# Hopdrop for Windows

WinUI 3 on .NET 11, following the Windows artboard of the design canvas
(“Windows (WinUI 3) 可交互原型”).

## Run

```powershell
scripts/build-core-windows.ps1 -Debug   # builds the Rust core into windows/Hopdrop/Native/x64
dotnet run --project windows/Hopdrop -p:Platform=x64
```

The app runs the real core. Settings › About › Developer › **Design demo**
switches to the design canvas's scenario (made-up devices and transfers) for
working on the UI.

To try transfers on one PC, start a second, separate device beside it:

```powershell
$env:HOPDROP_PROFILE = "b"; dotnet run --project windows/Hopdrop -p:Platform=x64
```

Each profile has its own identity, settings and history in
`%LOCALAPPDATA%\Hopdrop` (or `Hopdrop-b`), and its own single-instance lock.
Problems are logged to `hopdrop.log` in that folder.

## Windows integration

- **Send with Hopdrop** on files and folders in File Explorer (Settings ›
  General; on Windows 11 under "Show more options"). Each selected item starts
  `Hopdrop.exe --send <path>`, which hands it to the running Hopdrop.
- **hopdrop:// links** (invite links) open Receive with the link filled in and
  connect.
- **Start with Windows** writes `HKCU\…\Run` only when switched on, and starts
  with `--background` into the tray.
- Closing the window keeps Hopdrop in the tray; right-click for Quick drop.
- Paired devices are accepted without asking while "Auto-accept my devices" is
  on (the core always asks the app; the app answers).

## Release

Windows has its own version and its own tags, apart from the other platforms:

1. Add a `## <version>` section to [CHANGELOG.md](CHANGELOG.md): what changed, briefly.
2. Run, on an up-to-date main:

   ```powershell
   scripts/release-windows.ps1 0.1.2
   ```

   It commits the changelog as `chore(release): windows-v0.1.2`, tags that commit
   `windows-v0.1.2` and pushes both.

   If the release fails, commit the fix and run the same command again: the
   same version is built again, never the next one. See
   [RELEASING.md](../RELEASING.md) for the rules every platform follows.

[release-windows.yml](../.github/workflows/release-windows.yml) then tests the
core, builds x64 and ARM64, makes an installer for each and publishes a
release titled `windows-v0.1.1` with that changelog section as its notes and the
installers' SHA256SUMS.txt beside them. It refuses tags that
aren't on main or go backwards; `windows-v0.2.0-beta.1` becomes a pre-release.
"Run workflow" on the Actions page builds the installers without releasing;
it's for working on the workflow, not a step before a release.

The version comes from the tag (`VersionPrefix`/`VersionSuffix`); the one in
Hopdrop.csproj is only for local builds.

The installer ([installer/Hopdrop.iss](installer/Hopdrop.iss), Inno Setup 7)
installs for all users and adds an inbound Windows Firewall rule for
Hopdrop.exe, since networks are often "Public" and LocalSend apps and other
devices otherwise can't reach this PC; uninstalling removes it, along with
what Hopdrop registered for the user. Signing is optional: set the
`WINDOWS_CERTIFICATE` (base64 .pfx) and `WINDOWS_CERTIFICATE_PASSWORD` secrets.
Unsigned installers work, but SmartScreen warns before running them.

## Layout

- `ffi/` — `hopdrop_ffi.dll`: a C ABI over `hopdrop-core`, JSON in and out.
  UniFFI has no maintained C# generator for UniFFI 0.33, and the core uses async
  calls and a foreign callback trait, so four plain C functions stand in.
- `Hopdrop/Core` — P/Invoke and the typed wrapper (`CoreNode`).
- `Hopdrop/Model` — `AppModel` (live core state) and `Store`, a port of the macOS
  store: the same demo scenario, live mirroring, pairing and Ctrl+K commands.
- `Hopdrop/Theming` — the six styles, copied as CSS strings from the design and
  parsed, including the Glass material.
- `Hopdrop/UI` — the orbit, lane cards, dock, settings, tray, Quick drop,
  notifications and sounds. Views are built in code and redraw on `Store.Changed`;
  a `Region` only rebuilds when what it shows changes.

## Languages

English, 简体中文, 繁體中文, Español, Français, Deutsch, 日本語 and Português (Brasil),
picked in Settings › General or taken from Windows; switching restarts the app, as on macOS.

- Text goes through `L.T("…")` and `L.F("%@ … %lld", …)` (`Model/Loc.cs`). The key is the
  English text in the String Catalog's format; the first number picks singular or plural.
- Translations come from the macOS catalog, `apple/Hopdrop/Localizable.xcstrings`, embedded
  as is, so both apps say the same thing. Apple's words in it become Windows' at load time
  (点按 → 点击, Réglages → Paramètres, ⌘K → Ctrl+K).
- What only Windows says (this PC, File Explorer, the tray, Quit) is in
  `Hopdrop/Strings/Windows.xcstrings`, same format, and wins over the shared catalog.

## Sounds

Synthesized at run time (`UI/Sound.cs`), no audio files. Each style has its own
voice; the motifs are shared:

| Cue | When | Motif |
| --- | --- | --- |
| Send | the pocket goes to someone | root → fifth, a hop up |
| Accept | you accept something incoming | fourth below → root |
| Landed | a transfer you sent finished | rising arpeggio to the octave, rings out |
| Received | a transfer to you finished | the same arpeggio coming down, with the octave |
| Knock | someone wants to send to you | two-tone doorbell |
| Paired | a device joined your orbit | root, fifth, octave, a high sparkle |
| Declined | declined, failed, a bad code | low, soft falling third |
| Click · Pocket · Flip · Copy · New look | key clicks, the pocket filling, settings, copying, a style change | tick, plop, swish, tiny tick, airy sweep |

Settings › General › Sound: Off, Key moments (default: transfers, knocks,
pairing, failures) or Everything; volume; a preview of each cue.
