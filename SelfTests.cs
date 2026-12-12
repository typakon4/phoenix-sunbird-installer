using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// All self-tests execute exclusively inside a fresh temporary sandbox directory.
// Neither the user's real Discord/Phoenix/Sunbird nor real shortcuts or Registry are touched.
internal static class SelfTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("ASSERT FAILED: " + message);
    }

    static Dictionary<string, object> ReadJsonObj(string path)
    {
        var obj = Setup.Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
        Check(obj != null, "Expected JSON object in " + path);
        return obj;
    }

    static string[] ReadStringList(Dictionary<string, object> obj, string key)
    {
        Check(obj.ContainsKey(key), "Missing key: " + key);
        return ((System.Collections.IEnumerable)obj[key]).Cast<object>().Select(x => Convert.ToString(x)).ToArray();
    }

    static Dictionary<string, object> SubObj(Dictionary<string, object> obj, string key)
    {
        Check(obj.ContainsKey(key), "Missing object key: " + key);
        var sub = obj[key] as Dictionary<string, object>;
        Check(sub != null, "Expected nested object at key: " + key);
        return sub;
    }

    internal static int Run(string reportPath)
    {
        var passed = new List<string>();
        string sandbox = Path.Combine(Path.GetTempPath(), "PhoenixOfflineTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);

        try
        {
            // 1. Bundle integrity (v2 pure .NET GZip format — zero tar.exe / zstd dependency on Windows 10)
            var bundle = OfflineBundle.Open(Setup.Self);
            Check(bundle.PhoenixVersion == Setup.PhoenixVersion, "Unexpected Phoenix version in TOC");
            Check(bundle.SunbirdVersion == Setup.SunbirdVersion, "Unexpected Sunbird version in TOC");
            var appEntries = bundle.Entries.Keys.Where(k => k.StartsWith("app/", StringComparison.OrdinalIgnoreCase)).ToArray();
            Check(appEntries.Length == 24, "Expected 24 Phoenix client files in bundle, got " + appEntries.Length);
            Check(bundle.Entries.ContainsKey("app/Discord.exe"), "Missing app/Discord.exe in bundle");
            Check(bundle.Entries.ContainsKey("app/discord_media.exe"), "Missing app/discord_media.exe in bundle");
            Check(bundle.Entries.ContainsKey("app/krisp-bvc-o-pro-v3.kef"), "Missing Krisp model in bundle");
            Check(bundle.Entries.ContainsKey("app/modules/discord_clips-0/discord_clips/discord_clips.exe"), "Missing discord_clips module in bundle");
            Check(bundle.Entries.ContainsKey("sunbird.exe"), "Missing sunbird.exe in bundle");
            Check(bundle.Entries.ContainsKey("phoenix.dll"), "Missing phoenix.dll in bundle");
            Check(bundle.Entries.ContainsKey("version.txt"), "Missing version.txt in bundle");
            var metaPlugins = Setup.LoadPluginsMeta();
            Check(metaPlugins.Length == 17, "Expected 17 plugins in metadata");
            foreach (var p in metaPlugins)
                Check(bundle.Entries.ContainsKey("plugins/" + p.File), "Missing plugin in bundle: " + p.File);
            passed.Add("1. PASS bundle_toc_and_entries (" + bundle.Entries.Count + " artifacts, pure .NET GZip, no tar.exe)");

            // 1b. Path traversal rejection
            bool traversalBlocked = false;
            try { Setup.SafeRelativePath(sandbox, "../escape.exe"); }
            catch (InvalidOperationException) { traversalBlocked = true; }
            Check(traversalBlocked, "Path traversal was not blocked");

            // 2. Fresh offline install (default: 17 plugins ON, Catppuccin OFF)
            var paths = InstallPaths.ForSandbox(sandbox);
            string legacyDiscordDir = Path.Combine(paths.LocalAppData, "Discord");
            Directory.CreateDirectory(legacyDiscordDir);
            string legacyMarker = Path.Combine(legacyDiscordDir, "Update.exe");
            File.WriteAllText(legacyMarker, "legacy-discord-untouched");

            var defaultOpts = new InstallOptions {
                InstallPlugins = true,
                EnableCatppuccin = false,
                CreateDesktopShortcut = true,
                AutoStart = false
            };
            int lastPct = 0;
            Setup.Install(Setup.Self, paths, defaultOpts, CancellationToken.None, (pct, msg) => {
                if (pct > lastPct) lastPct = pct;
            });
            Check(lastPct == 100, "Progress did not reach 100%");
            Check(Setup.IsInstalled(paths), "IsInstalled returned false after install");
            Check(FileVersionInfo.GetVersionInfo(paths.PhoenixExe).FileVersion == Setup.PhoenixVersion, "Discord.exe version mismatch");
            Check(Setup.HashFile(paths.PhoenixExe) == bundle.Entries["app/Discord.exe"].Sha256, "Discord.exe hash mismatch");
            Check(File.Exists(Path.Combine(paths.PhoenixApp, "modules", "discord_clips-0", "discord_clips", "discord_clips.exe")), "discord_clips.exe missing");
            Check(Setup.HashFile(paths.SunbirdExe) == bundle.Entries["sunbird.exe"].Sha256, "sunbird.exe hash mismatch");
            Check(Setup.HashFile(Path.Combine(paths.SunbirdDir, "phoenix.dll")) == bundle.Entries["phoenix.dll"].Sha256, "phoenix.dll hash mismatch");
            Check(File.Exists(Path.Combine(paths.SunbirdDir, "version.txt")), "version.txt missing");
            passed.Add("2. PASS fresh_offline_install_binaries");

            // 3. Tiny uninstaller stub extraction
            Check(File.Exists(paths.UninstallerExe), "Uninstaller stub missing");
            long stubLen = new FileInfo(paths.UninstallerExe).Length;
            Check(stubLen == bundle.PayloadStart && stubLen < 1024 * 1024, "Uninstaller stub size unexpected: " + stubLen);
            byte[] mz = File.ReadAllBytes(paths.UninstallerExe);
            Check(mz[0] == (byte)'M' && mz[1] == (byte)'Z', "Uninstaller stub missing MZ header");
            passed.Add("3. PASS uninstaller_stub_extracted (" + stubLen + " bytes)");

            // 4. All 17 plugins + curated settings, NO Catppuccin by default
            foreach (var p in metaPlugins)
            {
                string installed = Path.Combine(paths.SunbirdHome, "plugins", p.File);
                Check(File.Exists(installed), "Plugin file missing: " + p.File);
                Check(Setup.HashFile(installed) == p.Sha256, "Plugin SHA256 mismatch: " + p.File);
            }
            string pluginsJsonPath = Path.Combine(paths.SunbirdHome, "plugins.json");
            var pj = ReadJsonObj(pluginsJsonPath);
            var enabled = ReadStringList(pj, "enabled");
            var disabled = ReadStringList(pj, "disabled");
            Check(enabled.Length == 17, "Expected 17 enabled plugins, got " + enabled.Length);
            Check(disabled.Length == 0, "Expected 0 disabled plugins");
            Check((bool)pj["staff"] == false && (bool)pj["remote_shell"] == false, "staff/remote_shell must default to false");

            var settings = SubObj(pj, "settings");
            Check(!settings.ContainsKey("desktop-themes"), "Catppuccin must NOT be enabled when unchecked");
            Check((string)SubObj(settings, "translate")["target"] == "ru", "translate.target != ru");
            Check((string)SubObj(settings, "translate")["service"] == "google", "translate.service != google");
            Check((bool)SubObj(settings, "message-logger")["keepAcrossRestarts"] == false, "message-logger must be RAM-only");
            Check((bool)SubObj(settings, "message-logger")["keepAttachments"] == false, "message-logger attachments must be false");
            Check((bool)SubObj(settings, "fakenitro")["enableStreamQualityBypass"] == true, "fakenitro stream bypass missing");
            Check((bool)SubObj(settings, "no-ads")["nitro"] == true, "no-ads.nitro missing");
            Check((bool)SubObj(settings, "no-telemetry")["science"] == true, "no-telemetry.science missing");
            Check((bool)SubObj(settings, "spotify-tweaks")["keepPlayingInVoice"] == true, "spotify-tweaks missing");
            Check(Convert.ToInt32(SubObj(settings, "more-quick-reactions")["count"]) == 5, "more-quick-reactions count != 5");
            Check((bool)SubObj(settings, "ShowHiddenThings")["showInvitesPaused"] == true, "ShowHiddenThings setting missing");
            passed.Add("4. PASS plugins_and_settings_default_no_catppuccin");

            // 5. launcher.conf & shortcuts
            string conf = File.ReadAllText(Path.Combine(paths.SunbirdHome, "launcher.conf"), Encoding.UTF8);
            Check(conf.Contains("onboarded=true") && conf.Contains("auto_update=true") && conf.Contains("patch_build_expiry=true") && conf.Contains("auto_start=false") && conf.Contains("developer_mode=false"),
                "Unexpected launcher.conf content: " + conf);
            string deskLnk = Path.Combine(paths.DesktopDir, Setup.ShortcutName);
            string startLnk = Path.Combine(paths.StartMenuDir, Setup.ShortcutName);
            Check(File.Exists(deskLnk) && File.Exists(startLnk), "Shortcuts not created");
            passed.Add("5. PASS launcher_conf_and_shortcuts");

            // 6. Re-install with Catppuccin enabled + custom user plugin preservation + backup
            pj["enabled"] = enabled.Concat(new[] { "my-custom-friend-plugin" }).ToArray();
            File.WriteAllText(pluginsJsonPath, Setup.PrettyJson(Setup.Json.Serialize(pj)), new UTF8Encoding(false));

            var catOpts = new InstallOptions {
                InstallPlugins = true,
                EnableCatppuccin = true,
                CreateDesktopShortcut = true,
                AutoStart = true
            };
            Setup.Install(Setup.Self, paths, catOpts, CancellationToken.None, (pct, msg) => { });

            var pj2 = ReadJsonObj(pluginsJsonPath);
            var enabled2 = ReadStringList(pj2, "enabled");
            Check(enabled2.Contains("my-custom-friend-plugin"), "Custom friend plugin was lost during reinstall");
            Check(enabled2.Length == 18, "Expected 18 enabled plugins after merge");
            Check((string)SubObj(SubObj(pj2, "settings"), "desktop-themes")["theme"] == "Catppuccin Mocha", "Catppuccin Mocha was not enabled");
            string backupsDir = Path.Combine(paths.SunbirdHome, "backups");
            Check(Directory.Exists(backupsDir) && Directory.GetFiles(backupsDir, "plugins.json", SearchOption.AllDirectories).Length >= 1,
                "plugins.json backup was not created");
            string conf2 = File.ReadAllText(Path.Combine(paths.SunbirdHome, "launcher.conf"), Encoding.UTF8);
            Check(conf2.Contains("auto_start=true"), "auto_start=true not updated");
            Check(File.ReadAllText(legacyMarker) == "legacy-discord-untouched", "Legacy Discord was modified!");
            passed.Add("6. PASS reinstall_catppuccin_merge_and_backup");

            // 7. Corrupt / truncated bundle rejected
            string badFile = Path.Combine(sandbox, "broken.exe");
            File.Copy(paths.UninstallerExe, badFile);
            bool rejected = false;
            try { OfflineBundle.Open(badFile); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Stub without payload should be rejected by OfflineBundle.Open");
            passed.Add("7. PASS corrupt_or_unpacked_exe_rejected");

            // 8. Cancellation check
            var cts = new CancellationTokenSource();
            cts.Cancel();
            bool cancelled = false;
            try { Setup.Install(Setup.Self, paths, defaultOpts, cts.Token, (p, m) => { }); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "Cancelled token did not abort install");
            Check(Directory.GetDirectories(paths.LocalAppData, ".PhoenixSetup-*").Length == 0, "Leftover temp staging dir found");
            passed.Add("8. PASS cancellation_and_temp_cleanup");

            // 9. Uninstall keeping user data
            Setup.Uninstall(paths, false);
            Check(!Directory.Exists(paths.SunbirdDir), "SunbirdDir not deleted on uninstall");
            Check(!Directory.Exists(paths.PhoenixApp), "PhoenixApp not deleted on uninstall");
            Check(!File.Exists(deskLnk) && !File.Exists(startLnk), "Shortcuts not removed on uninstall");
            Check(File.Exists(pluginsJsonPath), "User plugins.json should be preserved when removeUserData=false");
            Check(File.ReadAllText(legacyMarker) == "legacy-discord-untouched", "Legacy Discord touched during uninstall!");
            passed.Add("9. PASS uninstall_keep_user_data");

            // 10. Uninstall with full wipe
            Setup.Uninstall(paths, true);
            Check(!Directory.Exists(paths.PhoenixRoot), "PhoenixRoot not deleted on full wipe");
            Check(File.ReadAllText(legacyMarker) == "legacy-discord-untouched", "Legacy Discord touched during full wipe!");
            passed.Add("10. PASS uninstall_full_wipe_preserves_legacy_discord");

            File.WriteAllLines(reportPath, passed, new UTF8Encoding(false));
            return 0;
        }
        catch (Exception ex)
        {
            passed.Add("FAIL: " + ex.Message);
            File.WriteAllLines(reportPath, passed, new UTF8Encoding(false));
            return 1;
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }
}
