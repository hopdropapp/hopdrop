//! Paired devices, kept in `trusted.json` in the data folder, and the
//! safety number two paired screens show.

use std::{
    collections::BTreeMap,
    path::{Path, PathBuf},
};

use serde::{Deserialize, Serialize};

use crate::model::{DeviceKind, Peer};

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct Trusted {
    pub name: String,
    pub kind: DeviceKind,
}

#[derive(Debug)]
pub struct TrustStore {
    path: PathBuf,
    devices: BTreeMap<String, Trusted>,
}

impl TrustStore {
    pub fn load(dir: &Path) -> Self {
        let path = dir.join("trusted.json");
        let devices = std::fs::read(&path).ok().and_then(|b| serde_json::from_slice(&b).ok()).unwrap_or_default();
        TrustStore { path, devices }
    }

    /// The data folder the store lives in.
    pub fn dir(&self) -> PathBuf {
        self.path.parent().map(Path::to_path_buf).unwrap_or_default()
    }

    pub fn contains(&self, id: &str) -> bool {
        self.devices.contains_key(id)
    }

    pub fn get(&self, id: &str) -> Option<&Trusted> {
        self.devices.get(id)
    }

    pub fn peers(&self) -> Vec<Peer> {
        self.devices
            .iter()
            .map(|(id, t)| Peer { id: id.clone(), name: t.name.clone(), kind: t.kind, paired: true, local_send: false })
            .collect()
    }

    pub fn ids(&self) -> impl Iterator<Item = &String> {
        self.devices.keys()
    }

    /// Adds or updates a device and saves.
    pub fn add(&mut self, id: &str, name: &str, kind: DeviceKind) {
        self.devices.insert(id.to_string(), Trusted { name: name.to_string(), kind });
        self.save();
    }

    /// Keeps a paired device's name current, without saving for nothing.
    pub fn refresh(&mut self, id: &str, name: &str, kind: DeviceKind) {
        if let Some(t) = self.devices.get_mut(id)
            && (t.name != name || t.kind != kind)
        {
            t.name = name.to_string();
            t.kind = kind;
            self.save();
        }
    }

    pub fn remove(&mut self, id: &str) -> bool {
        let gone = self.devices.remove(id).is_some();
        if gone {
            self.save();
        }
        gone
    }

    fn save(&self) {
        let Ok(bytes) = serde_json::to_vec_pretty(&self.devices) else { return };
        let tmp = self.path.with_extension("tmp");
        if std::fs::write(&tmp, bytes).and_then(|_| std::fs::rename(&tmp, &self.path)).is_err() {
            tracing::warn!(path = %self.path.display(), "could not save paired devices");
        }
    }
}

/// Twelve digits in three groups, the same on both devices whichever way
/// round they are given.
pub fn safety_number(a: &[u8; 32], b: &[u8; 32]) -> String {
    let (lo, hi) = if a <= b { (a, b) } else { (b, a) };
    let mut h = blake3::Hasher::new_derive_key("hopdrop safety number v1");
    h.update(lo);
    h.update(hi);
    let out = h.finalize();
    let n = u64::from_le_bytes(out.as_bytes()[..8].try_into().unwrap()) % 1_000_000_000_000;
    let s = format!("{n:012}");
    format!("{} {} {}", &s[0..4], &s[4..8], &s[8..12])
}
