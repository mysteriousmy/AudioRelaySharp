using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relay;

public sealed record Target(string Address, int Port, string Name, string Id = "")
{
    public string Key => $"{Address}:{Port}";
    public static Target Parse(string address)
    {
        var a = address.Trim().Split(':');
        if (a.Length > 2 || !IPAddress.TryParse(a[0], out var ip) || ip.AddressFamily != AddressFamily.InterNetwork
            || ip.ToString() != a[0] || ip.GetAddressBytes()[0] is 0 or >= 224)
            throw new FormatException("请输入有效的 IPv4 地址，可附加端口");
        int port = Config.DefaultPort;
        if (a.Length == 2 && (!int.TryParse(a[1], out port) || port is <= 0 or > 65535))
            throw new FormatException("端口应为 1 到 65535");
        return new Target(ip.ToString(), port, ip.ToString());
    }
}

public enum TransportMode { Auto, Udp, Tcp }

public sealed record Config
{
    public const int DefaultPort = 24832, DiscoveryPort = 24831, WebPort = 24833;
    public string Name { get; init; } = OperatingSystem.IsAndroid() ? "Android" : Environment.MachineName;
    public int Port { get; init; } = DefaultPort;
    public bool Host { get; init; }
    public bool Web { get; init; }
    public bool AutoReconnect { get; init; } = true;
    public UpdateSettings Updates { get; init; }
    public bool AutoStart { get; init; }
    public bool Tray { get; init; }
    public bool Dark { get; init; } = true;
    public string Theme { get; init; } = "mint";
    public bool ReduceMotion { get; init; }
    public bool AudioFocus { get; init; }
    public bool VoiceProcessing { get; init; }
    public bool LowLatency { get; init; } = true;
    public bool English { get; init; }
    public string HostSource { get; init; } = OperatingSystem.IsAndroid() ? "off" : "monitor";
    public string HostSink { get; init; } = OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid() ? "virtual" : "off";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PendingCable16 { get; init; }
    public string ClientSource { get; init; } = "off";
    public string ClientSink { get; init; } = "default";
    public EncodingMode Codec { get; init; } = AudioQuality.Default;
    public TransportMode Transport { get; init; }
    public int BufferMs { get; init; } = PlaybackBuffer.LowLatencyMs;
    public bool CustomBuffer { get; init; }
    public int Volume { get; init; } = 100;
    public Target[] Saved { get; init; } = [];
    public string[] Trusted { get; init; } = [];
    public Dictionary<string, Route> Routes { get; init; } = new();

    public Route Defaults(bool incoming) => new(incoming ? HostSource : ClientSource,
        incoming ? HostSink : ClientSink, Codec, BufferMs) { CustomBuffer = CustomBuffer };

    public Route Preferred(string identity, bool incoming) =>
        Routes.GetValueOrDefault(identity) ?? Defaults(incoming);

    public static string Clean(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return "Device";
        var clean = new string(label.Where(c => !char.IsControl(c) && !char.IsSurrogate(c) &&
            char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).Take(36).ToArray()).Trim();
        return clean.Length > 0 ? clean : "Device";
    }

    internal bool IsValid()
    {
        static bool DeviceId(string? s) => s is { Length: > 0 and <= 1024 } && !s.Any(char.IsControl);
        static bool RouteValid(Route r) => r != null && DeviceId(r.Source) && DeviceId(r.Sink) &&
            Enum.IsDefined(r.Codec) && r.BufferMs is >= 0 and <= 200;
        if (Port is < 1 or > 65535 || Name == null || Saved is not {Length: <= 16} || Trusted is not { Length: <= 128 } ||
            !Enum.IsDefined(Codec) || !Enum.IsDefined(Transport) || Routes == null ||
            BufferMs is < 0 or > 200 || Volume is < 0 or > 150 ||
            !DeviceId(ClientSink) || !DeviceId(HostSink) || !DeviceId(ClientSource) || !DeviceId(HostSource))
            return false;
        return Routes.All(p => Fingerprint(p.Key) && RouteValid(p.Value)) &&
            Trusted.All(t => t is { Length: >= 65 and <= 2200 } && Fingerprint(t[..64])) &&
            Saved.All(t => t != null && t.Name != null && t.Port is > 0 and <= 65535 && Fingerprint(t.Id) &&
                IPAddress.TryParse(t.Address, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork);
    }

    internal static bool Fingerprint(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}

public sealed class Profile
{
    readonly Lock gate = new();
    readonly string file;
    Config config;
    public Config Read => Volatile.Read(ref config);
    public X509Certificate2 Certificate { get; }
    public string Id { get; }

    public Profile(string directory)
    {
        Directory.CreateDirectory(directory);
        file = Path.Combine(directory, "settings.json");
        try { config = ReadSettings(File.ReadAllBytes(file)); }
        catch (Exception e) when (e is JsonException or IOException) { config = new(); }
        // Never start a listener or reconnect based on a malformed partial profile.
        if (!config.IsValid()) config = new();
        var cng = Path.Combine(directory, "identity.cng");
        var path = Path.Combine(directory, "identity.pfx");
        Certificate = OperatingSystem.IsWindows() && (File.Exists(cng) ||
            (!OperatingSystem.IsWindowsVersionAtLeast(6, 2) && !File.Exists(path)))
            ? WindowsIdentity(cng) : PfxIdentity(path);
        Id = Certificate.GetCertHashString(HashAlgorithmName.SHA256);
    }

    static Config ReadSettings(byte[] json)
    {
#if NET10_0
        // The .NET 10 source generator passes zero/null for every omitted init
        // property. Supply just those defaults, leaving explicit values (even
        // invalid ones) intact for normal deserialization and validation.
        using var input = JsonDocument.Parse(json);
        if (input.RootElement.ValueKind != JsonValueKind.Object) return new();
        var defaults = JsonSerializer.SerializeToElement(new Config(), RelayJson.Default.Config);
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var field in defaults.EnumerateObject())
                if (!input.RootElement.TryGetProperty(field.Name, out _)) field.WriteTo(writer);
            foreach (var field in input.RootElement.EnumerateObject()) field.WriteTo(writer);
            writer.WriteEndObject();
        }
        return JsonSerializer.Deserialize(buffer.WrittenSpan, RelayJson.Default.Config) ?? new();
#else
        return JsonSerializer.Deserialize(json, RelayJson.Default.Config) ?? new();
#endif
    }

