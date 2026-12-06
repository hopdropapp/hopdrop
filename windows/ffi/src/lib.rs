//! A C ABI over `hopdrop-core` for the Windows app.
//!
//! UniFFI has no maintained C# generator for the UniFFI version the core
//! uses, and the core relies on async calls and a foreign callback trait. So
//! the Windows app talks to the core through four plain C functions instead,
//! with JSON going in and out:
//!
//! - [`hd_start`] starts a node and returns a handle. Core events arrive on
//!   the callback as JSON, on core threads.
//! - [`hd_call`] runs one method on a node and blocks until it returns.
//!   Call it off the UI thread for the slow ones (`createInvite`, `redeemCode`,
//!   `applySettings`, `shutdown`).
//! - [`hd_release`] drops a handle.
//! - [`hd_free`] frees every string this library returns.
//!
//! Every returned string is `{"ok": value}` or
//! `{"err": {"kind": "...", "message": "..."}}`.

use std::{
    collections::HashMap,
    ffi::{CStr, CString, c_char},
    sync::{
        Arc, LazyLock, Mutex,
        atomic::{AtomicU64, Ordering},
    },
};

use hopdrop_core::{
    Congestion, CoreError, DeviceKind, Direction, IncomingOffer, Invite, InviteKind, NetworkSettings, Node,
    NodeConfig, NodeListener, PairRequest, Peer, Progress, Route, SendItem, TransferOutcome, Visibility,
};
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};

/// Drives the core's async calls for callers on plain threads.
static RUNTIME: LazyLock<tokio::runtime::Runtime> = LazyLock::new(|| {
    tokio::runtime::Builder::new_multi_thread()
        .worker_threads(2)
        .enable_all()
        .thread_name("hopdrop-ffi")
        .build()
        .expect("failed to start the ffi runtime")
});

static NODES: LazyLock<Mutex<HashMap<u64, Arc<Node>>>> = LazyLock::new(|| Mutex::new(HashMap::new()));
static NEXT_HANDLE: AtomicU64 = AtomicU64::new(1);

/// Receives one event as a NUL-terminated UTF-8 JSON string. The string is
/// only valid during the call.
pub type EventCallback = extern "C" fn(event: *const c_char);

// ---- the C functions ----

/// Starts a node from a JSON [`ConfigJson`]. Returns `{"ok": handle}`.
///
/// # Safety
/// `config` must be a valid NUL-terminated string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn hd_start(config: *const c_char, on_event: EventCallback) -> *mut c_char {
    let result = (|| {
        let config: ConfigJson = parse(unsafe { read(config) }?)?;
        let listener = Arc::new(Events { on_event });
        let node = RUNTIME.block_on(hopdrop_core::start_node(config.into(), listener))?;
        let handle = NEXT_HANDLE.fetch_add(1, Ordering::Relaxed);
        NODES.lock().unwrap().insert(handle, node);
        Ok(json!(handle))
    })();
    reply(result)
}

/// Runs `method` on a node with JSON `args` (an object, or empty).
///
/// # Safety
/// `method` and `args` must be valid NUL-terminated strings; `args` may be null.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn hd_call(handle: u64, method: *const c_char, args: *const c_char) -> *mut c_char {
    let result = (|| {
        let method = unsafe { read(method) }?;
        let args: Value = if args.is_null() {
            Value::Null
        } else {
            let text = unsafe { read(args) }?;
            if text.trim().is_empty() { Value::Null } else { parse(text)? }
        };
        let node = NODES.lock().unwrap().get(&handle).cloned().ok_or(Fail::Closed)?;
        call(&node, method, args)
    })();
    reply(result)
}

/// Forgets a handle. Call `shutdown` first to close connections gracefully.
#[unsafe(no_mangle)]
pub extern "C" fn hd_release(handle: u64) {
    NODES.lock().unwrap().remove(&handle);
}

/// Frees a string returned by this library.
///
/// # Safety
/// `s` must come from this library and not be freed twice.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn hd_free(s: *mut c_char) {
    if !s.is_null() {
        drop(unsafe { CString::from_raw(s) });
    }
}

// ---- methods ----

