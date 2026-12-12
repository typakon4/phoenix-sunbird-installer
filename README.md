<div align="center">

# Discord Phoenix + Sunbird Installer

**One-click fully offline Windows x64 installer for Discord Phoenix + Sunbird with 17 curated, pre-configured plugins.**

[![Latest Release](https://img.shields.io/github/v/release/typakon4/phoenix-sunbird-installer?style=for-the-badge&color=5865F2)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/typakon4/phoenix-sunbird-installer/total?style=for-the-badge&color=23A55A)](https://github.com/typakon4/phoenix-sunbird-installer/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/typakon4/phoenix-sunbird-installer/ci.yml?style=for-the-badge&label=CI%20Build)](https://github.com/typakon4/phoenix-sunbird-installer/actions)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=for-the-badge)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest)
[![License](https://img.shields.io/github/license/typakon4/phoenix-sunbird-installer?style=for-the-badge)](LICENSE)

**English** | [Русский](README.ru.md)

<br/>

### [⬇ Download Phoenix-Sunbird-Setup.exe (Latest Release)](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest/download/Phoenix-Sunbird-Setup.exe)

<br/>

<img src="docs/screenshot-en.png" alt="Discord Phoenix + Sunbird Installer UI" width="560" />

</div>

---

## Features

- **100% Offline Single-File EXE (Windows 10 & 11)** — Everything (`Phoenix 0.1.0.2498`, `Sunbird 0.8.0`, and all `17 plugins`) is packed into one PE-overlay executable using pure .NET GZip extraction with per-file **SHA-256 verification** (no `tar.exe` / Zstd dependency on Windows 10, no internet needed).
- **Zero Admin Rights Required** — Installs cleanly per-user into `%LOCALAPPDATA%\DiscordPhoenix` and `%LOCALAPPDATA%\Sunbird` with Sunbird auto-updates and in-memory `patch_build_expiry=true` enabled (keeps `Discord.exe` cleanly signed so Krisp works and avoids the 14-day build expiry lockout).
- **Regular Discord Untouched** — Installs completely side-by-side without modifying `%LOCALAPPDATA%\Discord` or your regular Discord shortcuts.
- **17 Curated Plugins Ready Out of the Box** — Pre-installed and sensibly pre-configured (RAM-only MessageLogger, manual Google Translate, FakeNitro, NoAds, NoTelemetry, Spotify Tweaks, etc.).
- **Optional Catppuccin Mocha Theme** — Unchecked by default so you keep Discord's default theme unless you want it.
- **Native Windows Uninstaller** — Registers in **Windows Apps & Features** with a tiny `158 KB` uninstaller stub (option to keep or wipe settings/account data).
- **Safe Re-installs & Backups** — Re-running automatically backs up your `plugins.json` into `sunbird/backups/` and merges without deleting your custom plugins.
- **Bilingual UI (EN / RU)** — Automatically matches your Windows language with an instant `EN / RU` toggle in the top-right corner.

---

## Included Plugins (17)

All 17 plugins are verified by pinned SHA-256 hashes and can be toggled anytime in **User Settings → Sunbird Settings → Plugins**:

| Plugin | Type | Description |
| :--- | :--- | :--- |
| `always-expand-roles` | Official WASM | Always expands the full role list in user profiles |
| `bigger-stream-preview` | Official WASM | Enlarges live stream previews on hover |
| `call-timer` | Official WASM | Displays elapsed duration of active voice calls |
| `desktop-themes` | Official WASM | Theme support (optional **Catppuccin Mocha** checkbox in installer) |
| `fakenitro` | Official WASM | Free custom emojis, stickers, and higher stream quality |
| `game-activity-toggle` | Official WASM | One-click toggle for game activity status |
| `member-count` | Official WASM | Shows total and online member counts on servers |
| `message-logger` | Official WASM | Keeps deleted & edited messages in **RAM only** (never saved to disk) |
| `more-quick-reactions` | Official WASM | Shows 5 quick reactions on messages instead of 3 |
| `no-ads` | Official WASM | Hides Nitro promos, shop, quests, and gift button |
| `no-telemetry` | Official WASM | Blocks Discord telemetry and analytics metrics |
| `show-timeout-duration` | Official WASM | Shows remaining timeout duration on muted members |
| `spotify-tweaks` | Official WASM | Prevents Spotify auto-pause in voice and keeps idle status |
| `translate` | Official WASM | Manual message translation via Google Translate (auto-sets EN/RU target) |
| `view-icons` | Official WASM | Opens full-size user avatars and server banners |
| `ServerInfo` | Community JS | Detailed server information modal |
| `ShowHiddenThings` | Community JS | Shows hidden server info (e.g., paused invites) |

> **Privacy note:** No account tokens, cookies, `staff` flags, or `developer_mode` are ever bundled or enabled.

---

## Quick Start

1. Download **`Phoenix-Sunbird-Setup.exe`** from the [Releases page](https://github.com/typakon4/phoenix-sunbird-installer/releases/latest).
2. Run it, optionally check **Catppuccin Mocha** or **Launch on Windows startup**, and click **Install**.
3. Click **Launch Phoenix** and sign in to your Discord account.

---

## Uninstall

- Open **Windows Settings → Apps → Installed Apps → Discord Phoenix + Sunbird → Uninstall**, or click **Uninstall existing** inside the installer.
- Choose whether to keep your settings/plugins or wipe `%LOCALAPPDATA%\DiscordPhoenix` completely. Regular Discord is never affected.

---

## Build from Source & Self-Tests

No external build dependencies required — compiles with Windows' built-in `.NET Framework 4.x` compiler (`csc.exe`):

1. Place verified upstream artifacts in `.build-cache/` (`phoenix-setup.exe`, `sunbird.exe`, `phoenix-windows-x86_64.dll`, `version.txt`, and `plugins/`).
2. Run:
   ```cmd
   BUILD.cmd
   ```
3. Run the 10-scenario sandboxed self-test suite (never touches your real Discord/Sunbird/Registry):
   ```powershell
   Start-Process .\Phoenix-Sunbird-Setup.exe -ArgumentList '--self-test', 'report.txt' -Wait -PassThru
   ```

See [TESTS.md](TESTS.md) for the full verification report.

---

## Credits & Disclaimer

- Installer source code is licensed under [MIT](LICENSE).
- Built for [Sunbird](https://github.com/sunbird-tools/sunbird) (`EUPL-1.2`) and [mikhailfur/phoenix-plugins](https://github.com/mikhailfur/phoenix-plugins) (`GPL-3.0-or-later`). See [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md) for details.
- **Unofficial community project**, not affiliated with or endorsed by Discord Inc.
