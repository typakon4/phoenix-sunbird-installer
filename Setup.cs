using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2")]
[assembly: AssemblyTitle("Discord Phoenix + Sunbird Setup")]
[assembly: AssemblyProduct("Discord Phoenix + Sunbird")]
[assembly: AssemblyVersion("2.0.1.0")]
[assembly: AssemblyFileVersion("2.0.1.0")]

internal sealed class InstallPaths
{
    public string LocalAppData;
    public string DesktopDir;
    public string StartMenuDir;
    public bool WriteRegistry;

    public string PhoenixRoot { get { return Path.Combine(LocalAppData, "DiscordPhoenix"); } }
    public string PhoenixApp { get { return Path.Combine(PhoenixRoot, "app"); } }
    public string PhoenixExe { get { return Path.Combine(PhoenixApp, "Discord.exe"); } }
    public string SunbirdHome { get { return Path.Combine(PhoenixRoot, "sunbird"); } }
    public string SunbirdDir { get { return Path.Combine(LocalAppData, "Sunbird"); } }
    public string SunbirdExe { get { return Path.Combine(SunbirdDir, "sunbird.exe"); } }
    public string UninstallerExe { get { return Path.Combine(SunbirdDir, "Phoenix-Sunbird-Uninstall.exe"); } }

    public static InstallPaths Default()
    {
        return new InstallPaths {
            LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            StartMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            WriteRegistry = true
        };
    }

    public static InstallPaths ForSandbox(string root)
    {
        return new InstallPaths {
            LocalAppData = Path.Combine(root, "LocalAppData"),
            DesktopDir = Path.Combine(root, "Desktop"),
            StartMenuDir = Path.Combine(root, "StartMenu"),
            WriteRegistry = false
        };
    }
}

internal sealed class InstallOptions
{
    public bool InstallPlugins = true;
    public bool EnableCatppuccin = false;
    public bool CreateDesktopShortcut = true;
    public bool AutoStart = false;
    public string TranslateTarget = "ru";
}

internal static class Loc
{
    public static bool IsRu = string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "ru", StringComparison.OrdinalIgnoreCase);
    public static string T(string ru, string en) { return IsRu ? ru : en; }
}

internal sealed class BundleEntry
{
    public string Name;
    public long Offset;
    public long StoredSize;
    public long RawSize;
    public bool Gzip;
    public string Sha256;
}

internal sealed class SubStream : Stream
{
    readonly Stream inner;
    readonly long start;
    readonly long length;
    long pos;

    public SubStream(Stream inner, long start, long length)
    {
        this.inner = inner;
        this.start = start;
        this.length = length;
        this.inner.Seek(start, SeekOrigin.Begin);
    }

    public override bool CanRead { get { return true; } }
    public override bool CanSeek { get { return false; } }
    public override bool CanWrite { get { return false; } }
    public override long Length { get { return length; } }
    public override long Position { get { return pos; } set { throw new NotSupportedException(); } }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
    public override void SetLength(long value) { throw new NotSupportedException(); }
    public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        long remaining = length - pos;
        if (remaining <= 0) return 0;
        int toRead = (int)Math.Min(count, remaining);
        int read = inner.Read(buffer, offset, toRead);
        pos += read;
        return read;
    }
}

internal sealed class OfflineBundle
{
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("PXSBBND1");
    public const int FooterSize = 64;

    public string BundlePath;
    public long PayloadStart;
    public string PhoenixVersion;
    public string SunbirdVersion;
    public string SunbirdBuild;
    public Dictionary<string, BundleEntry> Entries = new Dictionary<string, BundleEntry>(StringComparer.OrdinalIgnoreCase);

    public static OfflineBundle Open(string path)
    {
        Setup.Require(File.Exists(path), "Файл установщика не найден.");
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Setup.Require(fs.Length > FooterSize + 1024, "Файл установщика неполный или повреждён.");
            fs.Seek(fs.Length - FooterSize, SeekOrigin.Begin);
            var footer = new byte[FooterSize];
            int got = fs.Read(footer, 0, FooterSize);
            Setup.Require(got == FooterSize, "Не удалось прочитать заголовок офлайн-архива.");

            for (int i = 0; i < 8; i++)
                Setup.Require(footer[i] == Magic[i], "Внутри EXE нет офлайн-пакета. Пересоберите установщик через BUILD.cmd.");

            long payloadStart = BitConverter.ToInt64(footer, 8);
            long tocStart = BitConverter.ToInt64(footer, 16);
            long tocLength = BitConverter.ToInt64(footer, 24);
            var expectedTocHash = new byte[32];
            Array.Copy(footer, 32, expectedTocHash, 0, 32);

            Setup.Require(payloadStart > 1024 && tocStart >= payloadStart && tocLength > 2 && tocLength < 10 * 1024 * 1024,
                "Офлайн-пакет повреждён (некорректная структура).");
            Setup.Require(tocStart + tocLength + FooterSize == fs.Length,
                "Офлайн-пакет усечён или повреждён. Скачайте установщик заново.");

            fs.Seek(tocStart, SeekOrigin.Begin);
            var tocBytes = new byte[tocLength];
            int totalRead = 0;
            while (totalRead < tocBytes.Length)
            {
                int n = fs.Read(tocBytes, totalRead, tocBytes.Length - totalRead);
                Setup.Require(n > 0, "Неожиданный конец файла при чтении оглавления.");
                totalRead += n;
            }

            using (var sha = SHA256.Create())
            {
                var actualHash = sha.ComputeHash(tocBytes);
                Setup.Require(actualHash.SequenceEqual(expectedTocHash), "Контрольная сумма оглавления не совпала. Файл повреждён.");
            }

            var meta = Setup.Json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(tocBytes));
            Setup.Require(Convert.ToInt32(meta["format"]) == 1, "Неподдерживаемый формат офлайн-пакета.");

            var bundle = new OfflineBundle {
                BundlePath = path,
                PayloadStart = payloadStart,
                PhoenixVersion = (string)meta["phoenixVersion"],
                SunbirdVersion = (string)meta["sunbirdVersion"],
                SunbirdBuild = (string)meta["sunbirdBuild"]
            };

            foreach (Dictionary<string, object> item in (System.Collections.IEnumerable)meta["entries"])
            {
                var entry = new BundleEntry {
                    Name = (string)item["name"],
                    Offset = Convert.ToInt64(item["offset"]),
                    StoredSize = Convert.ToInt64(item["storedSize"]),
                    RawSize = Convert.ToInt64(item["rawSize"]),
                    Gzip = (bool)item["gzip"],
                    Sha256 = (string)item["sha256"]
                };
                Setup.Require(entry.Offset >= 0 && entry.StoredSize >= 0 && payloadStart + entry.Offset + entry.StoredSize <= tocStart,
                    "Повреждённое смещение ресурса: " + entry.Name);
                bundle.Entries[entry.Name] = entry;
            }
            return bundle;
        }
    }

    public void ExtractEntry(string name, string targetPath, CancellationToken token, Action<long, long> progress)
    {
        BundleEntry entry;
        Setup.Require(Entries.TryGetValue(name, out entry), "В пакете отсутствует файл: " + name);
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath));

        string partial = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string actualSha;
            using (var fs = new FileStream(BundlePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sub = new SubStream(fs, PayloadStart + entry.Offset, entry.StoredSize))
            using (var input = entry.Gzip ? (Stream)new GZipStream(sub, CompressionMode.Decompress) : sub)
            using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var sha = SHA256.Create())
            {
                var buffer = new byte[512 * 1024];
                long written = 0;
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    written += count;
                    Setup.Require(written <= entry.RawSize, "Размер распакованного файла превысил ожидаемый: " + name);
                    sha.TransformBlock(buffer, 0, count, null, 0);
                    output.Write(buffer, 0, count);
                    if (progress != null) progress(written, entry.RawSize);
                }
                Setup.Require(written == entry.RawSize, "Файл распакован не полностью: " + name);
                sha.TransformFinalBlock(new byte[0], 0, 0);
                actualSha = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }

            Setup.Require(string.Equals(actualSha, entry.Sha256, StringComparison.OrdinalIgnoreCase),
                "Проверка целостности SHA-256 не пройдена для " + name + ". Установщик повреждён.");

            if (File.Exists(targetPath)) File.Replace(partial, targetPath, null);
            else File.Move(partial, targetPath);
        }
        finally
        {
            if (File.Exists(partial))
            {
                try { File.Delete(partial); } catch { }
            }
        }
    }

    public void WriteUninstallerStub(string targetPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
        string temp = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var src = new FileStream(BundlePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var dst = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                long remaining = PayloadStart;
                bool first = true;
                while (remaining > 0)
                {
                    int toRead = (int)Math.Min(buffer.Length, remaining);
                    int got = src.Read(buffer, 0, toRead);
                    Setup.Require(got > 0, "Не удалось записать деинсталлятор.");
                    if (first)
                    {
                        Setup.Require(got >= 2 && buffer[0] == (byte)'M' && buffer[1] == (byte)'Z', "Некорректный PE-заголовок установщика.");
                        first = false;
                    }
                    dst.Write(buffer, 0, got);
                    remaining -= got;
                }
            }
            if (File.Exists(targetPath)) File.Replace(temp, targetPath, null);
            else File.Move(temp, targetPath);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { }
            }
        }
    }
}

