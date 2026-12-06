//! Pairing with someone far away through a one-time invite: three words
//! found on the DHT, a link, or a manual "hd1:" code with a reply code.
//!
//! The person with the code connects with [`HELLO_ALPN`] and sends a
//! [`Hello`] carrying the code's token. The person who made the invite sees
//! a pairing request with a safety number and answers; on yes both devices
//! remember each other.

use std::{
    sync::Arc,
    time::{Duration, Instant, SystemTime, UNIX_EPOCH},
};

use iroh::{
    EndpointAddr,
    endpoint::Connection,
    protocol::{AcceptError, ProtocolHandler},
};
use tokio::sync::oneshot;

use crate::{
    codes::{self, Code, ManualCode, Token, Words},
    error::CoreError,
    model::{Invite, InviteKind, PairRequest, Peer},
    node::{RUNTIME, Shared, clean_name},
    protocol::{HELLO_ALPN, Hello, Via, Welcome, read_frame, write_frame},
    transfer::{ANSWER_TIMEOUT, CLOSE_DONE, CLOSE_REFUSED},
    trust::safety_number,
};

/// How long an invite works.
const INVITE_LIFETIME: Duration = Duration::from_secs(10 * 60);
/// Wrong tokens before every open invite is dropped, against guessing.
const MAX_WRONG_TOKENS: u32 = 20;
/// How long someone with a code keeps trying to get through.
const DIAL_FOR: Duration = Duration::from_secs(60);
const DIAL_ATTEMPT: Duration = Duration::from_secs(10);
const DIAL_PAUSE: Duration = Duration::from_secs(2);

pub(crate) struct ActiveInvite {
    pub words: Words,
    words_token: Token,
    token: Token,
    expires: Instant,
    wrong: u32,
}

fn invite_kind(via: Via) -> InviteKind {
    match via {
        Via::Words => InviteKind::Words,
        Via::Link => InviteKind::Link,
        Via::Manual => InviteKind::Manual,
    }
}

fn require_remote(shared: &Shared) -> Result<(), CoreError> {
    if shared.settings().local_only {
        return Err(CoreError::Unavailable {
            message: "codes need the internet; this device is set to local only".into(),
        });
    }
    Ok(())
}

// ---- making invites ----

pub(crate) async fn create_invite(shared: &Arc<Shared>) -> Result<Invite, CoreError> {
    require_remote(shared)?;
    // Give the endpoint a moment to learn its public addresses.
    let _ = tokio::time::timeout(Duration::from_secs(3), shared.endpoint.online()).await;
    let addr = shared.endpoint.addr();
    let token = codes::random_token();
    let words = {
        let mut invites = shared.invites.lock().unwrap();
        let now = Instant::now();
        invites.retain(|i| i.expires > now);
        let mut words = codes::random_words();
        while invites.iter().any(|i| i.words == words) {
            words = codes::random_words();
        }
        invites.push(ActiveInvite {
            words,
            words_token: codes::words_token(words),
            token,
            expires: now + INVITE_LIFETIME,
            wrong: 0,
        });
        words
    };

    let s = shared.clone();
    let published = addr.clone();
    RUNTIME.spawn(async move {
        if let Err(e) = s.dht.publish_pickup(words, &published).await {
            tracing::warn!(error = %e, "could not publish the pickup code");
        }
        s.publish_self().await;
    });

    let expires_at_ms =
        (SystemTime::now() + INVITE_LIFETIME).duration_since(UNIX_EPOCH).map(|d| d.as_millis() as u64).unwrap_or(0);
    Ok(Invite {
        words: codes::words_text(words),
        link: codes::link(addr.id, &token),
        manual_code: codes::manual(&ManualCode { addr, token }),
        expires_at_ms,
    })
}

/// Finds and uses up the invite a token belongs to.
fn take_invite(shared: &Shared, token: &Token, via: Via) -> Option<ActiveInvite> {
    let mut invites = shared.invites.lock().unwrap();
    let now = Instant::now();
    invites.retain(|i| i.expires > now);
    let found = invites.iter().position(|i| match via {
        Via::Words => &i.words_token == token,
        Via::Link | Via::Manual => &i.token == token,
    });
    match found {
        Some(i) => Some(invites.remove(i)),
        None => {
            for i in invites.iter_mut() {
                i.wrong += 1;
            }
            if invites.iter().any(|i| i.wrong >= MAX_WRONG_TOKENS) {
                tracing::warn!("too many wrong codes; dropping every open invite");
                invites.clear();
            }
            None
        }
    }
}

/// Answers people who use one of our codes.
#[derive(Clone)]
pub(crate) struct Greeter(pub Arc<Shared>);

impl std::fmt::Debug for Greeter {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str("Greeter")
    }
}

