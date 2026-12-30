<p align="center">
  <img src="docs/logo.png" width="128" alt="Trickster logo">
</p>

<h1 align="center">Trickster</h1>

<p align="center">
  <a href="README.md">Русский</a> · <b>English</b>
</p>

<p align="center">
  <a href="https://github.com/Normaldiff1/trickster/releases/latest"><img src="https://img.shields.io/github/v/release/Normaldiff1/trickster?style=flat-square" alt="Latest release"></a>
  <a href="https://github.com/Normaldiff1/trickster/releases"><img src="https://img.shields.io/github/downloads/Normaldiff1/trickster/total?style=flat-square" alt="Downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Normaldiff1/trickster?style=flat-square" alt="MIT license"></a>
  <a href="https://github.com/Normaldiff1/trickster"><img src="https://img.shields.io/github/languages/code-size/Normaldiff1/trickster?style=flat-square" alt="Code size"></a>
</p>

**Trickster** is a small Windows control panel for the built-in "Trickster" network engine: a single executable, a dark Russian-language interface and no installer.

Everything runs locally on your PC. It is not a VPN, does not encrypt traffic, does not hide your IP address, does not collect statistics and does not transmit your data: the only network requests are update checks, list downloads, DNS queries to public services, node availability checks (TLS probes) and a provider probe. The engine lives inside the same `.exe`, and target lists, techniques and options can be edited right in the window.

