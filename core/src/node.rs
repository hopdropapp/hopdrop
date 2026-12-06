//! A running Hopdrop device: identity, settings, local discovery, and the
//! calls the apps make. Transfers live in [`crate::transfer`], pairing in
//! [`crate::pairing`] and LocalSend in [`crate::localsend`].

use std::{
    collections::HashMap,
    net::{SocketAddr, SocketAddrV4},
    path::{Path, PathBuf},
    sync::{Arc, LazyLock, Mutex, RwLock},
    time::Duration,
};

use iroh::{
    Endpoint, EndpointAddr, EndpointId, RelayMap, RelayMode, RelayUrl, SecretKey,
    address_lookup::UserData,
    endpoint::{PortmapperConfig, QuicTransportConfig, presets},
    protocol::Router,
};
use iroh_mdns_address_lookup::{DiscoveryEvent, MdnsAddressLookup};
use n0_future::StreamExt;
use tokio::{sync::oneshot, task::JoinHandle};

use crate::{
    dht::Dht,
    error::CoreError,
    localsend::LocalSend,
    model::{DeviceKind, Invite, NetworkSettings, NodeConfig, NodeListener, Peer, SendItem, Visibility},
    net::{self, RateLimiter},
    pairing::{self, ActiveInvite, Greeter},
    protocol::{self, ALPN, HELLO_ALPN, NAME_ALPN, UNPAIR_ALPN},
    rename::{self, NameTag, Told},
    transfer::{self, Control, Inbox},
    trust::TrustStore,
    unpair::{self, Farewell, Forgotten},
};

/// All core work runs here, whatever thread the app calls from.
pub(crate) static RUNTIME: LazyLock<tokio::runtime::Runtime> = LazyLock::new(|| {
    tokio::runtime::Builder::new_multi_thread()
        .enable_all()
        .thread_name("hopdrop-core")
        .build()
        .expect("failed to start the core runtime")
});

/// mDNS service name: Hopdrop devices only see each other, not every iroh app.
const SERVICE: &str = "hopdrop";
/// Prefix of the public local-network announcement: "hd1|kind|name".
const ANNOUNCE_V1: &str = "hd1";
/// Prefix of the announcement only paired devices act on: "hd1p|kind".
/// It leaves the name out; they have it already.
const ANNOUNCE_PRIVATE_V1: &str = "hd1p";
/// How often our own DHT record is refreshed while someone may look for it.
const REPUBLISH_EVERY: Duration = Duration::from_secs(15 * 60);

/// Starts a node: loads (or creates) the device identity, starts listening
/// and starts looking for devices on the local network.
#[uniffi::export]
pub async fn start_node(config: NodeConfig, listener: Arc<dyn NodeListener>) -> Result<Arc<Node>, CoreError> {
    crate::logging::init();
    RUNTIME.spawn(Node::start(config, listener)).await.map_err(CoreError::net)?
}

pub(crate) enum Decision {
    Accept(PathBuf),
    Decline,
}

/// State every part of the node shares.
pub(crate) struct Shared {
    pub endpoint: Endpoint,
    pub listener: Arc<dyn NodeListener>,
    pub me: RwLock<protocol::Sender>,
    pub settings: RwLock<NetworkSettings>,
    /// Hopdrop devices seen on the local network.
    pub peers: Mutex<HashMap<EndpointId, (Peer, EndpointAddr)>>,
    pub trust: Mutex<TrustStore>,
    /// Devices forgotten here that still have to hear it.
    pub forgotten: Mutex<Forgotten>,
    /// The name each paired device last heard from this one.
    pub told: Mutex<Told>,
    /// Offers waiting for the person to answer.
    pub pending: Mutex<HashMap<String, oneshot::Sender<Decision>>>,
    /// Transfers that can be paused or cancelled.
    pub running: Mutex<HashMap<String, Control>>,
    /// Pairing requests waiting for the person to answer.
    pub pairing: Mutex<HashMap<String, oneshot::Sender<bool>>>,
    pub invites: Mutex<Vec<ActiveInvite>>,
    /// Devices found through three-word codes being redeemed, by the words,
    /// so their safety number can be shown while their owner decides.
    pub redeeming: Mutex<HashMap<crate::codes::Words, EndpointId>>,
    pub limiter: RateLimiter,
    pub dht: Dht,
    pub local_send: Mutex<Option<Arc<LocalSend>>>,
}

