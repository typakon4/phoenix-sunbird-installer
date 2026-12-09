using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// Packs a compiled stub EXE + verified Phoenix/Sunbird/plugin artifacts into a single offline EXE.
internal static class Pack
{
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("PXSBBND1");

    static string Sha256Bytes(byte[] data)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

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
            {
                src.CopyTo(output, 1024 * 1024);
            }
        }
        else
        {
            using (var src = File.OpenRead(sourcePath))
            using (var gz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                src.CopyTo(gz, 256 * 1024);
            }
        }

        long storedSize = (output.Position - payloadStart) - relOffset;
        Console.WriteLine(string.Format("  + {0,-38} raw={1,10:N0}  stored={2,10:N0}  {3}",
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
            if (args.Length < 6)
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

            string phoenixExpectedHash = "99ad256dff7a22e513b7c015e840338e3dae870741c6db2848259089462528f8";
            string sunbirdExpectedHash = "8c539968ea6b4928bb2c0a77201b87ff17c0aa315ad23c6d8d19e49c40a9c919";
            string sunbirdBuild = File.ReadAllText(versionTxt, Encoding.UTF8).Trim();

            string tempOut = outputExe + ".packing.tmp";
            if (File.Exists(tempOut)) File.Delete(tempOut);

            Console.WriteLine("Packing offline installer -> " + outputExe);
            var entries = new List<Dictionary<string, object>>();

            using (var output = new FileStream(tempOut, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var stub = File.OpenRead(stubExe))
                    stub.CopyTo(output, 256 * 1024);

                long payloadStart = output.Position;
                Console.WriteLine(string.Format("  Stub PE size: {0:N0} bytes", payloadStart));

                entries.Add(AppendEntry(output, payloadStart, "phoenix-setup.exe", phoenixSetup, false, phoenixExpectedHash));
                entries.Add(AppendEntry(output, payloadStart, "sunbird.exe", sunbirdExe, true, sunbirdExpectedHash));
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
                    { "format", 1 },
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
    }
}
