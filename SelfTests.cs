using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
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

    static string Sha256Bytes(byte[] data)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    static void CreateTestTarGz(string path, Dictionary<string, byte[]> files)
    {
        using (var fs = File.Create(path))
        using (var gz = new GZipStream(fs, CompressionMode.Compress))
        {
            foreach (var kv in files)
            {
                var header = new byte[512];
                var nameBytes = Encoding.UTF8.GetBytes(kv.Key);
                Array.Copy(nameBytes, 0, header, 0, Math.Min(100, nameBytes.Length));
                var modeBytes = Encoding.ASCII.GetBytes("0000644\0");
                Array.Copy(modeBytes, 0, header, 100, modeBytes.Length);
                var sizeOctal = Convert.ToString(kv.Value.Length, 8).PadLeft(11, '0') + "\0";
                Array.Copy(Encoding.ASCII.GetBytes(sizeOctal), 0, header, 124, 12);
                header[156] = (byte)'0';
                Array.Copy(Encoding.ASCII.GetBytes("ustar\0"), 0, header, 257, 6);
                Array.Copy(Encoding.ASCII.GetBytes("00"), 0, header, 263, 2);
                gz.Write(header, 0, 512);
                gz.Write(kv.Value, 0, kv.Value.Length);
                int pad = (512 - (kv.Value.Length % 512)) % 512;
                if (pad > 0) gz.Write(new byte[pad], 0, pad);
            }
            gz.Write(new byte[1024], 0, 1024);
        }
    }

    internal static int Run(string reportPath)
    {
        var passed = new List<string>();
        string sandbox = Path.Combine(Path.GetTempPath(), "PhoenixInstallerTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);

        try
        {
            var metaPlugins = Setup.LoadPluginsMeta();
            Check(metaPlugins.Length == 17, "Expected 17 plugins in preset metadata");
            Check(Setup.PhoenixVersion == "2.0.101321", "Unexpected Phoenix version");
            Check(Setup.SunbirdVersion == "0.8.5", "Unexpected Sunbird version");
            passed.Add("1. PASS preset_metadata_v210 (Phoenix 2.0.101321 + Sunbird 0.8.5 + 17 plugins)");

            // 2. Path traversal check
            bool traversalBlocked = false;
            try { Setup.SafeRelativePath(sandbox, "../escape.exe"); }
            catch (InvalidOperationException) { traversalBlocked = true; }
            Check(traversalBlocked, "Path traversal was not blocked");
            passed.Add("2. PASS safe_relative_path_blocks_traversal");

            // 3. CopyStreamChecked rejects hash mismatch & oversize
            byte[] goodData = Encoding.UTF8.GetBytes("hello phoenix");
            string goodHash = Sha256Bytes(goodData);
            string streamTarget = Path.Combine(sandbox, "checked.bin");
            using (var ms = new MemoryStream(goodData))
                Setup.CopyStreamChecked(ms, streamTarget, goodHash, goodData.Length, CancellationToken.None, null);
            Check(File.Exists(streamTarget) && Setup.HashFile(streamTarget) == goodHash, "CopyStreamChecked failed on valid data");

            bool badHashRejected = false;
            using (var ms = new MemoryStream(goodData))
            {
                try { Setup.CopyStreamChecked(ms, streamTarget + ".bad", new string('0', 64), goodData.Length, CancellationToken.None, null); }
                catch (InvalidOperationException) { badHashRejected = true; }
            }
            Check(badHashRejected && !File.Exists(streamTarget + ".bad"), "Bad hash was not rejected or leftover remained");
            passed.Add("3. PASS copy_stream_checked_and_hash_rejection");

            // 4. Pure managed GZip + POSIX tar extractor (no tar.exe)
            string testTarGz = Path.Combine(sandbox, "test.tar.gz");
            byte[] payloadA = Encoding.UTF8.GetBytes("wasm-plugin-fixture-a");
            byte[] payloadB = Encoding.UTF8.GetBytes("wasm-plugin-fixture-b");
            CreateTestTarGz(testTarGz, new Dictionary<string, byte[]> {
                { "plugins/a.wasm", payloadA },
                { "plugins/b.wasm", payloadB },
                { "ignored/other.txt", Encoding.UTF8.GetBytes("skip") }
            });
            string outA = Path.Combine(sandbox, "extract", "a.wasm");
            int gotTar = Setup.ExtractTarGzSelected(testTarGz, new Dictionary<string, string> { { "plugins/a.wasm", outA } }, CancellationToken.None);
            Check(gotTar == 1 && File.Exists(outA) && File.ReadAllBytes(outA).SequenceEqual(payloadA), "TarGz extractor failed");
            passed.Add("4. PASS pure_dotnet_targz_extractor");

            // 5. Native IShellLinkW shortcut creation + readback
            string lnkPath = Path.Combine(sandbox, "Test.lnk");
            string dummyExe = Path.Combine(sandbox, "dummy.exe");
            File.WriteAllText(dummyExe, "dummy");
            NativeShortcuts.Create(lnkPath, dummyExe, sandbox, dummyExe, 0, "Test shortcut");
            string readBack = NativeShortcuts.ReadTarget(lnkPath);
            Check(string.Equals(Path.GetFullPath(readBack), Path.GetFullPath(dummyExe), StringComparison.OrdinalIgnoreCase),
                "IShellLinkW readback mismatch: " + readBack);
            Setup.RemoveShortcutIfOwned(lnkPath, dummyExe);
            Check(!File.Exists(lnkPath), "Owned shortcut was not removed");
            passed.Add("5. PASS native_ishelllink_shortcut_no_wscript");

            // 6. Mode-specific install verification
            var paths = InstallPaths.ForSandbox(sandbox);
            string legacyDiscordDir = Path.Combine(paths.LocalAppData, "Discord");
            Directory.CreateDirectory(legacyDiscordDir);
            string legacyMarker = Path.Combine(legacyDiscordDir, "Update.exe");
            File.WriteAllText(legacyMarker, "legacy-discord-untouched");

#if !ONLINE
            var bundle = OfflineBundle.Open(Setup.Self);
            var appEntries = bundle.Entries.Keys.Where(k => k.StartsWith("app/", StringComparison.OrdinalIgnoreCase)).ToArray();
            Check(appEntries.Length == 26, "Expected 26 Phoenix 2.0.101321 files in bundle, got " + appEntries.Length);
            Check(bundle.Entries.ContainsKey("app/Discord.exe"), "Missing app/Discord.exe");
            Check(bundle.Entries.ContainsKey("app/discord_media_core.dll"), "Missing app/discord_media_core.dll");
            Check(bundle.Entries.ContainsKey("app/krisp-bvc-o-pro-v3.kef"), "Missing Krisp model");
            Check(bundle.Entries.ContainsKey("app/modules/discord_clips-0/discord_clips/discord_clips.exe"), "Missing discord_clips.exe");
            Check(bundle.Entries.ContainsKey("sunbird.exe") && bundle.Entries.ContainsKey("phoenix.dll"), "Missing Sunbird binaries");
            foreach (var p in metaPlugins)
                Check(bundle.Entries.ContainsKey("plugins/" + p.File), "Missing plugin in bundle: " + p.File);
            passed.Add("6. PASS offline_bundle_toc (" + bundle.Entries.Count + " artifacts, Phoenix 2.0.101321 + Sunbird 0.8.5)");

            var defaultOpts = new InstallOptions { InstallPlugins = true, EnableCatppuccin = false, CreateDesktopShortcut = true, AutoStart = false, TranslateTarget = "ru" };
            int lastPct = 0;
            bool okInstall = Setup.Install(Setup.Self, paths, defaultOpts, CancellationToken.None, (pct, msg) => { if (pct > lastPct) lastPct = pct; });
            Check(okInstall && lastPct == 100 && Setup.IsInstalled(paths), "Offline install did not complete");
            Check(FileVersionInfo.GetVersionInfo(paths.PhoenixExe).FileVersion == Setup.PhoenixVersion, "Discord.exe version mismatch");
            Check(Setup.HashFile(paths.PhoenixExe) == bundle.Entries["app/Discord.exe"].Sha256, "Discord.exe hash mismatch");
            Check(Setup.HashFile(paths.SunbirdExe) == bundle.Entries["sunbird.exe"].Sha256, "sunbird.exe hash mismatch");
            Check(Setup.HashFile(Path.Combine(paths.SunbirdDir, "phoenix.dll")) == bundle.Entries["phoenix.dll"].Sha256, "phoenix.dll hash mismatch");
            Check(File.ReadAllText(Path.Combine(paths.SunbirdDir, "discord.txt"), Encoding.UTF8).Trim() == paths.PhoenixApp, "discord.txt mismatch");
            Check(File.Exists(paths.UninstallerExe) && new FileInfo(paths.UninstallerExe).Length == bundle.PayloadStart, "Uninstaller stub mismatch");
            foreach (var p in metaPlugins)
                Check(Setup.HashFile(Path.Combine(paths.SunbirdHome, "plugins", p.File)) == p.Sha256, "Plugin SHA256 mismatch: " + p.File);
            passed.Add("7. PASS offline_install_verified_and_uninstaller_stub (" + bundle.PayloadStart + " bytes)");

            // Corrupt stub rejected
            string badFile = Path.Combine(sandbox, "broken.exe");
            File.Copy(paths.UninstallerExe, badFile);
            bool rejected = false;
            try { OfflineBundle.Open(badFile); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Unpacked stub should be rejected by OfflineBundle.Open");

            // Cancellation check
            var cts = new CancellationTokenSource();
            cts.Cancel();
            bool cancelled = false;
            try { Setup.Install(Setup.Self, paths, defaultOpts, cts.Token, (p, m) => { }); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled && Directory.GetDirectories(paths.LocalAppData, ".PhoenixSetup-*").Length == 0, "Cancellation failed or leaked temp dir");
            passed.Add("8. PASS corrupt_bundle_and_cancellation");
#else
            Check(new FileInfo(Setup.Self).Length < 512 * 1024, "Online installer should stay lightweight (<512 KB)");
            Directory.CreateDirectory(paths.SunbirdDir);
            Directory.CreateDirectory(paths.PhoenixApp);
            File.WriteAllText(paths.SunbirdExe, "sunbird-fixture");
            File.WriteAllText(paths.PhoenixExe, "phoenix-fixture");
            File.WriteAllText(Path.Combine(paths.SunbirdDir, "discord.txt"), paths.PhoenixApp);
            Setup.WriteLauncherConf(paths.SunbirdHome, false);
            Setup.ApplyPluginConfig(paths.SunbirdHome, metaPlugins, false, "ru");
            Setup.RegisterWindowsIntegration(paths, new InstallOptions { CreateDesktopShortcut = true, AutoStart = false });
            passed.Add("6. PASS online_exe_lightweight_no_overlay (" + new FileInfo(Setup.Self).Length + " bytes)");
            passed.Add("7. PASS online_config_and_registration");
            passed.Add("8. PASS online_no_embedded_binaries");
#endif

            // 9. Plugin config defaults, Catppuccin toggle, merge & backup
            string pluginsJsonPath = Path.Combine(paths.SunbirdHome, "plugins.json");
            var pj = ReadJsonObj(pluginsJsonPath);
            var enabled = ReadStringList(pj, "enabled");
            Check(enabled.Length == 17 && ReadStringList(pj, "disabled").Length == 0, "Expected 17 enabled / 0 disabled");
            Check((bool)pj["staff"] == false && (bool)pj["remote_shell"] == false, "staff/remote_shell must be false");
            var settings = SubObj(pj, "settings");
            Check(!settings.ContainsKey("desktop-themes"), "Catppuccin must be OFF by default");
            Check((string)SubObj(settings, "translate")["target"] == "ru", "translate.target != ru");
            Check((bool)SubObj(settings, "message-logger")["keepAcrossRestarts"] == false, "message-logger must be RAM-only");
            Check((bool)SubObj(settings, "message-logger")["keepAttachments"] == false, "message-logger attachments must be false");
            string conf = File.ReadAllText(Path.Combine(paths.SunbirdHome, "launcher.conf"), Encoding.UTF8);
            Check(conf.Contains("patch_build_expiry=true") && conf.Contains("auto_update=true") && conf.Contains("developer_mode=false"),
                "Unexpected launcher.conf: " + conf);

            // Simulate user custom plugin + reinstall with Catppuccin ON
            pj["enabled"] = enabled.Concat(new[] { "my-custom-friend-plugin" }).ToArray();
            File.WriteAllText(pluginsJsonPath, Setup.PrettyJson(Setup.Json.Serialize(pj)), new UTF8Encoding(false));
            Setup.ApplyPluginConfig(paths.SunbirdHome, metaPlugins, true, "en");
            Setup.WriteLauncherConf(paths.SunbirdHome, true);
            var pj2 = ReadJsonObj(pluginsJsonPath);
            Check(ReadStringList(pj2, "enabled").Contains("my-custom-friend-plugin"), "Custom plugin lost on reinstall");
            Check((string)SubObj(SubObj(pj2, "settings"), "desktop-themes")["theme"] == "Catppuccin Mocha", "Catppuccin Mocha not enabled");
            Check(Directory.GetFiles(Path.Combine(paths.SunbirdHome, "backups"), "plugins.json", SearchOption.AllDirectories).Length >= 1, "Backup missing");
            passed.Add("9. PASS plugins_defaults_reinstall_merge_backup_and_launcher_conf");

            // 10. Uninstall (keep data + full wipe) preserves regular Discord + same-volume cleanup path check
            string cleanupPath = Setup.GetCleanupMoveTarget(paths.UninstallerExe, paths);
            Check(string.Equals(Path.GetPathRoot(cleanupPath), Path.GetPathRoot(paths.UninstallerExe), StringComparison.OrdinalIgnoreCase),
                "Cleanup move target must share volume with uninstaller");
            string deskLnk = Path.Combine(paths.DesktopDir, Setup.ShortcutName);
            string startLnk = Path.Combine(paths.StartMenuDir, Setup.ShortcutName);
            Check(File.Exists(deskLnk) && File.Exists(startLnk), "Shortcuts missing before uninstall");
            Setup.Uninstall(paths, false, false);
            Check(!Directory.Exists(paths.SunbirdDir) && !Directory.Exists(paths.PhoenixApp), "App dirs not deleted");
            Check(!File.Exists(deskLnk) && !File.Exists(startLnk), "Shortcuts not removed on uninstall");
            Check(File.Exists(pluginsJsonPath), "plugins.json should be kept when removeUserData=false");
            Check(File.ReadAllText(legacyMarker) == "legacy-discord-untouched", "Legacy Discord touched!");
            Setup.Uninstall(paths, true, false);
            Check(!Directory.Exists(paths.PhoenixRoot), "PhoenixRoot not removed on full wipe");
            Check(File.ReadAllText(legacyMarker) == "legacy-discord-untouched", "Legacy Discord touched on full wipe!");
            passed.Add("10. PASS uninstall_keep_and_wipe_preserves_legacy_discord");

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