impl ProtocolHandler for Greeter {
    async fn accept(&self, conn: Connection) -> Result<(), AcceptError> {
        let shared = &self.0;
        let Ok((mut send, mut recv)) = conn.accept_bi().await else { return Ok(()) };
        let hello: Hello = match tokio::time::timeout(Duration::from_secs(30), read_frame(&mut recv)).await {
            Ok(Ok(h)) => h,
            _ => {
                conn.close(CLOSE_REFUSED, b"no hello");
                return Ok(());
            }
        };
        let Some(invite) = take_invite(shared, &hello.token, hello.via) else {
            let _ = write_frame(&mut send, &Welcome::Unknown).await;
            let _ = send.finish();
            let _ = tokio::time::timeout(Duration::from_secs(5), conn.closed()).await;
            return Ok(());
        };
        // One use only: the words stop pointing here.
        let s = shared.clone();
        RUNTIME.spawn(async move {
            let _ = s.dht.withdraw_pickup(invite.words).await;
        });

        let id = conn.remote_id();
        let peer = Peer {
            id: id.to_string(),
            name: clean_name(&hello.sender.name),
            kind: hello.sender.kind,
            paired: false,
            local_send: false,
        };
        // Paired already, so trusted already: there is nothing to ask. It only
        // happens when it forgot us and that hasn't reached us yet, or with an
        // older version that doesn't check first; yes puts both sides level.
        let accepted = if shared.is_paired(&peer.id) {
            tracing::info!(peer = %id, "paired already; saying yes without asking");
            true
        } else {
            let request_id = uuid::Uuid::new_v4().to_string();
            let (tx, rx) = oneshot::channel();
            shared.pairing.lock().unwrap().insert(request_id.clone(), tx);
            shared.listener.pair_requested(PairRequest {
                request_id: request_id.clone(),
                peer: peer.clone(),
                via: invite_kind(hello.via),
                safety_number: safety_number(shared.endpoint.id().as_bytes(), id.as_bytes()),
            });
            let accepted = tokio::select! {
                a = tokio::time::timeout(ANSWER_TIMEOUT, rx) => matches!(a, Ok(Ok(true))),
                _ = conn.closed() => false,
            };
            shared.pairing.lock().unwrap().remove(&request_id);
            accepted
        };

        let welcome = if accepted {
            shared.trust.lock().unwrap().add(&peer.id, &peer.name, peer.kind);
            shared.forgotten.lock().unwrap().remove(&peer.id);
            shared.told.lock().unwrap().set(&peer.id, &shared.me().name);
            Welcome::Accepted { sender: shared.me() }
        } else {
            Welcome::Declined
        };
        if write_frame(&mut send, &welcome).await.is_ok() {
            let _ = send.finish();
        }
        if accepted {
            shared.listener.paired(Peer { paired: true, ..peer });
            mark_peer_paired(shared, &id.to_string());
        }
        let _ = tokio::time::timeout(Duration::from_secs(10), conn.closed()).await;
        Ok(())
    }
}

/// Updates a device already on the radar once it is paired.
fn mark_peer_paired(shared: &Shared, id: &str) {
    let Ok(eid) = id.parse::<iroh::EndpointId>() else { return };
    let updated = {
        let mut peers = shared.peers.lock().unwrap();
        peers.get_mut(&eid).map(|(p, _)| {
            p.paired = true;
            p.clone()
        })
    };
    if let Some(p) = updated {
        shared.listener.peer_found(p);
    }
}

// ---- using someone else's code ----

/// The paired device a code belongs to, if it is one: then there's no need
/// to use the code, as names keep up on their own (see `rename`). Links and
/// hd1 codes carry the device; three words are looked up first.
pub(crate) async fn known_device(shared: &Arc<Shared>, input: &str) -> Result<Option<Peer>, CoreError> {
    let code = codes::parse(input)
        .ok_or(CoreError::InvalidInput { message: "that isn't a pickup code, an invite link or an hd1 code".into() })?;
    let id = match code {
        Code::Words(words) => {
            require_remote(shared)?;
            let addr = shared.dht.lookup_pickup(words).await?.ok_or(CoreError::Refused {
                message: "no one is waiting with that code; check the words, or ask for a new one".into(),
            })?;
            addr.id
        }
        Code::Link { id, .. } => id,
        Code::Manual(m) => m.addr.id,
    };
    let key = id.to_string();
    let trust = shared.trust.lock().unwrap();
    Ok(trust.get(&key).map(|t| Peer { id: key.clone(), name: t.name.clone(), kind: t.kind, paired: true, local_send: false }))
}

