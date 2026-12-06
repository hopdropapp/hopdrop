# Hopdrop for macOS

SwiftUI, macOS 26 or later, sandboxed.

## Run

Open `Hopdrop.xcodeproj` and run the Hopdrop scheme; a build phase builds the
Rust core. After changing the core's interface, regenerate the Swift bindings
with `scripts/build-core-apple.sh`.

## Release

macOS has its own version and its own tags (`macos-v*`), apart from the other
platforms.

1. Add a `## <version>` section to [CHANGELOG.md](CHANGELOG.md): what changed, briefly.
2. Run, on an up-to-date main:

   ```bash
   scripts/release-macos.sh 0.1.2
   ```

   It commits the changelog as `chore(release): macos-v0.1.2`, tags that commit
   `macos-v0.1.2` and pushes both. It refuses to run without the changelog
   section, off main, or with other uncommitted changes.

   If the release fails, commit the fix and run the same command again: the
   same version is built again, never the next one. See
   [RELEASING.md](../RELEASING.md) for the rules every platform follows.

[release-macos.yml](../.github/workflows/release-macos.yml) then:

1. checks the tag is on main and newer than the last `macos-v*` tag;
2. builds a universal app with the version from the tag and the run number as
   the build number (`CFBundleVersion`, which only goes up);
3. signs it with Developer ID, notarizes and staples it;
4. packs it twice: `Hopdrop-0.1.2-macos.dmg`, the disk image people download
   (Hopdrop beside a link to Applications, laid out by
   [scripts/make-dmg.sh](../scripts/make-dmg.sh) on the background in
   [Support/DiskImage](Support/DiskImage); signed, notarized and stapled too),
   and `Hopdrop-0.1.2-macos.zip`, which the app updates from, signed for Sparkle;
5. publishes a release titled `macos-v0.1.2` with both, that changelog section
   as its notes, and SHA256SUMS.txt;
6. adds the release to [appcast.xml](appcast.xml) and commits that to main as
   `chore(release): add macos-v0.1.2 to the macOS update feed`.

`macos-v0.2.0-beta.1` becomes a pre-release and stays out of the update feed.
"Run workflow" on the Actions page builds, signs and notarizes without
releasing anything; it's for working on the workflow, not a step before a
release.

The version in the Xcode project is only for local builds.

### One-time setup

The workflow needs these repository secrets:

| Secret | What |
| --- | --- |
| `MACOS_CERTIFICATE` | The "Developer ID Application" certificate with its private key, as a base64 .p12 |
| `MACOS_CERTIFICATE_PASSWORD` | The .p12's password |
| `APPLE_API_KEY` | An App Store Connect API key (Developer access), the .p8 file's contents, for notarizing |
| `APPLE_API_KEY_ID` | That key's ID |
| `APPLE_API_ISSUER_ID` | The issuer ID shown above the keys in App Store Connect |
| `SPARKLE_PRIVATE_KEY` | The private EdDSA key that signs updates |

The Sparkle key pair lives in the maintainer's login keychain under the account
`hopdrop`. `generate_keys` comes with the Sparkle package, in
`SourcePackages/artifacts/sparkle/Sparkle/bin/` of the build's derived data:

```bash
generate_keys --account hopdrop               # prints the public key
generate_keys --account hopdrop -x key.txt    # exports the private key for the secret
```

The public key is the `SPARKLE_PUBLIC_ED_KEY` build setting. Changing the pair
cuts off every installed copy from updates, so keep the private key backed up.

The workflow pushes the feed to main with the workflow's token, so main must
let GitHub Actions push.

## Updates

The app updates itself with [Sparkle](https://sparkle-project.org) 2. It reads
`appcast.xml` from main through raw.githubusercontent.com; nothing else is
hosted.

- `Model/Updates.swift` is Sparkle's user driver, so the app shows no Sparkle
  windows: Settings › About shows the state and its button, Hopdrop › Check for
  Updates… opens it, and background news arrives as a toast.
- With "Check for updates automatically" on (the default), it checks every six
  hours, downloads in the background and installs when you quit.
- The sandboxed app can't replace itself; Sparkle's installer XPC service does
  it, through the `-spks` and `-spki` mach-lookup exceptions in
  `Support/Hopdrop.entitlements`.
- Every update must carry an EdDSA signature that matches `SUPublicEDKey`;
  with no key set, updates stay off.
- A copy that isn't in /Applications or ~/Applications doesn't check in the
  background, and its Update button opens the release page instead.

To try an update locally, build two versions with a throwaway key and serve a
feed from a folder:

```bash
xcodebuild -project Hopdrop.xcodeproj -scheme Hopdrop -configuration Release \
  MARKETING_VERSION=0.1.0 CURRENT_PROJECT_VERSION=1 \
  SPARKLE_FEED_URL=http://127.0.0.1:8765/appcast.xml SPARKLE_PUBLIC_ED_KEY=<test public key> build
python3 -m http.server 8765 --bind 127.0.0.1   # in the folder with appcast.xml and the zip
```

Copy that build to ~/Applications, and remove it when you're done: it shares
its settings with the real app.
