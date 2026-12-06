//! Hopdrop-to-Hopdrop transfers over iroh, and what every transfer shares:
//! pause and cancel, and progress events.

use std::{
    path::{Path, PathBuf},
    sync::Arc,
    time::{Duration, Instant},
};

use iroh::{
    EndpointAddr, EndpointId, TransportAddr,
    endpoint::{ApplicationClose, Connection, ConnectionError, RecvStream, SendStream, VarInt},
    protocol::{AcceptError, ProtocolHandler},
};
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    sync::{oneshot, watch},
};
use tokio_util::sync::CancellationToken;

use crate::{
    files::{self, Placement, Source},
    model::{Direction, IncomingOffer, OfferFile, Peer, Progress, Route, TransferOutcome, Visibility},
    net,
    node::{Decision, RUNTIME, Shared, clean_name},
    protocol::{self, ALPN, Answer, Offer, Received, read_frame, write_frame},
    trust::safety_number,
};

/// QUIC close codes.
pub(crate) const CLOSE_DONE: VarInt = VarInt::from_u32(0);
pub(crate) const CLOSE_CANCELLED: VarInt = VarInt::from_u32(1);
pub(crate) const CLOSE_REFUSED: VarInt = VarInt::from_u32(2);

/// How long a person has to answer an offer.
pub(crate) const ANSWER_TIMEOUT: Duration = Duration::from_secs(10 * 60);
/// With relay fallback off: how long a transfer waits for a direct path
/// before it gives up. Hole punching usually takes a second or two.
const DIRECT_WAIT: Duration = Duration::from_secs(20);
/// Shown when no direct path came and data may not use the relay.
pub(crate) const NO_DIRECT: &str = "No direct path to them. Turn on Relay fallback to send through the relay.";
/// Shown to the sender when the other side takes data only directly.
pub(crate) const THEY_WANT_DIRECT: &str = "They only take direct connections, and there’s no direct path to them.";
/// Close reason for that.
const DIRECT_ONLY: &[u8] = b"direct only";
/// Progress events are sent at most this often.
const PROGRESS_EVERY: Duration = Duration::from_millis(100);
pub(crate) const CHUNK: usize = 256 * 1024;

// ---- control ----

/// Cancels or pauses one transfer.
#[derive(Clone)]
pub(crate) struct Control {
    pub token: CancellationToken,
    paused: Arc<watch::Sender<bool>>,
}

impl Control {
    pub fn new() -> Self {
        Control { token: CancellationToken::new(), paused: Arc::new(watch::Sender::new(false)) }
    }

    pub fn set_paused(&self, paused: bool) {
        self.paused.send_replace(paused);
    }

    /// Returns at once unless paused; then waits for resume.
    pub async fn while_paused(&self) {
        let mut rx = self.paused.subscribe();
        while *rx.borrow_and_update() {
            if rx.changed().await.is_err() {
                return;
            }
        }
    }

    /// Registers a transfer so the app can reach it by id.
    pub fn register(shared: &Shared, transfer_id: &str) -> Self {
        let c = Control::new();
        shared.running.lock().unwrap().insert(transfer_id.to_string(), c.clone());
        c
    }
}

// ---- progress ----

pub(crate) fn route(conn: &Connection) -> Route {
    for p in conn.paths().iter() {
        if p.is_selected() {
            return match p.remote_addr() {
                TransportAddr::Relay(_) => Route::Relay,
                TransportAddr::Ip(addr) if net::is_lan(addr.ip()) => Route::Lan,
                TransportAddr::Ip(_) => Route::Direct,
                _ => Route::Unknown,
            };
        }
    }
    Route::Unknown
}

/// With relay fallback off, returns once the connection runs over a direct
/// path, waiting while the hole punch finishes or a lost path comes back.
/// Data never goes through the relay then; only the few bytes that set the
/// connection up do.
pub(crate) async fn until_direct(shared: &Shared, conn: &Connection) -> Step<()> {
    let mut waited = Duration::ZERO;
    while !shared.settings.read().unwrap().relay_fallback && route(conn) == Route::Relay {
        if waited >= DIRECT_WAIT {
            return Err(NO_DIRECT.into());
        }
        let step = Duration::from_millis(100);
        tokio::time::sleep(step).await;
        waited += step;
    }
    Ok(())
}