internal sealed class PluginInfo
{
    public string Id;
    public string File;
    public string Sha256;
    public long Bytes;
    public string Description;
    public string DescriptionEn;
    public string LocalizedDesc { get { return Loc.IsRu ? Description : (string.IsNullOrEmpty(DescriptionEn) ? Description : DescriptionEn); } }
}

internal static class Setup
{
    internal const string PhoenixVersion = "0.1.0.2498";
    internal const string SunbirdVersion = "0.8.0";
    internal const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PhoenixSunbird";
    internal const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ShortcutName = "Discord Phoenix.lnk";
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

    internal static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

    internal static void Require(bool value, string error)
    {
        if (!value) throw new InvalidOperationException(error);
    }

    internal static string Quote(string value) { return "\"" + value + "\""; }

    internal static string HashFile(string file)
    {
        using (var stream = File.OpenRead(file))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    internal static string TextResource(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var reader = new StreamReader(stream, Encoding.UTF8))
            return reader.ReadToEnd();
    }

    internal static PluginInfo[] LoadPluginsMeta()
    {
        var preset = Json.Deserialize<Dictionary<string, object>>(TextResource("Preset"));
        var list = new List<PluginInfo>();
        foreach (Dictionary<string, object> item in (System.Collections.IEnumerable)preset["plugin_artifacts"])
        {
            list.Add(new PluginInfo {
                Id = (string)item["id"],
                File = (string)item["file"],
                Sha256 = (string)item["sha256"],
                Bytes = Convert.ToInt64(item["bytes"]),
                Description = item.ContainsKey("desc") ? (string)item["desc"] : "",
                DescriptionEn = item.ContainsKey("desc_en") ? (string)item["desc_en"] : ""
            });
        }
        Require(list.Count == 17, "В профиле должно быть ровно 17 плагинов.");
        return list.ToArray();
    }

