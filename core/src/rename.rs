//! Paired devices keep up with this one's name: when it changes, each is
//! told over [`NAME_ALPN`]. Announcements only carry the name while visible
//! to everyone, and devices far away see none, so without this a new name
//! would wait for the next transfer.
//!
//! `told.json` keeps the name each paired device last heard, so a device
//! renamed while Hopdrop was closed, or one that was away, is told later:
//! when it turns up on the local network, every little while, and at start.

use std::{
    collections::{BTreeMap, HashSet},
    path::{Path, PathBuf},
    sync::Arc,
    time::Duration,
};

use iroh::{
    EndpointAddr, EndpointId,
    endpoint::{ApplicationClose, Connection, ConnectionError},
    protocol::{AcceptError, ProtocolHandler},
};

use crate::{
    model::Peer,
    node::{RUNTIME, Shared, clean_name},
    protocol::{NAME_ALPN, Sender, read_frame, write_frame},
    transfer::{CLOSE_DONE, CLOSE_REFUSED},
};

const CONNECT_FOR: Duration = Duration::from_secs(15);
const ANSWER_FOR: Duration = Duration::from_secs(10);

/// The name each paired device last heard from us, by its id.
#[derive(Debug)]
pub(crate) struct Told {
    path: PathBuf,
    names: BTreeMap<String, String>,
    /// Being told right now, so one device isn't told twice at once.
    telling: HashSet<String>,
}

impl Told {
    /// Devices paired before this file existed are taken to know the name
    /// this device starts with.
    pub fn load<'a>(dir: &Path, name: &str, paired: impl Iterator<Item = &'a String>) -> Self {
        let path = dir.join("told.json");
        let names = std::fs::read(&path).ok().and_then(|b| serde_json::from_slice(&b).ok()).unwrap_or_default();
        let mut t = Told { path, names, telling: HashSet::new() };
        let mut changed = false;
        for id in paired {
            if !t.names.contains_key(id) {
                t.names.insert(id.clone(), name.to_string());
                changed = true;
            }
        }
        if changed {
            t.save();
        }
        t
    }

    /// It knows `name` now: from pairing, or from being told.
    pub fn set(&mut self, id: &str, name: &str) {
        if self.names.get(id).map(String::as_str) != Some(name) {
            self.names.insert(id.to_string(), name.to_string());
            self.save();
        }
    }

    pub fn remove(&mut self, id: &str) {
        if self.names.remove(id).is_some() {
            self.save();
        }
    }

    /// Whether a paired device still has to hear `name`.
    pub fn behind(&self, id: &str, name: &str) -> bool {
        self.names.get(id).is_some_and(|n| n != name)
    }

    fn save(&self) {
        let Ok(bytes) = serde_json::to_vec_pretty(&self.names) else { return };
        let tmp = self.path.with_extension("tmp");
        if std::fs::write(&tmp, bytes).and_then(|_| std::fs::rename(&tmp, &self.path)).is_err() {
            tracing::warn!(path = %self.path.display(), "could not save the names paired devices know");
        }
    }
}

/// Tells a paired device this one's name in the background if it hasn't
/// heard it yet. `addr` is where it was just seen, if it was.
pub(crate) fn tell_later(shared: &Arc<Shared>, id: &str, addr: Option<EndpointAddr>) {
    let me = shared.me();
    {
        let mut t = shared.told.lock().unwrap();
        if !t.behind(id, &me.name) || !t.telling.insert(id.to_string()) {
            return;
        }
    }
    let shared = shared.clone();
    let id = id.to_string();
    RUNTIME.spawn(async move {
        let heard = tell(&shared, &id, addr, &me).await;
        let mut t = shared.told.lock().unwrap();
        t.telling.remove(&id);
        if heard {
            tracing::info!(peer = %id, name = %me.name, "it knows this device's name");
            t.set(&id, &me.name);
        }
    });
    // Renamed again while that was under way: the next round catches it.
}

/// Tells every paired device that hasn't heard this one's name yet.
pub(crate) fn tell_all(shared: &Arc<Shared>) {
    let ids: Vec<String> = shared.trust.lock().unwrap().ids().cloned().collect();
    for id in ids {
        tell_later(shared, &id, None);
    }
}

