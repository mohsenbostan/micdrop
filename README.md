<div align="center">

<img src="assets/logo.png" width="140" alt="MicDrop logo" />

# MicDrop

**Walk away. Mic drop. 🎤**

Presence-aware microphone auto-switching for Windows. MicDrop watches two mics
and hands the Windows default over to whichever one should be live — so when you
lean back from your desk mic, your headset picks you up automatically. No
clicking, no settings-diving, no dropped words.

[![ci](https://github.com/mohsenbostan/micdrop/actions/workflows/ci.yml/badge.svg)](https://github.com/mohsenbostan/micdrop/actions/workflows/ci.yml)
[![release](https://img.shields.io/github/v/release/mohsenbostan/micdrop?include_prereleases&sort=semver)](https://github.com/mohsenbostan/micdrop/releases)
[![license](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)

</div>

---

## Why

Streamers, callers and remote workers often run a great desk mic (Elgato, Shure,
Blue) **and** a headset. The desk mic sounds amazing — until you roll your chair
back, stand up, or turn to a whiteboard, and suddenly you're off-mic. MicDrop
fixes that: it keeps you on the best-sounding source while you're in front of it,
and seamlessly falls back to your headset the moment you drift.

## How it works

Two independent loudness gates — no radios, no drivers, no cloud:

| Primary signal | Secondary signal | → Active mic |
|----------------|------------------|--------------|
| **strong**     | —                | **Primary** (always wins) |
| weak           | has signal       | **Secondary** (fallback) |
| weak           | silent           | hold current |

When your primary (desk) mic has a strong signal, it's used — full stop. When it
goes quiet (you walked away / leaned back), MicDrop falls back to the secondary
(worn) mic if *it* still hears you. A dead-band plus a configurable **sustain
timer** stop it from flapping mid-sentence.

The actual switch is done through the native Windows `IPolicyConfig` COM
interface — it sets the default capture device for the console, multimedia **and**
communications roles, so Discord, Zoom, OBS, Teams and friends all follow along.

## Install

**No installer needed** — MicDrop ships as a single self-contained `.exe`
(~49 MB, no .NET runtime required).

1. Grab `MicDrop.exe` from the [latest release](https://github.com/mohsenbostan/micdrop/releases).
2. Run it.
3. Pick your two mics → **Start** → **Calibrate** (two quick prompts).
4. Minimize — it tucks into the system tray and keeps working.

Prefer a wizard? An [Inno Setup](https://jrsoftware.org/isdl.php) script
(`installer.iss`) builds `MicDrop-Setup.exe` with optional desktop shortcut and
start-at-login.

## Usage

- **Primary mic** — your good desk mic.
- **Secondary mic** — the one worn on your body (headset/earbuds boom).
- **Calibrate** — talk normally on the primary, then walk away while still
  talking. MicDrop sets the thresholds for you.
- Fine-tune anytime:
  - **Primary strong (>)** — dB above which the primary is considered live.
  - **Secondary gate (>)** — dB above which the secondary counts as having signal.
  - **Sustain (ms)** — how long a condition must hold before switching.

Settings persist to `%AppData%\MicDrop\settings.json`.

## Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/mohsenbostan/micdrop.git
cd micdrop
./build.ps1          # regenerates the logo, publishes dist/MicDrop.exe
```

Or straight from the SDK:

```powershell
dotnet publish -c Release
```

The pixel-art logo + multi-resolution `.ico` are generated from a source pixel
matrix by [`tools/generate-logo.ps1`](tools/generate-logo.ps1) — edit the matrix,
rerun, done.

## Project layout

| Path | What |
|------|------|
| `Program.cs` | Entry point |
| `MainForm.cs` | WinForms UI, device picker, calibration, tray, settings |
| `AudioEngine.cs` | NAudio WASAPI capture, RMS metering, decision state machine |
| `PolicyConfig.cs` | `IPolicyConfig` COM interop to set the default endpoint |
| `tools/generate-logo.ps1` | Pixel-art logo + `.ico` generator |
| `installer.iss` | Inno Setup wizard |
| `.github/workflows` | CI build + tagged releases |

## Roadmap

- [ ] More than two sources / priority chains
- [ ] Hotkey to force a source
- [ ] Per-app overrides
- [ ] Optional output-device switching too

PRs welcome.

## Contributing

Commits and PR titles follow [Conventional Commits](https://www.conventionalcommits.org/)
— a `commitlint` check enforces it, and releases are cut automatically by
[release-please](https://github.com/googleapis/release-please): merging the
generated release PR bumps the version, tags it, writes `CHANGELOG.md`, and
publishes a GitHub Release with the built `MicDrop.exe` attached. So `feat:`
lands a minor bump, `fix:` a patch, and `feat!:` / `BREAKING CHANGE:` a major.
See [`.claude/CLAUDE.md`](.claude/CLAUDE.md) for the full rule.

## Credits

- Audio capture by [NAudio](https://github.com/naudio/NAudio).
- Built with a healthy disrespect for proprietary wireless protocols.

## License

[MIT](LICENSE) © 2026 Mohsen Bostan
