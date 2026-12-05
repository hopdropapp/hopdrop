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
    /// Fall back to n0's free public relays when a direct path can't be made.
    pub relay_fallback: bool,
}

/// Another Hopdrop device.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct Peer {
    /// Stable id of the device: its public key.
    pub id: String,
    pub name: String,
    pub kind: DeviceKind,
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
    /// Straight between the two devices.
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

/// Events from a running node. Called from background threads.
#[uniffi::export(with_foreign)]
pub trait NodeListener: Send + Sync {
    fn peer_found(&self, peer: Peer);
    fn peer_lost(&self, peer_id: String);
    fn offer_received(&self, offer: IncomingOffer);
    fn progress(&self, progress: Progress);
    fn finished(&self, transfer_id: String, direction: Direction, outcome: TransferOutcome);
}