    internal static void RejectLinks(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir != null; dir = dir.Parent)
            if (dir.Exists) Require((dir.Attributes & FileAttributes.ReparsePoint) == 0, "Установка через символическую ссылку не поддерживается: " + dir.FullName);
    }

    internal static bool IsInstalled(InstallPaths paths)
    {
        return File.Exists(paths.SunbirdExe) && File.Exists(paths.PhoenixExe);
    }

    internal static Process[] FindRunningProcesses(InstallPaths paths)
    {
        var found = new List<Process>();
        string appPrefix = Path.GetFullPath(paths.PhoenixApp).TrimEnd('\\') + "\\";
        string sunbirdPrefix = Path.GetFullPath(paths.SunbirdDir).TrimEnd('\\') + "\\";
        int selfId = Process.GetCurrentProcess().Id;

        foreach (var p in Process.GetProcesses())
        {
            bool keep = false;
            try
            {
                if (p.Id == selfId) continue;
                var mod = p.MainModule;
                if (mod == null) continue;
                string file = Path.GetFullPath(mod.FileName);
                if (file.StartsWith(appPrefix, StringComparison.OrdinalIgnoreCase) ||
                    file.StartsWith(sunbirdPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(p);
                    keep = true;
                }
            }
            catch { }
            finally { if (!keep) p.Dispose(); }
        }
        return found.ToArray();
    }

    internal static void StopRunningProcesses(InstallPaths paths)
    {
        var procs = FindRunningProcesses(paths);
        try
        {
            foreach (var p in procs)
            {
                try { if (!p.HasExited) p.CloseMainWindow(); } catch { }
            }
            var deadline = DateTime.UtcNow.AddSeconds(3);
            foreach (var p in procs)
            {
                int left = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalMilliseconds);
                try { if (!p.HasExited) p.WaitForExit(left); } catch { }
            }
            foreach (var p in procs)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.Kill();
                        p.WaitForExit(4000);
                    }
                }
                catch { }
            }
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
        Thread.Sleep(250);
    }

    internal static string RunTar(string arguments, CancellationToken token)
    {
        string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        Require(File.Exists(tar), "Не найден системный Windows tar.exe. Требуется актуальная Windows 10 или Windows 11.");

        var info = new ProcessStartInfo(tar, arguments) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var process = Process.Start(info))
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            while (!process.WaitForExit(100))
            {
                if (token.IsCancellationRequested)
                {
                    try { process.Kill(); } catch { }
                    try { process.WaitForExit(2000); } catch { }
                    token.ThrowIfCancellationRequested();
                }
            }
            token.ThrowIfCancellationRequested();
            Require(process.ExitCode == 0,
                "Windows tar не смог распаковать архив клиента. Проверьте обновления Windows (поддержка Zstandard).\n" + stderr.GetAwaiter().GetResult());
            return stdout.GetAwaiter().GetResult();
        }
    }

    internal static void ExtractPhoenixArchive(string archive, string targetDir, CancellationToken token, Action<int, string> report, int startPct, int endPct)
    {
        report(startPct, "Проверка структуры архива Discord Phoenix…");
        string listing = RunTar("-tf " + Quote(archive), token);
        string[] lines = listing.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        string fullTarget = Path.GetFullPath(targetDir).TrimEnd('\\') + "\\";

        foreach (var entry in lines)
        {
            string normalized = Path.GetFullPath(Path.Combine(targetDir, entry.Replace('/', Path.DirectorySeparatorChar)));
            Require(normalized.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase),
                "Архив содержит недопустимый путь вне папки установки.");
        }

        Directory.CreateDirectory(targetDir);
        string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        var info = new ProcessStartInfo(tar, "-xvf " + Quote(archive) + " -C " + Quote(targetDir)) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        int totalEntries = Math.Max(1, lines.Length);
        int done = 0;
        var errBuf = new StringBuilder();

        using (var process = Process.Start(info))
        {
            process.OutputDataReceived += (s, e) => {
                if (e.Data != null)
                {
                    int c = Interlocked.Increment(ref done);
                    int pct = startPct + (int)((long)Math.Min(c, totalEntries) * (endPct - startPct) / totalEntries);
                    if (c % 5 == 0 || c == totalEntries)
                        report(pct, "Распаковка клиента Discord Phoenix… (" + Math.Min(c, totalEntries) + " / " + totalEntries + ")");
                }
            };
            process.ErrorDataReceived += (s, e) => {
                if (e.Data == null) return;
                // bsdtar -xvf writes verbose progress lines ("x filename") to stderr on Windows!
                if (e.Data.StartsWith("x "))
                {
                    int c = Interlocked.Increment(ref done);
                    int pct = startPct + (int)((long)Math.Min(c, totalEntries) * (endPct - startPct) / totalEntries);
                    if (c % 5 == 0 || c == totalEntries)
                        report(pct, "Распаковка клиента Discord Phoenix… (" + Math.Min(c, totalEntries) + " / " + totalEntries + ")");
                }
                else
                {
                    lock (errBuf) { if (errBuf.Length < 4000) errBuf.AppendLine(e.Data); }
                }
            };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            while (!process.WaitForExit(100))
            {
                if (token.IsCancellationRequested)
                {
                    try { process.Kill(); } catch { }
                    try { process.WaitForExit(2000); } catch { }
                    token.ThrowIfCancellationRequested();
                }
            }
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            Require(process.ExitCode == 0,
                "Ошибка распаковки Discord Phoenix (код " + process.ExitCode + ").\n" + errBuf.ToString());
        }
    }

    internal static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        RejectLinks(Path.GetDirectoryName(path));
        Require(!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0,
            "Файл является символической ссылкой и не будет перезаписан: " + path);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp)) { try { File.Delete(temp); } catch { } }
        }
    }

    internal static string PrettyJson(string compact)
    {
        var sb = new StringBuilder(compact.Length * 2);
        int indent = 0;
        bool inString = false;
        bool escape = false;
        for (int i = 0; i < compact.Length; i++)
        {
            char c = compact[i];
            if (inString)
            {
                sb.Append(c);
                if (escape) escape = false;
                else if (c == '\\') escape = true;
                else if (c == '"') inString = false;
                continue;
            }
            switch (c)
            {
                case '"':
                    inString = true;
                    sb.Append(c);
                    break;
                case '{':
                case '[':
                    sb.Append(c);
                    if (i + 1 < compact.Length && compact[i + 1] != (c == '{' ? '}' : ']'))
                    {
                        indent++;
                        sb.Append("\r\n");
                        sb.Append(' ', indent * 2);
                    }
                    break;
                case '}':
                case ']':
                    if (i > 0 && compact[i - 1] != (c == '}' ? '{' : '['))
                    {
                        indent = Math.Max(0, indent - 1);
                        sb.Append("\r\n");
                        sb.Append(' ', indent * 2);
                    }
                    sb.Append(c);
                    break;
                case ',':
                    sb.Append(",\r\n");
                    sb.Append(' ', indent * 2);
                    break;
                case ':':
                    sb.Append(": ");
                    break;
                default:
                    if (!char.IsWhiteSpace(c)) sb.Append(c);
                    break;
            }
        }
        sb.Append("\r\n");
        return sb.ToString();
    }

    internal static void WriteLauncherConf(string sunbirdHome, bool autoStart)
    {
        Directory.CreateDirectory(sunbirdHome);
        string confPath = Path.Combine(sunbirdHome, "launcher.conf");
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "onboarded", "true" },
            { "auto_start", autoStart ? "true" : "false" },
            { "start_minimized", "false" },
            { "auto_update", "true" },
            { "patch_build_expiry", "true" },
            { "developer_mode", "false" },
            { "channel", "stable" }
        };
        var order = new List<string> { "onboarded", "auto_start", "start_minimized", "auto_update", "patch_build_expiry", "developer_mode", "channel" };

        if (File.Exists(confPath))
        {
            foreach (var rawLine in File.ReadAllLines(confPath, Encoding.UTF8))
            {
                string line = rawLine.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (!order.Contains(k, StringComparer.OrdinalIgnoreCase)) order.Add(k);
                if (!k.Equals("onboarded", StringComparison.OrdinalIgnoreCase) &&
                    !k.Equals("auto_start", StringComparison.OrdinalIgnoreCase) &&
                    !k.Equals("auto_update", StringComparison.OrdinalIgnoreCase) &&
                    !k.Equals("patch_build_expiry", StringComparison.OrdinalIgnoreCase))
                {
                    values[k] = v;
                }
            }
        }

        var sb = new StringBuilder();
        foreach (var key in order)
            sb.Append(key).Append('=').Append(values[key]).Append('\n');
        WriteAtomic(confPath, new UTF8Encoding(false).GetBytes(sb.ToString()));
    }

    internal static void ApplyPluginsAndSettings(
        string sunbirdHome,
        OfflineBundle bundle,
        bool enableCatppuccin,
        string translateTarget,
        CancellationToken token,
        Action<int, string> report,
        int startPct,
        int endPct)
    {
        var plugins = LoadPluginsMeta();
        string pluginsDir = Path.Combine(sunbirdHome, "plugins");
        Directory.CreateDirectory(pluginsDir);

        for (int i = 0; i < plugins.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var p = plugins[i];
            string target = Path.Combine(pluginsDir, p.File);
            int pct = startPct + (i * (endPct - startPct) / plugins.Length);
            report(pct, Loc.T("Установка плагинов… (", "Installing plugins… (") + (i + 1) + " / " + plugins.Length + ": " + p.Id + ")");
            bundle.ExtractEntry("plugins/" + p.File, target, token, null);
        }

        string jsonPath = Path.Combine(sunbirdHome, "plugins.json");
        byte[] oldBytes = File.Exists(jsonPath) ? File.ReadAllBytes(jsonPath) : null;
        Dictionary<string, object> root;

        if (oldBytes != null)
        {
            string backupDir = Path.Combine(sunbirdHome, "backups", "installer-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(backupDir);
            File.WriteAllBytes(Path.Combine(backupDir, "plugins.json"), oldBytes);
            try
            {
                root = Json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(oldBytes).TrimStart('\uFEFF'))
                    ?? new Dictionary<string, object>();
            }
            catch
            {
                root = new Dictionary<string, object>();
            }
        }
        else
        {
            root = new Dictionary<string, object>();
        }

        var enabled = new List<string>();
        if (root.ContainsKey("enabled") && root["enabled"] is System.Collections.IEnumerable && !(root["enabled"] is string))
            enabled.AddRange(((System.Collections.IEnumerable)root["enabled"]).Cast<object>().Select(x => Convert.ToString(x)));

        var disabled = new List<string>();
        if (root.ContainsKey("disabled") && root["disabled"] is System.Collections.IEnumerable && !(root["disabled"] is string))
            disabled.AddRange(((System.Collections.IEnumerable)root["disabled"]).Cast<object>().Select(x => Convert.ToString(x)));

        var enabledSet = new HashSet<string>(enabled, StringComparer.Ordinal);
        var disabledSet = new HashSet<string>(disabled, StringComparer.Ordinal);

        foreach (var p in plugins)
        {
            disabledSet.Remove(p.Id);
            if (enabledSet.Add(p.Id)) enabled.Add(p.Id);
        }

        var settings = root.ContainsKey("settings") ? root["settings"] as Dictionary<string, object> : null;
        if (settings == null) settings = new Dictionary<string, object>();

        Action<string, string, object, bool> setOpt = (pluginId, key, val, force) => {
            Dictionary<string, object> sec = settings.ContainsKey(pluginId) ? settings[pluginId] as Dictionary<string, object> : null;
            if (sec == null)
            {
                sec = new Dictionary<string, object>();
                settings[pluginId] = sec;
            }
            if (force || !sec.ContainsKey(key)) sec[key] = val;
        };

        // Optional Catppuccin Mocha theme (unchecked by default)
        if (enableCatppuccin)
        {
            setOpt("desktop-themes", "theme", "Catppuccin Mocha", true);
        }

        // Curated plugin settings matching owner's working setup (safe defaults, no personal data)
        setOpt("no-telemetry", "science", true, false);
        setOpt("no-telemetry", "metrics", true, false);

        setOpt("spotify-tweaks", "keepPlayingInVoice", true, false);
        setOpt("spotify-tweaks", "keepActivityWhenIdle", true, false);

        setOpt("translate", "channels", "", false);
        setOpt("translate", "target", string.IsNullOrEmpty(translateTarget) ? "ru" : translateTarget, false);
        setOpt("translate", "service", "google", false);

        setOpt("fakenitro", "enableStreamQualityBypass", true, false);
        setOpt("fakenitro", "enableAppearanceBypass", true, false);
        setOpt("fakenitro", "emojiSize", "48", false);
        setOpt("fakenitro", "useHyperLinks", true, false);
        setOpt("fakenitro", "hyperLinkText", "{{NAME}}", false);
        setOpt("fakenitro", "stickerSize", "160", false);
        setOpt("fakenitro", "renderFakeEmojis", true, false);
        setOpt("fakenitro", "renderFakeStickers", true, false);
        setOpt("fakenitro", "renderFakeGifs", true, false);
        setOpt("fakenitro", "renderOwnMessages", false, false);
        setOpt("fakenitro", "forceFake", false, false);

        setOpt("message-logger", "keepDeleted", true, false);
        setOpt("message-logger", "keepEdits", true, false);
        setOpt("message-logger", "keepAttachments", false, false);
        setOpt("message-logger", "ignoreBots", false, false);
        setOpt("message-logger", "ignoreSelf", false, false);
        setOpt("message-logger", "ignoreUsers", "", false);
        setOpt("message-logger", "ignoreChannels", "", false);
        setOpt("message-logger", "ignoreGuilds", "", false);
        setOpt("message-logger", "keepAcrossRestarts", false, false);

        setOpt("ShowHiddenThings", "showTimeouts", false, false);
        setOpt("ShowHiddenThings", "showInvitesPaused", true, false);

        setOpt("no-ads", "nitro", true, false);
        setOpt("no-ads", "shop", true, false);
        setOpt("no-ads", "quests", true, false);
        setOpt("no-ads", "gift", true, false);

        setOpt("more-quick-reactions", "count", 5, false);

        root["disabled"] = disabledSet.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        root["enabled"] = enabled.Distinct(StringComparer.Ordinal).ToArray();
        root["settings"] = settings;
        if (!root.ContainsKey("staff")) root["staff"] = false;
        if (!root.ContainsKey("remote_shell")) root["remote_shell"] = false;

        string formatted = PrettyJson(Json.Serialize(root));
        WriteAtomic(jsonPath, new UTF8Encoding(false).GetBytes(formatted));
    }

    internal static void CreateShortcut(string shortcutPath, string targetExe, string workingDir, string iconLocation, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link = shell.CreateShortcut(shortcutPath);
        link.TargetPath = targetExe;
        link.WorkingDirectory = workingDir;
        link.IconLocation = iconLocation;
        link.Description = description;
        link.Save();
    }

    internal static void RemoveShortcutIfOwned(string shortcutPath, string expectedTarget)
    {
        if (!File.Exists(shortcutPath)) return;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(shortcutPath);
            string target = (string)link.TargetPath;
            if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(expectedTarget), StringComparison.OrdinalIgnoreCase))
                File.Delete(shortcutPath);
        }
        catch { }
    }

    internal static void RegisterWindowsIntegration(InstallPaths paths, InstallOptions opts)
    {
        string iconLoc = paths.PhoenixExe + ",0";
        CreateShortcut(
            Path.Combine(paths.StartMenuDir, ShortcutName),
            paths.SunbirdExe,
            paths.SunbirdDir,
            iconLoc,
            "Discord Phoenix + Sunbird");

        string desktopLnk = Path.Combine(paths.DesktopDir, ShortcutName);
        if (opts.CreateDesktopShortcut)
        {
            CreateShortcut(desktopLnk, paths.SunbirdExe, paths.SunbirdDir, iconLoc, "Discord Phoenix + Sunbird");
        }

        if (!paths.WriteRegistry) return;

        using (var runKey = Registry.CurrentUser.CreateSubKey(RunRegKey))
        {
            if (runKey != null)
            {
                if (opts.AutoStart) runKey.SetValue("Sunbird", Quote(paths.SunbirdExe));
                else
                {
                    var cur = runKey.GetValue("Sunbird") as string;
                    if (!string.IsNullOrEmpty(cur) && cur.IndexOf(paths.SunbirdExe, StringComparison.OrdinalIgnoreCase) >= 0)
                        runKey.DeleteValue("Sunbird", false);
                }
            }
        }

        using (var uninstKey = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
        {
            if (uninstKey != null)
            {
                uninstKey.SetValue("DisplayName", "Discord Phoenix + Sunbird");
                uninstKey.SetValue("DisplayVersion", PhoenixVersion + " / " + SunbirdVersion);
                uninstKey.SetValue("Publisher", "Phoenix + Sunbird Friends Pack");
                uninstKey.SetValue("DisplayIcon", iconLoc);
                uninstKey.SetValue("InstallLocation", paths.PhoenixRoot);
                uninstKey.SetValue("UninstallString", Quote(paths.UninstallerExe) + " --uninstall");
                uninstKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                uninstKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                uninstKey.SetValue("EstimatedSize", 760000, RegistryValueKind.DWord);
            }
        }
    }

    internal static void SwapDirectoryAtomic(string stagedDir, string finalDir)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(finalDir));
        string backup = null;
        if (Directory.Exists(finalDir))
        {
            backup = finalDir + ".old-" + Guid.NewGuid().ToString("N");
            Directory.Move(finalDir, backup);
        }
        try
        {
            Directory.Move(stagedDir, finalDir);
        }
        catch
        {
            if (backup != null && Directory.Exists(backup) && !Directory.Exists(finalDir))
            {
                try { Directory.Move(backup, finalDir); } catch { }
            }
            throw;
        }
        if (backup != null && Directory.Exists(backup))
        {
            try { Directory.Delete(backup, true); } catch { }
        }
    }

    internal static void Install(
        string bundleExe,
        InstallPaths paths,
        InstallOptions opts,
        CancellationToken token,
        Action<int, string> report)
    {
        token.ThrowIfCancellationRequested();
        RejectLinks(paths.LocalAppData);
        RejectLinks(paths.PhoenixRoot);
        RejectLinks(paths.SunbirdDir);
        Directory.CreateDirectory(paths.LocalAppData);

        long freeBytes = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(paths.LocalAppData))).AvailableFreeSpace;
        Require(freeBytes >= 1400L * 1024 * 1024,
            "Недостаточно свободного места на диске (требуется минимум 1.4 ГБ).");

        report(2, Loc.T("Проверка целостности офлайн-установщика…", "Verifying offline bundle integrity…"));
        var bundle = OfflineBundle.Open(bundleExe);

        string work = Path.Combine(paths.LocalAppData, ".PhoenixSetup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            string setupArchive = Path.Combine(work, "phoenix-setup.exe");
            long lastReportedMb = -1;
            bundle.ExtractEntry("phoenix-setup.exe", setupArchive, token, (done, total) => {
                long mb = done / (1024 * 1024);
                if (mb != lastReportedMb)
                {
                    lastReportedMb = mb;
                    int pct = 3 + (int)(done * 35 / Math.Max(1, total));
                    report(pct, string.Format(Loc.T("Извлечение архива клиента… ({0} / {1} МБ)", "Extracting client archive… ({0} / {1} MB)"), mb, total / (1024 * 1024)));
                }
            });

            string stagedApp = Path.Combine(work, "app");
            ExtractPhoenixArchive(setupArchive, stagedApp, token, report, 38, 76);

            string stagedDiscord = Path.Combine(stagedApp, "Discord.exe");
            Require(File.Exists(stagedDiscord), Loc.T("В распакованном архиве не найден Discord.exe.", "Discord.exe not found in extracted archive."));
            Require(FileVersionInfo.GetVersionInfo(stagedDiscord).FileVersion == PhoenixVersion,
                Loc.T("Версия Discord Phoenix не соответствует ожидаемой (", "Discord Phoenix version mismatch (expected ") + PhoenixVersion + ").");

            token.ThrowIfCancellationRequested();
            report(78, Loc.T("Установка файлов Discord Phoenix…", "Installing Discord Phoenix files…"));
            Directory.CreateDirectory(paths.PhoenixRoot);
            SwapDirectoryAtomic(stagedApp, paths.PhoenixApp);

            token.ThrowIfCancellationRequested();
            report(82, Loc.T("Установка загрузчика Sunbird ", "Installing Sunbird loader ") + SunbirdVersion + "…");
            Directory.CreateDirectory(paths.SunbirdDir);
            bundle.ExtractEntry("sunbird.exe", paths.SunbirdExe, token, null);
            bundle.ExtractEntry("phoenix.dll", Path.Combine(paths.SunbirdDir, "phoenix.dll"), token, null);
            bundle.ExtractEntry("version.txt", Path.Combine(paths.SunbirdDir, "version.txt"), token, null);
            bundle.WriteUninstallerStub(paths.UninstallerExe);

            token.ThrowIfCancellationRequested();
            report(87, Loc.T("Настройка Sunbird…", "Configuring Sunbird…"));
            WriteLauncherConf(paths.SunbirdHome, opts.AutoStart);

            if (opts.InstallPlugins)
            {
                ApplyPluginsAndSettings(paths.SunbirdHome, bundle, opts.EnableCatppuccin, opts.TranslateTarget, token, report, 88, 96);
            }

            token.ThrowIfCancellationRequested();
            report(97, Loc.T("Создание ярлыков и регистрация в Windows…", "Creating shortcuts & registering uninstaller…"));
            RegisterWindowsIntegration(paths, opts);
            report(100, Loc.T("Установка успешно завершена!", "Installation complete!"));
        }
        finally
        {
            if (Directory.Exists(work))
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }

    internal static void Uninstall(InstallPaths paths, bool removeUserData)
    {
        StopRunningProcesses(paths);

        RemoveShortcutIfOwned(Path.Combine(paths.DesktopDir, ShortcutName), paths.SunbirdExe);
        RemoveShortcutIfOwned(Path.Combine(paths.StartMenuDir, ShortcutName), paths.SunbirdExe);

        if (paths.WriteRegistry)
        {
            try
            {
                using (var runKey = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (runKey != null)
                    {
                        var cur = runKey.GetValue("Sunbird") as string;
                        if (!string.IsNullOrEmpty(cur) && cur.IndexOf(paths.SunbirdExe, StringComparison.OrdinalIgnoreCase) >= 0)
                            runKey.DeleteValue("Sunbird", false);
                    }
                }
            }
            catch { }

            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false); } catch { }
        }

        if (Directory.Exists(paths.SunbirdDir))
        {
            RejectLinks(paths.SunbirdDir);
            Directory.Delete(paths.SunbirdDir, true);
        }

        if (removeUserData)
        {
            if (Directory.Exists(paths.PhoenixRoot))
            {
                RejectLinks(paths.PhoenixRoot);
                Directory.Delete(paths.PhoenixRoot, true);
            }
        }
        else if (Directory.Exists(paths.PhoenixApp))
        {
            RejectLinks(paths.PhoenixApp);
            Directory.Delete(paths.PhoenixApp, true);
        }
    }

    internal static void LaunchPhoenix(InstallPaths paths)
    {
        Require(File.Exists(paths.SunbirdExe), "Sunbird не найден. Сначала выполните установку.");
        Process.Start(new ProcessStartInfo(paths.SunbirdExe) {
            WorkingDirectory = paths.SunbirdDir,
            UseShellExecute = true
        });
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (args.Length > 0 && args[0] == "--self-test")
                return SelfTests.Run(args.Length > 1 ? args[1] : "self-test-results.txt");

            if (args.Length > 0 && args[0] == "--screenshot")
            {
                Require(args.Length >= 2, "Missing screenshot output path.");
                for (int i = 2; i < args.Length - 1; i++)
                {
                    if (args[i] == "--lang")
                        Loc.IsRu = string.Equals(args[i + 1], "ru", StringComparison.OrdinalIgnoreCase);
                }
                var previewPaths = new InstallPaths { LocalAppData = "%LOCALAPPDATA%" };
                using (var form = new InstallerForm(previewPaths, true))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(80, 80);
                    form.Shown += (s, e) => {
                        Application.DoEvents();
                        Thread.Sleep(150);
                        Application.DoEvents();
                        using (var bmp = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                            bmp.Save(args[1], ImageFormat.Png);
                        }
                        form.Close();
                    };
                    Application.Run(form);
                }
                return 0;
            }

            if (args.Length > 0 && args[0] == "--uninstall")
            {
                var paths = InstallPaths.Default();
                using (var dlg = new UninstallForm(paths))
                {
                    if (dlg.ShowDialog() != DialogResult.OK) return 0;
                    bool wipe = dlg.RemoveUserData;
                    string tempCopy = Path.Combine(Path.GetTempPath(), "PhoenixSunbird-Remove-" + Guid.NewGuid().ToString("N") + ".exe");
                    File.Copy(Self, tempCopy, true);
                    Process.Start(new ProcessStartInfo(tempCopy, "--remove " + Process.GetCurrentProcess().Id + (wipe ? " --wipe" : "")) {
                        UseShellExecute = false
                    });
                    return 0;
                }
            }

            if (args.Length > 0 && args[0] == "--remove")
            {
                Require(args.Length >= 2, "Некорректные параметры удаления.");
                int parentId = int.Parse(args[1]);
                bool wipe = args.Any(a => a == "--wipe");
                try { using (var parent = Process.GetProcessById(parentId)) parent.WaitForExit(15000); } catch { }

                var paths = InstallPaths.Default();
                Uninstall(paths, wipe);

                MessageBox.Show(
                    wipe
                        ? "Discord Phoenix, Sunbird и все их данные удалены.\nОбычный Discord не затронут."
                        : "Discord Phoenix и Sunbird удалены.\nНастройки и плагины сохранены в " + paths.SunbirdHome + "\nОбычный Discord не затронут.",
                    "Discord Phoenix + Sunbird",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                var cleanup = new ProcessStartInfo(
                    Environment.GetEnvironmentVariable("ComSpec"),
                    "/D /C ping -n 2 127.0.0.1 >nul & del /q \"%PHOENIX_SELF_DEL%\"") {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                cleanup.EnvironmentVariables["PHOENIX_SELF_DEL"] = Self;
                Process.Start(cleanup);
                return 0;
            }

            Require(args.Length == 0, "Неизвестный параметр запуска.");
            Require(Environment.OSVersion.Version.Major >= 10, "Требуется Windows 10 или Windows 11 (x64).");
            Application.Run(new InstallerForm(InstallPaths.Default(), false));
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Discord Phoenix + Sunbird — ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}

internal static class DarkTheme
{
    public static readonly Color BgWindow = Color.FromArgb(30, 31, 34);
    public static readonly Color BgCard = Color.FromArgb(43, 45, 49);
    public static readonly Color BgStrip = Color.FromArgb(35, 36, 40);
    public static readonly Color Border = Color.FromArgb(59, 61, 68);
    public static readonly Color Accent = Color.FromArgb(88, 101, 242);
    public static readonly Color AccentHover = Color.FromArgb(71, 82, 196);
    public static readonly Color AccentDown = Color.FromArgb(60, 69, 165);
    public static readonly Color Green = Color.FromArgb(35, 165, 90);
    public static readonly Color GreenHover = Color.FromArgb(29, 138, 75);
    public static readonly Color Danger = Color.FromArgb(218, 55, 60);
    public static readonly Color DangerHover = Color.FromArgb(184, 42, 47);
    public static readonly Color Secondary = Color.FromArgb(78, 80, 88);
    public static readonly Color SecondaryHover = Color.FromArgb(97, 100, 109);
    public static readonly Color TextPrimary = Color.FromArgb(242, 243, 245);
    public static readonly Color TextSecondary = Color.FromArgb(181, 186, 193);
    public static readonly Color TextMuted = Color.FromArgb(148, 155, 164);
    public static readonly Color Link = Color.FromArgb(124, 156, 255);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyDarkTitleBar(Form form)
    {
        try
        {
            int on = 1;
            if (DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref on, sizeof(int));
        }
        catch { }
    }

    public static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class RoundedPanel : Panel
{
    public Color FillColor = DarkTheme.BgCard;
    public Color BorderColor = DarkTheme.Border;
    public int Radius = 10;

    public RoundedPanel()
    {
        DoubleBuffered = true;
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = DarkTheme.RoundedRect(rect, Radius))
        using (var brush = new SolidBrush(FillColor))
        using (var pen = new Pen(BorderColor, 1f))
        {
            e.Graphics.FillPath(brush, path);
            e.Graphics.DrawPath(pen, path);
        }
    }
}

internal sealed class AccentButton : Control
{
    public Color NormalColor = DarkTheme.Accent;
    public Color HoverColor = DarkTheme.AccentHover;
    public Color DownColor = DarkTheme.AccentDown;
    public Color DisabledColor = Color.FromArgb(62, 65, 74);
    public int Radius = 6;
    bool hover;
    bool pressed;

    public AccentButton()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        ForeColor = Color.White;
        Font = new Font("Segoe UI Semibold", 10f);
        Size = new Size(140, 38);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color bg = !Enabled ? DisabledColor : (pressed ? DownColor : (hover ? HoverColor : NormalColor));
        Color fg = Enabled ? ForeColor : Color.FromArgb(145, 150, 158);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = DarkTheme.RoundedRect(rect, Radius))
        using (var brush = new SolidBrush(bg))
            e.Graphics.FillPath(brush, path);

        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, 0, Width, Height), fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}

