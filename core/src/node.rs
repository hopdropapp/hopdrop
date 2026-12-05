//! A running Hopdrop device: identity, local discovery and transfers.

use std::{
    collections::HashMap,
    path::{Path, PathBuf},
    sync::{Arc, LazyLock, Mutex, RwLock},
    time::{Duration, Instant},
};

use iroh::{
    Endpoint, EndpointAddr, EndpointId, RelayMode, SecretKey,
    address_lookup::UserData,
    endpoint::{ApplicationClose, Connection, ConnectionError, RecvStream, VarInt, presets},
    protocol::{AcceptError, ProtocolHandler, Router},
};
use iroh_mdns_address_lookup::{DiscoveryEvent, MdnsAddressLookup};
use n0_future::StreamExt;
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    sync::oneshot,
    task::JoinHandle,
};
use tokio_util::sync::CancellationToken;

use crate::{
    error::CoreError,
    files::{self, Placement, Source},
    model::{
        DeviceKind, Direction, IncomingOffer, NodeConfig, NodeListener, OfferFile, Peer, Progress, Route, SendItem,
        TransferOutcome,
    },
    protocol::{self, ALPN, Answer, Offer, Received, read_frame, write_frame},
};

/// All core work runs here, whatever thread the app calls from.
static RUNTIME: LazyLock<tokio::runtime::Runtime> = LazyLock::new(|| {
    tokio::runtime::Builder::new_multi_thread()
        .enable_all()
        .thread_name("hopdrop-core")
        .build()
        .expect("failed to start the core runtime")
});

/// mDNS service name: Hopdrop devices only see each other, not every iroh app.
const SERVICE: &str = "hopdrop";
/// Prefix of the local-network announcement, so the format can change later.
const ANNOUNCE_V1: &str = "hd1";

/// QUIC close codes.
const CLOSE_DONE: VarInt = VarInt::from_u32(0);
const CLOSE_CANCELLED: VarInt = VarInt::from_u32(1);
const CLOSE_REFUSED: VarInt = VarInt::from_u32(2);

/// How long a person has to answer an offer.
const ANSWER_TIMEOUT: Duration = Duration::from_secs(10 * 60);
/// Progress events are sent at most this often.
const PROGRESS_EVERY: Duration = Duration::from_millis(100);
const CHUNK: usize = 256 * 1024;

/// Starts a node: loads (or creates) the device identity, starts listening
/// and starts looking for devices on the local network.
#[uniffi::export]
pub async fn start_node(config: NodeConfig, listener: Arc<dyn NodeListener>) -> Result<Arc<Node>, CoreError> {
    crate::logging::init();
    RUNTIME.spawn(Node::start(config, listener)).await.map_err(CoreError::net)?
}

enum Decision {
    Accept(PathBuf),
    Decline,
}

struct Shared {
    endpoint: Endpoint,
    listener: Arc<dyn NodeListener>,
    me: RwLock<protocol::Sender>,
    peers: Mutex<HashMap<EndpointId, (Peer, EndpointAddr)>>,
    pending: Mutex<HashMap<String, oneshot::Sender<Decision>>>,
    running: Mutex<HashMap<String, CancellationToken>>,
}

#[derive(uniffi::Object)]
pub struct Node {
    shared: Arc<Shared>,
    router: Router,
    discovery: JoinHandle<()>,
    _mdns: MdnsAddressLookup,
}

