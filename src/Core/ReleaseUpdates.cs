using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Relay;

// Shared by the native profile and the browser's per-origin preferences.
// A missing entry in older profiles enables the daily check.
public readonly record struct UpdateSettings(bool Disabled = false, long LastAttempt = 0,
    long LastSuccess = 0, string? Latest = null, string? Dismissed = null,
    string? Notes = null, string? NotesEnglish = null, string? Asset = null)
{
    public bool Due(long now)
    {
        if (Disabled) return false;
        // A failed request should not turn every launch into a retry. Allow
        // clock corrections without suppressing updates indefinitely.
        long delay = LastSuccess == LastAttempt ? 86400 : 3600;
        return LastAttempt <= 0 || now < LastAttempt || now - LastAttempt >= delay;
    }

    public UpdateSettings Record(UpdateResult result, long now) => result.Version is { } version
        ? this with { Latest = version.ToString(), LastAttempt = now, LastSuccess = now,
            Notes = result.Notes, NotesEnglish = result.NotesEnglish, Asset = result.Asset }
        : this with { LastAttempt = now };

    public bool HasUpdate(Version installed) =>
        ReleaseUpdates.ParseVersion(Latest) is { } latest && latest > installed;

    public bool ShouldNotify(Version installed) => Latest != Dismissed && HasUpdate(installed);
}

public enum UpdateError { None, Offline, Timeout, RateLimit, InvalidRelease }
public readonly record struct UpdateResult(Version? Version, UpdateError Error = UpdateError.None,
    string? Notes = null, string? NotesEnglish = null, string? Asset = null);

internal enum PackageKind { Archive, Deb, AppImage, Arch, Setup, Portable, Mac, Android, Web, Unknown }

internal readonly record struct PackageTarget(PackageKind Kind, Architecture Cpu, bool Compatible)
{
    public static PackageTarget Current()
    {
        Architecture cpu = RuntimeInformation.ProcessArchitecture;
        if (OperatingSystem.IsBrowser()) return new(PackageKind.Web, cpu, false);
        if (OperatingSystem.IsAndroid()) return new(PackageKind.Android, cpu, false);
        if (OperatingSystem.IsMacOS()) return new(PackageKind.Mac, cpu, false);
        string path = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        PackageKind kind = PackageKind.Unknown;
        if (OperatingSystem.IsWindows())
            kind = File.Exists(Path.Combine(path, "unins000.exe")) ? PackageKind.Setup : PackageKind.Portable;
        else if (OperatingSystem.IsLinux())
        {
            bool packaged = path.EndsWith("/usr/lib/audiorelaysharp", StringComparison.Ordinal);
            if (packaged && (Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } ||
                path.Contains("/.mount_", StringComparison.Ordinal))) kind = PackageKind.AppImage;
            else if (packaged && (File.Exists("/etc/arch-release") || path.Contains("/audiorelaysharp-bin-", StringComparison.Ordinal) ||
                path.Contains("/audiorelaysharp-compatible-bin-", StringComparison.Ordinal))) kind = PackageKind.Arch;
            else kind = packaged ? PackageKind.Deb : PackageKind.Archive;
        }
#if NET10_0
        return new(kind, cpu, true);
#else
        return new(kind, cpu, false);
#endif
    }

    public string? Name(Version version)
    {
        string prefix = $"AudioRelaySharp-{version}-";
        string edition = Compatible ? "-compatible" : "";
        string cpu = Cpu == Architecture.Arm64 ? "arm64" : "x64";
        return Kind switch
        {
            PackageKind.Mac => prefix + "osx-universal.dmg",
            PackageKind.Android => Cpu switch
            {
                Architecture.Arm64 => prefix + "android.apk",
                Architecture.Arm => prefix + "android-arm32.apk",
                Architecture.X64 => prefix + "android-x86_64.apk",
                _ => null
            },
            PackageKind.Web => prefix + "web.zip",
            _ when Cpu is not (Architecture.X64 or Architecture.Arm64) => null,
            PackageKind.Setup => $"{prefix}win-{cpu}{edition}-setup.exe",
            PackageKind.Portable => $"{prefix}win-{cpu}{edition}.zip",
            PackageKind.AppImage => $"{prefix}linux-{cpu}{edition}.AppImage",
            PackageKind.Deb => $"{prefix}linux-{cpu}{edition}.deb",
            PackageKind.Archive => $"{prefix}linux-{cpu}{edition}.tar.gz",
            PackageKind.Arch => $"audiorelaysharp{edition}-bin-{version}-1-{(cpu == "x64" ? "x86_64" : "aarch64")}.pkg.tar.zst",
            _ => null
        };
    }
}