internal sealed class SmoothProgressBar : Control
{
    int val;
    public Color BarColor = DarkTheme.Accent;

    public int Value
    {
        get { return val; }
        set { val = Math.Max(0, Math.Min(100, value)); Invalidate(); }
    }

    public SmoothProgressBar()
    {
        DoubleBuffered = true;
        Height = 10;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int r = Height / 2;
        var track = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = DarkTheme.RoundedRect(track, r))
        using (var bg = new SolidBrush(Color.FromArgb(43, 45, 49)))
        using (var pen = new Pen(DarkTheme.Border, 1f))
        {
            e.Graphics.FillPath(bg, path);
            e.Graphics.DrawPath(pen, path);
        }

        if (val > 0)
        {
            int fillW = Math.Max(Height, (int)((Width - 1) * (val / 100.0)));
            var fill = new Rectangle(0, 0, Math.Min(Width - 1, fillW), Height - 1);
            using (var path = DarkTheme.RoundedRect(fill, r))
            using (var brush = new SolidBrush(BarColor))
                e.Graphics.FillPath(brush, path);
        }
    }
}

internal sealed class DarkCheckOption : Control
{
    bool isChecked;
    bool hover;
    public string Title = "";
    public string Subtitle = "";
    public event EventHandler CheckedChanged;