    static X509Certificate2 Issue(ECDsa key)
    {
        var request = new CertificateRequest("CN=AudioRelaySharp", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        foreach (var ip in Lan.Addresses()) names.AddIpAddress(ip);
        request.CertificateExtensions.Add(names.Build());
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
    }

    static X509Certificate2 PfxIdentity(string path)
    {
        if (!File.Exists(path))
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var cert = Issue(key);
            Write(path, cert.Export(X509ContentType.Pfx), false);
        }
        // macOS imports the identity into a temporary keychain. EphemeralKeySet is unsupported there.
        var storage = OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet :
            OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
        return X509CertificateLoader.LoadPkcs12FromFile(path, null, storage);
    }

    // The .NET 11 PFX loader needs CNG reusable hashes, introduced in Windows 8.
    // Keep a non-exportable P-256 key in the user's software KSP instead. The file
    // contains only its random 16-byte identifier and the public DER certificate.
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static X509Certificate2 WindowsIdentity(string path)
    {
        static string Name(Guid id) => $"AudioRelaySharp-{id:N}";
        if (!File.Exists(path))
        {
            var id = Guid.NewGuid();
            using var created = CngKey.Create(CngAlgorithm.ECDsaP256, Name(id));
            try
            {
                using var signer = new ECDsaCng(created);
                using var cert = Issue(signer);
                Write(path, [.. id.ToByteArray(), .. cert.RawData], false);
            }
            catch
            {
                created.Delete();
                throw;
            }
        }
        byte[] data = File.ReadAllBytes(path);
        if (data.Length <= 16) throw new InvalidDataException("Invalid Windows identity");
        using var key = CngKey.Open(Name(new Guid(data.AsSpan(0, 16))));
        using var material = new ECDsaCng(key);
        using var saved = X509CertificateLoader.LoadCertificate(data.AsSpan(16));
        return saved.CopyWithPrivateKey(material);
    }

    static void Write(string path, byte[] data, bool replace)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try
        {
            using (var f = new FileStream(temp, options)) { f.Write(data); f.Flush(true); }
            File.Move(temp, path, replace);
        }
        finally { File.Delete(temp); }
    }
    public void Update(Func<Config, Config> change)
    {
        lock (gate)
        {
            var next = change(config);
            if (next == config) return;
            Write(file, JsonSerializer.SerializeToUtf8Bytes(next, RelayJson.Default.Config), true);
            Volatile.Write(ref config, next);
        }
    }
}

public static class Lan
{
    public static IEnumerable<(IPAddress Ip, IPAddress Broadcast)> Interfaces()
    {
        var result = new List<(IPAddress, IPAddress)>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var b = ua.Address.GetAddressBytes();
                    var m = ua.IPv4Mask.GetAddressBytes();
                    for (int i = 0; i < 4; i++) b[i] |= (byte)~m[i];
                    result.Add((ua.Address, new IPAddress(b)));
                }
            }
        }
        catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException or SocketException) { }
        return result;
    }
    public static IPAddress[] Addresses() => Interfaces().Select(x => x.Ip).Distinct().ToArray();
}

internal sealed record Hello(string Name, bool Send, bool Receive, int Port, EncodingMode Codec, string Nonce,
    byte[]? PublicKey = null, byte[]? Proof = null, TransportMode Transport = TransportMode.Auto,
    EncodingMode[]? Encodings = null);
internal sealed record Welcome(long Session, byte[] Keys);
internal sealed record Offer(bool Send, bool Receive);
internal sealed record Advert(string Name, int Port, string Id, bool Send, bool Receive);

[JsonSerializable(typeof(Config))]
[JsonSerializable(typeof(Hello))]
[JsonSerializable(typeof(Welcome))]
[JsonSerializable(typeof(Offer))]
[JsonSerializable(typeof(Advert))]
internal partial class RelayJson : JsonSerializerContext;