impl Node {
    async fn start(config: NodeConfig, listener: Arc<dyn NodeListener>) -> Result<Arc<Node>, CoreError> {
        let dir = PathBuf::from(&config.data_dir);
        tokio::fs::create_dir_all(&dir).await?;
        let key = load_or_create_key(&dir.join("identity.key")).await?;
        let me = protocol::Sender { name: clean_name(&config.device_name), kind: config.device_kind };

        let endpoint = Endpoint::builder(presets::Minimal)
            .secret_key(key)
            .relay_mode(if config.relay_fallback { RelayMode::Default } else { RelayMode::Disabled })
            .user_data_for_address_lookup(announcement(&me))
            .bind()
            .await
            .map_err(CoreError::net)?;

        let mdns = MdnsAddressLookup::builder().service_name(SERVICE).build(endpoint.id()).map_err(CoreError::net)?;
        endpoint.address_lookup().map_err(CoreError::net)?.add(mdns.clone());

        let shared = Arc::new(Shared {
            endpoint: endpoint.clone(),
            listener,
            me: RwLock::new(me),
            peers: Mutex::default(),
            pending: Mutex::default(),
            running: Mutex::default(),
        });
        let router = Router::builder(endpoint).accept(ALPN, Inbox(shared.clone())).spawn();
        let events = mdns.subscribe().await;
        let discovery = tokio::spawn(discover(shared.clone(), events));
        tracing::info!(id = %shared.endpoint.id(), relay = config.relay_fallback, "node started");
        Ok(Arc::new(Node { shared, router, discovery, _mdns: mdns }))
    }

    /// Remembers how to reach a peer, as discovery would.
    #[cfg(test)]
    fn remember(&self, peer: Peer, addr: EndpointAddr) {
        self.shared.peers.lock().unwrap().insert(addr.id, (peer, addr));
    }
}

#[uniffi::export]
impl Node {
    /// This device's id (its public key).
    pub fn id(&self) -> String {
        self.shared.endpoint.id().to_string()
    }

    /// Devices seen on the local network right now.
    pub fn peers(&self) -> Vec<Peer> {
        let mut v: Vec<_> = self.shared.peers.lock().unwrap().values().map(|(p, _)| p.clone()).collect();
        v.sort_by(|a, b| a.name.cmp(&b.name));
        v
    }

    /// Changes the name other devices see.
    pub fn set_device_name(&self, name: String) {
        let mut me = self.shared.me.write().unwrap();
        me.name = clean_name(&name);
        self.shared.endpoint.set_user_data_for_address_lookup(Some(announcement(&me)));
    }

    /// Sends files, folders and texts to a peer. Returns the transfer id at
    /// once; progress and the result arrive through the listener.
    pub fn send(&self, peer_id: String, items: Vec<SendItem>) -> Result<String, CoreError> {
        let id: EndpointId = peer_id.parse().map_err(|_| CoreError::UnknownPeer { peer_id: peer_id.clone() })?;
        let addr =
            self.shared.peers.lock().unwrap().get(&id).map(|(_, a)| a.clone()).unwrap_or_else(|| EndpointAddr::new(id));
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

        let transfer_id = uuid::Uuid::new_v4().to_string();
        let token = CancellationToken::new();
        self.shared.running.lock().unwrap().insert(transfer_id.clone(), token.clone());
        let shared = self.shared.clone();
        let tid = transfer_id.clone();
        RUNTIME.spawn(async move {
            let outcome = send_transfer(&shared, addr, paths, texts, &tid, &token).await;
            shared.running.lock().unwrap().remove(&tid);
            shared.listener.finished(tid, Direction::Outgoing, outcome);
        });
        Ok(transfer_id)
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
        match self.shared.running.lock().unwrap().get(&transfer_id) {
            Some(t) => {
                t.cancel();
                Ok(())
            }
            None => Err(CoreError::UnknownTransfer { transfer_id }),
        }
    }

    /// Stops everything and closes connections gracefully.
    pub async fn shutdown(&self) {
        self.discovery.abort();
        for t in self.shared.running.lock().unwrap().values() {
            t.cancel();
        }
        let router = self.router.clone();
        let _ = RUNTIME.spawn(async move { router.shutdown().await }).await;
    }
}

impl Drop for Node {
    fn drop(&mut self) {
        self.discovery.abort();
    }
}

// ---- identity and announcement ----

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