    public bool Checked
    {
        get { return isChecked; }
        set
        {
            if (isChecked == value) return;
            isChecked = value;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }
    }

    public DarkCheckOption()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        BackColor = DarkTheme.BgCard;
        Height = 46;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e)
    {
        if (Enabled) Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(hover && Enabled ? Color.FromArgb(52, 55, 61) : DarkTheme.BgCard))
        using (var path = DarkTheme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 6))
            e.Graphics.FillPath(bg, path);

        int boxSize = 20;
        int boxX = 10;
        int boxY = (Height - boxSize) / 2;
        var boxRect = new Rectangle(boxX, boxY, boxSize, boxSize);

        using (var boxPath = DarkTheme.RoundedRect(boxRect, 5))
        {
            if (isChecked)
            {
                using (var fill = new SolidBrush(Enabled ? DarkTheme.Accent : Color.FromArgb(75, 82, 128)))
                    e.Graphics.FillPath(fill, boxPath);
                using (var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    e.Graphics.DrawLines(pen, new[] {
                        new PointF(boxX + 4.5f, boxY + 10.5f),
                        new PointF(boxX + 8.5f, boxY + 14.5f),
                        new PointF(boxX + 15.5f, boxY + 6.0f)
                    });
                }
            }
            else
            {
                using (var fill = new SolidBrush(Color.FromArgb(30, 31, 34)))
                using (var border = new Pen(hover && Enabled ? DarkTheme.TextSecondary : Color.FromArgb(114, 118, 125), 1.5f))
                {
                    e.Graphics.FillPath(fill, boxPath);
                    e.Graphics.DrawPath(border, boxPath);
                }
            }
        }

        int textX = boxX + boxSize + 12;
        int textW = Math.Max(40, Width - textX - 10);
        Color titleColor = Enabled ? DarkTheme.TextPrimary : DarkTheme.TextMuted;
        Color subColor = DarkTheme.TextMuted;

        using (var titleFont = new Font("Segoe UI Semibold", 9.8f))
        using (var subFont = new Font("Segoe UI", 8.5f))
        {
            TextRenderer.DrawText(e.Graphics, Title, titleFont, new Rectangle(textX, 5, textW, 20), titleColor,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, Subtitle, subFont, new Rectangle(textX, 25, textW, 18), subColor,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

internal sealed class PluginsDialog : Form
{
    public PluginsDialog(Icon icon)
    {
        Text = Loc.T("Набор плагинов (17 шт.)", "Bundled Plugins (17)");
        Icon = icon;
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        ClientSize = new Size(560, 520);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9.5f);

        var header = new Label {
            Text = Loc.T("Все 17 плагинов установятся и настроятся автоматически", "All 17 plugins will be installed and pre-configured automatically"),
            Font = new Font("Segoe UI Semibold", 11f),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(20, 16),
            AutoSize = true
        };
        var sub = new Label {
            Text = Loc.T("Управлять ими позже: Настройки Discord → Sunbird Settings → Plugins", "Manage anytime in: User Settings → Sunbird Settings → Plugins"),
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = DarkTheme.TextMuted,
            Location = new Point(20, 40),
            AutoSize = true
        };

        var listPanel = new Panel {
            Location = new Point(20, 68),
            Size = new Size(520, 386),
            BackColor = DarkTheme.BgCard,
            AutoScroll = true
        };

        var plugins = Setup.LoadPluginsMeta();
        int y = 10;
        foreach (var p in plugins)
        {
            var nameLbl = new Label {
                Text = "• " + p.Id,
                Font = new Font("Segoe UI Semibold", 9.5f),
                ForeColor = DarkTheme.TextPrimary,
                Location = new Point(12, y),
                AutoSize = true
            };
            var descLbl = new Label {
                Text = p.LocalizedDesc,
                Font = new Font("Segoe UI", 8.6f),
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(24, y + 19),
                Size = new Size(468, 20),
                AutoEllipsis = true
            };
            listPanel.Controls.Add(nameLbl);
            listPanel.Controls.Add(descLbl);
            y += 44;
        }

        var closeBtn = new AccentButton {
            Text = Loc.T("Понятно", "Close"),
            Size = new Size(120, 36),
            Location = new Point(420, 468)
        };
        closeBtn.Click += (s, e) => Close();

        Controls.Add(header);
        Controls.Add(sub);
        Controls.Add(listPanel);
        Controls.Add(closeBtn);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkTheme.ApplyDarkTitleBar(this);
    }
}

internal sealed class UninstallForm : Form
{
    readonly DarkCheckOption wipeOpt;
    public bool RemoveUserData { get { return wipeOpt.Checked; } }

    public UninstallForm(InstallPaths paths)
    {
        Text = Loc.T("Удаление Discord Phoenix + Sunbird", "Uninstall Discord Phoenix + Sunbird");
        try { Icon = Icon.ExtractAssociatedIcon(Setup.Self); } catch { }
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        ClientSize = new Size(460, 236);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        var title = new Label {
            Text = Loc.T("Удалить Discord Phoenix + Sunbird?", "Uninstall Discord Phoenix + Sunbird?"),
            Font = new Font("Segoe UI Semibold", 13f),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(22, 20),
            AutoSize = true
        };
        var desc = new Label {
            Text = Loc.T(
                "Программные файлы, ярлыки и запись автозапуска будут удалены.\nОбычный Discord останется полностью нетронутым.",
                "App binaries, shortcuts, and autostart entry will be removed.\nYour regular Discord installation will remain completely untouched."),
            Font = new Font("Segoe UI", 9.2f),
            ForeColor = DarkTheme.TextSecondary,
            Location = new Point(22, 52),
            Size = new Size(416, 40)
        };

        var card = new RoundedPanel { Location = new Point(22, 102), Size = new Size(416, 60) };
        wipeOpt = new DarkCheckOption {
            Title = Loc.T("Также удалить настройки, плагины и вход в аккаунт", "Also remove settings, plugins, and account data"),
            Subtitle = Loc.T("Удалит папку ", "Deletes folder ") + paths.PhoenixRoot,
            Checked = false,
            Location = new Point(8, 7),
            Size = new Size(400, 46)
        };
        card.Controls.Add(wipeOpt);

        var cancelBtn = new AccentButton {
            Text = Loc.T("Отмена", "Cancel"),
            NormalColor = DarkTheme.Secondary,
            HoverColor = DarkTheme.SecondaryHover,
            DownColor = DarkTheme.Border,
            Size = new Size(110, 36),
            Location = new Point(196, 180)
        };
        cancelBtn.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

        var removeBtn = new AccentButton {
            Text = Loc.T("Удалить", "Uninstall"),
            NormalColor = DarkTheme.Danger,
            HoverColor = DarkTheme.DangerHover,
            DownColor = Color.FromArgb(156, 35, 39),
            Size = new Size(120, 36),
            Location = new Point(318, 180)
        };
        removeBtn.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };

        Controls.Add(title);
        Controls.Add(desc);
        Controls.Add(card);
        Controls.Add(cancelBtn);
        Controls.Add(removeBtn);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkTheme.ApplyDarkTitleBar(this);
    }
}