fn call(node: &Node, method: &str, args: Value) -> Result<Value, Fail> {
    let s = |key: &str| -> Result<String, Fail> {
        args.get(key)
            .and_then(Value::as_str)
            .map(str::to_owned)
            .ok_or_else(|| Fail::Input(format!("missing \"{key}\"")))
    };
    let b = |key: &str| -> Result<bool, Fail> {
        args.get(key).and_then(Value::as_bool).ok_or_else(|| Fail::Input(format!("missing \"{key}\"")))
    };
    Ok(match method {
        "id" => json!(node.id()),
        "peers" => json!(node.peers().iter().map(PeerJson::from).collect::<Vec<_>>()),
        "pairedDevices" => json!(node.paired_devices().iter().map(PeerJson::from).collect::<Vec<_>>()),
        "setDeviceName" => {
            node.set_device_name(s("name")?);
            Value::Null
        }
        "applySettings" => {
            let settings: SettingsJson = from_value(args.get("settings").cloned().unwrap_or(Value::Null))?;
            RUNTIME.block_on(node.apply_settings(settings.into()));
            Value::Null
        }
        "send" => {
            let items: Vec<ItemJson> = from_value(args.get("items").cloned().unwrap_or(Value::Null))?;
            json!(node.send(s("peerId")?, items.into_iter().map(Into::into).collect())?)
        }
        "respond" => {
            let folder = args.get("folder").and_then(Value::as_str).map(str::to_owned);
            node.respond(s("transferId")?, b("accept")?, folder)?;
            Value::Null
        }
        "cancel" => {
            node.cancel(s("transferId")?)?;
            Value::Null
        }
        "pause" => {
            node.pause(s("transferId")?)?;
            Value::Null
        }
        "resume" => {
            node.resume(s("transferId")?)?;
            Value::Null
        }
        "createInvite" => json!(InviteJson::from(RUNTIME.block_on(node.create_invite())?)),
        "cancelInvites" => {
            node.cancel_invites();
            Value::Null
        }
        "redeemCode" => json!(PeerJson::from(&RUNTIME.block_on(node.redeem_code(s("code")?))?)),
        "pairedDeviceForCode" => {
            json!(RUNTIME.block_on(node.paired_device_for_code(s("code")?))?.as_ref().map(PeerJson::from))
        }
        "replyCode" => json!(node.reply_code(s("code")?)?),
        "acceptReplyCode" => {
            node.accept_reply_code(s("reply")?)?;
            Value::Null
        }
        "answerPairing" => {
            node.answer_pairing(s("requestId")?, b("accept")?)?;
            Value::Null
        }
        "forgetDevice" => json!(node.forget_device(s("peerId")?)),
        "safetyNumber" => json!(node.safety_number(s("peerId")?)?),
        "codeSafetyNumber" => json!(node.code_safety_number(s("code")?)),
        "shutdown" => {
            RUNTIME.block_on(node.shutdown());
            Value::Null
        }
        other => return Err(Fail::Input(format!("unknown method \"{other}\""))),
    })
}

// ---- events ----

struct Events {
    on_event: EventCallback,
}

impl Events {
    fn emit(&self, event: Value) {
        if let Ok(text) = CString::new(event.to_string()) {
            (self.on_event)(text.as_ptr());
        }
    }
}

impl NodeListener for Events {
    fn peer_found(&self, peer: Peer) {
        self.emit(json!({ "type": "peerFound", "peer": PeerJson::from(&peer) }));
    }

    fn peer_lost(&self, peer_id: String) {
        self.emit(json!({ "type": "peerLost", "peerId": peer_id }));
    }

    fn offer_received(&self, offer: IncomingOffer) {
        self.emit(json!({ "type": "offer", "offer": OfferJson::from(offer) }));
    }

    fn progress(&self, progress: Progress) {
        self.emit(json!({ "type": "progress", "progress": ProgressJson::from(progress) }));
    }

    fn finished(&self, transfer_id: String, direction: Direction, outcome: TransferOutcome) {
        self.emit(json!({
            "type": "finished",
            "transferId": transfer_id,
            "direction": direction_name(direction),
            "outcome": OutcomeJson::from(outcome),
        }));
    }

