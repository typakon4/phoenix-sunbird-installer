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
#if ONLINE
using System.Net;
using System.Net.Http;
#endif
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
#if ONLINE
[assembly: AssemblyTitle("Discord Phoenix + Sunbird Online Setup")]
[assembly: AssemblyDescription("Open-source online bootstrapper for Discord Phoenix + Sunbird with 17 curated plugins")]
#else
[assembly: AssemblyTitle("Discord Phoenix + Sunbird Offline Setup")]
[assembly: AssemblyDescription("Open-source offline Windows installer for Discord Phoenix + Sunbird with 17 curated plugins")]
#endif
[assembly: AssemblyCompany("Phoenix + Sunbird Installer Contributors")]
[assembly: AssemblyProduct("Discord Phoenix + Sunbird Installer")]
[assembly: AssemblyCopyright("Copyright (c) 2026 typakon4 (MIT License)")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]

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

internal sealed class PresetMeta
{
    public string PhoenixVersion;
    public string PhoenixUrl;
    public string PhoenixSha256;
    public long PhoenixBytes;
    public string SunbirdVersion;
    public string SunbirdBuild;
    public string SunbirdExeUrl;
    public string SunbirdExeSha256;
    public long SunbirdExeBytes;
    public string SunbirdDllUrl;
    public string SunbirdDllSha256;
    public long SunbirdDllBytes;
    public string SiteTarUrl;
    public string SiteTarSha256;
    public long SiteTarBytes;
    public PluginInfo[] Plugins;
}

internal sealed class PluginInfo
{
    public string Id;
    public string File;
    public string Sha256;
    public long Bytes;
    public string Url;
    public bool SiteFallback;
    public string Description;
    public string DescriptionEn;
    public string LocalizedDesc { get { return Loc.IsRu ? Description : (string.IsNullOrEmpty(DescriptionEn) ? Description : DescriptionEn); } }
}

internal static class Loc
{
    public static bool IsRu = string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "ru", StringComparison.OrdinalIgnoreCase);
    public static string T(string ru, string en) { return IsRu ? ru : en; }
}

// Native Shell COM interop avoids invoking WScript.Shell scripting host.
internal static class NativeShortcuts
{
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010B-0000-0000-C000-000000000046")]
    interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig]
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }

    public static void Create(string shortcutPath, string targetExe, string workingDir, string iconPath, int iconIndex, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath));
        var obj = new ShellLink();
        try
        {
            var link = (IShellLinkW)obj;
            link.SetPath(targetExe);
            link.SetWorkingDirectory(workingDir);
            link.SetDescription(description ?? "");
            if (!string.IsNullOrEmpty(iconPath))
                link.SetIconLocation(iconPath, iconIndex);
            var file = (IPersistFile)obj;
            file.Save(shortcutPath, true);
        }
        finally
        {
            if (Marshal.IsComObject(obj)) Marshal.FinalReleaseComObject(obj);
        }
    }

    public static string ReadTarget(string shortcutPath)
    {
        if (!File.Exists(shortcutPath)) return null;
        var obj = new ShellLink();
        try
        {
            var file = (IPersistFile)obj;
            file.Load(shortcutPath, 0);
            var link = (IShellLinkW)obj;
            var sb = new StringBuilder(1024);
            link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
            return sb.ToString();
        }
        finally
        {
            if (Marshal.IsComObject(obj)) Marshal.FinalReleaseComObject(obj);
        }
    }
}

