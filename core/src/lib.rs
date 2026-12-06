//! Hopdrop core: the device identity, finding other devices, and sending
//! files and text between them. Every Hopdrop app uses it through UniFFI.
//!
//! The transfer protocol ([`protocol`]) only needs a reliable byte stream;
//! iroh is the transport underneath, kept to [`node`].

uniffi::setup_scaffolding!();

mod codes;
mod dht;
mod error;
mod files;
mod localsend;
mod logging;
mod model;
mod net;
mod node;
mod pairing;
mod protocol;
mod rename;
mod transfer;
mod trust;
mod unpair;

pub use error::CoreError;
pub use model::*;
pub use node::{Node, start_node};
