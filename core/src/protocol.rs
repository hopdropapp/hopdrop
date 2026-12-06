//! The Hopdrop transfer protocol, independent of the transport underneath.
//!
//! A transfer runs over one bidirectional stream:
//!
//! 1. sender → receiver: [`Offer`] (who is sending, the files, the texts)
//! 2. receiver → sender: [`Answer`]
//! 3. if accepted, sender → receiver: the bytes of every file, in offer order
//! 4. receiver → sender: [`Received`] once everything is on disk
//!
//! Frames are a 4-byte big-endian length followed by a postcard-encoded value.

use serde::{Deserialize, Serialize, de::DeserializeOwned};
use tokio::io::{AsyncRead, AsyncReadExt, AsyncWrite, AsyncWriteExt};

use crate::model::DeviceKind;

/// ALPN of version 1 of the protocol.
pub const ALPN: &[u8] = b"hopdrop/1";
/// ALPN of the introduction: someone with one of our codes asks to pair.
/// One stream: [`Hello`] from them, [`Welcome`] back once the person here
/// has answered.
pub const HELLO_ALPN: &[u8] = b"hopdrop/hello/1";
/// ALPN of a farewell: a device that forgot this one says so (see `unpair`).
pub const UNPAIR_ALPN: &[u8] = b"hopdrop/unpair/1";
/// ALPN of a name change: a paired device says what it is called now (see `rename`).
pub const NAME_ALPN: &[u8] = b"hopdrop/name/1";

/// Largest frame we accept, to bound memory use.
pub const MAX_FRAME: usize = 8 * 1024 * 1024;
/// Largest single text item.
pub const MAX_TEXT: usize = 1024 * 1024;
/// Most files in one offer.
pub const MAX_FILES: usize = 100_000;

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct Sender {
    pub name: String,
    pub kind: DeviceKind,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct WireFile {
    /// Relative path with "/" separators.
    pub path: String,
    pub size: u64,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct Offer {
    pub sender: Sender,
    pub files: Vec<WireFile>,
    pub texts: Vec<String>,
}

impl Offer {
    pub fn total_bytes(&self) -> u64 {
        self.files.iter().map(|f| f.size).sum()
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum Answer {
    Accept,
    Decline,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub struct Received;

/// How the person who connects got our code.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum Via {
    Words,
    Link,
    Manual,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct Hello {
    /// From the code; proves they got it from us.
    pub token: [u8; 16],
    pub via: Via,
    pub sender: Sender,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub enum Welcome {
    Accepted {
        sender: Sender,
    },
    Declined,
    /// No such code, or it expired or was used.
    Unknown,
}

#[derive(Debug, thiserror::Error)]
pub enum FrameError {
    #[error(transparent)]
    Io(#[from] std::io::Error),
    #[error("frame of {0} bytes is too large")]
    TooLarge(usize),
    #[error("malformed frame: {0}")]
    Malformed(#[from] postcard::Error),
}

pub async fn write_frame<W, T>(w: &mut W, value: &T) -> Result<(), FrameError>
where
    W: AsyncWrite + Unpin,
    T: Serialize,
{
    let bytes = postcard::to_stdvec(value)?;
    if bytes.len() > MAX_FRAME {
        return Err(FrameError::TooLarge(bytes.len()));
    }
    w.write_all(&(bytes.len() as u32).to_be_bytes()).await?;
    w.write_all(&bytes).await?;
    Ok(())
}

pub async fn read_frame<R, T>(r: &mut R) -> Result<T, FrameError>
where
    R: AsyncRead + Unpin,
    T: DeserializeOwned,
{
    let mut len = [0u8; 4];
    r.read_exact(&mut len).await?;
    let len = u32::from_be_bytes(len) as usize;
    if len > MAX_FRAME {
        return Err(FrameError::TooLarge(len));
    }
    let mut buf = vec![0u8; len];
    r.read_exact(&mut buf).await?;
    Ok(postcard::from_bytes(&buf)?)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[tokio::test]
    async fn frames_round_trip() {
        let offer = Offer {
            sender: Sender { name: "Studio".into(), kind: DeviceKind::Mac },
            files: vec![WireFile { path: "a/b.txt".into(), size: 3 }],
            texts: vec!["hi".into()],
        };
        let (mut a, mut b) = tokio::io::duplex(1024);
        write_frame(&mut a, &offer).await.unwrap();
        write_frame(&mut a, &Answer::Accept).await.unwrap();
        let got: Offer = read_frame(&mut b).await.unwrap();
        let answer: Answer = read_frame(&mut b).await.unwrap();
        assert_eq!(got, offer);
        assert_eq!(answer, Answer::Accept);
        assert_eq!(got.total_bytes(), 3);
    }

    #[tokio::test]
    async fn oversized_frames_are_refused() {
        let (mut a, mut b) = tokio::io::duplex(16);
        a.write_all(&(u32::MAX).to_be_bytes()).await.unwrap();
        let got: Result<Answer, _> = read_frame(&mut b).await;
        assert!(matches!(got, Err(FrameError::TooLarge(_))));
    }
}