internal sealed class InstallerForm : Form
{
    readonly InstallPaths paths;
    readonly Label subtitleLbl;
    readonly Label infoText;
    readonly Label cardHeader;
    readonly Label pathHint;
    readonly DarkCheckOption optPlugins;
    readonly DarkCheckOption optCatppuccin;
    readonly DarkCheckOption optDesktop;
    readonly DarkCheckOption optAutostart;
    readonly LinkLabel pluginsLink;
    readonly AccentButton langBtn;
    readonly Label statusLabel;
    readonly Label pctLabel;
    readonly SmoothProgressBar progressBar;
    readonly AccentButton primaryBtn;
    readonly AccentButton cancelBtn;
    readonly LinkLabel uninstallLink;
    readonly bool alreadyInstalled;

    CancellationTokenSource running;
    bool finished;

    internal InstallerForm(InstallPaths paths, bool previewMode)
    {
        this.paths = paths;
        alreadyInstalled = !previewMode && Setup.IsInstalled(paths);

        try { Icon = Icon.ExtractAssociatedIcon(Setup.Self); } catch { }
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(580, 566);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var iconBox = new PictureBox {
            Location = new Point(26, 22),
            Size = new Size(48, 48),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent
        };
        try
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon"))
            {
                if (stream != null)
                {
                    using (var bigIco = new Icon(stream, 128, 128))
                    {
                        var bmp = new Bitmap(96, 96);
                        using (var g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(bigIco.ToBitmap(), 0, 0, 96, 96);
                        }
                        iconBox.Image = bmp;
                    }
                }
            }
        }
        catch { }