    fn pair_requested(&self, request: PairRequest) {
        self.emit(json!({ "type": "pairRequested", "request": PairRequestJson::from(request) }));
    }

    fn paired(&self, peer: Peer) {
        self.emit(json!({ "type": "paired", "peer": PeerJson::from(&peer) }));
    }

    fn unpaired(&self, peer_id: String) {
        self.emit(json!({ "type": "unpaired", "peerId": peer_id }));
    }
}

// ---- JSON shapes ----

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct ConfigJson {
    device_name: String,
    device_kind: KindJson,
    data_dir: String,
    settings: SettingsJson,
}

impl From<ConfigJson> for NodeConfig {
    fn from(c: ConfigJson) -> Self {
        NodeConfig {
            device_name: c.device_name,
            device_kind: c.device_kind.into(),
            data_dir: c.data_dir,
            settings: c.settings.into(),
        }
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", default)]
struct SettingsJson {
    visibility: VisibilityJson,
    local_only: bool,
    relay_fallback: bool,
    relay_urls: Vec<String>,
    bypass_vpn: bool,
    port_mapping: bool,
    local_send: bool,
    congestion: CongestionJson,
    circuit_breaker: bool,
    upload_limit: u64,
}

impl Default for SettingsJson {
    fn default() -> Self {
        let d = NetworkSettings::default();
        SettingsJson {
            visibility: VisibilityJson::Everyone,
            local_only: d.local_only,
            relay_fallback: d.relay_fallback,
            relay_urls: d.relay_urls,
            bypass_vpn: d.bypass_vpn,
            port_mapping: d.port_mapping,
            local_send: d.local_send,
            congestion: CongestionJson::Bbr,
            circuit_breaker: d.circuit_breaker,
            upload_limit: d.upload_limit,
        }
    }
}

impl From<SettingsJson> for NetworkSettings {
    fn from(s: SettingsJson) -> Self {
        NetworkSettings {
            visibility: match s.visibility {
                VisibilityJson::Everyone => Visibility::Everyone,
                VisibilityJson::MyDevices => Visibility::MyDevices,
                VisibilityJson::Hidden => Visibility::Hidden,
            },
            local_only: s.local_only,
            relay_fallback: s.relay_fallback,
            relay_urls: s.relay_urls,
            bypass_vpn: s.bypass_vpn,
            port_mapping: s.port_mapping,
            local_send: s.local_send,
            congestion: match s.congestion {
                CongestionJson::Bbr => Congestion::Bbr,
                CongestionJson::Cubic => Congestion::Cubic,
                CongestionJson::Brutal => Congestion::Brutal,
            },
            circuit_breaker: s.circuit_breaker,
            upload_limit: s.upload_limit,
        }
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
enum VisibilityJson {
    Everyone,
    MyDevices,
    Hidden,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
enum CongestionJson {
    Bbr,
    Cubic,
    Brutal,
}

#[derive(Serialize, Deserialize, Clone, Copy)]
#[serde(rename_all = "camelCase")]
enum KindJson {
    Mac,
    Iphone,
    Ipad,
    AndroidPhone,
    AndroidTablet,
    WindowsPc,
    Linux,
    Unknown,
}

impl From<KindJson> for DeviceKind {
    fn from(k: KindJson) -> Self {
        match k {
            KindJson::Mac => DeviceKind::Mac,
            KindJson::Iphone => DeviceKind::Iphone,
            KindJson::Ipad => DeviceKind::Ipad,
            KindJson::AndroidPhone => DeviceKind::AndroidPhone,
            KindJson::AndroidTablet => DeviceKind::AndroidTablet,
            KindJson::WindowsPc => DeviceKind::WindowsPc,
            KindJson::Linux => DeviceKind::Linux,
            KindJson::Unknown => DeviceKind::Unknown,
        }
    }
}

impl From<DeviceKind> for KindJson {
    fn from(k: DeviceKind) -> Self {
        match k {
            DeviceKind::Mac => KindJson::Mac,
            DeviceKind::Iphone => KindJson::Iphone,
            DeviceKind::Ipad => KindJson::Ipad,
            DeviceKind::AndroidPhone => KindJson::AndroidPhone,
            DeviceKind::AndroidTablet => KindJson::AndroidTablet,
            DeviceKind::WindowsPc => KindJson::WindowsPc,
            DeviceKind::Linux => KindJson::Linux,
            DeviceKind::Unknown => KindJson::Unknown,
        }
    }
}

#[derive(Deserialize)]
#[serde(untagged)]
enum ItemJson {
    Path { path: String },
    Text { text: String },
}

impl From<ItemJson> for SendItem {
    fn from(i: ItemJson) -> Self {
        match i {
            ItemJson::Path { path } => SendItem::Path { path },
            ItemJson::Text { text } => SendItem::Text { text },
        }
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct PeerJson {
    id: String,
    name: String,
    kind: KindJson,
    paired: bool,
    local_send: bool,
}

impl From<&Peer> for PeerJson {
    fn from(p: &Peer) -> Self {
        PeerJson { id: p.id.clone(), name: p.name.clone(), kind: p.kind.into(), paired: p.paired, local_send: p.local_send }
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct OfferJson {
    transfer_id: String,
    from: PeerJson,
    files: Vec<Value>,
    texts: Vec<String>,
    total_bytes: u64,
    safety_number: Option<String>,
}

impl From<IncomingOffer> for OfferJson {
    fn from(o: IncomingOffer) -> Self {
        OfferJson {
            transfer_id: o.transfer_id,
            from: PeerJson::from(&o.from),
            files: o.files.into_iter().map(|f| json!({ "path": f.path, "size": f.size })).collect(),
            texts: o.texts,
            total_bytes: o.total_bytes,
            safety_number: o.safety_number,
        }
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct ProgressJson {
    transfer_id: String,
    direction: &'static str,
    peer_id: String,
    done_bytes: u64,
    total_bytes: u64,
    route: &'static str,
}

impl From<Progress> for ProgressJson {
    fn from(p: Progress) -> Self {
        ProgressJson {
            transfer_id: p.transfer_id,
            direction: direction_name(p.direction),
            peer_id: p.peer_id,
            done_bytes: p.done_bytes,
            total_bytes: p.total_bytes,
            route: match p.route {
                Route::Lan => "lan",
                Route::Direct => "direct",
                Route::Relay => "relay",
                Route::Unknown => "unknown",
            },
        }
    }
}

#[derive(Serialize)]
#[serde(tag = "kind", rename_all = "camelCase")]
enum OutcomeJson {
    Completed { saved: Vec<String> },
    Declined,
    Cancelled,
    Failed { message: String },
}

impl From<TransferOutcome> for OutcomeJson {
    fn from(o: TransferOutcome) -> Self {
        match o {
            TransferOutcome::Completed { saved } => OutcomeJson::Completed { saved },
            TransferOutcome::Declined => OutcomeJson::Declined,
            TransferOutcome::Cancelled => OutcomeJson::Cancelled,
            TransferOutcome::Failed { message } => OutcomeJson::Failed { message },
        }
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct PairRequestJson {
    request_id: String,
    peer: PeerJson,
    via: &'static str,
    safety_number: String,
}

impl From<PairRequest> for PairRequestJson {
    fn from(r: PairRequest) -> Self {
        PairRequestJson {
            request_id: r.request_id,
            peer: PeerJson::from(&r.peer),
            via: match r.via {
                InviteKind::Words => "words",
                InviteKind::Link => "link",
                InviteKind::Manual => "manual",
            },
            safety_number: r.safety_number,
        }
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct InviteJson {
    words: String,
    link: String,
    manual_code: String,
    expires_at_ms: u64,
}

impl From<Invite> for InviteJson {
    fn from(i: Invite) -> Self {
        InviteJson { words: i.words, link: i.link, manual_code: i.manual_code, expires_at_ms: i.expires_at_ms }
    }
}

fn direction_name(d: Direction) -> &'static str {
    match d {
        Direction::Outgoing => "outgoing",
        Direction::Incoming => "incoming",
    }
}

// ---- plumbing ----

enum Fail {
    Core(CoreError),
    Input(String),
    Closed,
}

impl From<CoreError> for Fail {
    fn from(e: CoreError) -> Self {
        Fail::Core(e)
    }
}

fn error_json(f: Fail) -> Value {
    let (kind, message) = match f {
        Fail::Core(e) => {
            let kind = match &e {
                CoreError::Io { .. } => "io",
                CoreError::Network { .. } => "network",
                CoreError::UnknownPeer { .. } => "unknownPeer",
                CoreError::UnknownTransfer { .. } => "unknownTransfer",
                CoreError::InvalidInput { .. } => "invalidInput",
                CoreError::Refused { .. } => "refused",
                CoreError::Unavailable { .. } => "unavailable",
            };
            let message = match e {
                CoreError::Io { message }
                | CoreError::Network { message }
                | CoreError::InvalidInput { message }
                | CoreError::Refused { message }
                | CoreError::Unavailable { message } => message,
                CoreError::UnknownPeer { .. } => "that device isn’t around".into(),
                CoreError::UnknownTransfer { .. } => "that request is gone".into(),
            };
            (kind, message)
        }
        Fail::Input(m) => ("invalidInput", m),
        Fail::Closed => ("unavailable", "Hopdrop isn’t running".into()),
    };
    json!({ "kind": kind, "message": message })
}

fn reply(result: Result<Value, Fail>) -> *mut c_char {
    let v = match result {
        Ok(v) => json!({ "ok": v }),
        Err(f) => json!({ "err": error_json(f) }),
    };
    // serde_json never writes a NUL byte, so this can't fail.
    CString::new(v.to_string()).unwrap_or_default().into_raw()
}

/// # Safety
/// `p` must be null or a valid NUL-terminated string that outlives `'a`.
unsafe fn read<'a>(p: *const c_char) -> Result<&'a str, Fail> {
    if p.is_null() {
        return Err(Fail::Input("missing argument".into()));
    }
    unsafe { CStr::from_ptr(p) }.to_str().map_err(|_| Fail::Input("not UTF-8".into()))
}

fn parse<T: serde::de::DeserializeOwned>(text: &str) -> Result<T, Fail> {
    serde_json::from_str(text).map_err(|e| Fail::Input(e.to_string()))
}

fn from_value<T: serde::de::DeserializeOwned>(v: Value) -> Result<T, Fail> {
    serde_json::from_value(v).map_err(|e| Fail::Input(e.to_string()))
}

#[cfg(test)]
mod tests {
    use super::*;

    extern "C" fn ignore(_: *const c_char) {}

    fn take(p: *mut c_char) -> Value {
        let v = serde_json::from_str(unsafe { CStr::from_ptr(p) }.to_str().unwrap()).unwrap();
        unsafe { hd_free(p) };
        v
    }

    #[test]
    fn starts_answers_and_shuts_down() {
        let dir = std::env::temp_dir().join(format!("hopdrop-ffi-{}", std::process::id()));
        let config = json!({
            "deviceName": "Test PC",
            "deviceKind": "windowsPc",
            "dataDir": dir.to_string_lossy(),
            "settings": { "visibility": "hidden", "localOnly": true, "localSend": false, "portMapping": false },
        });
        let config = CString::new(config.to_string()).unwrap();
        let started = take(unsafe { hd_start(config.as_ptr(), ignore) });
        let handle = started["ok"].as_u64().unwrap_or_else(|| panic!("start failed: {started}"));

        let call = |m: &str, a: Value| {
            let m = CString::new(m).unwrap();
            let a = CString::new(a.to_string()).unwrap();
            take(unsafe { hd_call(handle, m.as_ptr(), a.as_ptr()) })
        };
        assert!(call("id", Value::Null)["ok"].as_str().is_some_and(|s| !s.is_empty()));
        assert!(call("peers", Value::Null)["ok"].is_array());
        assert_eq!(call("nope", Value::Null)["err"]["kind"], "invalidInput");
        // Codes need the internet, and this node is local only.
        assert_eq!(call("createInvite", Value::Null)["err"]["kind"], "unavailable");
        assert_eq!(call("send", json!({ "peerId": "x", "items": [] }))["err"]["kind"], "invalidInput");
        call("shutdown", Value::Null);
        hd_release(handle);
        assert_eq!(call("id", Value::Null)["err"]["kind"], "unavailable");
        let _ = std::fs::remove_dir_all(dir);
    }
}
