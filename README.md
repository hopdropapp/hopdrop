# Hopdrop

Send files and text to anyone, on the same Wi‑Fi or across the internet. No account, and no server to run.

Website: https://hopdropapp.github.io

> Early days. There is nothing to install yet.

## What it does

- **Nearby:** devices on the same network show up on their own.
- **Far away:** share a three-word code, a link or a QR code. Works through NAT, including double NAT.
- **Files and text:** send a batch to one person or several, paste from the clipboard, or type a note.
- **LocalSend compatible:** can talk to LocalSend devices on the same network.

## How it connects, without servers

Hopdrop never depends on a server of its own.

- Discovery on the local network uses mDNS.
- Finding someone far away uses the public Mainline DHT (the BitTorrent DHT).
- NAT traversal uses public STUN and QUIC hole punching.
- If a direct path can't be made, Hopdrop can fall back to n0's free public relays. This can be turned off.
- Transfers are end-to-end encrypted.

## Platforms

| Platform | UI | Status |
| --- | --- | --- |
| macOS | Swift | In design |
| iOS / iPadOS | Swift | Planned |
| Android | Kotlin | Planned |
| Windows | WinUI 3 (.NET) | In design |
| Linux | | Later |

A shared Rust core, built on [iroh](https://github.com/n0-computer/iroh), handles networking and transfers. Each app calls it through UniFFI bindings.

## Support

If Hopdrop is useful to you, you can [sponsor its development](https://github.com/sponsors/0xnoahzhu).

## License

Licensed under either of

- Apache License, Version 2.0 ([LICENSE-APACHE](LICENSE-APACHE))
- MIT license ([LICENSE-MIT](LICENSE-MIT))

at your option.

Unless you explicitly state otherwise, any contribution intentionally submitted for inclusion in Hopdrop by you, as defined in the Apache-2.0 license, shall be dual licensed as above, without any additional terms or conditions.