        var titleLbl = new Label {
            Text = "Discord Phoenix + Sunbird",
            Font = new Font("Segoe UI Semibold", 16f),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(86, 20),
            AutoSize = true
        };
        subtitleLbl = new Label {
            Font = new Font("Segoe UI", 9f),
            ForeColor = DarkTheme.TextMuted,
            Location = new Point(88, 50),
            AutoSize = true
        };

        langBtn = new AccentButton {
            NormalColor = DarkTheme.BgCard,
            HoverColor = DarkTheme.Secondary,
            DownColor = DarkTheme.Border,
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI Semibold", 8.5f),
            Radius = 6,
            Size = new Size(52, 26),
            Location = new Point(502, 24)
        };
        langBtn.Click += (s, e) => {
            if (running != null) return;
            Loc.IsRu = !Loc.IsRu;
            ApplyLanguage();
        };

        var infoStrip = new RoundedPanel {
            Location = new Point(26, 86),
            Size = new Size(528, 38),
            FillColor = DarkTheme.BgStrip,
            BorderColor = DarkTheme.Border,
            Radius = 8
        };
        infoText = new Label {
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = DarkTheme.TextSecondary,
            Location = new Point(14, 10),
            AutoSize = true
        };
        infoStrip.Controls.Add(infoText);

        var card = new RoundedPanel {
            Location = new Point(26, 138),
            Size = new Size(528, 260),
            FillColor = DarkTheme.BgCard,
            BorderColor = DarkTheme.Border,
            Radius = 10
        };

        cardHeader = new Label {
            Font = new Font("Segoe UI Semibold", 8.2f),
            ForeColor = DarkTheme.TextMuted,
            Location = new Point(18, 14),
            AutoSize = true
        };

        pluginsLink = new LinkLabel {
            Font = new Font("Segoe UI Semibold", 8.5f),
            LinkColor = DarkTheme.Link,
            ActiveLinkColor = Color.White,
            VisitedLinkColor = DarkTheme.Link,
            LinkBehavior = LinkBehavior.HoverUnderline,
            AutoSize = true,
            Location = new Point(358, 13),
            BackColor = DarkTheme.BgCard
        };
        pluginsLink.Click += (s, e) => {
            using (var dlg = new PluginsDialog(Icon)) dlg.ShowDialog(this);
        };

        optPlugins = new DarkCheckOption { Checked = true, Location = new Point(10, 40), Size = new Size(508, 48) };
        optCatppuccin = new DarkCheckOption { Checked = false, Location = new Point(10, 92), Size = new Size(508, 48) };
        optDesktop = new DarkCheckOption { Checked = true, Location = new Point(10, 144), Size = new Size(508, 48) };
        optAutostart = new DarkCheckOption { Checked = false, Location = new Point(10, 196), Size = new Size(508, 48) };

        optPlugins.CheckedChanged += (s, e) => {
            optCatppuccin.Enabled = optPlugins.Checked;
            if (!optPlugins.Checked) optCatppuccin.Checked = false;
        };

        card.Controls.Add(cardHeader);
        card.Controls.Add(pluginsLink);
        card.Controls.Add(optPlugins);
        card.Controls.Add(optCatppuccin);
        card.Controls.Add(optDesktop);
        card.Controls.Add(optAutostart);

        statusLabel = new Label {
            Font = new Font("Segoe UI", 9f),
            ForeColor = DarkTheme.TextSecondary,
            Location = new Point(26, 416),
            Size = new Size(468, 22),
            AutoEllipsis = true
        };
        pctLabel = new Label {
            Text = "",
            Font = new Font("Segoe UI Semibold", 9f),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(500, 416),
            Size = new Size(54, 22),
            TextAlign = ContentAlignment.TopRight
        };
        progressBar = new SmoothProgressBar {
            Location = new Point(26, 444),
            Size = new Size(528, 12),
            Value = 0
        };

        pathHint = new Label {
            Font = new Font("Segoe UI", 8.2f),
            ForeColor = DarkTheme.TextMuted,
            Location = new Point(26, 464),
            Size = new Size(528, 18),
            AutoEllipsis = true
        };

        uninstallLink = new LinkLabel {
            Font = new Font("Segoe UI", 9f),
            LinkColor = Color.FromArgb(235, 118, 122),
            ActiveLinkColor = Color.White,
            VisitedLinkColor = Color.FromArgb(235, 118, 122),
            LinkBehavior = LinkBehavior.HoverUnderline,
            AutoSize = true,
            Location = new Point(26, 512),
            Visible = alreadyInstalled
        };
        uninstallLink.Click += (s, e) => RunUninstallFromUi();

        cancelBtn = new AccentButton {
            NormalColor = DarkTheme.Secondary,
            HoverColor = DarkTheme.SecondaryHover,
            DownColor = DarkTheme.Border,
            Size = new Size(116, 40),
            Location = new Point(264, 502)
        };
        cancelBtn.Click += (s, e) => {
            if (running != null) running.Cancel();
            else Close();
        };

        primaryBtn = new AccentButton {
            Size = new Size(164, 40),
            Location = new Point(390, 502)
        };
        primaryBtn.Click += OnPrimaryClick;

        FormClosing += (s, e) => {
            if (running != null)
            {
                running.Cancel();
                e.Cancel = true;
            }
        };

        Controls.Add(iconBox);
        Controls.Add(titleLbl);
        Controls.Add(subtitleLbl);
        Controls.Add(langBtn);
        Controls.Add(infoStrip);
        Controls.Add(card);
        Controls.Add(statusLabel);
        Controls.Add(pctLabel);
        Controls.Add(progressBar);
        Controls.Add(pathHint);
        Controls.Add(uninstallLink);
        Controls.Add(cancelBtn);
        Controls.Add(primaryBtn);

