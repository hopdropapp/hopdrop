//! LocalSend v2 compatibility, so Hopdrop and LocalSend apps on one network
//! see each other and trade files.
//!
//! Discovery is JSON over UDP multicast on 224.0.0.167:53317. Transfers are
//! HTTP: the sender asks with `prepare-upload`, the receiver answers with a
//! token per file, and each file is a `POST upload`. We serve plain HTTP and
//! say so in our announcement; we talk to LocalSend's HTTPS servers with any
//! certificate, as LocalSend itself does (they are self-signed).

use std::{
    collections::{HashMap, HashSet},
    net::{IpAddr, Ipv4Addr, SocketAddr, SocketAddrV4},
    path::{Path, PathBuf},
    sync::{Arc, Mutex, Weak},
    time::{Duration, Instant},
};

use axum::{
    Json, Router,
    body::Body,
    extract::{ConnectInfo, DefaultBodyLimit, Query, State},
    http::StatusCode,
    response::{IntoResponse, Response},
    routing::{get, post},
};
use bytes::Bytes;
use futures_util::{Stream, StreamExt};
use serde::{Deserialize, Serialize};
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    net::{TcpListener, UdpSocket},
    sync::oneshot,
};
use tokio_util::sync::CancellationToken;

use crate::{
    error::CoreError,
    files::{self, Placement},
    model::{DeviceKind, Direction, IncomingOffer, OfferFile, Peer, TransferOutcome},
    net,
    node::{Decision, RUNTIME, Shared, clean_name},
    protocol,
    transfer::{self, ANSWER_TIMEOUT, CHUNK, Control, Meter},
};

/// Peer ids of LocalSend apps start with this, then the fingerprint.
pub const ID_PREFIX: &str = "ls:";
const PORT: u16 = 53317;
const GROUP: Ipv4Addr = Ipv4Addr::new(224, 0, 0, 167);
const VERSION: &str = "2.1";
const API: &str = "/api/localsend/v2";
/// Starts the fingerprint Hopdrop uses on LocalSend, so two Hopdrop devices
/// skip each other there: they already meet through their own protocol.
const HOPDROP_FINGERPRINT: &str = "hopdrop-";
const ANNOUNCE_EVERY: Duration = Duration::from_secs(30);
/// A LocalSend app unseen for this long is gone.
const FORGET_AFTER: Duration = Duration::from_secs(100);

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct Info {
    alias: String,
    #[serde(default)]
    version: Option<String>,
    #[serde(default)]
    device_model: Option<String>,
    #[serde(default)]
    device_type: Option<String>,
    fingerprint: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    port: Option<u16>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    protocol: Option<String>,
    #[serde(default)]
    download: Option<bool>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    announce: Option<bool>,
    /// Version 1 spelling of `announce`.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    announcement: Option<bool>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct FileMeta {
    id: String,
    file_name: String,
    size: u64,
    file_type: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    sha256: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    preview: Option<String>,
}

#[derive(Debug, Serialize, Deserialize)]
struct PrepareRequest {
    info: Info,
    files: HashMap<String, FileMeta>,
}

