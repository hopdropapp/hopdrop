//! Codes that let someone far away reach this device: three pickup words
//! (looked up on the DHT), an invite link and the manual "hd1:" codes.

use data_encoding::{BASE32_NOPAD, BASE64URL_NOPAD};
use iroh::{EndpointAddr, EndpointId};
use serde::{Deserialize, Serialize};

/// One word per byte, so three words are 24 bits. Short-lived and only
/// good for one pairing that both people confirm, which is plenty.
const WORDS: [&str; 256] = [
    "acorn",
    "amber",
    "anchor",
    "apple",
    "arrow",
    "aspen",
    "atlas",
    "autumn",
    "badge",
    "bamboo",
    "banjo",
    "basil",
    "beacon",
    "berry",
    "birch",
    "biscuit",
    "blossom",
    "bonfire",
    "breeze",
    "brook",
    "bubble",
    "cabin",
    "cactus",
    "camel",
    "candle",
    "canyon",
    "captain",
    "caramel",
    "castle",
    "cedar",
    "cello",
    "cherry",
    "chess",
    "cider",
    "cinder",
    "citrus",
    "clover",
    "cobalt",
    "comet",
    "copper",
    "coral",
    "cotton",
    "cougar",
    "crane",
    "crater",
    "cricket",
    "crystal",
    "cypress",
    "daisy",
    "dawn",
    "delta",
    "denim",
    "desert",
    "dingo",
    "dolphin",
    "dragon",
    "drum",
    "dune",
    "eagle",
    "echo",
    "ember",
    "emerald",
    "falcon",
    "feather",
    "fern",
    "fiddle",
    "fig",
    "flame",
    "flint",
    "forest",
    "fossil",
    "fox",
    "frost",
    "galaxy",
    "garden",
    "garnet",
    "gecko",
    "ginger",
    "glacier",
    "globe",
    "goose",
    "granite",
    "grape",
    "gravel",
    "harbor",
    "hazel",
    "heron",
    "hickory",
    "honey",
    "horizon",
    "husky",
    "iceberg",
    "indigo",
    "iris",
    "island",
    "ivory",
    "jade",
    "jasmine",
    "jelly",
    "jungle",
    "juniper",
    "kayak",
    "kettle",
    "kiwi",
    "koala",
    "lagoon",
    "lantern",
    "lark",
    "lava",
    "lemon",
    "lilac",
    "lily",
    "linen",
    "lizard",
    "llama",
    "lotus",
    "lunar",
    "magnet",
    "mango",
    "maple",
    "marble",
    "marsh",
    "meadow",
    "melon",
    "mint",
    "mirror",
    "moose",
    "mosaic",
    "moss",
    "nectar",
    "needle",
    "nickel",
    "nova",
    "nutmeg",
    "oak",
    "oasis",
    "ocean",
    "olive",
    "onyx",
    "opal",
    "orbit",
    "orchid",
    "otter",
    "owl",
    "paddle",
    "panda",
    "papaya",
    "parrot",
    "peach",
    "pearl",
    "pebble",
    "pepper",
    "pigeon",
    "pilot",
    "pine",
    "planet",
    "plum",
    "polar",
    "pond",
    "poppy",
    "prairie",
    "prism",
    "puffin",
    "pumpkin",
    "quartz",
    "quill",
    "rabbit",
    "radar",
    "raven",
    "reef",
    "ribbon",
    "river",
    "robin",
    "rocket",
    "ruby",
    "saddle",
    "saffron",
    "salmon",
    "sapphire",
    "satin",
    "scarlet",
    "sequoia",
    "shadow",
    "shell",
    "sierra",
    "silver",
    "sky",
    "slate",
    "sparrow",
    "spruce",
    "squid",
    "star",
    "stone",
    "storm",
    "summit",
    "sunset",
    "swan",
    "tango",
    "thistle",
    "thunder",
    "tiger",
    "timber",
    "topaz",
    "torch",
    "tulip",
    "tundra",
    "turtle",
    "twig",
    "umber",
    "valley",
    "velvet",
    "violet",
    "volcano",
    "walnut",
    "walrus",
    "wave",
    "willow",
    "window",
    "winter",
    "wolf",
    "wren",
    "yarrow",
    "zebra",
    "zephyr",
    "zinc",
    "anvil",
    "bison",
    "bobcat",
    "cobra",
    "condor",
    "coyote",
    "ferret",
    "gopher",
    "hamster",
    "ibis",
    "jaguar",
    "kestrel",
    "lemur",
    "lynx",
    "magpie",
    "marten",
    "mole",
    "newt",
    "ocelot",
    "osprey",
    "panther",
    "pelican",
    "quail",
    "raccoon",
    "salamander",
    "seal",
    "skunk",
    "stork",
    "toucan",
    "viper",
    "weasel",
];

const LINK_HOST: &str = "hopdropapp.github.io/t#";
pub const LINK_PREFIX: &str = "https://hopdropapp.github.io/t#";
const APP_LINK_PREFIX: &str = "hopdrop://t/";
const MANUAL_PREFIX: &str = "hd1:";

/// Proves the person who connects got the code from us.
pub type Token = [u8; 16];
pub type Words = [u8; 3];

#[derive(Debug, Clone)]
pub enum Code {
    Words(Words),
    Link { id: EndpointId, token: Token },
    Manual(ManualCode),
}