impl Shared {
    pub fn settings(&self) -> NetworkSettings {
        self.settings.read().unwrap().clone()
    }

    pub fn me(&self) -> protocol::Sender {
        self.me.read().unwrap().clone()
    }

    pub fn is_paired(&self, id: &str) -> bool {
        self.trust.lock().unwrap().contains(id)
    }

    /// Whether this device announces itself and listens for strangers.
    pub fn accepts_strangers(&self) -> bool {
        self.settings.read().unwrap().visibility == Visibility::Everyone
    }

    /// Where a Hopdrop device can be reached: from mDNS, else from the DHT,
    /// else by id alone (which only a relay can make work).
    pub async fn resolve(&self, id: EndpointId) -> EndpointAddr {
        if let Some((_, addr)) = self.peers.lock().unwrap().get(&id) {
            return addr.clone();
        }
        if !self.settings().local_only
            && let Ok(Some(addr)) = self.dht.lookup(id).await
        {
            return addr;
        }
        EndpointAddr::new(id)
    }

    /// Puts our address on the DHT, if anyone far away may look for it.
    pub async fn publish_self(&self) {
        let s = self.settings();
        let wanted = !s.local_only
            && (!self.invites.lock().unwrap().is_empty() || self.trust.lock().unwrap().ids().next().is_some());
        if !wanted {
            return;
        }
        let _ = tokio::time::timeout(Duration::from_secs(3), self.endpoint.online()).await;
        if let Err(e) = self.dht.publish_self(self.endpoint.secret_key(), &self.endpoint.addr()).await {
            tracing::warn!(error = %e, "could not publish our address");
        }
    }
}

#[derive(uniffi::Object)]
pub struct Node {
    shared: Arc<Shared>,
    router: Router,
    tasks: Vec<JoinHandle<()>>,
    _mdns: MdnsAddressLookup,
}

impl Node {
    async fn start(config: NodeConfig, listener: Arc<dyn NodeListener>) -> Result<Arc<Node>, CoreError> {
        let dir = PathBuf::from(&config.data_dir);
        tokio::fs::create_dir_all(&dir).await?;
        let key = load_or_create_key(&dir.join("identity.key")).await?;
        let me = protocol::Sender { name: clean_name(&config.device_name), kind: config.device_kind };
        let settings = config.settings;

        // The relay is how two devices behind NATs learn their public
        // addresses and punch through, so it stays on unless the node keeps
        // to the local network. Whether data may go through it is
        // `relay_fallback`, checked per transfer.
        let relay = if settings.local_only { RelayMode::Disabled } else { relay_mode(&settings.relay_urls) };
        let transport = QuicTransportConfig::builder()
            .congestion_controller_factory(net::controller(
                settings.congestion,
                settings.upload_limit,
                settings.circuit_breaker,
            ))
            .build();
        let mut builder = Endpoint::builder(presets::Minimal)
            .secret_key(key)
            .relay_mode(relay)
            .transport_config(transport)
            .portmapper_config(if settings.port_mapping && !settings.local_only {
                PortmapperConfig::default()
            } else {
                PortmapperConfig::Disabled
            });
        if let Some(announce) = announcement(&me, settings.visibility) {
            builder = builder.user_data_for_address_lookup(announce);
        }
        if settings.bypass_vpn {
            match net::physical_ipv4() {
                Some(ip) => {
                    tracing::info!(%ip, "binding to the physical interface");
                    builder = builder
                        .clear_ip_transports()
                        .bind_addr(SocketAddr::V4(SocketAddrV4::new(ip, 0)))
                        .map_err(CoreError::net)?;
                }
                None => tracing::warn!("no physical interface found; the VPN stays in the way"),
            }
        }
        let endpoint = builder.bind().await.map_err(CoreError::net)?;

        // On the local network's interfaces, not the default route's: that
        // may be a VPN or a proxy's TUN, where no one nearby hears it.
        let mdns = MdnsAddressLookup::builder()
            .service_name(SERVICE)
            .multicast_interfaces_v4(net::lan_ipv4s)
            .build(endpoint.id())
            .map_err(CoreError::net)?;
        endpoint.address_lookup().map_err(CoreError::net)?.add(mdns.clone());

        let trust = TrustStore::load(&dir);
        let told = Told::load(&dir, &me.name, trust.ids());
        let shared = Arc::new(Shared {
            endpoint: endpoint.clone(),
            listener,
            me: RwLock::new(me),
            limiter: RateLimiter::new(settings.upload_limit),
            settings: RwLock::new(settings.clone()),
            peers: Mutex::default(),
            trust: Mutex::new(trust),
            forgotten: Mutex::new(Forgotten::load(&dir)),
            told: Mutex::new(told),
            pending: Mutex::default(),
            running: Mutex::default(),
            pairing: Mutex::default(),
            invites: Mutex::default(),
            redeeming: Mutex::default(),
            dht: Dht::default(),
            local_send: Mutex::default(),
        });
        let router = Router::builder(endpoint)
            .accept(ALPN, Inbox(shared.clone()))
            .accept(HELLO_ALPN, Greeter(shared.clone()))
            .accept(UNPAIR_ALPN, Farewell(shared.clone()))
            .accept(NAME_ALPN, NameTag(shared.clone()))
            .spawn();
        let events = mdns.subscribe().await;
        let tasks = vec![
            tokio::spawn(discover(shared.clone(), events)),
            tokio::spawn(republish(shared.clone())),
            tokio::spawn(follow_up(shared.clone())),
        ];
        if settings.local_send {
            match LocalSend::start(&shared, &dir).await {
                Ok(ls) => *shared.local_send.lock().unwrap() = Some(ls),
                Err(e) => tracing::warn!(error = %e, "LocalSend is off: could not start it"),
            }
        }
        tracing::info!(id = %shared.endpoint.id(), ?settings, "node started");
        Ok(Arc::new(Node { shared, router, tasks, _mdns: mdns }))
    }

