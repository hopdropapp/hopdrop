//! Unpairing is mutual: forgetting a device tells it, over [`UNPAIR_ALPN`],
//! and it forgets this one too. The connection itself says who is asking, so
//! a device can only ever have itself forgotten.
//!
//! A device that can't be reached hears it later: the notice waits in
//! `forgotten.json` and is tried again when the device turns up on the local
//! network, every little while for one far away (see `node::follow_up`), for
//! up to [`GIVE_UP_AFTER`]. Pairing with it again drops the notice.

use std::{
    collections::{BTreeMap, HashSet},
    path::{Path, PathBuf},
    sync::Arc,
    time::{Duration, SystemTime, UNIX_EPOCH},
};

use iroh::{
    EndpointAddr, EndpointId,
    endpoint::{ApplicationClose, Connection, ConnectionError},
    protocol::{AcceptError, ProtocolHandler},
};

use crate::{
    node::{RUNTIME, Shared, drop_trust},
    protocol::UNPAIR_ALPN,
    transfer::CLOSE_DONE,
};

/// How long a notice keeps waiting for a device that doesn't turn up.
const GIVE_UP_AFTER: Duration = Duration::from_secs(30 * 24 * 60 * 60);
const CONNECT_FOR: Duration = Duration::from_secs(15);
const ANSWER_FOR: Duration = Duration::from_secs(10);

/// Devices that still have to hear they were forgotten, with when (seconds
/// since 1970). Its own file: older versions read `trusted.json` as devices only.
#[derive(Debug)]
pub(crate) struct Forgotten {
    path: PathBuf,
    devices: BTreeMap<String, u64>,
    /// Being told right now, so one device isn't told twice at once.
    telling: HashSet<String>,
}

fn now() -> u64 {
    SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or_default()
}

impl Forgotten {
    pub fn load(dir: &Path) -> Self {
        let path = dir.join("forgotten.json");
        let devices = std::fs::read(&path).ok().and_then(|b| serde_json::from_slice(&b).ok()).unwrap_or_default();
        let mut f = Forgotten { path, devices, telling: HashSet::new() };
        let before = f.devices.len();
        let cutoff = now().saturating_sub(GIVE_UP_AFTER.as_secs());
        f.devices.retain(|_, since| *since >= cutoff);
        if f.devices.len() != before {
            f.save();
        }
        f
    }

    pub fn add(&mut self, id: &str) {
        self.devices.insert(id.to_string(), now());
        self.save();
    }

    /// Paired again, or it has heard: nothing left to tell it.
    pub fn remove(&mut self, id: &str) {
        if self.devices.remove(id).is_some() {
            self.save();
        }
    }

    pub fn contains(&self, id: &str) -> bool {
        self.devices.contains_key(id)
    }

    fn ids(&self) -> Vec<String> {
        self.devices.keys().cloned().collect()
    }

    fn save(&self) {
        let Ok(bytes) = serde_json::to_vec_pretty(&self.devices) else { return };
        let tmp = self.path.with_extension("tmp");
        if std::fs::write(&tmp, bytes).and_then(|_| std::fs::rename(&tmp, &self.path)).is_err() {
            tracing::warn!(path = %self.path.display(), "could not save forgotten devices");
        }
    }
}

/// Tells a forgotten device in the background, unless that's already under way.
/// `addr` is where it was just seen, if it was.
pub(crate) fn tell_later(shared: &Arc<Shared>, id: &str, addr: Option<EndpointAddr>) {
    {
        let mut f = shared.forgotten.lock().unwrap();
        if !f.contains(id) || !f.telling.insert(id.to_string()) {
            return;
        }
    }
    let shared = shared.clone();
    let id = id.to_string();
    RUNTIME.spawn(async move {
        let heard = tell(&shared, &id, addr).await;
        let mut f = shared.forgotten.lock().unwrap();
        f.telling.remove(&id);
        if heard {
            tracing::info!(peer = %id, "it knows it was forgotten");
            f.remove(&id);
        }
    });
}

/// Connects and waits for the device to close the connection once it has
/// forgotten us. A device too old to know the protocol refuses it: it stays
/// on the list in case it is updated.
async fn tell(shared: &Arc<Shared>, id: &str, addr: Option<EndpointAddr>) -> bool {
    let Ok(eid) = id.parse::<EndpointId>() else { return true };
    let addr = match addr {
        Some(a) => a,
        None => shared.resolve(eid).await,
    };
    let conn = match tokio::time::timeout(CONNECT_FOR, shared.endpoint.connect(addr, UNPAIR_ALPN)).await {
        Ok(Ok(conn)) => conn,
        _ => return false,
    };
    let _ = tokio::time::timeout(ANSWER_FOR, conn.closed()).await;
    heard(&conn)
}