public static class ReleaseUpdates
{
    const string Endpoint = "https://api.github.com/repos/mysteriousmy/AudioRelaySharp/releases/latest";
    // Never open a URL supplied by the network or by saved preferences.
    public static readonly Uri Downloads = new("https://github.com/mysteriousmy/AudioRelaySharp/releases/latest");
    public static readonly Version Installed = new(typeof(ReleaseUpdates).Assembly.GetName().Version!.ToString(3));

    public static Version? ParseVersion(string? value) =>
        value is { Length: > 0 and <= 32 } && Version.TryParse(value, out var v) &&
        v.Build >= 0 && v.Revision < 0 && v.ToString() == value ? v : null;

    public static Uri? Package(string? release, string? asset)
    {
        if (ParseVersion(release) is not { } v || asset == null || asset != PackageTarget.Current().Name(v)) return null;
        return new Uri($"https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v{v}/{asset}");
    }

    public static Uri Details(string? release) => ParseVersion(release) is { } version
        ? new Uri($"https://github.com/mysteriousmy/AudioRelaySharp/releases/tag/v{version}") : Downloads;

    // Display release highlights as plain text, never rich HTML or remote
    // anchors. Stop before the package table. Bound both the UI and cache.
    internal static (string? Zh, string? En) Highlights(string body)
    {
        var zh = new List<string>(6);
        var en = new List<string>(6);
        foreach (var raw in body.AsSpan(0, Math.Min(12000, body.Length)).EnumerateLines())
        {
            var line = raw.Trim();
            if (line.StartsWith("### Downloads", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("## Downloads", StringComparison.OrdinalIgnoreCase) || line.StartsWith("|")) break;
            if (!line.StartsWith("- ") && !line.StartsWith("* ")) continue;
            line = line[2..];
            var b = new StringBuilder();
            bool chinese = false;
            for (int i = 0; i < line.Length && b.Length < 240; i++)
            {
                char c = line[i];
                if (c == ']' && i + 1 < line.Length && line[i + 1] == '(')
                {
                    int end = line[(i + 2)..].IndexOf(')');
                    if (end < 0) break;
                    i += end + 2;
                    continue;
                }
                if (c is '<' or '>') break;
                if (c is '[' or ']' or '`' or '*' || char.IsControl(c) || char.IsSurrogate(c) ||
                    char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;
                if (c is >= '㐀' and <= '鿿') chinese = true;
                b.Append(c);
            }
            string text = b.ToString().Trim();
            var group = chinese ? zh : en;
            if (group.Count < 6 && text.Length > 0) group.Add(text);
        }
        return (zh.Count == 0 ? null : string.Join('\n', zh), en.Count == 0 ? null : string.Join('\n', en));
    }

    internal static UpdateResult Parse(ReadOnlyMemory<byte> json) => Parse(json, PackageTarget.Current());
    internal static UpdateResult Parse(ReadOnlyMemory<byte> json, PackageTarget target)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.False &&
                root.TryGetProperty("prerelease", out var preview) && preview.ValueKind == JsonValueKind.False &&
                root.TryGetProperty("tag_name", out var tag) && tag.ValueKind == JsonValueKind.String &&
                tag.GetString() is { Length: > 1 } name && name[0] == 'v' && ParseVersion(name[1..]) is { } version)
            {
                var notes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String
                    ? Highlights(body.GetString()!) : default;
                string? asset = null;
                if (target.Name(version) is { } filename && root.TryGetProperty("assets", out var files) &&
                    files.ValueKind == JsonValueKind.Array)
                    foreach (var item in files.EnumerateArray())
                        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var file) &&
                            file.ValueKind == JsonValueKind.String && file.ValueEquals(filename) &&
                            item.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String &&
                            state.ValueEquals("uploaded"))
                        {
                            asset = filename;
                            break;
                        }
                return new(version, Notes: notes.Zh, NotesEnglish: notes.En, Asset: asset);
            }
        }
        catch (JsonException) { }
        return new(null, UpdateError.InvalidRelease);
    }

    public static Task<UpdateResult> CheckAsync(CancellationToken token) =>
        CheckAsync(OperatingSystem.IsBrowser() ? new HttpClientHandler() :
            new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }, token);

    internal static async Task<UpdateResult> CheckAsync(HttpMessageHandler handler, CancellationToken token)
    {
        using var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(12),
            MaxResponseContentBufferSize = 512 * 1024
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        if (!OperatingSystem.IsBrowser()) request.Headers.UserAgent.ParseAdd("AudioRelaySharp");
        try
        {
            using var response = await client.SendAsync(request, token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                return new(null, UpdateError.RateLimit);
            if (response.StatusCode != HttpStatusCode.OK) return new(null, UpdateError.Offline);
            return Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(null, UpdateError.Timeout); }
        catch (Exception e) when (e is HttpRequestException or IOException) { return new(null, UpdateError.Offline); }
    }
}
