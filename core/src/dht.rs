//! The Mainline DHT: where a pickup code's record lives, and where this
//! device publishes its own address so paired devices and invite links can
//! find it from anywhere. Records are BEP 44 mutable items, at most 1000
//! bytes each. The DHT client starts on first use.

use std::time::{SystemTime, UNIX_EPOCH};

use iroh::{EndpointAddr, EndpointId, SecretKey, TransportAddr};
use mainline::{MutableItem, SigningKey, async_dht::AsyncDht};
use tokio::sync::OnceCell;

use crate::{
    codes::{self, Words},
    error::CoreError,
};

/// BEP 44 caps a value at 1000 bytes.
const MAX_VALUE: usize = 1000;

#[derive(Default)]
pub struct Dht {
    client: OnceCell<AsyncDht>,
}

impl Dht {
    async fn client(&self) -> Result<&AsyncDht, CoreError> {
        self.client
            .get_or_try_init(|| async {
                let dht = tokio::task::spawn_blocking(mainline::Dht::client).await.map_err(CoreError::net)?;
                Ok::<_, CoreError>(dht.map_err(CoreError::net)?.as_async())
            })
            .await
    }

    async fn put(&self, signer: SigningKey, value: &[u8]) -> Result<(), CoreError> {
        let item = MutableItem::new(signer, value, seq(), None);
        self.client().await?.put_mutable(item, None).await.map_err(CoreError::net)?;
        Ok(())
    }

    async fn get(&self, key: &[u8; 32]) -> Result<Option<Vec<u8>>, CoreError> {
        let item = self.client().await?.get_mutable_most_recent(key, None).await;
        Ok(item.map(|i| i.value().to_vec()).filter(|v| !v.is_empty()))
    }

    /// Publishes where this device can be reached, signed with its own key,
    /// so the record sits under its id.
    pub async fn publish_self(&self, secret: &SecretKey, addr: &EndpointAddr) -> Result<(), CoreError> {
        let signer = SigningKey::from_bytes(&secret.to_bytes());
        self.put(signer, &encode_addr(addr)).await
    }

    pub async fn lookup(&self, id: EndpointId) -> Result<Option<EndpointAddr>, CoreError> {
        let Some(value) = self.get(id.as_bytes()).await? else { return Ok(None) };
        Ok(postcard::from_bytes::<EndpointAddr>(&value).ok().filter(|a| a.id == id))
    }

    /// Publishes the address behind a pickup code, encrypted with the words.
    pub async fn publish_pickup(&self, words: Words, addr: &EndpointAddr) -> Result<(), CoreError> {
        let sealed = codes::seal(&codes::pickup_seal_key(words), &encode_addr(addr));
        self.put(codes::pickup_signer(words), &sealed).await
    }

    /// Replaces a pickup record with an empty one once the code is used.
    pub async fn withdraw_pickup(&self, words: Words) -> Result<(), CoreError> {
        self.put(codes::pickup_signer(words), &[]).await
    }

    pub async fn lookup_pickup(&self, words: Words) -> Result<Option<EndpointAddr>, CoreError> {
        let key = codes::pickup_signer(words).verifying_key().to_bytes();
        let Some(value) = self.get(&key).await? else { return Ok(None) };
        let Some(plain) = codes::open(&codes::pickup_seal_key(words), &value) else { return Ok(None) };
        Ok(postcard::from_bytes(&plain).ok())
    }
}

/// Newer records must have a higher sequence number.
fn seq() -> i64 {
    SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_millis() as i64).unwrap_or(0)
}

/// Encodes an address, dropping IP addresses until it fits in a record
/// once sealed. Relay URLs stay: they work from anywhere.
fn encode_addr(addr: &EndpointAddr) -> Vec<u8> {
    let mut addr = addr.clone();
    loop {
        let bytes = postcard::to_stdvec(&addr).expect("an address encodes");
        if bytes.len() + 48 <= MAX_VALUE {
            return bytes;
        }
        let last_ip = addr.addrs.iter().rev().find(|a| matches!(a, TransportAddr::Ip(_))).cloned();
        match last_ip {
            Some(a) => {
                addr.addrs.remove(&a);
            }
            None => return bytes[..MAX_VALUE - 48].to_vec(),
        }
    }
}