fn clean_name(name: &str) -> String {
    let name: String = name.chars().filter(|c| !c.is_control() && *c != '|').collect();
    let name = name.trim();
    if name.is_empty() { "Hopdrop device".to_string() } else { name.to_string() }
}

/// "hd1|<kind>|<name>", cut to fit an mDNS user-data record.
fn announcement(me: &protocol::Sender) -> UserData {
    let mut s = format!("{ANNOUNCE_V1}|{}|{}", me.kind.code(), me.name);
    while s.len() > UserData::MAX_LENGTH {
        s.pop();
    }
    UserData::try_from(s).expect("announcement fits")
}

fn parse_announcement(s: &str) -> Option<(String, DeviceKind)> {
    let mut parts = s.splitn(3, '|');
    if parts.next()? != ANNOUNCE_V1 {
        return None;
    }
    let kind = DeviceKind::from_code(parts.next()?);
    Some((clean_name(parts.next()?), kind))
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
                let Some((name, kind)) = endpoint_info.user_data().and_then(|u| parse_announcement(u.as_ref())) else {
                    continue;
                };
                let peer = Peer { id: id.to_string(), name, kind };
                let addr = endpoint_info.into_endpoint_addr();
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

// ---- transfers ----

type Step<T> = Result<T, String>;

fn s(e: impl std::fmt::Display) -> String {
    e.to_string()
}

fn route(conn: &Connection) -> Route {
    for p in conn.paths().iter() {
        if p.is_selected() {
            return if p.is_relay() { Route::Relay } else { Route::Direct };
        }
    }
    Route::Unknown
}

fn cancelled_by_peer(conn: &Connection) -> bool {
    matches!(conn.close_reason(), Some(ConnectionError::ApplicationClosed(ApplicationClose { error_code, .. })) if error_code == CLOSE_CANCELLED)
}

/// Sends throttled progress events.
struct Meter<'a> {
    shared: &'a Shared,
    conn: &'a Connection,
    transfer_id: &'a str,
    direction: Direction,
    peer_id: String,
    done: u64,
    total: u64,
    last: Instant,
}

impl<'a> Meter<'a> {
    fn new(shared: &'a Shared, conn: &'a Connection, transfer_id: &'a str, direction: Direction, total: u64) -> Self {
        let peer_id = conn.remote_id().to_string();
        let m = Meter { shared, conn, transfer_id, direction, peer_id, done: 0, total, last: Instant::now() };
        m.emit();
        m
    }

    fn add(&mut self, n: usize) {
        self.done += n as u64;
        if self.last.elapsed() >= PROGRESS_EVERY {
            self.last = Instant::now();
            self.emit();
        }
    }

    fn emit(&self) {
        self.shared.listener.progress(Progress {
            transfer_id: self.transfer_id.to_string(),
            direction: self.direction,
            peer_id: self.peer_id.clone(),
            done_bytes: self.done,
            total_bytes: self.total,
            route: route(self.conn),
        });
    }
}

async fn send_transfer(
    shared: &Shared,
    addr: EndpointAddr,
    paths: Vec<PathBuf>,
    texts: Vec<String>,
    transfer_id: &str,
    token: &CancellationToken,
) -> TransferOutcome {
    let sources = match tokio::task::spawn_blocking(move || files::collect(&paths)).await {
        Ok(Ok(s)) => s,
        Ok(Err(e)) => return TransferOutcome::Failed { message: e.to_string() },
        Err(e) => return TransferOutcome::Failed { message: e.to_string() },
    };
    if sources.len() > protocol::MAX_FILES {
        return TransferOutcome::Failed { message: "too many files in one batch".into() };
    }
    let offer = Offer {
        sender: shared.me.read().unwrap().clone(),
        files: sources.iter().map(|s| s.wire.clone()).collect(),
        texts,
    };
    let conn = tokio::select! {
        c = shared.endpoint.connect(addr, ALPN) => match c {
            Ok(c) => c,
            Err(e) => return TransferOutcome::Failed { message: e.to_string() },
        },
        _ = token.cancelled() => return TransferOutcome::Cancelled,
    };
    let result = tokio::select! {
        r = run_send(shared, &conn, &offer, &sources, transfer_id) => r,
        _ = token.cancelled() => {
            conn.close(CLOSE_CANCELLED, b"cancelled");
            return TransferOutcome::Cancelled;
        }
    };
    match result {
        Ok(outcome) => outcome,
        Err(_) if cancelled_by_peer(&conn) => TransferOutcome::Cancelled,
        Err(message) => TransferOutcome::Failed { message },
    }
}

