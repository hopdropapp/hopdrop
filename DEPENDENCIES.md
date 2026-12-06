# Dependencies

Hopdrop stays on the newest versions of what it builds on. When you touch a
dependency, or update them all, follow these rules.

## The rules

- **Newest stable release.** Libraries, packages, tools and CI actions move to
  their newest stable version, major versions included. Fix what a major
  version breaks rather than staying behind.
- **Newest LTS for platforms that have one.** Where a runtime or platform has
  long-term-support releases, use the newest LTS, not the newest release.
  Today that's .NET: Hopdrop is on .NET 10 (LTS) and stays there through
  .NET 11 (short-term), moving to .NET 12 when it ships as the next LTS.
- **No previews.** Betas, release candidates and previews wait for their
  stable release.
- **When the newest can't be used, take the newest that works and write down
  why** (below), so the next update checks whether it still holds.

## What that means for each kind

| Kind | Where | Update with |
| --- | --- | --- |
| Rust crates | `Cargo.toml` of each crate, `Cargo.lock` | Newest version of each crate on crates.io in `Cargo.toml`, then `cargo update` |
| Rust toolchain | CI uses `stable`; locally `rustup update stable` | |
| Swift packages | `apple/Hopdrop.xcodeproj` (Sparkle), `Package.resolved` | Newest release; Xcode resolves within the major version set in the project |
| Xcode | CI: `setup-xcode` with `latest-stable` | |
| .NET | `TargetFramework` in `windows/Hopdrop/Hopdrop.csproj`, `dotnet-version` in `release-windows.yml` | Newest LTS |
| NuGet packages | `windows/Hopdrop/Hopdrop.csproj` | Newest stable on nuget.org |
| dmgbuild (lays out the macOS disk image) | `DMGBUILD_VERSION` in `scripts/make-dmg.sh` | Newest stable on PyPI |
| Python (for dmgbuild) | CI: `setup-python` with `3.x` | |
| Inno Setup | `INNO_TAG` / `INNO_SETUP` in `release-windows.yml` | Newest stable release of jrsoftware/issrc (not the `-preview` ones) |
| GitHub Actions | `.github/workflows/*.yml` | Newest major (`@v7`) of each action |

After updating: build the core and run its tests (`cargo test -p hopdrop-core`),
build the macOS app, and release as usual ([RELEASING.md](RELEASING.md)); the
release builds Windows.

## Held back for now

| What | Held at | Newest | Why |
| --- | --- | --- | --- |
| .NET | 10 (LTS) | 11 | 11 is short-term support; the next LTS is 12. |
| Windows SDK target (`TargetFramework`) | 10.0.26100 | 10.0.28000 | The .NET SDK doesn't accept 10.0.28000 as a target platform version yet (NETSDK1140). `Microsoft.Windows.SDK.BuildTools` is on the newest. |
| `matchit` (Rust, through axum) | 0.8.4 | 0.8.6 | axum pins it exactly. |
| `generic-array` (Rust, through the crypto crates) | 0.14.7 | 0.14.9 | Pinned upstream. |

## Patched

| What | Patched copy of | Why |
| --- | --- | --- |
| `iroh-mdns-address-lookup` | 0.6.1, in `vendor/` | Upstream can't send mDNS on chosen interfaces, so a VPN or TUN on the default route hides devices nearby. When updating iroh, check upstream for the option and drop the copy if it's there ([HOPDROP.md](vendor/iroh-mdns-address-lookup/HOPDROP.md)); otherwise re-apply the change to the new version. |