    /// Remembers how to reach a peer, as discovery would.
    #[cfg(test)]
    pub(crate) fn remember(&self, peer: Peer, addr: EndpointAddr) {
        self.shared.peers.lock().unwrap().insert(addr.id, (peer, addr));
    }

    /// Pairs with a device without asking, as if it had been.
    #[cfg(test)]
    pub(crate) fn trust_for_test(&self, peer_id: &str) {
        self.shared.trust.lock().unwrap().add(peer_id, "test", DeviceKind::Mac);
        self.shared.told.lock().unwrap().set(peer_id, &self.shared.me().name);
    }

    #[cfg(test)]
    pub(crate) fn waiting_to_tell(&self, peer_id: &str) -> bool {
        self.shared.forgotten.lock().unwrap().contains(peer_id)
    }

    #[cfg(test)]
    pub(crate) fn port(&self) -> u16 {
        self.shared.endpoint.bound_sockets().iter().find(|s| s.is_ipv4()).unwrap().port()
    }
}

#[uniffi::export]
impl Node {
    /// This device's id (its public key).
    pub fn id(&self) -> String {
        self.shared.endpoint.id().to_string()
    }

    /// Devices seen on the local network right now, LocalSend apps included.
    pub fn peers(&self) -> Vec<Peer> {
        let mut v: Vec<_> = self.shared.peers.lock().unwrap().values().map(|(p, _)| p.clone()).collect();
        if let Some(ls) = self.shared.local_send.lock().unwrap().as_ref() {
            v.extend(ls.peers());
        }
        v.sort_by(|a, b| a.name.cmp(&b.name));
        v
    }

    /// Changes the name other devices see.
    /// Paired devices are told it too, now or once they can be reached.
    pub fn set_device_name(&self, name: String) {
        let visibility = self.shared.settings.read().unwrap().visibility;
        {
            let mut me = self.shared.me.write().unwrap();
            me.name = clean_name(&name);
            self.shared.endpoint.set_user_data_for_address_lookup(announcement(&me, visibility));
        }
        let shared = self.shared.clone();
        RUNTIME.spawn(async move { rename::tell_all(&shared) });
    }