async fn run_send(
    shared: &Shared,
    conn: &Connection,
    offer: &Offer,
    sources: &[Source],
    transfer_id: &str,
) -> Step<TransferOutcome> {
    let (mut send, mut recv) = conn.open_bi().await.map_err(s)?;
    write_frame(&mut send, offer).await.map_err(s)?;
    let answer: Answer = read_frame(&mut recv).await.map_err(s)?;
    if answer == Answer::Decline {
        conn.close(CLOSE_DONE, b"declined");
        return Ok(TransferOutcome::Declined);
    }
    let mut meter = Meter::new(shared, conn, transfer_id, Direction::Outgoing, offer.total_bytes());
    let mut buf = vec![0u8; CHUNK];
    for src in sources {
        let mut file = tokio::fs::File::open(&src.abs).await.map_err(s)?;
        let mut left = src.wire.size;
        while left > 0 {
            let want = buf.len().min(left as usize);
            let n = file.read(&mut buf[..want]).await.map_err(s)?;
            if n == 0 {
                return Err(format!("{} got shorter while sending", src.wire.path));
            }
            send.write_all(&buf[..n]).await.map_err(s)?;
            left -= n as u64;
            meter.add(n);
        }
    }
    send.finish().map_err(s)?;
    let _: Received = read_frame(&mut recv).await.map_err(s)?;
    meter.emit();
    conn.close(CLOSE_DONE, b"done");
    Ok(TransferOutcome::Completed { saved: Vec::new() })
}

/// Handles incoming connections.
#[derive(Clone)]
struct Inbox(Arc<Shared>);

impl std::fmt::Debug for Inbox {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str("Inbox")
    }
}

impl ProtocolHandler for Inbox {
    async fn accept(&self, conn: Connection) -> Result<(), AcceptError> {
        let shared = &self.0;
        let (mut send, mut recv) = conn.accept_bi().await?;
        let offer: Offer = match read_frame(&mut recv).await {
            Ok(o) => o,
            Err(_) => {
                conn.close(CLOSE_REFUSED, b"bad offer");
                return Ok(());
            }
        };
        let Some(rels) = check_offer(&offer) else {
            conn.close(CLOSE_REFUSED, b"bad offer");
            return Ok(());
        };

        let transfer_id = uuid::Uuid::new_v4().to_string();
        let token = CancellationToken::new();
        let (tx, rx) = oneshot::channel();
        shared.pending.lock().unwrap().insert(transfer_id.clone(), tx);
        shared.running.lock().unwrap().insert(transfer_id.clone(), token.clone());
        shared.listener.offer_received(IncomingOffer {
            transfer_id: transfer_id.clone(),
            from: Peer {
                id: conn.remote_id().to_string(),
                name: clean_name(&offer.sender.name),
                kind: offer.sender.kind,
            },
            files: offer.files.iter().map(|f| OfferFile { path: f.path.clone(), size: f.size }).collect(),
            texts: offer.texts.clone(),
            total_bytes: offer.total_bytes(),
        });

        let outcome = tokio::select! {
            r = receive(shared, &conn, &mut send, &mut recv, &offer, &rels, rx, &transfer_id) => match r {
                Ok(o) => o,
                Err(_) if cancelled_by_peer(&conn) => TransferOutcome::Cancelled,
                Err(message) => TransferOutcome::Failed { message },
            },
            _ = token.cancelled() => {
                conn.close(CLOSE_CANCELLED, b"cancelled");
                TransferOutcome::Cancelled
            }
        };
        shared.pending.lock().unwrap().remove(&transfer_id);
        shared.running.lock().unwrap().remove(&transfer_id);
        let finished_ok = matches!(outcome, TransferOutcome::Completed { .. } | TransferOutcome::Declined);
        shared.listener.finished(transfer_id, Direction::Incoming, outcome);
        if finished_ok {
            // Let the sender read our last frame before the connection goes away.
            let _ = tokio::time::timeout(Duration::from_secs(10), conn.closed()).await;
        }
        Ok(())
    }
}

