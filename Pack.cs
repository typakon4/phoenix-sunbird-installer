using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// Packs a compiled offline stub EXE + verified unpacked Discord Phoenix client files
// (repacked per-file with GZip so Windows 10 needs no tar/zstd) + Sunbird + 17 plugins.
internal static class Pack
{
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("PXSBBND1");

    static string Sha256File(string path)
    {
        using (var sha = SHA256.Create())
        using (var fs = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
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
        try
        {
            if (args.Length < 8)
            {
                Console.Error.WriteLine("Usage: Pack.exe <stubExe> <outputExe> <phoenixAppDir> <sunbirdExe> <phoenixDll> <versionTxt> <pluginsDir> <presetJson>");
                return 1;
            }

            string stubExe = args[0];
            string outputExe = args[1];
            string phoenixAppDir = args[2];
            string sunbirdExe = args[3];
            string phoenixDll = args[4];
            string versionTxt = args[5];
            string pluginsDir = args[6];
            string presetJson = args[7];

            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            var preset = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(presetJson, Encoding.UTF8));
            var refs = (Dictionary<string, object>)preset["reference_versions"];
            string expectedPhoenixVer = (string)refs["phoenix"];
            string expectedSunbirdVer = (string)refs["sunbird"];
            string expectedSunbirdExeSha = (string)refs["sunbird_exe_sha256"];
            string expectedSunbirdDllSha = (string)refs["sunbird_dll_sha256"];
            var artifacts = ((System.Collections.IEnumerable)preset["plugin_artifacts"]).Cast<Dictionary<string, object>>().ToArray();
            string sunbirdBuild = File.ReadAllText(versionTxt, Encoding.UTF8).Trim();

            string discordExe = Path.Combine(phoenixAppDir, "Discord.exe");
            if (!File.Exists(discordExe))
                throw new FileNotFoundException("Discord.exe not found in " + phoenixAppDir);
            string actualVer = FileVersionInfo.GetVersionInfo(discordExe).FileVersion;
            if (actualVer != expectedPhoenixVer)
                throw new InvalidOperationException("Discord.exe version mismatch: expected " + expectedPhoenixVer + ", got " + actualVer);

            string[] appFiles = Directory.GetFiles(phoenixAppDir, "*", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Console.WriteLine("Packing " + appFiles.Length + " Discord Phoenix " + expectedPhoenixVer + " files -> " + outputExe);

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
                    string rel = full.Substring(phoenixAppDir.TrimEnd('\\', '/').Length + 1).Replace('\\', '/');
                    // .kef Krisp model files are encrypted/high-entropy; store directly to avoid expansion
                    bool compress = !rel.EndsWith(".kef", StringComparison.OrdinalIgnoreCase);
                    entries.Add(AppendEntry(output, payloadStart, "app/" + rel, full, compress, null));
                }

                entries.Add(AppendEntry(output, payloadStart, "sunbird.exe", sunbirdExe, true, expectedSunbirdExeSha));
                entries.Add(AppendEntry(output, payloadStart, "phoenix.dll", phoenixDll, true, expectedSunbirdDllSha));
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
                    { "format", 3 },
                    { "phoenixVersion", expectedPhoenixVer },
                    { "sunbirdVersion", expectedSunbirdVer },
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
    }
}