    /// Applies new settings. Visibility, the upload limit and LocalSend
    /// change at once; the rest need `shutdown` and a new node.
    pub async fn apply_settings(&self, settings: NetworkSettings) {
        let shared = self.shared.clone();
        let _ = RUNTIME
            .spawn(async move {
                let old = std::mem::replace(&mut *shared.settings.write().unwrap(), settings.clone());
                shared.limiter.set_rate(settings.upload_limit);
                if old.visibility != settings.visibility {
                    let me = shared.me();
                    shared.endpoint.set_user_data_for_address_lookup(announcement(&me, settings.visibility));
                }
                if old.local_send != settings.local_send {
                    let running = shared.local_send.lock().unwrap().take();
                    if let Some(ls) = running {
                        ls.stop();
                    }
                    if settings.local_send {
                        let dir = shared.trust.lock().unwrap().dir();
                        match LocalSend::start(&shared, &dir).await {
                            Ok(ls) => *shared.local_send.lock().unwrap() = Some(ls),
                            Err(e) => tracing::warn!(error = %e, "could not start LocalSend"),
                        }
                    }
                }
            })
            .await;
    }

    /// Sends files, folders and texts to a peer. Returns the transfer id at
    /// once; progress and the result arrive through the listener.
    pub fn send(&self, peer_id: String, items: Vec<SendItem>) -> Result<String, CoreError> {
        let mut paths = Vec::new();
        let mut texts = Vec::new();
        for item in items {
            match item {
                SendItem::Path { path } => paths.push(PathBuf::from(path)),
                SendItem::Text { text } if text.len() > protocol::MAX_TEXT => {
                    return Err(CoreError::InvalidInput { message: "text is longer than 1 MB".into() });
                }
                SendItem::Text { text } => texts.push(text),
            }
        }
        if paths.is_empty() && texts.is_empty() {
            return Err(CoreError::InvalidInput { message: "nothing to send".into() });
        }
        if peer_id.starts_with(crate::localsend::ID_PREFIX) {
            let ls = self.shared.local_send.lock().unwrap().clone();
            let ls = ls.ok_or(CoreError::Unavailable { message: "LocalSend is turned off".into() })?;
            return ls.send(&self.shared, &peer_id, paths, texts);
        }
        let id: EndpointId = peer_id.parse().map_err(|_| CoreError::UnknownPeer { peer_id: peer_id.clone() })?;
        Ok(transfer::start_send(&self.shared, id, paths, texts))
    }

    /// Answers an incoming offer. Accepting needs the folder to save into.
    pub fn respond(&self, transfer_id: String, accept: bool, folder: Option<String>) -> Result<(), CoreError> {
        let decision = match (accept, folder) {
            (false, _) => Decision::Decline,
            (true, Some(f)) => Decision::Accept(PathBuf::from(f)),
            (true, None) => return Err(CoreError::InvalidInput { message: "accepting needs a folder".into() }),
        };
        let tx = self.shared.pending.lock().unwrap().remove(&transfer_id);
        match tx {
            Some(tx) => {
                let _ = tx.send(decision);
                Ok(())
            }
            None => Err(CoreError::UnknownTransfer { transfer_id }),
        }
    }

    /// Stops a running transfer, in either direction.
    pub fn cancel(&self, transfer_id: String) -> Result<(), CoreError> {
        self.control(&transfer_id).map(|c| c.token.cancel())
    }

    /// Holds a running transfer where it is, in either direction.
    pub fn pause(&self, transfer_id: String) -> Result<(), CoreError> {
        self.control(&transfer_id).map(|c| c.set_paused(true))
    }

    pub fn resume(&self, transfer_id: String) -> Result<(), CoreError> {
        self.control(&transfer_id).map(|c| c.set_paused(false))
    }

    /// Makes a fresh invite: words, a link and a manual code. Older invites
    /// keep working until they expire.
    pub async fn create_invite(&self) -> Result<Invite, CoreError> {
        let shared = self.shared.clone();
        RUNTIME.spawn(async move { pairing::create_invite(&shared).await }).await.map_err(CoreError::net)?
    }