/// Validates an offer from the network and returns the safe relative paths.
fn check_offer(offer: &Offer) -> Option<Vec<PathBuf>> {
    if offer.files.len() > protocol::MAX_FILES || offer.texts.iter().any(|t| t.len() > protocol::MAX_TEXT) {
        return None;
    }
    if offer.files.is_empty() && offer.texts.is_empty() {
        return None;
    }
    offer.files.iter().map(|f| files::sanitize(&f.path)).collect()
}

#[allow(clippy::too_many_arguments)]
async fn receive(
    shared: &Shared,
    conn: &Connection,
    send: &mut iroh::endpoint::SendStream,
    recv: &mut RecvStream,
    offer: &Offer,
    rels: &[PathBuf],
    answer: oneshot::Receiver<Decision>,
    transfer_id: &str,
) -> Step<TransferOutcome> {
    let decision = tokio::select! {
        d = tokio::time::timeout(ANSWER_TIMEOUT, answer) => match d {
            Ok(Ok(d)) => d,
            _ => Decision::Decline,
        },
        _ = conn.closed() => return Ok(TransferOutcome::Cancelled),
    };
    let folder = match decision {
        Decision::Decline => {
            write_frame(send, &Answer::Decline).await.map_err(s)?;
            return Ok(TransferOutcome::Declined);
        }
        Decision::Accept(folder) => folder,
    };
    write_frame(send, &Answer::Accept).await.map_err(s)?;

    let mut place = Placement::new(folder);
    let mut meter = Meter::new(shared, conn, transfer_id, Direction::Incoming, offer.total_bytes());
    let mut buf = vec![0u8; CHUNK];
    for (file, rel) in offer.files.iter().zip(rels) {
        let target = place.target(rel);
        let part = part_path(&target);
        let result = receive_file(recv, &target, &part, file.size, &mut buf, &mut meter).await;
        if let Err(e) = result {
            let _ = tokio::fs::remove_file(&part).await;
            return Err(e);
        }
    }
    write_frame(send, &Received).await.map_err(s)?;
    send.finish().map_err(s)?;
    meter.emit();
    Ok(TransferOutcome::Completed { saved: place.tops() })
}

fn part_path(target: &Path) -> PathBuf {
    let mut name = target.file_name().unwrap_or_default().to_os_string();
    name.push(".hopdrop-part");
    target.with_file_name(name)
}

async fn receive_file(
    recv: &mut RecvStream,
    target: &Path,
    part: &Path,
    size: u64,
    buf: &mut [u8],
    meter: &mut Meter<'_>,
) -> Step<()> {
    if let Some(dir) = target.parent() {
        tokio::fs::create_dir_all(dir).await.map_err(s)?;
    }
    let mut out = tokio::fs::File::create(part).await.map_err(s)?;
    let mut left = size;
    while left > 0 {
        let want = buf.len().min(left as usize);
        let n = recv.read(&mut buf[..want]).await.map_err(s)?.ok_or("the sender stopped early")?;
        out.write_all(&buf[..n]).await.map_err(s)?;
        left -= n as u64;
        meter.add(n);
    }
    out.flush().await.map_err(s)?;
    drop(out);
    tokio::fs::rename(part, target).await.map_err(s)?;
    Ok(())
}