        ApplyLanguage();
    }

    void ApplyLanguage()
    {
        Text = Loc.T("Discord Phoenix + Sunbird — Установка", "Discord Phoenix + Sunbird — Setup");
        subtitleLbl.Text = Loc.T("Полностью офлайн-установщик", "Fully offline installer") +
            "  •  Phoenix " + Setup.PhoenixVersion + " + Sunbird " + Setup.SunbirdVersion;
        langBtn.Text = Loc.IsRu ? "EN" : "RU";
        infoText.Text = Loc.T(
            "Обычный Discord останется нетронутым — установка идёт в DiscordPhoenix + Sunbird",
            "Regular Discord stays untouched — installs side-by-side into DiscordPhoenix + Sunbird");
        cardHeader.Text = Loc.T("ПАРАМЕТРЫ УСТАНОВКИ", "INSTALL OPTIONS");
        pluginsLink.Text = Loc.T("Посмотреть список (17) ▸", "View plugin list (17) ▸");
        pluginsLink.Location = new Point(Loc.IsRu ? 358 : 376, 13);

        optPlugins.Title = Loc.T("Установить 17 плагинов и готовые настройки", "Install 17 curated plugins & settings");
        optPlugins.Subtitle = Loc.T(
            "FakeNitro, Translate (RU), MessageLogger (ОЗУ), NoAds, Spotify Tweaks и др.",
            "FakeNitro, Translate, MessageLogger (RAM-only), NoAds, Spotify Tweaks & more");
        optPlugins.Invalidate();

        optCatppuccin.Title = Loc.T("Включить тему Catppuccin Mocha", "Enable Catppuccin Mocha theme");
        optCatppuccin.Subtitle = Loc.T(
            "Опционально — по умолчанию останется стандартная тема Discord",
            "Optional — keeps default Discord theme unless checked");
        optCatppuccin.Invalidate();

        optDesktop.Title = Loc.T("Создать ярлык на рабочем столе", "Create Desktop shortcut");
        optDesktop.Subtitle = Loc.T(
            "Также добавится ярлык в меню «Пуск» и пункт в «Приложения и возможности»",
            "Also adds Start Menu shortcut and Windows Apps & Features uninstaller");
        optDesktop.Invalidate();

        optAutostart.Title = Loc.T("Запускать вместе с Windows", "Launch on Windows startup");
        optAutostart.Subtitle = Loc.T(
            "Автозапуск Discord Phoenix через Sunbird при входе в систему",
            "Automatically starts Discord Phoenix via Sunbird when you sign in");
        optAutostart.Invalidate();

        pathHint.Text = Loc.T("Папка установки: ", "Install folder: ") + paths.PhoenixRoot;
        uninstallLink.Text = Loc.T("Удалить установленный", "Uninstall existing");

        if (!finished && running == null)
        {
            statusLabel.Text = alreadyInstalled
                ? Loc.T("Discord Phoenix уже установлен — можно обновить или переустановить плагины.", "Discord Phoenix is already installed — you can update or reinstall plugins.")
                : Loc.T("Готов к офлайн-установке • интернет не нужен • ~750 МБ на диске", "Ready for offline install • no internet needed • ~750 MB disk space");
            primaryBtn.Text = alreadyInstalled ? Loc.T("Обновить", "Update") : Loc.T("Установить", "Install");
            cancelBtn.Text = Loc.T("Закрыть", "Close");
        }
        else if (finished)
        {
            primaryBtn.Text = Loc.T("Запустить Phoenix", "Launch Phoenix");
            cancelBtn.Text = Loc.T("Закрыть", "Close");
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkTheme.ApplyDarkTitleBar(this);
    }

    void RunUninstallFromUi()
    {
        if (running != null) return;
        using (var dlg = new UninstallForm(paths))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                Setup.Uninstall(paths, dlg.RemoveUserData);
                uninstallLink.Visible = false;
                primaryBtn.Text = Loc.T("Установить", "Install");
                primaryBtn.NormalColor = DarkTheme.Accent;
                primaryBtn.HoverColor = DarkTheme.AccentHover;
                finished = false;
                progressBar.Value = 0;
                pctLabel.Text = "";
                statusLabel.ForeColor = DarkTheme.TextSecondary;
                statusLabel.Text = Loc.T("Discord Phoenix + Sunbird удалены. Обычный Discord не затронут.", "Discord Phoenix + Sunbird removed. Regular Discord untouched.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Не удалось удалить: ", "Uninstall failed: ") + ex.Message, Loc.T("Ошибка удаления", "Uninstall Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    async void OnPrimaryClick(object sender, EventArgs e)
    {
        if (finished)
        {
            try
            {
                Setup.LaunchPhoenix(paths);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Не удалось запустить Phoenix: ", "Failed to launch Phoenix: ") + ex.Message, Loc.T("Ошибка запуска", "Launch Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return;
        }

        var active = Setup.FindRunningProcesses(paths);
        if (active.Length > 0)
        {
            foreach (var p in active) p.Dispose();
            var res = MessageBox.Show(
                Loc.T("Discord Phoenix сейчас запущен.\nЗакрыть его автоматически и продолжить установку?", "Discord Phoenix is currently running.\nClose it automatically and continue installation?"),
                Loc.T("Discord Phoenix запущен", "Discord Phoenix Running"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;
            Setup.StopRunningProcesses(paths);
        }

        var opts = new InstallOptions {
            InstallPlugins = optPlugins.Checked,
            EnableCatppuccin = optPlugins.Checked && optCatppuccin.Checked,
            CreateDesktopShortcut = optDesktop.Checked,
            AutoStart = optAutostart.Checked,
            TranslateTarget = Loc.IsRu ? "ru" : "en"
        };

        running = new CancellationTokenSource();
        var token = running.Token;
        primaryBtn.Enabled = false;
        langBtn.Enabled = false;
        optPlugins.Enabled = optCatppuccin.Enabled = optDesktop.Enabled = optAutostart.Enabled = false;
        uninstallLink.Visible = false;
        cancelBtn.Text = Loc.T("Отмена", "Cancel");
        progressBar.BarColor = DarkTheme.Accent;
        progressBar.Value = 1;
        statusLabel.ForeColor = DarkTheme.TextPrimary;

        var reporter = new Progress<Tuple<int, string>>(p => {
            progressBar.Value = p.Item1;
            pctLabel.Text = p.Item1 + "%";
            statusLabel.Text = p.Item2;
        });

        try
        {
            await Task.Run(() => Setup.Install(
                Setup.Self,
                paths,
                opts,
                token,
                (pct, msg) => ((IProgress<Tuple<int, string>>)reporter).Report(Tuple.Create(pct, msg))));

            finished = true;
            progressBar.BarColor = DarkTheme.Green;
            progressBar.Value = 100;
            pctLabel.Text = "100%";
            statusLabel.ForeColor = Color.FromArgb(95, 224, 146);
            statusLabel.Text = opts.InstallPlugins
                ? Loc.T("Готово! Все 17 плагинов и настройки установлены. Можно запускать!", "Done! All 17 plugins and settings installed. Ready to launch!")
                : Loc.T("Готово! Клиент Discord Phoenix + Sunbird установлен.", "Done! Discord Phoenix + Sunbird client installed.");
            primaryBtn.Text = Loc.T("Запустить Phoenix", "Launch Phoenix");
            primaryBtn.NormalColor = DarkTheme.Green;
            primaryBtn.HoverColor = DarkTheme.GreenHover;
            primaryBtn.DownColor = Color.FromArgb(24, 118, 63);
            primaryBtn.Enabled = true;
        }
        catch (OperationCanceledException)
        {
            progressBar.BarColor = DarkTheme.Secondary;
            statusLabel.ForeColor = DarkTheme.TextSecondary;
            statusLabel.Text = Loc.T("Установка отменена. Система не изменена.", "Installation cancelled. No changes were applied.");
            pctLabel.Text = "";
        }
        catch (Exception ex)
        {
            progressBar.BarColor = DarkTheme.Danger;
            statusLabel.ForeColor = Color.FromArgb(245, 130, 134);
            statusLabel.Text = Loc.T("Ошибка: ", "Error: ") + ex.Message;
            MessageBox.Show(ex.Message, Loc.T("Ошибка установки", "Install Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            running.Dispose();
            running = null;
            langBtn.Enabled = true;
            cancelBtn.Text = Loc.T("Закрыть", "Close");
            if (!finished)
            {
                optPlugins.Enabled = optDesktop.Enabled = optAutostart.Enabled = true;
                optCatppuccin.Enabled = optPlugins.Checked;
                primaryBtn.Enabled = true;
                uninstallLink.Visible = Setup.IsInstalled(paths);
            }
        }
    }
}