    /// Stops every invite from working.
    pub fn cancel_invites(&self) {
        let gone: Vec<_> = self.shared.invites.lock().unwrap().drain(..).collect();
        let shared = self.shared.clone();
        RUNTIME.spawn(async move {
            for invite in gone {
                let _ = shared.dht.withdraw_pickup(invite.words).await;
            }
        });
    }

    /// Uses someone else's code: three words, a link or an "hd1:" code.
    /// Returns once they have answered; on yes both devices are paired.
    pub async fn redeem_code(&self, code: String) -> Result<Peer, CoreError> {
        let shared = self.shared.clone();
        RUNTIME.spawn(async move { pairing::redeem(&shared, &code).await }).await.map_err(CoreError::net)?
    }

    /// The paired device a code belongs to, if it is one, so the app can say
    /// so instead of pairing again. Three words need a DHT lookup.
    pub async fn paired_device_for_code(&self, code: String) -> Result<Option<Peer>, CoreError> {
        let shared = self.shared.clone();
        RUNTIME.spawn(async move { pairing::known_device(&shared, &code).await }).await.map_err(CoreError::net)?
    }

    /// For an "hd1:" code: the reply code to send back, so the other device
    /// can reach this one too. Keep `redeem_code` running meanwhile.
    pub fn reply_code(&self, code: String) -> Result<String, CoreError> {
        pairing::reply_code(&self.shared, &code)
    }

    /// Takes the reply code to one of our "hd1:" codes and reaches out to
    /// that device, so its connection gets through the NATs in between.
    pub fn accept_reply_code(&self, reply: String) -> Result<(), CoreError> {
        pairing::accept_reply(&self.shared, &reply)
    }

    /// Answers a pairing request.
    pub fn answer_pairing(&self, request_id: String, accept: bool) -> Result<(), CoreError> {
        let tx = self.shared.pairing.lock().unwrap().remove(&request_id);
        match tx {
            Some(tx) => {
                let _ = tx.send(accept);
                Ok(())
            }
            None => Err(CoreError::UnknownTransfer { transfer_id: request_id }),
        }
    }

    /// The devices this one is paired with.
    pub fn paired_devices(&self) -> Vec<Peer> {
        self.shared.trust.lock().unwrap().peers()
    }

    /// Unpairs a device, on both sides: it is told, now or once it can be
    /// reached, and forgets this one too. Returns whether it was paired.
    pub fn forget_device(&self, peer_id: String) -> bool {
        let gone = drop_trust(&self.shared, &peer_id);
        if gone {
            self.shared.forgotten.lock().unwrap().add(&peer_id);
            unpair::tell_later(&self.shared, &peer_id, None);
        }
        gone
    }

    /// The safety number for a code being redeemed, once the other device is
    /// known: at once for links and hd1 codes, and after the DHT lookup for
    /// three words. The person who made the code sees the same digits with
    /// their pairing request. None for an unknown code or before the lookup.
    pub fn code_safety_number(&self, code: String) -> Option<String> {
        let id = match crate::codes::parse(&code)? {
            crate::codes::Code::Link { id, .. } => id,
            crate::codes::Code::Manual(m) => m.addr.id,
            crate::codes::Code::Words(w) => *self.shared.redeeming.lock().unwrap().get(&w)?,
        };
        Some(crate::trust::safety_number(self.shared.endpoint.id().as_bytes(), id.as_bytes()))
    }

    /// Twelve digits to compare with a paired device's screen.
    pub fn safety_number(&self, peer_id: String) -> Result<String, CoreError> {
        let id: EndpointId = peer_id.parse().map_err(|_| CoreError::UnknownPeer { peer_id: peer_id.clone() })?;
        Ok(crate::trust::safety_number(self.shared.endpoint.id().as_bytes(), id.as_bytes()))
    }

    /// Stops everything and closes connections gracefully.
    pub async fn shutdown(&self) {
        for t in &self.tasks {
            t.abort();
        }
        for c in self.shared.running.lock().unwrap().values() {
            c.token.cancel();
        }
        if let Some(ls) = self.shared.local_send.lock().unwrap().take() {
            ls.stop();
        }
        let router = self.router.clone();
        let _ = RUNTIME.spawn(async move { router.shutdown().await }).await;
    }
}