fn heard(conn: &Connection) -> bool {
    matches!(conn.close_reason(), Some(ConnectionError::ApplicationClosed(ApplicationClose { error_code, .. })) if error_code == CLOSE_DONE)
}

/// Tries every device still waiting to hear.
pub(crate) fn tell_all(shared: &Arc<Shared>) {
    let ids = shared.forgotten.lock().unwrap().ids();
    for id in ids {
        tell_later(shared, &id, None);
    }
}

/// Hears from devices that forgot this one, and forgets them in turn.
#[derive(Clone)]
pub(crate) struct Farewell(pub Arc<Shared>);

impl std::fmt::Debug for Farewell {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str("Farewell")
    }
}

impl ProtocolHandler for Farewell {
    async fn accept(&self, conn: Connection) -> Result<(), AcceptError> {
        let id = conn.remote_id().to_string();
        // If we had forgotten it too, there's nothing left to tell it either.
        self.0.forgotten.lock().unwrap().remove(&id);
        if drop_trust(&self.0, &id) {
            tracing::info!(peer = %id, "it forgot this device, so this device forgot it");
            self.0.listener.unpaired(id);
        }
        // The answer: closing with "done" says it was heard.
        conn.close(CLOSE_DONE, b"forgotten");
        Ok(())
    }
}

#[cfg(test)]
pub(crate) mod tests {
    use std::{net::Ipv4Addr, net::SocketAddr, path::Path, sync::Arc, time::Duration};

    use iroh::{EndpointAddr, TransportAddr};
    use tokio::sync::mpsc;

    use crate::{
        model::{
            DeviceKind, Direction, IncomingOffer, NetworkSettings, NodeConfig, NodeListener, PairRequest, Peer, Progress,
            TransferOutcome,
        },
        node::{Node, start_node},
    };

    struct Recorder(mpsc::UnboundedSender<String>);

    impl NodeListener for Recorder {
        fn peer_found(&self, _: Peer) {}
        fn peer_lost(&self, _: String) {}
        fn offer_received(&self, _: IncomingOffer) {}
        fn progress(&self, _: Progress) {}
        fn finished(&self, _: String, _: Direction, _: TransferOutcome) {}
        fn pair_requested(&self, _: PairRequest) {}
        fn paired(&self, _: Peer) {}
        fn unpaired(&self, peer_id: String) {
            let _ = self.0.send(peer_id);
        }
    }

    pub(crate) async fn node(dir: &Path, name: &str) -> (Arc<Node>, mpsc::UnboundedReceiver<String>) {
        let (tx, rx) = mpsc::unbounded_channel();
        let config = NodeConfig {
            device_name: name.into(),
            device_kind: DeviceKind::Mac,
            data_dir: dir.join(name).to_string_lossy().into_owned(),
            settings: NetworkSettings {
                local_only: true,
                relay_fallback: false,
                port_mapping: false,
                local_send: false,
                ..NetworkSettings::default()
            },
        };
        (start_node(config, Arc::new(Recorder(tx))).await.unwrap(), rx)
    }

    fn introduce(a: &Node, b: &Node) {
        let addr = EndpointAddr::from_parts(
            b.id().parse().unwrap(),
            [TransportAddr::Ip(SocketAddr::new(Ipv4Addr::LOCALHOST.into(), b.port()))],
        );
        a.remember(Peer { id: b.id(), name: "b".into(), kind: DeviceKind::Mac, paired: true, local_send: false }, addr);
    }

    #[tokio::test]
    async fn forgetting_is_mutual() {
        let tmp = tempfile::tempdir().unwrap();
        let (a, _a_rx) = node(tmp.path(), "a").await;
        let (b, mut b_rx) = node(tmp.path(), "b").await;
        a.trust_for_test(&b.id());
        b.trust_for_test(&a.id());
        introduce(&a, &b);

        assert!(a.forget_device(b.id()));
        let gone = tokio::time::timeout(Duration::from_secs(20), b_rx.recv()).await.expect("timed out").unwrap();
        assert_eq!(gone, a.id());
        assert!(b.paired_devices().is_empty());

        // Heard: nothing waits to be told any more.
        for _ in 0..50 {
            if !a.waiting_to_tell(&b.id()) {
                break;
            }
            tokio::time::sleep(Duration::from_millis(100)).await;
        }
        assert!(!a.waiting_to_tell(&b.id()));
    }
}