#[cfg(test)]
mod tests {
    use std::net::{Ipv4Addr, SocketAddr};

    use iroh::TransportAddr;
    use tokio::sync::mpsc;

    use super::*;

    #[derive(Debug)]
    enum Event {
        Offer(IncomingOffer),
        Done(Direction, TransferOutcome),
    }

    struct Recorder(mpsc::UnboundedSender<Event>);

    struct Finder(mpsc::UnboundedSender<Peer>);

    impl NodeListener for Finder {
        fn peer_found(&self, peer: Peer) {
            let _ = self.0.send(peer);
        }
        fn peer_lost(&self, _: String) {}
        fn offer_received(&self, _: IncomingOffer) {}
        fn progress(&self, _: Progress) {}
        fn finished(&self, _: String, _: Direction, _: TransferOutcome) {}
    }

    impl NodeListener for Recorder {
        fn peer_found(&self, _: Peer) {}
        fn peer_lost(&self, _: String) {}
        fn offer_received(&self, offer: IncomingOffer) {
            let _ = self.0.send(Event::Offer(offer));
        }
        fn progress(&self, _: Progress) {}
        fn finished(&self, _: String, direction: Direction, outcome: TransferOutcome) {
            let _ = self.0.send(Event::Done(direction, outcome));
        }
    }

    async fn node(dir: &Path, name: &str) -> (Arc<Node>, mpsc::UnboundedReceiver<Event>) {
        let (tx, rx) = mpsc::unbounded_channel();
        let config = NodeConfig {
            device_name: name.into(),
            device_kind: DeviceKind::Mac,
            data_dir: dir.join(name).to_string_lossy().into_owned(),
            relay_fallback: false,
        };
        (start_node(config, Arc::new(Recorder(tx))).await.unwrap(), rx)
    }

    /// Lets `a` reach `b` over loopback, without waiting for mDNS.
    fn introduce(a: &Node, b: &Node) {
        let port = b.shared.endpoint.bound_sockets().iter().find(|s| s.is_ipv4()).unwrap().port();
        let addr = EndpointAddr::from_parts(
            b.shared.endpoint.id(),
            [TransportAddr::Ip(SocketAddr::new(Ipv4Addr::LOCALHOST.into(), port))],
        );
        a.remember(Peer { id: b.id(), name: "b".into(), kind: DeviceKind::Mac }, addr);
    }

    async fn next(rx: &mut mpsc::UnboundedReceiver<Event>) -> Event {
        tokio::time::timeout(Duration::from_secs(20), rx.recv()).await.expect("timed out").expect("closed")
    }

    #[tokio::test]
    async fn files_folders_and_text_arrive() {
        let tmp = tempfile::tempdir().unwrap();
        let (a, mut a_rx) = node(tmp.path(), "a").await;
        let (b, mut b_rx) = node(tmp.path(), "b").await;
        introduce(&a, &b);

        let src = tmp.path().join("src");
        std::fs::create_dir_all(src.join("Shoot/raw")).unwrap();
        let big: Vec<u8> = (0..3_000_000u32).map(|i| (i % 251) as u8).collect();
        std::fs::write(src.join("Shoot/raw/big.bin"), &big).unwrap();
        std::fs::write(src.join("Shoot/empty.txt"), b"").unwrap();
        std::fs::write(src.join("note.txt"), b"hello").unwrap();
        let inbox = tmp.path().join("inbox");
        std::fs::create_dir_all(&inbox).unwrap();
        std::fs::write(inbox.join("note.txt"), b"older").unwrap();

        a.send(
            b.id(),
            vec![
                SendItem::Path { path: src.join("Shoot").to_string_lossy().into() },
                SendItem::Path { path: src.join("note.txt").to_string_lossy().into() },
                SendItem::Text { text: "see you".into() },
            ],
        )
        .unwrap();

        let Event::Offer(offer) = next(&mut b_rx).await else { panic!("expected an offer") };
        assert_eq!(offer.from.name, "a");
        assert_eq!(offer.texts, vec!["see you".to_string()]);
        assert_eq!(offer.files.len(), 3);
        assert_eq!(offer.total_bytes, 3_000_005);
        b.respond(offer.transfer_id, true, Some(inbox.to_string_lossy().into())).unwrap();

        let Event::Done(Direction::Incoming, TransferOutcome::Completed { saved }) = next(&mut b_rx).await else {
            panic!("receive failed")
        };
        let Event::Done(Direction::Outgoing, TransferOutcome::Completed { .. }) = next(&mut a_rx).await else {
            panic!("send failed")
        };
        assert_eq!(std::fs::read(inbox.join("Shoot/raw/big.bin")).unwrap(), big);
        assert_eq!(std::fs::read(inbox.join("Shoot/empty.txt")).unwrap(), b"");
        assert_eq!(std::fs::read(inbox.join("note (2).txt")).unwrap(), b"hello");
        assert_eq!(std::fs::read(inbox.join("note.txt")).unwrap(), b"older");
        assert_eq!(saved.len(), 2);

        a.shutdown().await;
        b.shutdown().await;
    }

