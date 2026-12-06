# Hopdrop

Send files and text to anyone, on the same Wi‑Fi or across the internet. No account, and no server to run.

<a href="https://github.com/sponsors/0xnoahzhu"><img src=".github/assets/sponsor-button.svg" alt="Sponsor Hopdrop" height="32"></a>

Website: https://hopdropapp.github.io

## Download

Get Hopdrop from the [website's download section](https://hopdropapp.github.io/#download),
which always offers each platform's newest release, or pick one from
[all releases](https://github.com/hopdropapp/hopdrop/releases).

| Platform | Requires | Install |
| --- | --- | --- |
| macOS | macOS 26 or later | Open the disk image and drag Hopdrop to Applications |
| Windows | Windows 10 (2004) or later, x64 or Arm64 | Run the installer for your PC |

Both apps update themselves: Settings › About › Check for updates.

Each platform has its own version and changelog:
[macOS](apple/CHANGELOG.md), [Windows](windows/CHANGELOG.md).

## What it does

- **Nearby:** devices on the same network show up around you on their own.
  Click one to send.
- **Far away:** share three pickup words, an invite link or a QR code, or a
  manual code when nothing else gets through. Works through NAT, including
  double NAT.
- **Files and text:** what you send waits in your pocket. Send it to one
  device or several, keep earlier batches on the shelf, paste from the
  clipboard, or type a note.
- **Pairing:** pair with devices you use often, and transfers from them can be
  accepted without asking.
- **From other apps:** Hopdrop in the macOS Share menu (switch it on in
  System Settings), and Send with Hopdrop in File Explorer on Windows.
- **LocalSend compatible:** sends to and receives from LocalSend devices on the
  same network.
- **History:** everything sent and received, with the files where they were saved.
- In English, 简体中文, 繁體中文, Español, Français, Deutsch, 日本語 and
  Português (Brasil).

## How it connects, without servers

Hopdrop never depends on a server of its own.

- Devices on the local network find each other with mDNS.
- Pickup words are looked up on the public Mainline DHT (the BitTorrent DHT),
  encrypted with the words themselves.
- n0's free public relays help two devices behind NATs learn their addresses
  and connect directly. You can use relays of your own instead.
- If no direct path can be made, the data can go through a relay. This can be
  turned off.
- Transfers are end-to-end encrypted, relayed ones too.

## Platforms

| Platform | UI | Status |
| --- | --- | --- |
| macOS | SwiftUI | Released |
| Windows | WinUI 3 (.NET 10) | Released |
| iOS / iPadOS | Swift | Planned |
| Android | Kotlin | Planned |
| Linux | | Later |

A shared Rust core, built on [iroh](https://github.com/n0-computer/iroh),
handles discovery, networking and transfers. The macOS app calls it through
UniFFI bindings, the Windows app through a C ABI.

## Building

| Folder | What's there |
| --- | --- |
| [`core/`](core) | The Rust core |
| [`apple/`](apple) | The macOS app: [how to build, release and test updates](apple/README.md) |
| [`windows/`](windows) | The Windows app: [how to build and release](windows/README.md) |
| [`scripts/`](scripts) | Core builds and release scripts |

[RELEASING.md](RELEASING.md) has the rules every release follows, and
[DEPENDENCIES.md](DEPENDENCIES.md) how dependencies stay current.

## Support

<a href="https://github.com/sponsors/0xnoahzhu">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/assets/sponsor-banner-dark.svg">
    <img src=".github/assets/sponsor-banner-light.svg" width="720" alt="Keep Hopdrop free: no ads, no account, no server of ours. Sponsor its development on GitHub.">
  </picture>
</a>

## License

Licensed under either of

- Apache License, Version 2.0 ([LICENSE-APACHE](LICENSE-APACHE))
- MIT license ([LICENSE-MIT](LICENSE-MIT))

at your option.

Unless you explicitly state otherwise, any contribution intentionally submitted for inclusion in Hopdrop by you, as defined in the Apache-2.0 license, shall be dual licensed as above, without any additional terms or conditions.