#[derive(Debug, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct PrepareResponse {
    session_id: String,
    files: HashMap<String, String>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct UploadQuery {
    session_id: String,
    file_id: String,
    token: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct SessionQuery {
    session_id: String,
}

/// A LocalSend app on the network.
#[derive(Debug, Clone)]
struct Remote {
    peer: Peer,
    ip: IpAddr,
    port: u16,
    https: bool,
    seen: Instant,
}

impl Remote {
    fn base(&self) -> String {
        let scheme = if self.https { "https" } else { "http" };
        let host = match self.ip {
            IpAddr::V4(v4) => v4.to_string(),
            IpAddr::V6(v6) => format!("[{v6}]"),
        };
        format!("{scheme}://{host}:{}{API}", self.port)
    }
}

/// An incoming transfer from a LocalSend app.
struct Session {
    transfer_id: String,
    files: HashMap<String, (String, PathBuf, u64)>,
    state: tokio::sync::Mutex<SessionState>,
    control: Control,
}

struct SessionState {
    place: Placement,
    left: HashSet<String>,
    meter: Meter,
}

pub struct LocalSend {
    shared: Weak<Shared>,
    port: u16,
    fingerprint: String,
    devices: Mutex<HashMap<String, Remote>>,
    sessions: Mutex<HashMap<String, Arc<Session>>>,
    client: reqwest::Client,
    stop: CancellationToken,
}

impl LocalSend {
    pub(crate) async fn start(shared: &Arc<Shared>, _data_dir: &Path) -> Result<Arc<LocalSend>, CoreError> {
        let settings = shared.settings();
        let bind_ip = settings.bypass_vpn.then(net::physical_ipv4).flatten();
        // LocalSend's own port, unless the LocalSend app already has it.
        let listener = match TcpListener::bind((Ipv4Addr::UNSPECIFIED, PORT)).await {
            Ok(l) => l,
            Err(_) => TcpListener::bind((Ipv4Addr::UNSPECIFIED, 0)).await?,
        };
        let port = listener.local_addr()?.port();
        let udp = Arc::new(multicast_socket()?);
        let hex: String = blake3::derive_key("hopdrop localsend fingerprint v1", shared.endpoint.id().as_bytes())
            .iter()
            .take(16)
            .map(|b| format!("{b:02x}"))
            .collect();
        let fingerprint = format!("{HOPDROP_FINGERPRINT}{hex}");
        let ls = Arc::new(LocalSend {
            shared: Arc::downgrade(shared),
            port,
            fingerprint,
            devices: Mutex::default(),
            sessions: Mutex::default(),
            client: http_client(bind_ip.map(IpAddr::V4))?,
            stop: CancellationToken::new(),
        });

        let app = Router::new()
            .route(&format!("{API}/info"), get(info))
            .route(&format!("{API}/register"), post(register))
            .route(&format!("{API}/prepare-upload"), post(prepare_upload))
            .route(&format!("{API}/upload"), post(upload))
            .route(&format!("{API}/cancel"), post(cancel))
            .layer(DefaultBodyLimit::disable())
            .with_state(ls.clone());
        let stop = ls.stop.clone();
        RUNTIME.spawn(async move {
            let serve = axum::serve(listener, app.into_make_service_with_connect_info::<SocketAddr>())
                .with_graceful_shutdown(async move { stop.cancelled().await });
            if let Err(e) = serve.await {
                tracing::warn!(error = %e, "LocalSend server stopped");
            }
        });
        RUNTIME.spawn(listen(ls.clone(), udp.clone()));
        RUNTIME.spawn(announce(ls.clone(), udp));
        tracing::info!(port, "LocalSend started");
        Ok(ls)
    }

    pub(crate) fn stop(&self) {
        self.stop.cancel();
        let gone: Vec<_> = self.devices.lock().unwrap().drain().map(|(_, r)| r.peer.id).collect();
        if let Some(shared) = self.shared.upgrade() {
            for id in gone {
                shared.listener.peer_lost(id);
            }
        }
    }

    pub(crate) fn peers(&self) -> Vec<Peer> {
        self.devices.lock().unwrap().values().map(|r| r.peer.clone()).collect()
    }

    fn my_info(&self, shared: &Shared, announce: Option<bool>) -> Info {
        let me = shared.me();
        let (model, kind) = match me.kind {
            DeviceKind::Mac => ("macOS", "desktop"),
            DeviceKind::Iphone => ("iPhone", "mobile"),
            DeviceKind::Ipad => ("iPad", "mobile"),
            DeviceKind::AndroidPhone | DeviceKind::AndroidTablet => ("Android", "mobile"),
            DeviceKind::WindowsPc => ("Windows", "desktop"),
            DeviceKind::Linux => ("Linux", "desktop"),
            DeviceKind::Unknown => ("Hopdrop", "desktop"),
        };
        Info {
            alias: me.name,
            version: Some(VERSION.into()),
            device_model: Some(model.into()),
            device_type: Some(kind.into()),
            fingerprint: self.fingerprint.clone(),
            port: Some(self.port),
            protocol: Some("http".into()),
            download: Some(false),
            announce,
            announcement: announce,
        }
    }

    /// Notes an app we heard from, and tells the app about it if it's new.
    fn remember(&self, info: &Info, ip: IpAddr) -> Option<Peer> {
        if info.fingerprint.starts_with(HOPDROP_FINGERPRINT) {
            return None;
        }
        let shared = self.shared.upgrade()?;
        if shared.settings().local_only && !net::is_lan(ip) {
            return None;
        }
        let peer = Peer {
            id: format!("{ID_PREFIX}{}", info.fingerprint),
            name: clean_name(&info.alias),
            kind: kind_of(info),
            paired: false,
            local_send: true,
        };
        let remote = Remote {
            peer: peer.clone(),
            ip,
            port: info.port.unwrap_or(PORT),
            https: info.protocol.as_deref() != Some("http"),
            seen: Instant::now(),
        };
        let changed = {
            let mut devices = self.devices.lock().unwrap();
            let old = devices.insert(info.fingerprint.clone(), remote);
            old.is_none_or(|o| o.peer != peer)
        };
        if changed {
            tracing::info!(name = %peer.name, %ip, "found a LocalSend app");
            shared.listener.peer_found(peer.clone());
        }
        Some(peer)
    }

    fn forget_stale(&self) {
        let now = Instant::now();
        let gone: Vec<_> = {
            let mut devices = self.devices.lock().unwrap();
            let stale: Vec<_> = devices
                .iter()
                .filter(|(_, r)| now.duration_since(r.seen) > FORGET_AFTER)
                .map(|(k, _)| k.clone())
                .collect();
            stale.into_iter().filter_map(|k| devices.remove(&k)).map(|r| r.peer.id).collect()
        };
        if let Some(shared) = self.shared.upgrade() {
            for id in gone {
                shared.listener.peer_lost(id);
            }
        }
    }

    // ---- sending ----

    pub(crate) fn send(
        self: &Arc<Self>,
        shared: &Arc<Shared>,
        peer_id: &str,
        paths: Vec<PathBuf>,
        texts: Vec<String>,
    ) -> Result<String, CoreError> {
        let fingerprint = &peer_id[ID_PREFIX.len()..];
        let remote = self
            .devices
            .lock()
            .unwrap()
            .get(fingerprint)
            .cloned()
            .ok_or_else(|| CoreError::UnknownPeer { peer_id: peer_id.to_string() })?;
        let transfer_id = uuid::Uuid::new_v4().to_string();
        let control = Control::register(shared, &transfer_id);
        let (ls, shared, tid) = (self.clone(), shared.clone(), transfer_id.clone());
        RUNTIME.spawn(async move {
            let outcome = ls.send_to(&shared, &remote, paths, texts, &tid, &control).await;
            shared.running.lock().unwrap().remove(&tid);
            shared.listener.finished(tid, Direction::Outgoing, outcome);
        });
        Ok(transfer_id)
    }

    async fn send_to(
        &self,
        shared: &Arc<Shared>,
        remote: &Remote,
        paths: Vec<PathBuf>,
        texts: Vec<String>,
        transfer_id: &str,
        control: &Control,
    ) -> TransferOutcome {
        let sources = match transfer::collect(paths).await {
            Ok(s) => s,
            Err(message) => return TransferOutcome::Failed { message },
        };
        enum Item {
            File(PathBuf, u64),
            Text(String),
        }
        let mut items = HashMap::new();
        let mut metas = HashMap::new();
        for src in sources {
            let id = uuid::Uuid::new_v4().to_string();
            metas.insert(
                id.clone(),
                FileMeta {
                    id: id.clone(),
                    file_name: src.wire.path.clone(),
                    size: src.wire.size,
                    file_type: mime_of(&src.wire.path).into(),
                    sha256: None,
                    preview: None,
                },
            );
            items.insert(id, Item::File(src.abs, src.wire.size));
        }
        for text in texts {
            let id = uuid::Uuid::new_v4().to_string();
            metas.insert(
                id.clone(),
                FileMeta {
                    id: id.clone(),
                    file_name: format!("{id}.txt"),
                    size: text.len() as u64,
                    file_type: "text/plain".into(),
                    sha256: None,
                    preview: Some(text.clone()),
                },
            );
            items.insert(id, Item::Text(text));
        }

        let base = remote.base();
        let request = PrepareRequest { info: self.my_info(shared, None), files: metas };
        let response = tokio::select! {
            r = self.client.post(format!("{base}/prepare-upload")).json(&request).timeout(ANSWER_TIMEOUT).send() => r,
            _ = control.token.cancelled() => return TransferOutcome::Cancelled,
        };
        let response = match response {
            Ok(r) => r,
            Err(e) => return TransferOutcome::Failed { message: e.to_string() },
        };
        let prepared: PrepareResponse = match response.status() {
            StatusCode::NO_CONTENT => return TransferOutcome::Completed { saved: Vec::new() },
            StatusCode::FORBIDDEN => return TransferOutcome::Declined,
            StatusCode::CONFLICT => {
                return TransferOutcome::Failed { message: "they're busy with another transfer".into() };
            }
            s if s.is_success() => match response.json().await {
                Ok(p) => p,
                Err(e) => return TransferOutcome::Failed { message: e.to_string() },
            },
            s => return TransferOutcome::Failed { message: format!("LocalSend answered {s}") },
        };

        let total = prepared
            .files
            .keys()
            .filter_map(|id| items.get(id))
            .map(|i| match i {
                Item::File(_, size) => *size,
                Item::Text(t) => t.len() as u64,
            })
            .sum();
        let meter = Arc::new(Mutex::new(Meter::new(
            shared,
            None,
            transfer_id,
            Direction::Outgoing,
            remote.peer.id.clone(),
            total,
        )));
        let session = prepared.session_id.clone();
        let uploads = async {
            for (file_id, token) in &prepared.files {
                let Some(item) = items.get(file_id) else { continue };
                let body = match item {
                    Item::File(path, size) => reqwest::Body::wrap_stream(file_stream(
                        path.clone(),
                        *size,
                        shared.clone(),
                        control.clone(),
                        meter.clone(),
                    )),
                    Item::Text(t) => {
                        meter.lock().unwrap().add(t.len());
                        reqwest::Body::from(t.clone())
                    }
                };
                let r = self
                    .client
                    .post(format!("{base}/upload"))
                    .query(&[("sessionId", session.as_str()), ("fileId", file_id.as_str()), ("token", token.as_str())])
                    .body(body)
                    .send()
                    .await
                    .map_err(|e| e.to_string())?;
                if !r.status().is_success() {
                    return Err(format!("LocalSend answered {} to an upload", r.status()));
                }
            }
            Ok::<_, String>(())
        };
        let result = tokio::select! {
            r = uploads => r,
            _ = control.token.cancelled() => {
                let _ = self.client.post(format!("{base}/cancel")).query(&[("sessionId", session.as_str())]).send().await;
                return TransferOutcome::Cancelled;
            }
        };
        meter.lock().unwrap().emit();
        match result {
            Ok(()) => TransferOutcome::Completed { saved: Vec::new() },
            Err(_) if control.token.is_cancelled() => TransferOutcome::Cancelled,
            Err(message) => TransferOutcome::Failed { message },
        }
    }

    // ---- receiving ----

    /// Ends an incoming session once; later calls do nothing.
    async fn finish(&self, session_id: &str, outcome: impl FnOnce(&SessionState) -> TransferOutcome) {
        let Some(session) = self.sessions.lock().unwrap().remove(session_id) else { return };
        let Some(shared) = self.shared.upgrade() else { return };
        let outcome = {
            let state = session.state.lock().await;
            state.meter.emit();
            outcome(&state)
        };
        shared.running.lock().unwrap().remove(&session.transfer_id);
        shared.listener.finished(session.transfer_id.clone(), Direction::Incoming, outcome);
    }
}

fn kind_of(info: &Info) -> DeviceKind {
    let model = info.device_model.as_deref().unwrap_or_default().to_lowercase();
    let mobile = info.device_type.as_deref() == Some("mobile");
    if model.contains("iphone") {
        DeviceKind::Iphone
    } else if model.contains("ipad") {
        DeviceKind::Ipad
    } else if model.contains("mac") {
        DeviceKind::Mac
    } else if model.contains("windows") {
        DeviceKind::WindowsPc
    } else if model.contains("linux") {
        DeviceKind::Linux
    } else if mobile {
        DeviceKind::AndroidPhone
    } else {
        DeviceKind::Unknown
    }
}

fn mime_of(name: &str) -> &'static str {
    let ext = name.rsplit_once('.').map(|(_, e)| e.to_ascii_lowercase()).unwrap_or_default();
    match ext.as_str() {
        "jpg" | "jpeg" => "image/jpeg",
        "png" => "image/png",
        "gif" => "image/gif",
        "heic" => "image/heic",
        "webp" => "image/webp",
        "mp4" => "video/mp4",
        "mov" => "video/quicktime",
        "mp3" => "audio/mpeg",
        "m4a" => "audio/mp4",
        "pdf" => "application/pdf",
        "zip" => "application/zip",
        "txt" | "md" => "text/plain",
        "apk" => "application/vnd.android.package-archive",
        _ => "application/octet-stream",
    }
}

