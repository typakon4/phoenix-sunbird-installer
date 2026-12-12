using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// Packs a compiled stub EXE + verified Phoenix (repacked per-file with GZip so Windows 10 needs no tar/zstd)
// + Sunbird + 17 plugins into a single offline EXE.
internal static class Pack
{
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("PXSBBND1");
    const string PhoenixExpectedHash = "99ad256dff7a22e513b7c015e840338e3dae870741c6db2848259089462528f8";
    const string SunbirdExpectedHash = "8c539968ea6b4928bb2c0a77201b87ff17c0aa315ad23c6d8d19e49c40a9c919";

    static string Sha256File(string path)
    {
        using (var sha = SHA256.Create())
        using (var fs = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
    }

    static void ExtractPhoenixForBuild(string phoenixSetup, string destDir)
    {
        string actual = Sha256File(phoenixSetup);
        if (!string.Equals(actual, PhoenixExpectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SHA-256 mismatch for phoenix-setup.exe: expected " + PhoenixExpectedHash + ", got " + actual);

        Directory.CreateDirectory(destDir);
        string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        string tarErr = "";
        int tarCode = -1;
        if (File.Exists(tar))
        {
            var psi = new ProcessStartInfo(tar, "-xf \"" + phoenixSetup + "\" -C \"" + destDir + "\"") {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(psi))
            {
                tarErr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                tarCode = p.ExitCode;
            }
        }

        if (tarCode != 0)
        {
            string sevenZip = new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe"),
                "7z.exe"
            }.FirstOrDefault(p => p == "7z.exe" || File.Exists(p));

            Console.WriteLine("Build-host tar.exe failed (code " + tarCode + "), falling back to 7-Zip...");
            if (Directory.Exists(destDir)) Directory.Delete(destDir, true);
            Directory.CreateDirectory(destDir);

            var psi7 = new ProcessStartInfo(sevenZip, "x -tzip -y \"-o" + destDir + "\" \"" + phoenixSetup + "\"") {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(psi7))
            {
                string err7 = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new InvalidOperationException("Failed to unpack phoenix-setup.exe with both tar.exe and 7z.exe.\ntar: " + tarErr + "\n7z: " + err7);
            }
        }

        string discordExe = Path.Combine(destDir, "Discord.exe");
        if (!File.Exists(discordExe))
            throw new FileNotFoundException("Discord.exe not found after unpacking phoenix-setup.exe");
        string ver = FileVersionInfo.GetVersionInfo(discordExe).FileVersion;
        if (ver != "0.1.0.2498")
            throw new InvalidOperationException("Unexpected Discord.exe version: " + ver);
    }

    static Dictionary<string, object> AppendEntry(
        FileStream output,
        long payloadStart,
        string name,
        string sourcePath,
        bool useGzip,
        string expectedSha256)
    {
        string actualSha = Sha256File(sourcePath);
        if (!string.IsNullOrEmpty(expectedSha256) &&
            !string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("SHA-256 mismatch for " + name + ": expected " + expectedSha256 + ", got " + actualSha);
        }

        long rawSize = new FileInfo(sourcePath).Length;
        long relOffset = output.Position - payloadStart;

        if (!useGzip)
        {
            using (var src = File.OpenRead(sourcePath))
                src.CopyTo(output, 1024 * 1024);
        }
        else
        {
            using (var src = File.OpenRead(sourcePath))
            using (var gz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                src.CopyTo(gz, 512 * 1024);
        }

        long storedSize = (output.Position - payloadStart) - relOffset;
        Console.WriteLine(string.Format("  + {0,-58} raw={1,11:N0}  stored={2,11:N0}  {3}",
            name, rawSize, storedSize, useGzip ? "gzip" : "store"));

        return new Dictionary<string, object> {
            { "name", name },
            { "offset", relOffset },
            { "storedSize", storedSize },
            { "rawSize", rawSize },
            { "gzip", useGzip },
            { "sha256", actualSha }
        };
    }

    static int Main(string[] args)
    {
        string unpackDir = null;
        try
        {
            if (args.Length < 8)
            {
                Console.Error.WriteLine("Usage: Pack.exe <stubExe> <outputExe> <phoenixSetup> <sunbirdExe> <phoenixDll> <versionTxt> <pluginsDir> <presetJson>");
                return 1;
            }

            string stubExe = args[0];
            string outputExe = args[1];
            string phoenixSetup = args[2];
            string sunbirdExe = args[3];
            string phoenixDll = args[4];
            string versionTxt = args[5];
            string pluginsDir = args[6];
            string presetJson = args[7];

            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            var preset = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(presetJson, Encoding.UTF8));
            var artifacts = ((System.Collections.IEnumerable)preset["plugin_artifacts"]).Cast<Dictionary<string, object>>().ToArray();
            string sunbirdBuild = File.ReadAllText(versionTxt, Encoding.UTF8).Trim();

            unpackDir = Path.Combine(Path.GetTempPath(), "PhoenixPackUnpack-" + Guid.NewGuid().ToString("N"));
            Console.WriteLine("Verifying & unpacking phoenix-setup.exe for universal Windows 10/11 GZip repack...");
            ExtractPhoenixForBuild(phoenixSetup, unpackDir);

            string[] appFiles = Directory.GetFiles(unpackDir, "*", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Console.WriteLine("Repacking " + appFiles.Length + " Discord Phoenix client files -> " + outputExe);

            string tempOut = outputExe + ".packing.tmp";
            if (File.Exists(tempOut)) File.Delete(tempOut);

            var entries = new List<Dictionary<string, object>>();

            using (var output = new FileStream(tempOut, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var stub = File.OpenRead(stubExe))
                    stub.CopyTo(output, 256 * 1024);

                long payloadStart = output.Position;
                Console.WriteLine(string.Format("  Stub PE size: {0:N0} bytes", payloadStart));

                foreach (var full in appFiles)
                {
                    string rel = full.Substring(unpackDir.Length + 1).Replace('\\', '/');
                    // .kef Krisp model files are encrypted/high-entropy; store directly to avoid expansion
                    bool compress = !rel.EndsWith(".kef", StringComparison.OrdinalIgnoreCase);
                    entries.Add(AppendEntry(output, payloadStart, "app/" + rel, full, compress, null));
                }

                entries.Add(AppendEntry(output, payloadStart, "sunbird.exe", sunbirdExe, true, SunbirdExpectedHash));
                entries.Add(AppendEntry(output, payloadStart, "phoenix.dll", phoenixDll, true, null));
                entries.Add(AppendEntry(output, payloadStart, "version.txt", versionTxt, false, null));

                foreach (var art in artifacts)
                {
                    string file = (string)art["file"];
                    string sha = (string)art["sha256"];
                    string full = Path.Combine(pluginsDir, file);
                    if (!File.Exists(full))
                        throw new FileNotFoundException("Missing plugin file: " + full);
                    entries.Add(AppendEntry(output, payloadStart, "plugins/" + file, full, true, sha));
                }

                var tocObj = new Dictionary<string, object> {
                    { "format", 2 },
                    { "phoenixVersion", "0.1.0.2498" },
                    { "sunbirdVersion", "0.8.0" },
                    { "sunbirdBuild", sunbirdBuild },
                    { "entries", entries.ToArray() }
                };

                byte[] tocBytes = new UTF8Encoding(false).GetBytes(json.Serialize(tocObj));
                long tocStart = output.Position;
                output.Write(tocBytes, 0, tocBytes.Length);

                byte[] tocHash;
                using (var sha = SHA256.Create()) tocHash = sha.ComputeHash(tocBytes);

                using (var bw = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
                {
                    bw.Write(Magic);
                    bw.Write(payloadStart);
                    bw.Write(tocStart);
                    bw.Write((long)tocBytes.Length);
                    bw.Write(tocHash);
                }

                Console.WriteLine(string.Format("Total offline EXE size: {0:N0} bytes ({1:F1} MB)",
                    output.Position, output.Position / (1024.0 * 1024.0)));
            }

            if (File.Exists(outputExe)) File.Delete(outputExe);
            File.Move(tempOut, outputExe);
            Console.WriteLine("Packed successfully.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Pack failed: " + ex.Message);
            return 1;
        }
        finally
        {
            if (unpackDir != null && Directory.Exists(unpackDir))
            {
                try { Directory.Delete(unpackDir, true); } catch { }
            }
        }
    }
}
