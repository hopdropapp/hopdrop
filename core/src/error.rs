/// Errors returned to the apps.
#[derive(Debug, thiserror::Error, uniffi::Error)]
pub enum CoreError {
    #[error("file error: {message}")]
    Io { message: String },
    #[error("network error: {message}")]
    Network { message: String },
    #[error("no such device: {peer_id}")]
    UnknownPeer { peer_id: String },
    #[error("no such transfer: {transfer_id}")]
    UnknownTransfer { transfer_id: String },
    #[error("invalid input: {message}")]
    InvalidInput { message: String },
    /// The other side said no, or the code is used up or expired.
    #[error("refused: {message}")]
    Refused { message: String },
    /// Turned off in the settings, for example codes while local only.
    #[error("not available: {message}")]
    Unavailable { message: String },
}

impl CoreError {
    pub(crate) fn net(e: impl std::fmt::Display) -> Self {
        CoreError::Network { message: e.to_string() }
    }
}

impl From<std::io::Error> for CoreError {
    fn from(e: std::io::Error) -> Self {
        CoreError::Io { message: e.to_string() }
    }
}