impl Node {
    fn control(&self, transfer_id: &str) -> Result<Control, CoreError> {
        self.shared
            .running
            .lock()
            .unwrap()
            .get(transfer_id)
            .cloned()
            .ok_or_else(|| CoreError::UnknownTransfer { transfer_id: transfer_id.to_string() })
    }
}

impl Drop for Node {
    fn drop(&mut self) {
        for t in &self.tasks {
            t.abort();
        }
    }
}

// ---- identity and announcement ----

/// n0's public relays, or the ones in the settings that are valid URLs.
/// iroh measures every relay in the map and homes on the closest.
pub(crate) fn relay_mode(urls: &[String]) -> RelayMode {
    let mut ours = Vec::new();
    for u in urls.iter().map(|u| u.trim()).filter(|u| !u.is_empty()) {
        match u.parse::<RelayUrl>() {
            Ok(url) if u.starts_with("https://") || u.starts_with("http://") => ours.push(url),
            _ => tracing::warn!(url = u, "not a relay URL; skipped"),
        }
    }
    if ours.is_empty() { RelayMode::Default } else { RelayMode::Custom(ours.into_iter().collect::<RelayMap>()) }
}

async fn load_or_create_key(path: &Path) -> Result<SecretKey, CoreError> {
    match tokio::fs::read(path).await {
        Ok(bytes) => {
            let bytes: [u8; 32] =
                bytes.try_into().map_err(|_| CoreError::Io { message: format!("{} is damaged", path.display()) })?;
            Ok(SecretKey::from_bytes(&bytes))
        }
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => {
            let key = SecretKey::generate();
            let tmp = path.with_extension("tmp");
            tokio::fs::write(&tmp, key.to_bytes()).await?;
            tokio::fs::rename(&tmp, path).await?;
            Ok(key)
        }
        Err(e) => Err(e.into()),
    }
}

pub(crate) fn clean_name(name: &str) -> String {
    let name: String = name.chars().filter(|c| !c.is_control() && *c != '|').collect();
    let name = name.trim();
    if name.is_empty() { "Hopdrop device".to_string() } else { name.to_string() }
}

/// What this device says about itself on the local network, by visibility:
/// its name and kind to everyone, only its kind to paired devices, or
/// nothing at all.
fn announcement(me: &protocol::Sender, visibility: Visibility) -> Option<UserData> {
    let mut s = match visibility {
        Visibility::Everyone => format!("{ANNOUNCE_V1}|{}|{}", me.kind.code(), me.name),
        Visibility::MyDevices => format!("{ANNOUNCE_PRIVATE_V1}|{}", me.kind.code()),
        Visibility::Hidden => return None,
    };
    while s.len() > UserData::MAX_LENGTH {
        s.pop();
    }
    Some(UserData::try_from(s).expect("announcement fits"))
}

enum Announced {
    Public(String, DeviceKind),
    Private(DeviceKind),
}

fn parse_announcement(s: &str) -> Option<Announced> {
    let mut parts = s.splitn(3, '|');
    match parts.next()? {
        ANNOUNCE_V1 => {
            let kind = DeviceKind::from_code(parts.next()?);
            Some(Announced::Public(clean_name(parts.next()?), kind))
        }
        ANNOUNCE_PRIVATE_V1 => Some(Announced::Private(DeviceKind::from_code(parts.next()?))),
        _ => None,
    }
}

/// Forgets a paired device here, and takes it off the radar if it was only
/// there for being paired. Returns whether it was paired.
pub(crate) fn drop_trust(shared: &Shared, peer_id: &str) -> bool {
    let gone = shared.trust.lock().unwrap().remove(peer_id);
    shared.told.lock().unwrap().remove(peer_id);
    if gone && let Ok(id) = peer_id.parse::<EndpointId>() {
        let mut peers = shared.peers.lock().unwrap();
        let private = peers.get(&id).is_some_and(|(p, _)| p.paired);
        if let Some((p, _)) = peers.get_mut(&id) {
            p.paired = false;
        }
        if private {
            // It only announced itself to paired devices.
            peers.remove(&id);
            drop(peers);
            shared.listener.peer_lost(peer_id.to_string());
        }
    }
    gone
}

// ---- discovery ----

