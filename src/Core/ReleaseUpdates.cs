using System.Net;
using System.Text.Json;

namespace Relay;

// Shared by the native profile and the browser's per-origin preferences.
// A missing entry in older profiles enables the daily check.
public readonly record struct UpdateSettings(bool Disabled = false, long LastAttempt = 0,
    long LastSuccess = 0, string? Latest = null, string? Dismissed = null)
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
        ? this with { Latest = version.ToString(), LastAttempt = now, LastSuccess = now }
        : this with { LastAttempt = now };

    public bool HasUpdate(Version installed) =>
        ReleaseUpdates.ParseVersion(Latest) is { } latest && latest > installed;

    public bool ShouldNotify(Version installed) => Latest != Dismissed && HasUpdate(installed);
}

public enum UpdateError { None, Offline, Timeout, RateLimit, InvalidRelease }
public readonly record struct UpdateResult(Version? Version, UpdateError Error = UpdateError.None);

public static class ReleaseUpdates
{
    const string Endpoint = "https://api.github.com/repos/mysteriousmy/AudioRelaySharp/releases/latest";
    // Never open a URL supplied by the network or by saved preferences.
    public static readonly Uri Downloads = new("https://github.com/mysteriousmy/AudioRelaySharp/releases/latest");
    public static readonly Version Installed = new(typeof(ReleaseUpdates).Assembly.GetName().Version!.ToString(3));

    public static Version? ParseVersion(string? value) =>
        value is { Length: > 0 and <= 32 } && Version.TryParse(value, out var v) &&
        v.Build >= 0 && v.Revision < 0 && v.ToString() == value ? v : null;

    internal static UpdateResult Parse(ReadOnlyMemory<byte> json)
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
                return new(version);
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
