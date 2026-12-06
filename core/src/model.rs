//! Types shared with the apps through UniFFI.

use serde::{Deserialize, Serialize};

/// What kind of device a peer is. Apps use it to pick an icon.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize, uniffi::Enum)]
pub enum DeviceKind {
    Mac,
    Iphone,
    Ipad,
    AndroidPhone,
    AndroidTablet,
    WindowsPc,
    Linux,
    Unknown,
}

impl DeviceKind {
    /// Short code used in the local-network announcement.
    pub(crate) fn code(self) -> &'static str {
        match self {
            DeviceKind::Mac => "mac",
            DeviceKind::Iphone => "iphone",
            DeviceKind::Ipad => "ipad",
            DeviceKind::AndroidPhone => "aphone",
            DeviceKind::AndroidTablet => "atablet",
            DeviceKind::WindowsPc => "win",
            DeviceKind::Linux => "linux",
            DeviceKind::Unknown => "other",
        }
    }

    pub(crate) fn from_code(code: &str) -> Self {
        match code {
            "mac" => DeviceKind::Mac,
            "iphone" => DeviceKind::Iphone,
            "ipad" => DeviceKind::Ipad,
            "aphone" => DeviceKind::AndroidPhone,
            "atablet" => DeviceKind::AndroidTablet,
            "win" => DeviceKind::WindowsPc,
            "linux" => DeviceKind::Linux,
            _ => DeviceKind::Unknown,
        }
    }
}

/// How a node starts.
#[derive(Debug, Clone, uniffi::Record)]
pub struct NodeConfig {
    /// The name other people see, for example "Noah's MacBook Pro".
    pub device_name: String,
    pub device_kind: DeviceKind,
    /// A private folder the core may write to. The device identity lives here.
    pub data_dir: String,
    pub settings: NetworkSettings,
}

/// Who can see this device.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize, uniffi::Enum)]
pub enum Visibility {
    /// Anyone on the local network sees it and can offer files.
    #[default]
    Everyone,
    /// Only paired devices see it; offers from anyone else are refused.
    MyDevices,
    /// It doesn't announce itself; only paired devices can still send.
    Hidden,
}

/// How a sender paces its packets.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, uniffi::Enum)]
pub enum Congestion {
    /// BBRv3: fast and fair to other traffic.
    #[default]
    Bbr,
    /// Cubic: gentle, for old routers.
    Cubic,
    /// A fixed rate that ignores loss. Takes the upload limit, or measures
    /// the line for a few seconds when there is none.
    Brutal,
}

/// Network and transfer settings. Visibility, the upload limit, the circuit
/// breaker and LocalSend apply at once; the rest take a restart of the node.
#[derive(Debug, Clone, uniffi::Record)]
pub struct NetworkSettings {
    pub visibility: Visibility,
    /// Only reach devices on the local network: no relays, no DHT, no codes.
    pub local_only: bool,
    /// Let file data go through the relay when no direct path can be made.
    /// The relay is used either way to find each other's addresses and to
    /// punch through NATs; with this off, data waits for a direct path and
    /// the transfer fails if none comes. Applies at once.
    pub relay_fallback: bool,
    /// Relays of your own ("https://relay.example.com"), used instead of
    /// n0's free public ones; empty for those. With several, each device
    /// measures them all and homes on the closest. Takes a restart.
    #[uniffi(default = [])]
    pub relay_urls: Vec<String>,
    /// Bind to the physical network interface so traffic skips a VPN.
    pub bypass_vpn: bool,
    /// Ask the router for a port mapping (UPnP, PCP, NAT-PMP).
    pub port_mapping: bool,
    /// Find and talk to LocalSend apps on the local network.
    pub local_send: bool,
    pub congestion: Congestion,
    /// With Brutal: fall back to backing off while more than a fifth of the
    /// packets get lost.
    pub circuit_breaker: bool,
    /// Upload limit in bytes per second; 0 is no limit.
    pub upload_limit: u64,
}