#if !ONLINE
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
    readonly long length;
    long pos;

    public SubStream(Stream inner, long start, long length)
    {
        this.inner = inner;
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
        Setup.Require(File.Exists(path), Loc.T("Файл установщика не найден.", "Installer file not found."));
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Setup.Require(fs.Length > FooterSize + 1024, Loc.T("Файл установщика неполный или повреждён.", "Installer file is incomplete or corrupted."));
            fs.Seek(fs.Length - FooterSize, SeekOrigin.Begin);
            var footer = new byte[FooterSize];
            int got = fs.Read(footer, 0, FooterSize);
            Setup.Require(got == FooterSize, Loc.T("Не удалось прочитать заголовок офлайн-архива.", "Failed to read offline archive footer."));

            for (int i = 0; i < 8; i++)
                Setup.Require(footer[i] == Magic[i], Loc.T("Внутри EXE нет офлайн-пакета. Пересоберите установщик через BUILD.cmd.", "No offline payload inside EXE. Rebuild with BUILD.cmd."));

            long payloadStart = BitConverter.ToInt64(footer, 8);
            long tocStart = BitConverter.ToInt64(footer, 16);
            long tocLength = BitConverter.ToInt64(footer, 24);
            var expectedTocHash = new byte[32];
            Array.Copy(footer, 32, expectedTocHash, 0, 32);

            Setup.Require(payloadStart > 1024 && tocStart >= payloadStart && tocLength > 2 && tocLength < 10 * 1024 * 1024,
                Loc.T("Офлайн-пакет повреждён (некорректная структура).", "Offline bundle is corrupted (invalid layout)."));
            Setup.Require(tocStart + tocLength + FooterSize == fs.Length,
                Loc.T("Офлайн-пакет усечён или повреждён. Скачайте установщик заново.", "Offline bundle is truncated or corrupted. Re-download the installer."));

            fs.Seek(tocStart, SeekOrigin.Begin);
            var tocBytes = new byte[tocLength];
            int totalRead = 0;
            while (totalRead < tocBytes.Length)
            {
                int n = fs.Read(tocBytes, totalRead, tocBytes.Length - totalRead);
                Setup.Require(n > 0, Loc.T("Неожиданный конец файла при чтении оглавления.", "Unexpected EOF while reading bundle index."));
                totalRead += n;
            }

            using (var sha = SHA256.Create())
            {
                var actualHash = sha.ComputeHash(tocBytes);
                Setup.Require(actualHash.SequenceEqual(expectedTocHash), Loc.T("Контрольная сумма оглавления не совпала. Файл повреждён.", "Bundle index checksum mismatch."));
            }

            var meta = Setup.Json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(tocBytes));
            Setup.Require(Convert.ToInt32(meta["format"]) == 3, Loc.T("Неподдерживаемый формат офлайн-пакета.", "Unsupported offline bundle format."));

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
                    "Invalid entry offset: " + entry.Name);
                bundle.Entries[entry.Name] = entry;
            }
            return bundle;
        }
    }

    public void ExtractEntry(string name, string targetPath, CancellationToken token, Action<long, long> progress)
    {
        BundleEntry entry;
        Setup.Require(Entries.TryGetValue(name, out entry), "Missing bundle entry: " + name);
        using (var fs = new FileStream(BundlePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var sub = new SubStream(fs, PayloadStart + entry.Offset, entry.StoredSize))
        using (var input = entry.Gzip ? (Stream)new GZipStream(sub, CompressionMode.Decompress) : sub)
        {
            Setup.CopyStreamChecked(input, targetPath, entry.Sha256, entry.RawSize, token, progress);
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
                    Setup.Require(got > 0, "Failed to write uninstaller.");
                    if (first)
                    {
                        Setup.Require(got >= 2 && buffer[0] == (byte)'M' && buffer[1] == (byte)'Z', "Invalid PE header.");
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
            if (File.Exists(temp)) { try { File.Delete(temp); } catch { } }
        }
    }
}
#endif

internal static class Setup
{
    internal const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PhoenixSunbird";
    internal const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ShortcutName = "Discord Phoenix.lnk";
    internal const string CleanupFileName = "PhoenixSunbird-Uninstall-Cleanup.exe";
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

    internal static readonly PresetMeta Meta = LoadPresetMeta();
    internal static string PhoenixVersion { get { return Meta.PhoenixVersion; } }
    internal static string SunbirdVersion { get { return Meta.SunbirdVersion; } }
#if ONLINE
    internal static readonly bool IsOnlineBuild = true;
#else
    internal static readonly bool IsOnlineBuild = false;
#endif

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, int dwFlags);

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

    static PresetMeta LoadPresetMeta()
    {
        var preset = Json.Deserialize<Dictionary<string, object>>(TextResource("Preset"));
        var refs = (Dictionary<string, object>)preset["reference_versions"];
        var plugins = new List<PluginInfo>();
        foreach (Dictionary<string, object> item in (System.Collections.IEnumerable)preset["plugin_artifacts"])
        {
            plugins.Add(new PluginInfo {
                Id = (string)item["id"],
                File = (string)item["file"],
                Sha256 = (string)item["sha256"],
                Bytes = Convert.ToInt64(item["bytes"]),
                Url = item.ContainsKey("url") ? (string)item["url"] : null,
                SiteFallback = item.ContainsKey("site_fallback") && Convert.ToBoolean(item["site_fallback"]),
                Description = item.ContainsKey("desc") ? (string)item["desc"] : "",
                DescriptionEn = item.ContainsKey("desc_en") ? (string)item["desc_en"] : ""
            });
        }
        Require(plugins.Count == 17, "Expected exactly 17 plugins in preset.json.");
        return new PresetMeta {
            PhoenixVersion = (string)refs["phoenix"],
            PhoenixUrl = (string)refs["phoenix_url"],
            PhoenixSha256 = (string)refs["phoenix_sha256"],
            PhoenixBytes = Convert.ToInt64(refs["phoenix_bytes"]),
            SunbirdVersion = (string)refs["sunbird"],
            SunbirdBuild = (string)refs["sunbird_build"],
            SunbirdExeUrl = (string)refs["sunbird_exe_url"],
            SunbirdExeSha256 = (string)refs["sunbird_exe_sha256"],
            SunbirdExeBytes = Convert.ToInt64(refs["sunbird_exe_bytes"]),
            SunbirdDllUrl = (string)refs["sunbird_dll_url"],
            SunbirdDllSha256 = (string)refs["sunbird_dll_sha256"],
            SunbirdDllBytes = Convert.ToInt64(refs["sunbird_dll_bytes"]),
            SiteTarUrl = (string)refs["site_tar_url"],
            SiteTarSha256 = (string)refs["site_tar_sha256"],
            SiteTarBytes = Convert.ToInt64(refs["site_tar_bytes"]),
            Plugins = plugins.ToArray()
        };
    }

    internal static PluginInfo[] LoadPluginsMeta() { return Meta.Plugins; }

    internal static void RejectLinks(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir != null; dir = dir.Parent)
            if (dir.Exists) Require((dir.Attributes & FileAttributes.ReparsePoint) == 0, "Symlink/junction paths are not supported: " + dir.FullName);
    }

    internal static string SafeRelativePath(string rootDir, string relUnixPath)
    {
        Require(!string.IsNullOrEmpty(relUnixPath) && !relUnixPath.StartsWith("/") && !relUnixPath.StartsWith("\\"),
            "Archive contains an invalid absolute path.");
        string fullRoot = Path.GetFullPath(rootDir).TrimEnd('\\') + "\\";
        string fullDest = Path.GetFullPath(Path.Combine(rootDir, relUnixPath.Replace('/', Path.DirectorySeparatorChar)));
        Require(fullDest.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase),
            "Archive contains path outside install directory: " + relUnixPath);
        return fullDest;
    }

    internal static void CopyStreamChecked(Stream input, string targetPath, string expectedSha256, long expectedSize, CancellationToken token, Action<long, long> progress)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
        string partial = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string actualSha;
            using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var sha = SHA256.Create())
            {
                var buffer = new byte[256 * 1024];
                long written = 0;
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    written += count;
                    Require(written <= expectedSize, "File size exceeded expected limit: " + Path.GetFileName(targetPath));
                    sha.TransformBlock(buffer, 0, count, null, 0);
                    output.Write(buffer, 0, count);
                    if (progress != null) progress(written, expectedSize);
                }
                Require(written == expectedSize, "File size mismatch (incomplete stream): " + Path.GetFileName(targetPath));
                sha.TransformFinalBlock(new byte[0], 0, 0);
                actualSha = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }

            Require(string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase),
                "SHA-256 verification failed for " + Path.GetFileName(targetPath) + ".");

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

    // Pure managed GZip + POSIX tar extractor (zero external tar.exe dependency on Windows 10/11).
    internal static int ExtractTarGzSelected(string tarGzPath, IDictionary<string, string> entryToDest, CancellationToken token)
    {
        int extracted = 0;
        var header = new byte[512];
        var discard = new byte[65536];
        string pendingLongName = null;

        using (var fs = File.OpenRead(tarGzPath))
        using (var gz = new GZipStream(fs, CompressionMode.Decompress))
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int got = ReadExactOrZero(gz, header, 512);
                if (got == 0) break;
                Require(got == 512, "Truncated tar header.");

                bool allZero = true;
                for (int i = 0; i < 512; i++) { if (header[i] != 0) { allZero = false; break; } }
                if (allZero) break;

                string name = ReadTarString(header, 0, 100);
                string magic = ReadTarString(header, 257, 6);
                string prefix = magic.StartsWith("ustar", StringComparison.Ordinal) ? ReadTarString(header, 345, 155) : "";
                string fullName = pendingLongName ?? (string.IsNullOrEmpty(prefix) ? name : (prefix + "/" + name));
                pendingLongName = null;
                byte typeFlag = header[156];
                long size = ParseTarOctal(header, 124, 12);
                long pad = (512 - (size % 512)) % 512;

                if (typeFlag == (byte)'L')
                {
                    var nameBytes = new byte[size];
                    int read = ReadExactOrZero(gz, nameBytes, (int)size);
                    Require(read == size, "Truncated GNU longname entry.");
                    pendingLongName = Encoding.UTF8.GetString(nameBytes).TrimEnd('\0');
                    SkipBytes(gz, pad, discard);
                    continue;
                }

                string normalized = fullName.Replace('\\', '/');
                if (normalized.StartsWith("./", StringComparison.Ordinal)) normalized = normalized.Substring(2);

                string dest;
                if ((typeFlag == (byte)'0' || typeFlag == 0) && entryToDest.TryGetValue(normalized, out dest))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var outFs = File.Create(dest))
                    {
                        long remaining = size;
                        while (remaining > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            int chunk = (int)Math.Min(discard.Length, remaining);
                            int n = gz.Read(discard, 0, chunk);
                            Require(n > 0, "Unexpected EOF inside tar entry: " + normalized);
                            outFs.Write(discard, 0, n);
                            remaining -= n;
                        }
                    }
                    extracted++;
                }
                else
                {
                    SkipBytes(gz, size, discard);
                }
                SkipBytes(gz, pad, discard);
            }
        }
        return extracted;
    }

    static int ReadExactOrZero(Stream s, byte[] buf, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = s.Read(buf, total, count - total);
            if (n == 0) return total;
            total += n;
        }
        return total;
    }

    static void SkipBytes(Stream s, long count, byte[] scratch)
    {
        long remaining = count;
        while (remaining > 0)
        {
            int chunk = (int)Math.Min(scratch.Length, remaining);
            int n = s.Read(scratch, 0, chunk);
            Require(n > 0, "Unexpected EOF while skipping tar data.");
            remaining -= n;
        }
    }

    static string ReadTarString(byte[] header, int offset, int length)
    {
        int end = offset;
        int limit = offset + length;
        while (end < limit && header[end] != 0) end++;
        return Encoding.UTF8.GetString(header, offset, end - offset);
    }

    static long ParseTarOctal(byte[] header, int offset, int length)
    {
        string s = ReadTarString(header, offset, length).Trim();
        if (string.IsNullOrEmpty(s)) return 0;
        return Convert.ToInt64(s, 8);
    }