pub(crate) async fn redeem(shared: &Arc<Shared>, input: &str) -> Result<Peer, CoreError> {
    let code = codes::parse(input)
        .ok_or(CoreError::InvalidInput { message: "that isn't a pickup code, an invite link or an hd1 code".into() })?;
    let (addr, token, via) = match code {
        Code::Words(words) => {
            require_remote(shared)?;
            let addr = shared.dht.lookup_pickup(words).await?.ok_or(CoreError::Refused {
                message: "no one is waiting with that code; check the words, or ask for a new one".into(),
            })?;
            shared.redeeming.lock().unwrap().insert(words, addr.id);
            (addr, codes::words_token(words), Via::Words)
        }
        Code::Link { id, token } => {
            require_remote(shared)?;
            let addr = shared.dht.lookup(id).await?.unwrap_or_else(|| EndpointAddr::new(id));
            (addr, token, Via::Link)
        }
        Code::Manual(m) => (m.addr, m.token, Via::Manual),
    };
    if addr.id == shared.endpoint.id() {
        return Err(CoreError::InvalidInput { message: "that is this device's own code".into() });
    }

    let result = async {
        let conn = dial(shared, addr).await?;
        let result = greet(shared, &conn, token, via).await;
        conn.close(CLOSE_DONE, b"done");
        result
    }
    .await;
    if let Some(Code::Words(words)) = codes::parse(input) {
        shared.redeeming.lock().unwrap().remove(&words);
    }
    result
}

/// Keeps trying for a while: with a reply code the other side opens its
/// NAT for us only once it has read our reply.
async fn dial(shared: &Shared, addr: EndpointAddr) -> Result<Connection, CoreError> {
    let until = Instant::now() + DIAL_FOR;
    loop {
        match tokio::time::timeout(DIAL_ATTEMPT, shared.endpoint.connect(addr.clone(), HELLO_ALPN)).await {
            Ok(Ok(conn)) => return Ok(conn),
            Ok(Err(e)) if Instant::now() >= until => return Err(CoreError::net(e)),
            Err(_) if Instant::now() >= until => {
                return Err(CoreError::Network { message: "couldn't reach that device".into() });
            }
            _ => tokio::time::sleep(DIAL_PAUSE).await,
        }
    }
}

async fn greet(shared: &Shared, conn: &Connection, token: Token, via: Via) -> Result<Peer, CoreError> {
    let (mut send, mut recv) = conn.open_bi().await.map_err(CoreError::net)?;
    write_frame(&mut send, &Hello { token, via, sender: shared.me() }).await.map_err(CoreError::net)?;
    let welcome: Welcome = tokio::time::timeout(ANSWER_TIMEOUT + Duration::from_secs(30), read_frame(&mut recv))
        .await
        .map_err(|_| CoreError::Refused { message: "they didn't answer in time".into() })?
        .map_err(CoreError::net)?;
    match welcome {
        Welcome::Accepted { sender } => {
            let id = conn.remote_id().to_string();
            let name = clean_name(&sender.name);
            shared.trust.lock().unwrap().add(&id, &name, sender.kind);
            shared.forgotten.lock().unwrap().remove(&id);
            shared.told.lock().unwrap().set(&id, &shared.me().name);
            let peer = Peer { id: id.clone(), name, kind: sender.kind, paired: true, local_send: false };
            shared.listener.paired(peer.clone());
            mark_peer_paired(shared, &id);
            Ok(peer)
        }
        Welcome::Declined => Err(CoreError::Refused { message: "they said no".into() }),
        Welcome::Unknown => Err(CoreError::Refused { message: "that code is used up or has expired".into() }),
    }
}

// ---- manual codes ----

pub(crate) fn reply_code(shared: &Shared, input: &str) -> Result<String, CoreError> {
    let Some(Code::Manual(m)) = codes::parse(input) else {
        return Err(CoreError::InvalidInput { message: "that isn't an hd1 code".into() });
    };
    Ok(codes::manual(&ManualCode { addr: shared.endpoint.addr(), token: m.token }))
}

pub(crate) fn accept_reply(shared: &Arc<Shared>, input: &str) -> Result<(), CoreError> {
    let Some(Code::Manual(m)) = codes::parse(input) else {
        return Err(CoreError::InvalidInput { message: "that isn't an hd1 reply code".into() });
    };
    let ours = shared.invites.lock().unwrap().iter().any(|i| i.token == m.token && i.expires > Instant::now());
    if !ours {
        return Err(CoreError::Refused { message: "that reply doesn't belong to one of your codes".into() });
    }
    // Reaching out opens our NAT for their connection; theirs does the rest.
    let shared = shared.clone();
    RUNTIME.spawn(async move {
        if let Ok(conn) = dial(&shared, m.addr).await {
            conn.close(CLOSE_DONE, b"hole punched");
        }
    });
    Ok(())
}

#[cfg(test)]
mod tests {
    use crate::{codes, unpair::tests::node};

    #[tokio::test]
    async fn a_paired_devices_link_is_known_before_use() {
        let tmp = tempfile::tempdir().unwrap();
        let (a, _) = node(tmp.path(), "a").await;
        let (b, _) = node(tmp.path(), "b").await;
        let link = codes::link(b.id().parse().unwrap(), &codes::random_token());

        assert!(a.paired_device_for_code(link.clone()).await.unwrap().is_none());
        a.trust_for_test(&b.id());
        let known = a.paired_device_for_code(link).await.unwrap().expect("paired");
        assert_eq!(known.id, b.id());
        assert!(known.paired);
        assert!(a.paired_device_for_code("not a code".into()).await.is_err());
    }
}