impl Default for NetworkSettings {
    fn default() -> Self {
        NetworkSettings {
            visibility: Visibility::Everyone,
            local_only: false,
            relay_fallback: true,
            relay_urls: Vec::new(),
            bypass_vpn: false,
            port_mapping: true,
            local_send: true,
            congestion: Congestion::Bbr,
            circuit_breaker: true,
            upload_limit: 0,
        }
    }
}

/// Another device: a Hopdrop device, or a LocalSend app.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct Peer {
    /// Stable id of the device: its public key, or "ls:" and a LocalSend
    /// fingerprint.
    pub id: String,
    pub name: String,
    pub kind: DeviceKind,
    /// Paired with this device, so it is one of "my devices".
    pub paired: bool,
    /// A LocalSend app rather than Hopdrop.
    pub local_send: bool,
}

/// Something to send.
#[derive(Debug, Clone, uniffi::Enum)]
pub enum SendItem {
    /// A file or a folder on disk. Folders are sent with everything inside them.
    Path { path: String },
    /// A piece of text, such as a note or the clipboard.
    Text { text: String },
}

/// One file inside an incoming offer.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct OfferFile {
    /// Relative path, using "/" between folders.
    pub path: String,
    pub size: u64,
}

/// Someone wants to send us something. Answer with `Node::respond`.
#[derive(Debug, Clone, uniffi::Record)]
pub struct IncomingOffer {
    pub transfer_id: String,
    pub from: Peer,
    pub files: Vec<OfferFile>,
    pub texts: Vec<String>,
    pub total_bytes: u64,
    /// Digits both screens show for this pair of devices, to check that no
    /// one sits in between. None for LocalSend.
    pub safety_number: Option<String>,
}

/// Which way a transfer goes.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum Direction {
    Outgoing,
    Incoming,
}

/// The path the bytes take right now.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum Route {
    /// Straight between the two devices, inside the local network.
    Lan,
    /// Straight between the two devices, across the internet.
    Direct,
    /// Through a public relay, because a direct path isn't there (yet).
    Relay,
    Unknown,
}

/// Progress of a running transfer.
#[derive(Debug, Clone, uniffi::Record)]
pub struct Progress {
    pub transfer_id: String,
    pub direction: Direction,
    pub peer_id: String,
    pub done_bytes: u64,
    pub total_bytes: u64,
    pub route: Route,
}

/// How a transfer ended.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum TransferOutcome {
    /// Everything arrived. For incoming transfers, `saved` lists the top-level
    /// files and folders that were written.
    Completed {
        saved: Vec<String>,
    },
    /// The receiver said no, or didn't answer in time.
    Declined,
    /// One side cancelled.
    Cancelled,
    Failed {
        message: String,
    },
}

/// A way for someone far away to reach this device once.
#[derive(Debug, Clone, uniffi::Record)]
pub struct Invite {
    /// Three words to read out; found through the DHT.
    pub words: String,
    /// A link that opens Hopdrop and connects straight here.
    pub link: String,
    /// An "hd1:" code with this device's addresses, for when there is no
    /// DHT and no relay. The other side answers with a reply code.
    pub manual_code: String,
    /// Milliseconds since 1970 when the invite stops working.
    pub expires_at_ms: u64,
}

/// How someone reached us.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum InviteKind {
    Words,
    Link,
    Manual,
}

/// Someone used one of our invites and wants to pair. Answer with
/// `Node::answer_pairing`.
#[derive(Debug, Clone, uniffi::Record)]
pub struct PairRequest {
    pub request_id: String,
    pub peer: Peer,
    pub via: InviteKind,
    /// The same digits show on their screen.
    pub safety_number: String,
}

/// Events from a running node. Called from background threads.
#[uniffi::export(with_foreign)]
pub trait NodeListener: Send + Sync {
    fn peer_found(&self, peer: Peer);
    fn peer_lost(&self, peer_id: String);
    fn offer_received(&self, offer: IncomingOffer);
    fn progress(&self, progress: Progress);
    fn finished(&self, transfer_id: String, direction: Direction, outcome: TransferOutcome);
    fn pair_requested(&self, request: PairRequest);
    /// A device was paired, from either side.
    fn paired(&self, peer: Peer);
    /// A paired device forgot this one, so this one forgot it too.
    fn unpaired(&self, peer_id: String);
}
