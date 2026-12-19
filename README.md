<div align="center">

# Discord Phoenix + Sunbird Installer

**One-click Windows x64 installer for official Discord Phoenix `2.0.101321` + Sunbird `v0.8.5` with 17 curated, pre-configured plugins.**

[![Latest Release](https://img.shields.io/github/v/release/typakon4/phoenix-sunbird-installer?style=for-the-badge&color=5865F2)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/typakon4/phoenix-sunbird-installer/total?style=for-the-badge&color=23A55A)](https://github.com/typakon4/phoenix-sunbird-installer/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/typakon4/phoenix-sunbird-installer/ci.yml?style=for-the-badge&label=CI%20Build)](https://github.com/typakon4/phoenix-sunbird-installer/actions)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=for-the-badge)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![License](https://img.shields.io/github/license/typakon4/phoenix-sunbird-installer?style=for-the-badge)](LICENSE)

**English** | [Русский](README.ru.md)

<br/>

### [⬇ Download Phoenix-Sunbird-Setup-Online.exe (~160 KB, Recommended)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest/download/Phoenix-Sunbird-Setup-Online.exe)
[Offline full bundle: Phoenix-Sunbird-Setup.exe (~271 MB)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest/download/Phoenix-Sunbird-Setup.exe)

<br/>

<img src="docs/screenshot-en.png" alt="Discord Phoenix + Sunbird Installer UI" width="560" />

</div>

---

## Features

- **Lightweight Online Installer (Recommended, ~160 KB)** — Contains **zero embedded `.exe` / `.dll` binaries**, minimizing antivirus false positives. Downloads verified components straight from **official Discord CDN** (`stable.dl2.discordapp.net`) and **GitHub Releases** with strict **SHA-256 verification** (with immutable `v0.8.5` `site.tar.gz` fallback using a pure managed `.tar.gz` reader — no `tar.exe` needed on Windows 10).
- **Offline Single-File Installer Also Available** — `Phoenix-Sunbird-Setup.exe` packs all 46 files using native `.NET GZipStream` (no `tar.exe` / Zstd dependency on Windows 10).
- **Zero Admin Rights Required** — Installs cleanly per-user into `%LOCALAPPDATA%\DiscordPhoenix` and `%LOCALAPPDATA%\Sunbird` with Sunbird auto-updates and in-memory `patch_build_expiry=true` enabled (keeps `Discord.exe` cleanly signed so **Krisp** works natively).
- **Regular Discord Untouched** — Installs completely side-by-side without modifying `%LOCALAPPDATA%\Discord` or your regular Discord shortcuts.
- **17 Curated Plugins Ready Out of the Box** — Updated for **Sunbird `v0.8.5`** + **`sunbird-tools/plugins v0.5.1`** (`fakenitro`, `message-logger` RAM-only, manual Google `translate`, `no-ads`, `no-telemetry`, `spotify-tweaks`, etc.).
- **Optional Catppuccin Mocha Theme** — Unchecked by default so you keep Discord's default theme unless you want it.
- **Native Windows Uninstaller** — Registers in **Windows Apps & Features** with zero `cmd.exe` self-delete tricks (uses clean in-process `MoveFileEx` and native `IShellLinkW` COM shortcuts instead of `WScript.Shell`).
- **Safe Re-installs & Backups** — Re-running automatically backs up your `plugins.json` into `sunbird/backups/` and merges without deleting your custom plugins.
- **Bilingual UI (EN / RU)** — Automatically matches your Windows language with an instant `EN / RU` toggle in the top-right corner.

---

## Antivirus / Windows SmartScreen & Verification

Windows Defender and SmartScreen sometimes flag **unsigned** installers and **upstream Sunbird binaries** (`sunbird.exe` / `phoenix.dll`) as false positives on Windows 10 and 11. This happens for two reasons:
1. **No paid Authenticode certificate & low download volume** — SmartScreen/Defender cloud ML flags unseen unsigned executables.
2. **How Sunbird works** — Upstream `sunbird.exe` injects `phoenix.dll` into `Discord.exe` at launch to load plugins in memory (documented in upstream `sunbird-tools/sunbird` issues `#584`, `#297`, `#322`).

**What this project does to minimize false positives:**
- Provides **`Phoenix-Sunbird-Setup-Online.exe` (~160 KB)** with **zero embedded EXEs/DLLs**.
- Switches from third-party mirrors to **official Discord CDN (`stable.dl2.discordapp.net`)** for Phoenix `2.0.101321`.
- Removes common dropper heuristics (`WScript.Shell` replaced with native `IShellLinkW`, `cmd.exe ping & del` self-delete replaced with `MoveFileEx`, full PE version metadata added).
- Builds all releases transparently on **GitHub Actions** with public logs, `SHA256SUMS.txt`, and **Build Provenance Attestations**.

**Do not disable Windows Defender globally.** Instead, verify what you downloaded:

```powershell
# 1. Compare SHA-256 against SHA256SUMS.txt from the release
certutil -hashfile Phoenix-Sunbird-Setup-Online.exe SHA256

# 2. Verify cryptographic GitHub Actions build provenance (requires GitHub CLI)
gh attestation verify Phoenix-Sunbird-Setup-Online.exe --owner typakon4
```

You can also inspect the source (`Setup.cs`, `SelfTests.cs`, `Pack.cs`) and compile locally with `BUILD.cmd`, or report a false positive to [Microsoft Security Intelligence](https://www.microsoft.com/en-us/wdsi/filesubmission).

---

## Included Plugins (17)

All 17 plugins are verified by pinned SHA-256 hashes and can be toggled anytime in **User Settings → Sunbird Settings → Plugins**:

| Plugin | Source | Description |
| :--- | :--- | :--- |
| `always-expand-roles` | Sunbird `v0.8.5` WASM | Always expands the full role list in user profiles |
| `bigger-stream-preview` | Sunbird `v0.8.5` WASM | Enlarges live stream previews on hover |
| `call-timer` | Sunbird `v0.8.5` WASM | Displays elapsed duration of active voice calls |
| `desktop-themes` | Sunbird `v0.8.5` WASM | Theme support (optional **Catppuccin Mocha** checkbox in installer) |
| `fakenitro` | `sunbird-tools/plugins` `v0.5.1` WASM | Free custom emojis, stickers, and higher stream quality |
| `game-activity-toggle` | Sunbird `v0.8.5` WASM | One-click toggle for game activity status |
| `member-count` | Sunbird `v0.8.5` WASM | Shows total and online member counts on servers |
| `message-logger` | `sunbird-tools/plugins` `v0.5.1` WASM | Keeps deleted & edited messages in **RAM only** (never saved to disk) |
| `more-quick-reactions` | Sunbird `v0.8.5` WASM | Shows 5 quick reactions on messages instead of 3 |
| `no-ads` | Sunbird `v0.8.5` WASM | Hides Nitro promos, shop, quests, and gift button |
| `no-telemetry` | Sunbird `v0.8.5` WASM | Blocks Discord telemetry and analytics metrics |
| `show-timeout-duration` | Sunbird `v0.8.5` WASM | Shows remaining timeout duration on muted members |
| `spotify-tweaks` | Sunbird `v0.8.5` WASM | Prevents Spotify auto-pause in voice and keeps idle status |
| `translate` | Sunbird `v0.8.5` WASM | Manual message translation via Google Translate (auto-sets EN/RU target) |
| `view-icons` | Sunbird `v0.8.5` WASM | Opens full-size user avatars and server banners |
| `ServerInfo` | Community JS (`44cea245`) | Detailed server information modal |
| `ShowHiddenThings` | Community JS (`44cea245`) | Shows hidden server info (e.g., paused invites) |

> **Privacy note:** No account tokens, cookies, `staff` flags, or `developer_mode` are ever bundled or enabled.

---

## Quick Start & Uninstall

1. Download **`Phoenix-Sunbird-Setup-Online.exe`** from the [Releases page](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest) (or `Phoenix-Sunbird-Setup.exe` if you need offline installation).
2. Run it, optionally check **Catppuccin Mocha** or **Launch on Windows startup**, and click **Install**.
3. Click **Launch Phoenix** and sign in to your Discord account.

**Uninstall:** open **Windows Settings → Apps → Installed Apps → Discord Phoenix + Sunbird → Uninstall**, or click **Uninstall existing** inside the installer. Choose whether to keep your settings/plugins or wipe `%LOCALAPPDATA%\DiscordPhoenix` completely. Regular Discord is never affected.

---

## Build from Source & Self-Tests

Compiles with Windows' built-in `.NET Framework 4.x` compiler (`csc.exe`):

```cmd
:: Lightweight online installer only (zero cached upstream files needed)
BUILD.cmd online

:: Both online and offline EXEs (uses .build-cache-v085\)
BUILD.cmd all
```

Run the 10-scenario sandboxed self-test suite (never touches your real Discord/Sunbird/Registry):

```powershell
Start-Process .\Phoenix-Sunbird-Setup-Online.exe -ArgumentList '--self-test', 'report.txt' -Wait -PassThru
```

See [TESTS.md](TESTS.md) and [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md) for verification details and licenses.

---

## Credits & Disclaimer

- Installer source code is licensed under [MIT](LICENSE).
- Built for [Sunbird](https://github.com/sunbird-tools/sunbird) (`EUPL-1.2`), [sunbird-tools/plugins](https://github.com/sunbird-tools/plugins), and [mikhailfur/phoenix-plugins](https://github.com/mikhailfur/phoenix-plugins) (`GPL-3.0-or-later`).
- **Unofficial community project**, not affiliated with or endorsed by Discord Inc.