#if ONLINE
    static HttpClient CreateHttpClient()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        client.Timeout = TimeSpan.FromMinutes(10);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Phoenix-Sunbird-Installer/2.1.0");
        return client;
    }

    static async Task<HttpResponseMessage> GetHttpsAsync(HttpClient client, string url, CancellationToken token)
    {
        var uri = new Uri(url);
        for (int hop = 0; hop < 8; hop++)
        {
            Require(string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase), "Only HTTPS downloads are allowed.");
            var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            int code = (int)response.StatusCode;
            if (code >= 300 && code < 400 && response.Headers.Location != null)
            {
                var next = new Uri(uri, response.Headers.Location);
                response.Dispose();
                uri = next;
                continue;
            }
            try { response.EnsureSuccessStatusCode(); return response; }
            catch { response.Dispose(); throw; }
        }
        throw new IOException("Too many HTTPS redirects.");
    }

    internal static void DownloadChecked(HttpClient client, string url, string destPath, string expectedSha256, long expectedSize, CancellationToken token, Action<long, long> progress)
    {
        using (var response = GetHttpsAsync(client, url, token).GetAwaiter().GetResult())
        using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
        using (token.Register(() => { try { input.Dispose(); } catch { } }))
        {
            try
            {
                CopyStreamChecked(input, destPath, expectedSha256, expectedSize, token, progress);
            }
            catch (IOException) { token.ThrowIfCancellationRequested(); throw; }
            catch (ObjectDisposedException) { token.ThrowIfCancellationRequested(); throw; }
        }
    }