/// Sends throttled progress events.
pub(crate) struct Meter {
    shared: Arc<Shared>,
    /// The iroh connection, for the route; LocalSend is always on the LAN.
    conn: Option<Connection>,
    transfer_id: String,
    direction: Direction,
    peer_id: String,
    pub done: u64,
    total: u64,
    last: Instant,
}

impl Meter {
    pub fn new(
        shared: &Arc<Shared>,
        conn: Option<&Connection>,
        transfer_id: &str,
        direction: Direction,
        peer_id: String,
        total: u64,
    ) -> Self {
        let m = Meter {
            shared: shared.clone(),
            conn: conn.cloned(),
            transfer_id: transfer_id.to_string(),
            direction,
            peer_id,
            done: 0,
            total,
            last: Instant::now(),
        };
        m.emit();
        m
    }

    pub fn add(&mut self, n: usize) {
        self.done += n as u64;
        if self.last.elapsed() >= PROGRESS_EVERY {
            self.last = Instant::now();
            self.emit();
        }
    }

    pub fn emit(&self) {
        self.shared.listener.progress(Progress {
            transfer_id: self.transfer_id.clone(),
            direction: self.direction,
            peer_id: self.peer_id.clone(),
            done_bytes: self.done,
            total_bytes: self.total,
            route: self.conn.as_ref().map(route).unwrap_or(Route::Lan),
        });
    }
}

// ---- sending ----

type Step<T> = Result<T, String>;

fn s(e: impl std::fmt::Display) -> String {
    e.to_string()
}

/// Whether the other side closed the connection with this reason.
fn closed_with(conn: &Connection, reason: &[u8]) -> bool {
    matches!(conn.close_reason(), Some(ConnectionError::ApplicationClosed(ApplicationClose { reason: r, .. })) if r.as_ref() == reason)
}

fn cancelled_by_peer(conn: &Connection) -> bool {
    matches!(conn.close_reason(), Some(ConnectionError::ApplicationClosed(ApplicationClose { error_code, .. })) if error_code == CLOSE_CANCELLED)
}

/// Starts sending in the background and returns the transfer id.
pub(crate) fn start_send(shared: &Arc<Shared>, id: EndpointId, paths: Vec<PathBuf>, texts: Vec<String>) -> String {
    let transfer_id = uuid::Uuid::new_v4().to_string();
    let control = Control::register(shared, &transfer_id);
    let shared = shared.clone();
    let tid = transfer_id.clone();
    RUNTIME.spawn(async move {
        let addr = shared.resolve(id).await;
        let outcome = send_transfer(&shared, addr, paths, texts, &tid, &control).await;
        shared.running.lock().unwrap().remove(&tid);
        shared.listener.finished(tid, Direction::Outgoing, outcome);
    });
    transfer_id
}

pub(crate) async fn collect(paths: Vec<PathBuf>) -> Result<Vec<Source>, String> {
    let sources = tokio::task::spawn_blocking(move || files::collect(&paths)).await.map_err(s)?.map_err(s)?;
    if sources.len() > protocol::MAX_FILES {
        return Err("too many files in one batch".into());
    }
    Ok(sources)
}

