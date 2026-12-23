using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Relay;

internal static class CablePackage
{
    // Keep in sync with scripts/release.py. The portable directory is user writable.
    internal const string Name = "VBCABLE_Driver_Pack46.zip";
    internal const string Hash = "bc44e8974191a5a2427d6c979e2dab08dbb09925f3f435dfa2f0ba3e45b6eb90";
    const string Url = "https://download.vb-audio.com/Download_CABLE/" + Name;
    const string Setup = "VBCABLE_Setup_x64.exe";
    const int Limit = 4 * 1024 * 1024;
    static string Archive => Path.Combine(AppContext.BaseDirectory, Name);
    internal static bool Bundled => File.Exists(Archive);

    internal static byte[] Read(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length is 0 or > Limit) throw new InvalidDataException();
        var bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    internal static void Extract(byte[] bytes, string directory)
    {
        // Extract exactly the bytes we verified. Never reopen the original by path.
        if (!SHA256.HashData(bytes).AsSpan().SequenceEqual(Convert.FromHexString(Hash)))
            throw new InvalidDataException();
        using var zip = new MemoryStream(bytes, writable: false);
        ZipFile.ExtractToDirectory(zip, directory);
    }

    internal static async Task<int> RunAsync(Action<CableStep> progress, bool download, bool verifyOnly = false)
    {
        byte[] bytes;
        if (download && !verifyOnly)
        {
            progress(CableStep.Downloading);
            using var http = new HttpClient { MaxResponseContentBufferSize = Limit, Timeout = TimeSpan.FromSeconds(60) };
            bytes = await http.GetByteArrayAsync(Url);
        }
        else bytes = Read(Archive);

        var folder = Directory.CreateTempSubdirectory("AudioRelaySharp-");
        try
        {
            Extract(bytes, folder.FullName);
            // Pack46 uses the x64 setup for 64-bit Windows, including ARM64.
            using var executable = File.OpenRead(Path.Combine(folder.FullName, Setup));
            if (verifyOnly) return 0;
            progress(CableStep.Installing);
            using var child = Process.Start(new ProcessStartInfo
            {
                FileName = executable.Name, WorkingDirectory = folder.FullName,
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = "-h -i -H -n"
            }) ?? throw new IOException("VB-CABLE setup did not start.");
            await child.WaitForExitAsync();
            return child.ExitCode;
        }
        finally
        {
            try { folder.Delete(recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