#endif

    internal static bool IsInstalled(InstallPaths paths)
    {
        return File.Exists(paths.SunbirdExe) && File.Exists(paths.PhoenixExe);
    }

    internal static string GetCleanupMoveTarget(string currentExePath, InstallPaths paths)
    {
        string tempDir = Path.GetTempPath();
        string curRoot = Path.GetPathRoot(Path.GetFullPath(currentExePath));
        string tempRoot = Path.GetPathRoot(Path.GetFullPath(tempDir));
        if (string.Equals(curRoot, tempRoot, StringComparison.OrdinalIgnoreCase))
            return Path.Combine(tempDir, CleanupFileName);
        return Path.Combine(paths.LocalAppData, CleanupFileName);
    }

    static void CleanupStaleUninstaller(InstallPaths paths)
    {
        foreach (var candidate in new[] {
            Path.Combine(Path.GetTempPath(), CleanupFileName),
            Path.Combine(paths.LocalAppData, CleanupFileName)
        })
        {
            try { if (File.Exists(candidate)) File.Delete(candidate); } catch { }
        }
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

    internal static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        RejectLinks(Path.GetDirectoryName(path));
        Require(!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0,
            "Refusing to overwrite symbolic link: " + path);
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

    internal static void ApplyPluginConfig(string sunbirdHome, PluginInfo[] plugins, bool enableCatppuccin, string translateTarget)
    {
        Directory.CreateDirectory(sunbirdHome);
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

        if (enableCatppuccin)
            setOpt("desktop-themes", "theme", "Catppuccin Mocha", true);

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

    internal static void RemoveShortcutIfOwned(string shortcutPath, string expectedTarget)
    {
        if (!File.Exists(shortcutPath)) return;
        try
        {
            string target = NativeShortcuts.ReadTarget(shortcutPath);
            if (!string.IsNullOrEmpty(target) &&
                string.Equals(Path.GetFullPath(target), Path.GetFullPath(expectedTarget), StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(shortcutPath);
            }
        }
        catch { }
    }

    internal static void RegisterWindowsIntegration(InstallPaths paths, InstallOptions opts)
    {
        string iconPath = File.Exists(paths.PhoenixExe) ? paths.PhoenixExe : paths.UninstallerExe;
        NativeShortcuts.Create(
            Path.Combine(paths.StartMenuDir, ShortcutName),
            paths.SunbirdExe,
            paths.SunbirdDir,
            iconPath,
            0,
            "Discord Phoenix + Sunbird");

        string desktopLnk = Path.Combine(paths.DesktopDir, ShortcutName);
        if (opts.CreateDesktopShortcut)
            NativeShortcuts.Create(desktopLnk, paths.SunbirdExe, paths.SunbirdDir, iconPath, 0, "Discord Phoenix + Sunbird");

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
                uninstKey.SetValue("Publisher", "Phoenix + Sunbird Installer Contributors");
                uninstKey.SetValue("DisplayIcon", iconPath + ",0");
                uninstKey.SetValue("InstallLocation", paths.PhoenixRoot);
                uninstKey.SetValue("UninstallString", Quote(paths.UninstallerExe) + " --uninstall");
                uninstKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                uninstKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                uninstKey.SetValue("EstimatedSize", 760000, RegistryValueKind.DWord);
            }
        }
    }

#if !ONLINE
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

    internal static void ExtractPhoenixAppFiles(OfflineBundle bundle, string targetDir, CancellationToken token, Action<int, string> report, int startPct, int endPct)
    {
        var appEntries = bundle.Entries.Values
            .Where(e => e.Name.StartsWith("app/", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Require(appEntries.Length > 0, Loc.T("В пакете отсутствуют файлы клиента Discord Phoenix.", "Discord Phoenix client files are missing from bundle."));

        Directory.CreateDirectory(targetDir);
        long totalBytes = Math.Max(1, appEntries.Sum(e => e.RawSize));
        long completedBefore = 0;
        long lastReportedMb = -1;

        for (int i = 0; i < appEntries.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = appEntries[i];
            string rel = entry.Name.Substring(4);
            string dest = SafeRelativePath(targetDir, rel);
            long baseBytes = completedBefore;

            bundle.ExtractEntry(entry.Name, dest, token, (done, size) => {
                long cur = baseBytes + done;
                long mb = cur / (1024 * 1024);
                if (mb != lastReportedMb)
                {
                    lastReportedMb = mb;
                    int pct = startPct + (int)(cur * (endPct - startPct) / totalBytes);
                    report(pct, string.Format(
                        Loc.T("Распаковка Discord Phoenix… ({0} / {1} МБ)", "Extracting Discord Phoenix… ({0} / {1} MB)"),
                        mb, totalBytes / (1024 * 1024)));
                }
            });
            completedBefore += entry.RawSize;
        }
    }

    internal static bool Install(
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
        CleanupStaleUninstaller(paths);

        long freeBytes = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(paths.LocalAppData))).AvailableFreeSpace;
        Require(freeBytes >= 1000L * 1024 * 1024,
            Loc.T("Недостаточно свободного места на диске (требуется минимум 1 ГБ).", "Not enough free disk space (at least 1 GB required)."));

        report(2, Loc.T("Проверка целостности офлайн-установщика…", "Verifying offline bundle integrity…"));
        var bundle = OfflineBundle.Open(bundleExe);

        string work = Path.Combine(paths.LocalAppData, ".PhoenixSetup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            string stagedApp = Path.Combine(work, "app");
            ExtractPhoenixAppFiles(bundle, stagedApp, token, report, 3, 76);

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
            WriteAtomic(Path.Combine(paths.SunbirdDir, "discord.txt"), new UTF8Encoding(false).GetBytes(paths.PhoenixApp));
            bundle.WriteUninstallerStub(paths.UninstallerExe);

            token.ThrowIfCancellationRequested();
            report(87, Loc.T("Настройка Sunbird…", "Configuring Sunbird…"));
            WriteLauncherConf(paths.SunbirdHome, opts.AutoStart);

            if (opts.InstallPlugins)
            {
                var plugins = LoadPluginsMeta();
                string pluginsDir = Path.Combine(paths.SunbirdHome, "plugins");
                Directory.CreateDirectory(pluginsDir);
                for (int i = 0; i < plugins.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var p = plugins[i];
                    int pct = 88 + (i * 8 / plugins.Length);
                    report(pct, Loc.T("Установка плагинов… (", "Installing plugins… (") + (i + 1) + " / " + plugins.Length + ": " + p.Id + ")");
                    bundle.ExtractEntry("plugins/" + p.File, Path.Combine(pluginsDir, p.File), token, null);
                }
                ApplyPluginConfig(paths.SunbirdHome, plugins, opts.EnableCatppuccin, opts.TranslateTarget);
            }

            token.ThrowIfCancellationRequested();
            report(97, Loc.T("Создание ярлыков и регистрация в Windows…", "Creating shortcuts & registering uninstaller…"));
            RegisterWindowsIntegration(paths, opts);
            report(100, Loc.T("Установка успешно завершена!", "Installation complete!"));
            return true;
        }
        finally
        {
            if (Directory.Exists(work))
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }
#else
    internal static bool Install(
        string selfExe,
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
        CleanupStaleUninstaller(paths);

        long freeBytes = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(paths.LocalAppData))).AvailableFreeSpace;
        Require(freeBytes >= 1000L * 1024 * 1024,
            Loc.T("Недостаточно свободного места на диске (требуется минимум 1 ГБ).", "Not enough free disk space (at least 1 GB required)."));

        string work = Path.Combine(paths.LocalAppData, ".PhoenixSetup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            Directory.CreateDirectory(paths.SunbirdDir);
            using (var client = CreateHttpClient())
            {
                report(5, Loc.T("Загрузка Sunbird ", "Downloading Sunbird ") + SunbirdVersion + " (sunbird.exe)…");
                DownloadChecked(client, Meta.SunbirdExeUrl, paths.SunbirdExe, Meta.SunbirdExeSha256, Meta.SunbirdExeBytes, token, null);

                long lastMb = -1;
                DownloadChecked(client, Meta.SunbirdDllUrl, Path.Combine(paths.SunbirdDir, "phoenix.dll"), Meta.SunbirdDllSha256, Meta.SunbirdDllBytes, token, (done, total) => {
                    long mb = done / (1024 * 1024);
                    if (mb != lastMb)
                    {
                        lastMb = mb;
                        int pct = 10 + (int)(done * 45 / Math.Max(1, total));
                        report(pct, string.Format(Loc.T("Загрузка phoenix.dll… ({0} / {1} МБ)", "Downloading phoenix.dll… ({0} / {1} MB)"), mb, total / (1024 * 1024)));
                    }
                });

                WriteAtomic(Path.Combine(paths.SunbirdDir, "version.txt"), new UTF8Encoding(false).GetBytes(Meta.SunbirdBuild + "\n"));
                WriteAtomic(Path.Combine(paths.SunbirdDir, "discord.txt"), new UTF8Encoding(false).GetBytes(paths.PhoenixApp));
                File.Copy(selfExe, paths.UninstallerExe, true);

                report(58, Loc.T("Настройка Sunbird…", "Configuring Sunbird…"));
                WriteLauncherConf(paths.SunbirdHome, opts.AutoStart);

                if (opts.InstallPlugins)
                {
                    var plugins = LoadPluginsMeta();
                    string pluginsDir = Path.Combine(paths.SunbirdHome, "plugins");
                    Directory.CreateDirectory(pluginsDir);
                    var fallbackNeeded = new List<PluginInfo>();

                    for (int i = 0; i < plugins.Length; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        var p = plugins[i];
                        int pct = 60 + (i * 22 / plugins.Length);
                        report(pct, Loc.T("Загрузка плагинов… (", "Downloading plugins… (") + (i + 1) + " / " + plugins.Length + ": " + p.Id + ")");
                        string dest = Path.Combine(pluginsDir, p.File);
                        try
                        {
                            Require(!string.IsNullOrEmpty(p.Url), "Missing plugin URL: " + p.Id);
                            DownloadChecked(client, p.Url, dest, p.Sha256, p.Bytes, token, null);
                        }
                        catch (Exception)
                        {
                            if (!p.SiteFallback || token.IsCancellationRequested) throw;
                            fallbackNeeded.Add(p);
                        }
                    }

                    if (fallbackNeeded.Count > 0)
                    {
                        string siteTar = Path.Combine(work, "site.tar.gz");
                        long siteMb = -1;
                        DownloadChecked(client, Meta.SiteTarUrl, siteTar, Meta.SiteTarSha256, Meta.SiteTarBytes, token, (done, total) => {
                            long mb = done / (1024 * 1024);
                            if (mb != siteMb)
                            {
                                siteMb = mb;
                                report(83, string.Format(Loc.T("Загрузка архива плагинов… ({0} / {1} МБ)", "Downloading pinned plugin archive… ({0} / {1} MB)"), mb, total / (1024 * 1024)));
                            }
                        });
                        var stageMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        var mapToPlugin = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
                        foreach (var p in fallbackNeeded)
                        {
                            string stageFile = Path.Combine(work, p.File);
                            stageMap["plugins/" + p.File] = stageFile;
                            mapToPlugin[p.File] = p;
                        }
                        int got = ExtractTarGzSelected(siteTar, stageMap, token);
                        Require(got == fallbackNeeded.Count, "Failed to extract all fallback plugins from site.tar.gz.");
                        foreach (var p in fallbackNeeded)
                        {
                            string stageFile = Path.Combine(work, p.File);
                            Require(HashFile(stageFile) == p.Sha256, "SHA-256 mismatch for extracted plugin: " + p.Id);
                            using (var fs = File.OpenRead(stageFile))
                                CopyStreamChecked(fs, Path.Combine(pluginsDir, p.File), p.Sha256, p.Bytes, token, null);
                        }
                    }

                    ApplyPluginConfig(paths.SunbirdHome, plugins, opts.EnableCatppuccin, opts.TranslateTarget);
                }
            }

            bool hasDiscord = File.Exists(paths.PhoenixExe);
            if (hasDiscord)
            {
                try
                {
                    string existingVer = FileVersionInfo.GetVersionInfo(paths.PhoenixExe).FileVersion ?? "";
                    if (existingVer.StartsWith("0.", StringComparison.Ordinal))
                    {
                        hasDiscord = false;
                    }
                }
                catch { }
            }
            if (!hasDiscord)
            {
                token.ThrowIfCancellationRequested();
                report(88, Loc.T("Запуск загрузчика Sunbird для установки Discord Phoenix…", "Opening Sunbird downloader to install Discord Phoenix…"));
                var psi = new ProcessStartInfo(paths.SunbirdExe, "--install-discord") {
                    WorkingDirectory = paths.SunbirdDir,
                    UseShellExecute = false
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        while (!proc.WaitForExit(200))
                        {
                            if (token.IsCancellationRequested)
                            {
                                try { proc.CloseMainWindow(); } catch { }
                                token.ThrowIfCancellationRequested();
                            }
                        }
                    }
                }
                hasDiscord = File.Exists(paths.PhoenixExe);
            }

            token.ThrowIfCancellationRequested();
            report(97, Loc.T("Создание ярлыков и регистрация в Windows…", "Creating shortcuts & registering uninstaller…"));
            RegisterWindowsIntegration(paths, opts);
            report(100, hasDiscord
                ? Loc.T("Установка успешно завершена!", "Installation complete!")
                : Loc.T("Sunbird и плагины установлены. Запустите ярлык для докачки Discord.", "Sunbird & plugins installed. Launch shortcut to finish downloading Discord."));
            return hasDiscord;
        }
        finally
        {
            if (Directory.Exists(work))
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }
#endif

    internal static void Uninstall(InstallPaths paths, bool removeUserData, bool moveSelfOutOfSunbird)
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

        if (moveSelfOutOfSunbird)
        {
            string self = Path.GetFullPath(Self);
            string sunbirdPrefix = Path.GetFullPath(paths.SunbirdDir).TrimEnd('\\') + "\\";
            if (self.StartsWith(sunbirdPrefix, StringComparison.OrdinalIgnoreCase) && File.Exists(self))
            {
                string moved = GetCleanupMoveTarget(self, paths);
                MoveFileEx(self, moved, 1 /* MOVEFILE_REPLACE_EXISTING */);
            }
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
        Require(File.Exists(paths.SunbirdExe), Loc.T("Sunbird не найден. Сначала выполните установку.", "Sunbird not found. Please install first."));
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
                    Uninstall(paths, wipe, true);
                    MessageBox.Show(
                        wipe
                            ? Loc.T("Discord Phoenix, Sunbird и все их данные удалены.\nОбычный Discord не затронут.", "Discord Phoenix, Sunbird, and all their data have been removed.\nRegular Discord was not touched.")
                            : Loc.T("Discord Phoenix и Sunbird удалены.\nНастройки и плагины сохранены в ", "Discord Phoenix and Sunbird removed.\nSettings and plugins kept in ") + paths.SunbirdHome + Loc.T("\nОбычный Discord не затронут.", "\nRegular Discord was not touched."),
                        "Discord Phoenix + Sunbird",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return 0;
                }
            }

            Require(args.Length == 0, "Unknown launch argument.");
            Require(Environment.OSVersion.Version.Major >= 10, Loc.T("Требуется Windows 10 или Windows 11 (x64).", "Windows 10 or Windows 11 (x64) is required."));
            Application.Run(new InstallerForm(InstallPaths.Default(), false));
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Loc.T("Discord Phoenix + Sunbird — ошибка", "Discord Phoenix + Sunbird — Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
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
            AutoEllipsis = true,
            UseMnemonic = false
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
            AutoEllipsis = true,
            UseMnemonic = false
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
        string modeLabel = Setup.IsOnlineBuild
            ? Loc.T("Онлайн-установщик", "Online installer")
            : Loc.T("Полностью офлайн-установщик", "Fully offline installer");
        subtitleLbl.Text = modeLabel + "  •  Phoenix " + Setup.PhoenixVersion + " + Sunbird " + Setup.SunbirdVersion;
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
            if (alreadyInstalled)
            {
                statusLabel.Text = Loc.T(
                    "Discord Phoenix уже установлен — можно обновить или переустановить плагины.",
                    "Discord Phoenix is already installed — you can update or reinstall plugins.");
            }
            else if (Setup.IsOnlineBuild)
            {
                statusLabel.Text = Loc.T(
                    "Онлайн-загрузка с серверов Discord и GitHub (SHA-256) • ~750 МБ на диске",
                    "Downloads from official Discord & GitHub (SHA-256) • ~750 MB disk space");
            }
            else
            {
                statusLabel.Text = Loc.T(
                    "Готов к офлайн-установке • интернет не нужен • ~750 МБ на диске",
                    "Ready for offline install • no internet needed • ~750 MB disk space");
            }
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
                Setup.Uninstall(paths, dlg.RemoveUserData, false);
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
            bool complete = await Task.Run(() => Setup.Install(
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
            if (complete)
            {
                statusLabel.Text = opts.InstallPlugins
                    ? Loc.T("Готово! Все 17 плагинов и настройки установлены. Можно запускать!", "Done! All 17 plugins and settings installed. Ready to launch!")
                    : Loc.T("Готово! Клиент Discord Phoenix + Sunbird установлен.", "Done! Discord Phoenix + Sunbird client installed.");
            }
            else
            {
                statusLabel.Text = Loc.T(
                    "Sunbird и плагины готовы! Нажмите «Запустить Phoenix», чтобы докачать клиент.",
                    "Sunbird & plugins ready! Click \"Launch Phoenix\" to download Discord.");
            }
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