/// What an "hd1:" code carries: where to reach a device, and the token of
/// the invite it belongs to. Reply codes use the same shape.
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ManualCode {
    pub addr: EndpointAddr,
    pub token: Token,
}

pub fn random_words() -> Words {
    rand::random()
}

pub fn random_token() -> Token {
    rand::random()
}

pub fn words_text(w: Words) -> String {
    w.iter().map(|b| WORDS[*b as usize]).collect::<Vec<_>>().join(" ")
}

pub fn link(id: EndpointId, token: &Token) -> String {
    let mut bytes = id.as_bytes().to_vec();
    bytes.extend_from_slice(token);
    format!("{LINK_PREFIX}{}", BASE32_NOPAD.encode(&bytes).to_lowercase())
}

pub fn manual(code: &ManualCode) -> String {
    let bytes = postcard::to_stdvec(code).expect("a manual code encodes");
    format!("{MANUAL_PREFIX}{}", BASE64URL_NOPAD.encode(&bytes))
}

fn starts_with_ignoring_case(s: &str, prefix: &str) -> bool {
    s.get(..prefix.len()).is_some_and(|p| p.eq_ignore_ascii_case(prefix))
}

/// Reads words, a link (web or app) or an "hd1:" code.
pub fn parse(input: &str) -> Option<Code> {
    let s = input.trim();
    if starts_with_ignoring_case(s, MANUAL_PREFIX) {
        let bytes = BASE64URL_NOPAD.decode(s[MANUAL_PREFIX.len()..].trim().as_bytes()).ok()?;
        return postcard::from_bytes(&bytes).ok().map(Code::Manual);
    }
    let fragment = if let Some(i) = s.find(LINK_HOST) {
        Some(&s[i + LINK_HOST.len()..])
    } else if starts_with_ignoring_case(s, APP_LINK_PREFIX) {
        Some(&s[APP_LINK_PREFIX.len()..])
    } else {
        None
    };
    if let Some(f) = fragment {
        let bytes = BASE32_NOPAD.decode(f.trim().to_uppercase().as_bytes()).ok()?;
        if bytes.len() != 48 {
            return None;
        }
        let id = EndpointId::from_bytes(bytes[..32].try_into().ok()?).ok()?;
        let token: Token = bytes[32..].try_into().ok()?;
        return Some(Code::Link { id, token });
    }
    let lower = s.to_lowercase();
    let parts: Vec<&str> =
        lower.split(|c: char| c.is_whitespace() || "-·.,".contains(c)).filter(|p| !p.is_empty()).collect();
    if parts.len() != 3 {
        return None;
    }
    let mut w = [0u8; 3];
    for (i, p) in parts.iter().enumerate() {
        w[i] = WORDS.iter().position(|x| x == p)? as u8;
    }
    Some(Code::Words(w))
}

fn derive(context: &str, words: Words) -> [u8; 32] {
    blake3::derive_key(context, &words)
}

/// The key the pickup record is signed with; anyone with the words has it.
pub fn pickup_signer(words: Words) -> mainline::SigningKey {
    mainline::SigningKey::from_bytes(&derive("hopdrop pickup signer v1", words))
}

pub fn pickup_seal_key(words: Words) -> [u8; 32] {
    derive("hopdrop pickup seal v1", words)
}

pub fn words_token(words: Words) -> Token {
    derive("hopdrop pickup token v1", words)[..16].try_into().unwrap()
}

/// Encrypt-then-MAC with BLAKE3: a keyed XOF as the stream, a keyed hash
/// over nonce and ciphertext as the tag. Layout: nonce(16) | data | tag(32).
pub fn seal(key: &[u8; 32], plain: &[u8]) -> Vec<u8> {
    let nonce: [u8; 16] = rand::random();
    let mut out = Vec::with_capacity(16 + plain.len() + 32);
    out.extend_from_slice(&nonce);
    out.extend_from_slice(plain);
    xor_stream(key, &nonce, &mut out[16..]);
    let tag = mac(key, &out);
    out.extend_from_slice(tag.as_bytes());
    out
}

pub fn open(key: &[u8; 32], sealed: &[u8]) -> Option<Vec<u8>> {
    if sealed.len() < 48 {
        return None;
    }
    let (body, tag) = sealed.split_at(sealed.len() - 32);
    let tag = blake3::Hash::from_bytes(tag.try_into().ok()?);
    // `Hash` compares in constant time.
    if mac(key, body) != tag {
        return None;
    }
    let (nonce, data) = body.split_at(16);
    let mut plain = data.to_vec();
    xor_stream(key, nonce.try_into().ok()?, &mut plain);
    Some(plain)
}

fn xor_stream(key: &[u8; 32], nonce: &[u8; 16], data: &mut [u8]) {
    let mut h = blake3::Hasher::new_keyed(key);
    h.update(b"stream");
    h.update(nonce);
    let mut ks = vec![0u8; data.len()];
    h.finalize_xof().fill(&mut ks);
    data.iter_mut().zip(ks).for_each(|(d, k)| *d ^= k);
}

fn mac(key: &[u8; 32], data: &[u8]) -> blake3::Hash {
    let mac_key = blake3::derive_key("hopdrop seal mac v1", key);
    blake3::keyed_hash(&mac_key, data)
}