    #[tokio::test]
    async fn declining_tells_the_sender() {
        let tmp = tempfile::tempdir().unwrap();
        let (a, mut a_rx) = node(tmp.path(), "a").await;
        let (b, mut b_rx) = node(tmp.path(), "b").await;
        introduce(&a, &b);
        a.send(b.id(), vec![SendItem::Text { text: "hi".into() }]).unwrap();
        let Event::Offer(offer) = next(&mut b_rx).await else { panic!("expected an offer") };
        b.respond(offer.transfer_id, false, None).unwrap();
        assert!(matches!(next(&mut a_rx).await, Event::Done(Direction::Outgoing, TransferOutcome::Declined)));
        assert!(matches!(next(&mut b_rx).await, Event::Done(Direction::Incoming, TransferOutcome::Declined)));
    }

    #[tokio::test]
    async fn identity_survives_a_restart() {
        let tmp = tempfile::tempdir().unwrap();
        let (a, _) = node(tmp.path(), "a").await;
        let id = a.id();
        a.shutdown().await;
        drop(a);
        let (a, _) = node(tmp.path(), "a").await;
        assert_eq!(a.id(), id);
    }

    /// Needs multicast on the local network, so it doesn't run by default.
    #[tokio::test]
    #[ignore]
    async fn devices_find_each_other_over_mdns() {
        let tmp = tempfile::tempdir().unwrap();
        let start = |name: &str| {
            let (tx, rx) = mpsc::unbounded_channel();
            let config = NodeConfig {
                device_name: name.into(),
                device_kind: DeviceKind::Mac,
                data_dir: tmp.path().join(name).to_string_lossy().into_owned(),
                relay_fallback: false,
            };
            (start_node(config, Arc::new(Finder(tx))), rx)
        };
        let (a, mut a_rx) = start("a");
        let (b, _) = start("b");
        let (_a, b) = (a.await.unwrap(), b.await.unwrap());
        let found =
            tokio::time::timeout(Duration::from_secs(20), a_rx.recv()).await.expect("not found in time").unwrap();
        assert_eq!(found.id, b.id());
        assert_eq!(found.name, "b");
    }

    #[test]
    fn announcements_round_trip() {
        let me = protocol::Sender { name: "Noah's Mac".into(), kind: DeviceKind::Mac };
        let got = parse_announcement(announcement(&me).as_ref());
        assert_eq!(got, Some(("Noah's Mac".to_string(), DeviceKind::Mac)));
        let long = protocol::Sender { name: "é".repeat(300), kind: DeviceKind::Iphone };
        assert!(announcement(&long).to_string().len() <= UserData::MAX_LENGTH);
        assert_eq!(parse_announcement("other|mac|x"), None);
    }
}