/// A file's bytes as a request body, held back by pause and the upload
/// limit, counted by the meter.
fn file_stream(
    path: PathBuf,
    size: u64,
    shared: Arc<Shared>,
    control: Control,
    meter: Arc<Mutex<Meter>>,
) -> impl Stream<Item = Result<Bytes, std::io::Error>> + Send + 'static {
    futures_util::stream::unfold((None::<tokio::fs::File>, size), move |(file, left)| {
        let (path, shared, control, meter) = (path.clone(), shared.clone(), control.clone(), meter.clone());
        async move {
            if left == 0 {
                return None;
            }
            let mut file = match file {
                Some(f) => f,
                None => match tokio::fs::File::open(&path).await {
                    Ok(f) => f,
                    Err(e) => return Some((Err(e), (None, 0))),
                },
            };
            control.while_paused().await;
            if control.token.is_cancelled() {
                return Some((Err(std::io::Error::other("cancelled")), (None, 0)));
            }
            let mut buf = vec![0u8; CHUNK.min(left as usize)];
            let n = match file.read(&mut buf).await {
                Ok(0) => return Some((Err(std::io::ErrorKind::UnexpectedEof.into()), (None, 0))),
                Ok(n) => n,
                Err(e) => return Some((Err(e), (None, 0))),
            };
            buf.truncate(n);
            shared.limiter.take(n).await;
            meter.lock().unwrap().add(n);
            Some((Ok(Bytes::from(buf)), (Some(file), left - n as u64)))
        }
    })
}