/// Sends the name and waits for the device to close the connection once it
/// has it. A device too old to know the protocol refuses it, and is tried
/// again later in case it is updated.
async fn tell(shared: &Arc<Shared>, id: &str, addr: Option<EndpointAddr>, me: &Sender) -> bool {
    let Ok(eid) = id.parse::<EndpointId>() else { return true };
    let addr = match addr {
        Some(a) => a,
        None => shared.resolve(eid).await,
    };
    let conn = match tokio::time::timeout(CONNECT_FOR, shared.endpoint.connect(addr, NAME_ALPN)).await {
        Ok(Ok(conn)) => conn,
        _ => return false,
    };
    let Ok(mut send) = conn.open_uni().await else { return false };
    if write_frame(&mut send, me).await.is_err() || send.finish().is_err() {
        return false;
    }
    let _ = tokio::time::timeout(ANSWER_FOR, conn.closed()).await;
    heard(&conn)
}

fn heard(conn: &Connection) -> bool {
    matches!(conn.close_reason(), Some(ConnectionError::ApplicationClosed(ApplicationClose { error_code, .. })) if error_code == CLOSE_DONE)
}

/// Hears new names from paired devices.
#[derive(Clone)]
pub(crate) struct NameTag(pub Arc<Shared>);

impl std::fmt::Debug for NameTag {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str("NameTag")
    }
}

impl ProtocolHandler for NameTag {
    async fn accept(&self, conn: Connection) -> Result<(), AcceptError> {
        let shared = &self.0;
        let id = conn.remote_id();
        let key = id.to_string();
        let sender: Sender = match tokio::time::timeout(ANSWER_FOR, async {
            let mut recv = conn.accept_uni().await.ok()?;
            read_frame(&mut recv).await.ok()
        })
        .await
        {
            Ok(Some(s)) => s,
            _ => {
                conn.close(CLOSE_REFUSED, b"no name");
                return Ok(());
            }
        };
        // Only a paired device's name is kept; anyone else's is ignored, and
        // "done" all the same, so it stops asking.
        if shared.is_paired(&key) {
            let name = clean_name(&sender.name);
            shared.trust.lock().unwrap().refresh(&key, &name, sender.kind);
            let on_radar = {
                let mut peers = shared.peers.lock().unwrap();
                peers.get_mut(&id).map(|(p, _)| {
                    p.name = name.clone();
                    p.kind = sender.kind;
                    p.clone()
                })
            };
            if let Some(p) = on_radar {
                shared.listener.peer_found(p);
            }
            // The paired list keeps its devices by id: this brings its name up to date.
            shared.listener.paired(Peer { id: key, name, kind: sender.kind, paired: true, local_send: false });
        }
        conn.close(CLOSE_DONE, b"named");
        Ok(())
    }
}

#[cfg(test)]
mod tests {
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

    struct Recorder(mpsc::UnboundedSender<Peer>);

    impl NodeListener for Recorder {
        fn peer_found(&self, _: Peer) {}
        fn peer_lost(&self, _: String) {}
        fn offer_received(&self, _: IncomingOffer) {}
        fn progress(&self, _: Progress) {}
        fn finished(&self, _: String, _: Direction, _: TransferOutcome) {}
        fn pair_requested(&self, _: PairRequest) {}
        fn paired(&self, peer: Peer) {
            let _ = self.0.send(peer);
        }
        fn unpaired(&self, _: String) {}
    }

    async fn node(dir: &Path, name: &str) -> (Arc<Node>, mpsc::UnboundedReceiver<Peer>) {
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

    #[tokio::test]
    async fn a_new_name_reaches_paired_devices() {
        let tmp = tempfile::tempdir().unwrap();
        let (a, _a_rx) = node(tmp.path(), "a").await;
        let (b, mut b_rx) = node(tmp.path(), "b").await;
        a.trust_for_test(&b.id());
        b.trust_for_test(&a.id());
        let addr = EndpointAddr::from_parts(
            b.id().parse().unwrap(),
            [TransportAddr::Ip(SocketAddr::new(Ipv4Addr::LOCALHOST.into(), b.port()))],
        );
        a.remember(Peer { id: b.id(), name: "b".into(), kind: DeviceKind::Mac, paired: true, local_send: false }, addr);

        a.set_device_name("Noah's Mac".into());
        let peer = tokio::time::timeout(Duration::from_secs(20), b_rx.recv()).await.expect("timed out").unwrap();
        assert_eq!(peer.id, a.id());
        assert_eq!(peer.name, "Noah's Mac");
        assert!(b.paired_devices().iter().any(|p| p.id == a.id() && p.name == "Noah's Mac"));
    }
}