async fn discover(shared: Arc<Shared>, mut events: impl n0_future::Stream<Item = DiscoveryEvent> + Unpin) {
    let me = shared.endpoint.id();
    while let Some(event) = events.next().await {
        match event {
            DiscoveryEvent::Discovered { endpoint_info, .. } => {
                let id = endpoint_info.endpoint_id;
                if id == me {
                    continue;
                }
                let key = id.to_string();
                let announced = endpoint_info.user_data().and_then(|u| parse_announcement(u.as_ref()));
                let peer = {
                    let mut trust = shared.trust.lock().unwrap();
                    match announced {
                        Some(Announced::Public(name, kind)) => {
                            trust.refresh(&key, &name, kind);
                            Some(Peer { id: key.clone(), name, kind, paired: trust.contains(&key), local_send: false })
                        }
                        // Only paired devices know who announces privately.
                        Some(Announced::Private(kind)) => trust.get(&key).map(|t| Peer {
                            id: key.clone(),
                            name: t.name.clone(),
                            kind,
                            paired: true,
                            local_send: false,
                        }),
                        None => None,
                    }
                };
                let addr = endpoint_info.into_endpoint_addr();
                // A device we forgot while it was away: now it can hear it.
                if shared.forgotten.lock().unwrap().contains(&key) {
                    unpair::tell_later(&shared, &key, Some(addr.clone()));
                }
                // A paired device that missed a new name of ours (it checks whether it did).
                rename::tell_later(&shared, &key, Some(addr.clone()));
                let Some(peer) = peer else {
                    // It went quiet (hidden) or private: drop it if we showed it.
                    if shared.peers.lock().unwrap().remove(&id).is_some() {
                        shared.listener.peer_lost(key);
                    }
                    continue;
                };
                let changed = {
                    let mut peers = shared.peers.lock().unwrap();
                    let old = peers.insert(id, (peer.clone(), addr));
                    old.is_none_or(|(p, _)| p != peer)
                };
                if changed {
                    tracing::info!(peer = %id, name = %peer.name, "found a device");
                    shared.listener.peer_found(peer);
                }
            }
            DiscoveryEvent::Expired { endpoint_id } if shared.peers.lock().unwrap().remove(&endpoint_id).is_some() => {
                shared.listener.peer_lost(endpoint_id.to_string());
            }
            #[allow(unreachable_patterns)]
            _ => {}
        }
    }
}

/// How often devices that still have something to hear are tried again.
const FOLLOW_UP_EVERY: Duration = Duration::from_secs(10 * 60);
/// Before the first round: devices nearby turn up on their own by then.
const FOLLOW_UP_FIRST: Duration = Duration::from_secs(30);

/// Tries again to reach devices that still have something to hear: that
/// they were forgotten, or this device's new name.
async fn follow_up(shared: Arc<Shared>) {
    tokio::time::sleep(FOLLOW_UP_FIRST).await;
    loop {
        unpair::tell_all(&shared);
        rename::tell_all(&shared);
        tokio::time::sleep(FOLLOW_UP_EVERY).await;
    }
}

/// Keeps our DHT record fresh, so paired devices far away can find us.
async fn republish(shared: Arc<Shared>) {
    loop {
        shared.publish_self().await;
        tokio::time::sleep(REPUBLISH_EVERY).await;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn announcements_round_trip() {
        let me = protocol::Sender { name: "Noah's Mac".into(), kind: DeviceKind::Mac };
        let public = announcement(&me, Visibility::Everyone).unwrap();
        assert!(matches!(
            parse_announcement(public.as_ref()),
            Some(Announced::Public(n, DeviceKind::Mac)) if n == "Noah's Mac"
        ));
        let private = announcement(&me, Visibility::MyDevices).unwrap();
        assert!(matches!(parse_announcement(private.as_ref()), Some(Announced::Private(DeviceKind::Mac))));
        assert!(announcement(&me, Visibility::Hidden).is_none());
        let long = protocol::Sender { name: "é".repeat(300), kind: DeviceKind::Iphone };
        assert!(announcement(&long, Visibility::Everyone).unwrap().to_string().len() <= UserData::MAX_LENGTH);
        assert!(parse_announcement("other|mac|x").is_none());
    }
}
