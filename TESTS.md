# Verification Report (v2.1.0)

## Verified locally & on clean Windows GitHub Actions VM

1. **Compilation (`BUILD.cmd all`, `/warn:4 /warnaserror+`, zero warnings)**:
   - `Phoenix-Sunbird-Setup-Online.exe` (`#define ONLINE`): **165,376 bytes (~161.5 KB)** — zero embedded `.exe`/`.dll` binaries, zero PE overlay, no `Microsoft.CSharp.dll` dependency.
   - `Phoenix-Sunbird-Setup.exe` (offline bundle): **284,144,555 bytes (~271.0 MB)** — 46 SHA-256 verified artifacts (`26` official Discord Phoenix `2.0.101321` files repacked with native .NET GZip, `sunbird.exe` `v0.8.5`, `phoenix.dll` `v0.8.5`, `version.txt`, and `17` curated plugins).
   - `Uninstaller stub` (`Offline` mode): **169,984 bytes (~166 KB)**.

2. **Sandboxed self-tests (`--self-test`, 10/10 PASS on BOTH EXEs)**:
   - `preset_metadata_v210` — Phoenix `2.0.101321`, Sunbird `v0.8.5`, 17 plugins.
   - `safe_relative_path_blocks_traversal` — rejects `../escape.exe`.
   - `copy_stream_checked_and_hash_rejection` — accepts valid streams and rejects/deletes hash mismatches.
   - `pure_dotnet_targz_extractor` — extracts selected files from `.tar.gz` using pure managed `GZipStream` + POSIX tar parser (zero `tar.exe`).
   - `native_ishelllink_shortcut_no_wscript` — creates, reads back, and removes `.lnk` shortcuts via native COM `IShellLinkW` + `IPersistFile` (zero `WScript.Shell`).
   - `offline_bundle_toc` / `online_exe_lightweight_no_overlay` — confirms exact artifact count (46) for offline and `<512 KB` zero-overlay build for online.
   - `offline_install_verified_and_uninstaller_stub` — full extraction of Phoenix `2.0.101321` (including `discord_media_core.dll`, Krisp `.kef` models, `discord_clips.exe`), Sunbird `v0.8.5`, `discord.txt`, and all 17 plugins with exact SHA-256 checks.
   - `corrupt_bundle_and_cancellation` — rejects truncated/unpacked stub and cleans staging temp directory on cancel.
   - `plugins_defaults_reinstall_merge_backup_and_launcher_conf` — 17 plugins enabled, `Catppuccin Mocha` OFF by default, `message-logger` RAM-only, `translate` Google (`ru`/`en`), `staff=false`, `remote_shell=false`, `patch_build_expiry=true`, reinstall preserves custom user plugins and creates backup of `plugins.json`.
   - `uninstall_keep_and_wipe_preserves_legacy_discord` — same-volume `MoveFileEx` cleanup target check (zero `cmd.exe ping & del`), uninstall keeping user data, full wipe, and regular Discord left untouched.

3. **Visual UI inspection (`--screenshot`)**:
   - Verified both EN and RU screenshots (`docs/screenshot-en.png`, `docs/screenshot-ru.png`): crisp icon, aligned cards, no clipping, `UseMnemonic = false` on status/path labels so `&` renders properly.

4. **Supply-chain transparency**:
   - Official Discord Phoenix `2.0.101321` fetched straight from `https://stable.dl2.discordapp.net/distro/phoenix/stable/win/x64/2.0.101321/full.distro` (valid Discord Inc. Authenticode signature, `WinVerifyTrust: 0x00000000`).
   - GitHub Actions release workflow generates `SHA256SUMS.txt` and attaches **Build Provenance Attestations** (`actions/attest-build-provenance@v2`) for both EXEs.

## Not tested on this machine

- Live Windows 10 VM install + `sunbird.exe --install-discord` interactive download dialog + live Discord account login (host's real Discord/Sunbird/Registry were not modified during testing).
- Authenticode signing (no paid certificate or SignPath enrollment yet) and Microsoft Security Intelligence false-positive portal submission (requires manual upload).