/// Any certificate goes: LocalSend's are self-signed, and it only ever
/// talks inside the local network.
fn http_client(bind: Option<IpAddr>) -> Result<reqwest::Client, CoreError> {
    use rustls::{
        DigitallySignedStruct, SignatureScheme,
        client::danger::{HandshakeSignatureValid, ServerCertVerified, ServerCertVerifier},
        crypto::CryptoProvider,
        pki_types::{CertificateDer, ServerName, UnixTime},
    };

    #[derive(Debug)]
    struct AnyCert(Arc<CryptoProvider>);

    impl ServerCertVerifier for AnyCert {
        fn verify_server_cert(
            &self,
            _: &CertificateDer<'_>,
            _: &[CertificateDer<'_>],
            _: &ServerName<'_>,
            _: &[u8],
            _: UnixTime,
        ) -> Result<ServerCertVerified, rustls::Error> {
            Ok(ServerCertVerified::assertion())
        }

        fn verify_tls12_signature(
            &self,
            message: &[u8],
            cert: &CertificateDer<'_>,
            dss: &DigitallySignedStruct,
        ) -> Result<HandshakeSignatureValid, rustls::Error> {
            rustls::crypto::verify_tls12_signature(message, cert, dss, &self.0.signature_verification_algorithms)
        }

        fn verify_tls13_signature(
            &self,
            message: &[u8],
            cert: &CertificateDer<'_>,
            dss: &DigitallySignedStruct,
        ) -> Result<HandshakeSignatureValid, rustls::Error> {
            rustls::crypto::verify_tls13_signature(message, cert, dss, &self.0.signature_verification_algorithms)
        }

        fn supported_verify_schemes(&self) -> Vec<SignatureScheme> {
            self.0.signature_verification_algorithms.supported_schemes()
        }
    }

    // ring, like iroh: aws-lc would bring a C toolchain into every build.
    #[allow(deprecated)]
    let provider = Arc::new(rustls::crypto::ring::default_provider());
    let tls = rustls::ClientConfig::builder_with_provider(provider.clone())
        .with_safe_default_protocol_versions()
        .map_err(CoreError::net)?
        .dangerous()
        .with_custom_certificate_verifier(Arc::new(AnyCert(provider)))
        .with_no_client_auth();
    reqwest::Client::builder()
        .tls_backend_preconfigured(tls)
        .local_address(bind)
        .connect_timeout(Duration::from_secs(5))
        .build()
        .map_err(CoreError::net)
}

// ---- discovery ----

/// A UDP socket on the LocalSend port, shared with a LocalSend app if one
/// runs here too, in the multicast group on every interface.
fn multicast_socket() -> Result<UdpSocket, CoreError> {
    use socket2::{Domain, Protocol, Socket, Type};
    let sock = Socket::new(Domain::IPV4, Type::DGRAM, Some(Protocol::UDP))?;
    sock.set_reuse_address(true)?;
    #[cfg(unix)]
    sock.set_reuse_port(true)?;
    sock.bind(&SocketAddr::V4(SocketAddrV4::new(Ipv4Addr::UNSPECIFIED, PORT)).into())?;
    let mut joined = false;
    for i in netdev::get_interfaces().iter().filter(|i| i.is_up() && !i.is_loopback()) {
        for net in &i.ipv4 {
            joined |= sock.join_multicast_v4(&GROUP, &net.addr()).is_ok();
        }
    }
    if !joined {
        sock.join_multicast_v4(&GROUP, &Ipv4Addr::UNSPECIFIED)?;
    }
    sock.set_multicast_loop_v4(true)?;
    sock.set_nonblocking(true)?;
    Ok(UdpSocket::from_std(sock.into())?)
}

async fn listen(ls: Arc<LocalSend>, udp: Arc<UdpSocket>) {
    let mut buf = vec![0u8; 64 * 1024];
    loop {
        let (n, from) = tokio::select! {
            r = udp.recv_from(&mut buf) => match r {
                Ok(r) => r,
                Err(_) => continue,
            },
            _ = ls.stop.cancelled() => return,
        };
        let Ok(info) = serde_json::from_slice::<Info>(&buf[..n]) else { continue };
        if ls.remember(&info, from.ip()).is_none() {
            continue;
        }
        if info.announce.or(info.announcement) == Some(true) {
            // Answer over HTTP as LocalSend does, or by multicast if that fails.
            let (ls, udp) = (ls.clone(), udp.clone());
            RUNTIME.spawn(async move {
                let Some(shared) = ls.shared.upgrade() else { return };
                let remote = ls.devices.lock().unwrap().get(&info.fingerprint).cloned();
                let Some(remote) = remote else { return };
                let mine = ls.my_info(&shared, None);
                let ok = ls
                    .client
                    .post(format!("{}/register", remote.base()))
                    .json(&mine)
                    .timeout(Duration::from_secs(5))
                    .send()
                    .await
                    .is_ok_and(|r| r.status().is_success());
                if !ok {
                    let reply = ls.my_info(&shared, Some(false));
                    if let Ok(bytes) = serde_json::to_vec(&reply) {
                        let _ = udp.send_to(&bytes, (GROUP, PORT)).await;
                    }
                }
            });
        }
    }
}

async fn announce(ls: Arc<LocalSend>, udp: Arc<UdpSocket>) {
    loop {
        if let Some(shared) = ls.shared.upgrade() {
            // Hidden and my-devices-only don't show to LocalSend at all.
            if shared.accepts_strangers()
                && let Ok(bytes) = serde_json::to_vec(&ls.my_info(&shared, Some(true)))
            {
                let _ = udp.send_to(&bytes, (GROUP, PORT)).await;
            }
        }
        ls.forget_stale();
        tokio::select! {
            _ = tokio::time::sleep(ANNOUNCE_EVERY) => {}
            _ = ls.stop.cancelled() => return,
        }
    }
}

// ---- the HTTP server ----

type Ls = State<Arc<LocalSend>>;

async fn info(State(ls): Ls) -> Response {
    match ls.shared.upgrade() {
        Some(shared) if shared.accepts_strangers() => Json(ls.my_info(&shared, None)).into_response(),
        _ => StatusCode::FORBIDDEN.into_response(),
    }
}

async fn register(State(ls): Ls, ConnectInfo(from): ConnectInfo<SocketAddr>, Json(info): Json<Info>) -> Response {
    let Some(shared) = ls.shared.upgrade() else { return StatusCode::SERVICE_UNAVAILABLE.into_response() };
    if !shared.accepts_strangers() {
        return StatusCode::FORBIDDEN.into_response();
    }
    ls.remember(&info, from.ip());
    Json(ls.my_info(&shared, None)).into_response()
}

async fn prepare_upload(
    State(ls): Ls,
    ConnectInfo(from): ConnectInfo<SocketAddr>,
    Json(req): Json<PrepareRequest>,
) -> Response {
    let Some(shared) = ls.shared.upgrade() else { return StatusCode::SERVICE_UNAVAILABLE.into_response() };
    // LocalSend apps are never paired, so they only get through while this
    // device is visible to everyone.
    if !shared.accepts_strangers() {
        return StatusCode::FORBIDDEN.into_response();
    }
    let Some(peer) = ls.remember(&req.info, from.ip()) else { return StatusCode::FORBIDDEN.into_response() };
    if req.files.len() > protocol::MAX_FILES {
        return StatusCode::PAYLOAD_TOO_LARGE.into_response();
    }

    // Texts come as small text files with the whole text as the preview.
    let mut texts = Vec::new();
    let mut wanted = Vec::new();
    for (id, meta) in &req.files {
        match &meta.preview {
            Some(p) if meta.file_type.starts_with("text/") && p.len() as u64 == meta.size => texts.push(p.clone()),
            _ => {
                let Some(rel) = files::sanitize(&meta.file_name) else {
                    return StatusCode::BAD_REQUEST.into_response();
                };
                wanted.push((id.clone(), meta.file_name.clone(), rel, meta.size));
            }
        }
    }
    if texts.is_empty() && wanted.is_empty() {
        return StatusCode::BAD_REQUEST.into_response();
    }

    let transfer_id = uuid::Uuid::new_v4().to_string();
    let control = Control::register(&shared, &transfer_id);
    let (tx, rx) = oneshot::channel();
    shared.pending.lock().unwrap().insert(transfer_id.clone(), tx);
    let total = wanted.iter().map(|w| w.3).sum();
    shared.listener.offer_received(IncomingOffer {
        transfer_id: transfer_id.clone(),
        from: peer.clone(),
        files: wanted.iter().map(|(_, name, _, size)| OfferFile { path: name.clone(), size: *size }).collect(),
        texts,
        total_bytes: total,
        safety_number: None,
    });
    let decision = tokio::select! {
        d = tokio::time::timeout(ANSWER_TIMEOUT, rx) => match d {
            Ok(Ok(d)) => d,
            _ => Decision::Decline,
        },
        _ = control.token.cancelled() => Decision::Decline,
    };
    shared.pending.lock().unwrap().remove(&transfer_id);

    let folder = match decision {
        Decision::Decline => {
            shared.running.lock().unwrap().remove(&transfer_id);
            shared.listener.finished(transfer_id, Direction::Incoming, TransferOutcome::Declined);
            return StatusCode::FORBIDDEN.into_response();
        }
        Decision::Accept(folder) => folder,
    };
    if wanted.is_empty() {
        shared.running.lock().unwrap().remove(&transfer_id);
        shared.listener.finished(transfer_id, Direction::Incoming, TransferOutcome::Completed { saved: Vec::new() });
        return StatusCode::NO_CONTENT.into_response();
    }

    let session_id = uuid::Uuid::new_v4().to_string();
    let mut tokens = HashMap::new();
    let mut session_files = HashMap::new();
    for (id, _, rel, size) in wanted {
        let token = uuid::Uuid::new_v4().simple().to_string();
        tokens.insert(id.clone(), token.clone());
        session_files.insert(id, (token, rel, size));
    }
    let session = Arc::new(Session {
        transfer_id: transfer_id.clone(),
        state: tokio::sync::Mutex::new(SessionState {
            place: Placement::new(folder),
            left: session_files.keys().cloned().collect(),
            meter: Meter::new(&shared, None, &transfer_id, Direction::Incoming, peer.id, total),
        }),
        files: session_files,
        control: control.clone(),
    });
    ls.sessions.lock().unwrap().insert(session_id.clone(), session);

    // Cancelling here ends the session even when no upload is running.
    let (ls2, sid) = (ls.clone(), session_id.clone());
    RUNTIME.spawn(async move {
        control.token.cancelled().await;
        ls2.finish(&sid, |_| TransferOutcome::Cancelled).await;
    });
    Json(PrepareResponse { session_id, files: tokens }).into_response()
}

async fn upload(State(ls): Ls, Query(q): Query<UploadQuery>, body: Body) -> Response {
    let session = ls.sessions.lock().unwrap().get(&q.session_id).cloned();
    let Some(session) = session else { return StatusCode::FORBIDDEN.into_response() };
    let Some((token, rel, size)) = session.files.get(&q.file_id).cloned() else {
        return StatusCode::FORBIDDEN.into_response();
    };
    if token != q.token {
        return StatusCode::FORBIDDEN.into_response();
    }
    let target = {
        let mut state = session.state.lock().await;
        if !state.left.contains(&q.file_id) {
            return StatusCode::CONFLICT.into_response();
        }
        state.place.target(&rel)
    };
    let part = transfer::part_path(&target);
    match receive_body(&session, body, &target, &part, size).await {
        Ok(()) => {
            let done = {
                let mut state = session.state.lock().await;
                state.left.remove(&q.file_id);
                state.left.is_empty()
            };
            if done {
                ls.finish(&q.session_id, |s| TransferOutcome::Completed { saved: s.place.tops() }).await;
            }
            StatusCode::OK.into_response()
        }
        Err(message) => {
            let _ = tokio::fs::remove_file(&part).await;
            if session.control.token.is_cancelled() {
                ls.finish(&q.session_id, |_| TransferOutcome::Cancelled).await;
            } else {
                ls.finish(&q.session_id, |_| TransferOutcome::Failed { message: message.clone() }).await;
            }
            StatusCode::INTERNAL_SERVER_ERROR.into_response()
        }
    }
}

async fn receive_body(session: &Session, body: Body, target: &Path, part: &Path, size: u64) -> Result<(), String> {
    if let Some(dir) = target.parent() {
        tokio::fs::create_dir_all(dir).await.map_err(|e| e.to_string())?;
    }
    let mut out = tokio::fs::File::create(part).await.map_err(|e| e.to_string())?;
    let mut stream = body.into_data_stream();
    let mut got = 0u64;
    loop {
        session.control.while_paused().await;
        let chunk = tokio::select! {
            c = stream.next() => c,
            _ = session.control.token.cancelled() => return Err("cancelled".into()),
        };
        let Some(chunk) = chunk else { break };
        let chunk = chunk.map_err(|e| e.to_string())?;
        got += chunk.len() as u64;
        if got > size {
            return Err("more bytes than offered".into());
        }
        out.write_all(&chunk).await.map_err(|e| e.to_string())?;
        session.state.lock().await.meter.add(chunk.len());
    }
    if got != size {
        return Err("the sender stopped early".into());
    }
    out.flush().await.map_err(|e| e.to_string())?;
    drop(out);
    tokio::fs::rename(part, target).await.map_err(|e| e.to_string())
}

async fn cancel(State(ls): Ls, Query(q): Query<SessionQuery>) -> StatusCode {
    let session = ls.sessions.lock().unwrap().get(&q.session_id).cloned();
    if let Some(session) = session {
        session.control.token.cancel();
        ls.finish(&q.session_id, |_| TransferOutcome::Cancelled).await;
    }
    StatusCode::OK
}