The official source of builds is this repository and its [Releases](https://github.com/Normaldiff1/trickster/releases) section. Files from elsewhere may differ — verify the SHA-256.

---

### Features

- **One file.** `Trickster.exe` (about 1 MB) bundles the UI, engine, target lists, packet templates and WinDivert. No installation required.
- **Stream.** A live feed of connections on the start page: which host the engine is working with, the selected technique, any failure and what it switched to, response latency and speed, plus the engine power button and overall counters. Click a row (or use ↑/↓ and Enter from the keyboard) to open that technique's card in "Tricks".
- **Trickster engine.** Own TCP/UDP processing techniques, per-SNI auto-selection, per-network learning, custom domains, imitation options, RST suppression, MD5 signature and TTL tuning.
- **Transparent local relay.** DNS queries and TCP 443 to sites from the lists go through Trickster on this PC: for targets DNS answers `127.0.0.1`, outgoing TCP 443 is redirected to the local relay, everything else goes directly without processing. TLS stays end-to-end, addresses are chosen by a race (first to answer wins), CDN alternates and a cache of working IPs; enabled by default (disable with `LocalRelay=0` in the registry).
- **Own strategies.** Custom processing parameter sets, variant generators (repeats, overlap, MD5 mark, TTL), auto-tuning, checking and removing losers; final count — 204 own strategies (203 confirmed).
- **Stream confirmation and metrics.** A technique counts as working once the stream really flows (≥ 8 KB): retransmit and server ACK control, mass stalls are recognized as a network failure and do not reset learned techniques; per-technique TTFB, drops and speed are collected and the rating is used when choosing a technique.
- **Tricks.** An illustrated lab: what ClientHello is made of and what the selected technique does to it, step by step. The diagrams are reference schemes; the host list at the bottom comes from the engine's learned techniques.
- **Mobile hotspot.** The Windows mobile hotspot under Trickster's control: the "Hotspot" toggle at the top of the page turns it on or off (the choice is remembered); right there are the network name (SSID), password and Wi-Fi band — auto, 2.4 or 5 GHz (after switching the band, reconnect the phone). The status shows connected clients, the phone link speed and the current relay speed.
- **Relay for connected devices.** For sites from the lists Trickster answers DNS queries and accepts TCP 443 from connected devices and passes the traffic through the engine: TLS stays end-to-end with the real certificate, and each host gets its selected technique. Other requests go directly. QUIC from the phone (UDP 443) can be dropped with a toggle so apps switch to TCP straight away. Nothing needs to be configured on the phone — just join the Wi-Fi; both toggles are in the "Для точки доступа" card, and the relay line shows TCP/DNS/QUIC counters, retries and response time.
- **Check.** TLS reachability checks for Discord, YouTube and Google, A/B comparison with and without the engine, background monitoring with history.
- **Diagnostics.** Classify a domain issue, probe an IP/SNI, probe your ISP, copy the status or save a report.
- **Lists.** Updatable target and exclusion lists; your edits in the `user` files are preserved.
- **Log and settings.** Readable log, autostart, minimize to tray, the `Ctrl+Alt+Z` hotkey, accent colours and Quick setup.

### Screenshots

| Stream | Tricks |
|---|---|
| ![Stream](docs/screenshots/01-home.png) | ![Tricks](docs/screenshots/02-lab.png) |
| **Lists** | **Check** |
| ![Lists](docs/screenshots/03-lists.png) | ![Check](docs/screenshots/04-check.png) |
| **Help** | **Engine** |
| ![Help](docs/screenshots/05-help.png) | ![Engine](docs/screenshots/06-engine.png) |
| **Mobile hotspot** | **Diagnostics** |
| ![Mobile hotspot](docs/screenshots/07-hotspot.png) | ![Diagnostics](docs/screenshots/08-diag.png) |
| **Log** | **Settings** |
| ![Log](docs/screenshots/09-log.png) | ![Settings](docs/screenshots/10-settings.png) |
| **About** | |
| ![About](docs/screenshots/11-about.png) | |

### Usage

1. Download `Trickster.exe` from the [latest release](https://github.com/Normaldiff1/trickster/releases/latest) and run it as administrator — Windows will not let the app work with network packets otherwise.
2. On the "Stream" start page, press the power button at the bottom left (or press `Ctrl+Alt+Z`): the engine picks a technique for your network and remembers what works.
3. If something does not open, check the "Check" or "Diagnostics" pages — they show which stage is failing.
4. The close button minimizes the app to the tray; use the tray icon menu to quit. `Ctrl+Alt+Z` toggles the engine from any window.
5. Settings, lists and logs are stored in `C:\ProgramData\Trickster\` (`core` — working files, `user` — your edits). Updates do not overwrite them.

### Building

Requirements: Windows 10/11 x64, .NET Framework 4.8 (part of the OS) and PowerShell 7.

```powershell
git clone https://github.com/Normaldiff1/trickster.git
cd trickster
pwsh -File build.ps1 -OutDir out
```

The result is `out\Trickster.exe`. The build uses the system `csc.exe` and needs nothing else: sources, lists, templates, WinDivert and the icon are all in the repository.

Bumping the version and generating release notes:

```powershell
pwsh -File bump-version.ps1 -Version X.Y.Z
pwsh -File release-notes.ps1 -ReleaseRoot D:\release -OutDir D:\release\notes
```

### Integrity

Every release ships a `SHA256.txt` next to `Trickster.exe`. To verify a download:

```powershell
Get-FileHash .\Trickster.exe -Algorithm SHA256
```

The hash is also included in the release description. Built-in self-check: `Trickster.exe --selftest` (does not start the engine or change settings).

### Dependencies

- [WinDivert](https://github.com/basil00/WinDivert) — driver and library for working with network packets (bundled into the exe; dual-licensed LGPL v3 / GPL v2, used under LGPL v3).
- [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) — target lists and packet templates (MIT; part of the data originates from [bol-van/zapret](https://github.com/bol-van/zapret)).
- Everything else is Trickster's own code and Flowseal data (see above); no other third-party libraries or installers.

Details and full licence texts are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and the [`third-party`](third-party) folder.

### License

Trickster's own code is released under the [MIT](LICENSE) licence. Third-party components keep their own terms (see above).

### Credits

- [basil00](https://github.com/basil00) — for [WinDivert](https://github.com/basil00/WinDivert).
- [Flowseal](https://github.com/Flowseal) and [bol-van](https://github.com/bol-van) — for the target lists and packet templates.
- [romanvht](https://github.com/romanvht) — for the README layout idea in [ByeByeDPI](https://github.com/romanvht/ByeByeDPI).