async fn send_transfer(
    shared: &Arc<Shared>,
    addr: EndpointAddr,
    paths: Vec<PathBuf>,
    texts: Vec<String>,
    transfer_id: &str,
    control: &Control,
) -> TransferOutcome {
    let sources = match collect(paths).await {
        Ok(s) => s,
        Err(message) => return TransferOutcome::Failed { message },
    };
    let offer = Offer { sender: shared.me(), files: sources.iter().map(|s| s.wire.clone()).collect(), texts };
    let conn = tokio::select! {
        c = shared.endpoint.connect(addr, ALPN) => match c {
            Ok(c) => c,
            Err(e) => return TransferOutcome::Failed { message: e.to_string() },
        },
        _ = control.token.cancelled() => return TransferOutcome::Cancelled,
    };
    if shared.settings().local_only && route(&conn) != Route::Lan {
        conn.close(CLOSE_DONE, b"local only");
        return TransferOutcome::Failed { message: "that device isn't on this network".into() };
    }
    let result = tokio::select! {
        r = run_send(shared, &conn, &offer, &sources, transfer_id, control) => r,
        _ = control.token.cancelled() => {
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
    shared: &Arc<Shared>,
    conn: &Connection,
    offer: &Offer,
    sources: &[Source],
    transfer_id: &str,
    control: &Control,
) -> Step<TransferOutcome> {
    until_direct(shared, conn).await?;
    let (mut send, mut recv) = conn.open_bi().await.map_err(s)?;
    write_frame(&mut send, offer).await.map_err(s)?;
    let answer: Answer = match read_frame(&mut recv).await {
        Ok(a) => a,
        Err(_) if closed_with(conn, DIRECT_ONLY) => return Err(THEY_WANT_DIRECT.into()),
        Err(e) => return Err(s(e)),
    };
    if answer == Answer::Decline {
        conn.close(CLOSE_DONE, b"declined");
        return Ok(TransferOutcome::Declined);
    }
    let peer_id = conn.remote_id().to_string();
    let mut meter = Meter::new(shared, Some(conn), transfer_id, Direction::Outgoing, peer_id, offer.total_bytes());
    let mut buf = vec![0u8; CHUNK];
    for src in sources {
        let mut file = tokio::fs::File::open(&src.abs).await.map_err(s)?;
        let mut left = src.wire.size;
        while left > 0 {
            control.while_paused().await;
            until_direct(shared, conn).await?;
            let want = buf.len().min(left as usize);
            let n = file.read(&mut buf[..want]).await.map_err(s)?;
            if n == 0 {
                return Err(format!("{} got shorter while sending", src.wire.path));
            }
            shared.limiter.take(n).await;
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

// ---- receiving ----

/// Handles incoming transfers.
#[derive(Clone)]
pub(crate) struct Inbox(pub Arc<Shared>);

impl std::fmt::Debug for Inbox {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str("Inbox")
    }
}

impl ProtocolHandler for Inbox {
    async fn accept(&self, conn: Connection) -> Result<(), AcceptError> {
        let shared = &self.0;
        let from_id = conn.remote_id();
        let key = from_id.to_string();
        let paired = shared.is_paired(&key);
        let settings = shared.settings();
        // Strangers only get through while this device is visible to everyone,
        // and nothing from outside the network gets through while local only.
        let allowed = (paired || settings.visibility == Visibility::Everyone)
            && (!settings.local_only || route(&conn) == Route::Lan);
        if !allowed {
            conn.close(CLOSE_REFUSED, b"not accepting");
            return Ok(());
        }
        // Our own rule too: with relay fallback off, nothing comes in through the relay.
        if until_direct(shared, &conn).await.is_err() {
            conn.close(CLOSE_REFUSED, DIRECT_ONLY);
            return Ok(());
        }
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
        let name = clean_name(&offer.sender.name);
        if paired {
            shared.trust.lock().unwrap().refresh(&key, &name, offer.sender.kind);
        }

        let transfer_id = uuid::Uuid::new_v4().to_string();
        let control = Control::register(shared, &transfer_id);
        let (tx, rx) = oneshot::channel();
        shared.pending.lock().unwrap().insert(transfer_id.clone(), tx);
        shared.listener.offer_received(IncomingOffer {
            transfer_id: transfer_id.clone(),
            from: Peer { id: key, name, kind: offer.sender.kind, paired, local_send: false },
            files: offer.files.iter().map(|f| OfferFile { path: f.path.clone(), size: f.size }).collect(),
            texts: offer.texts.clone(),
            total_bytes: offer.total_bytes(),
            safety_number: Some(safety_number(shared.endpoint.id().as_bytes(), from_id.as_bytes())),
        });

        let outcome = tokio::select! {
            r = receive(shared, &conn, &mut send, &mut recv, &offer, &rels, rx, &transfer_id, &control) => match r {
                Ok(o) => o,
                Err(_) if cancelled_by_peer(&conn) => TransferOutcome::Cancelled,
                Err(message) => TransferOutcome::Failed { message },
            },
            _ = control.token.cancelled() => {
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
    shared: &Arc<Shared>,
    conn: &Connection,
    send: &mut SendStream,
    recv: &mut RecvStream,
    offer: &Offer,
    rels: &[PathBuf],
    answer: oneshot::Receiver<Decision>,
    transfer_id: &str,
    control: &Control,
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
    let peer_id = conn.remote_id().to_string();
    let mut meter = Meter::new(shared, Some(conn), transfer_id, Direction::Incoming, peer_id, offer.total_bytes());
    let mut buf = vec![0u8; CHUNK];
    for (file, rel) in offer.files.iter().zip(rels) {
        let target = place.target(rel);
        let part = part_path(&target);
        let result = receive_file(shared, conn, recv, &target, &part, file.size, &mut buf, &mut meter, control).await;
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

pub(crate) fn part_path(target: &Path) -> PathBuf {
    let mut name = target.file_name().unwrap_or_default().to_os_string();
    name.push(".hopdrop-part");
    target.with_file_name(name)
}

#[allow(clippy::too_many_arguments)]
async fn receive_file(
    shared: &Shared,
    conn: &Connection,
    recv: &mut RecvStream,
    target: &Path,
    part: &Path,
    size: u64,
    buf: &mut [u8],
    meter: &mut Meter,
    control: &Control,
) -> Step<()> {
    if let Some(dir) = target.parent() {
        tokio::fs::create_dir_all(dir).await.map_err(s)?;
    }
    let mut out = tokio::fs::File::create(part).await.map_err(s)?;
    let mut left = size;
    while left > 0 {
        // Not reading holds the sender back through flow control.
        control.while_paused().await;
        until_direct(shared, conn).await?;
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
    use crate::{
        model::{DeviceKind, NetworkSettings, NodeConfig, NodeListener, PairRequest, SendItem},
        node::{Node, start_node},
    };

    #[derive(Debug)]
    enum Event {
        Offer(IncomingOffer),
        Done(Direction, TransferOutcome),
    }

    struct Recorder(mpsc::UnboundedSender<Event>);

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
        fn pair_requested(&self, _: PairRequest) {}
        fn paired(&self, _: Peer) {}
        fn unpaired(&self, _: String) {}
    }

    #[test]
    fn relay_mode_takes_only_web_urls() {
        use crate::node::relay_mode;
        use iroh::RelayMode;
        let mode = |urls: &[&str]| relay_mode(&urls.iter().map(|u| u.to_string()).collect::<Vec<_>>());
        assert!(matches!(mode(&[]), RelayMode::Default));
        assert!(matches!(mode(&["  "]), RelayMode::Default));
        assert!(matches!(mode(&["relay.example.com", "ftp://relay.example.com"]), RelayMode::Default));
        match mode(&["https://sh.example.com", "bad", "https://fra.example.com"]) {
            RelayMode::Custom(map) => assert_eq!(map.len(), 2),
            _ => panic!("expected our two relays"),
        }
    }

    async fn node(dir: &Path, name: &str) -> (Arc<Node>, mpsc::UnboundedReceiver<Event>) {
        let (tx, rx) = mpsc::unbounded_channel();
        let config = NodeConfig {
            device_name: name.into(),
            device_kind: DeviceKind::Mac,
            data_dir: dir.join(name).to_string_lossy().into_owned(),
            settings: NetworkSettings {
                // Loopback only: no relays, nothing leaves the machine.
                local_only: true,
                relay_fallback: false,
                port_mapping: false,
                local_send: false,
                ..NetworkSettings::default()
            },
        };
        (start_node(config, Arc::new(Recorder(tx))).await.unwrap(), rx)
    }

    /// Lets `a` reach `b` over loopback, without waiting for mDNS.
    fn introduce(a: &Node, b: &Node) {
        let addr = EndpointAddr::from_parts(
            b.id().parse().unwrap(),
            [TransportAddr::Ip(SocketAddr::new(Ipv4Addr::LOCALHOST.into(), b.port()))],
        );
        a.remember(
            Peer { id: b.id(), name: "b".into(), kind: DeviceKind::Mac, paired: false, local_send: false },
            addr,
        );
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
}
