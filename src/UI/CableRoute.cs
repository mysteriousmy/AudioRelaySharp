namespace Relay;

public enum CableStep { Checking, Downloading, Installing, Waiting }

// The first values are also the exit codes consumed by Windows Setup.
public enum CableStatus
{
    Ready = 0, Failed = 1, Cancelled = 2, Pending = 3, No16Channels = 4,
    InvalidPackage = 5, Busy = 6, DownloadFailed = 7, DeviceError = 8, RouteChanged = 9
}

public readonly record struct CableResult(CableStatus Status, int? Error = null);

public interface ICableSetup
{
    bool Bundled { get; }
    Task<CableResult> InstallAsync(Action<CableStep> progress);
}

public static class CableRoute
{
    // WASAPI may add a device number, including inside the adapter suffix.
    // CABLE Input, CABLE-A/B and the "loop:" monitor are different endpoints.
    static string Label(Device device)
    {
        static string WithoutNumber(string text)
        {
            int n = 0;
            while (n < text.Length && char.IsAsciiDigit(text[n])) n++;
            return n > 0 && n < text.Length && text[n] == '-' ? text[(n + 1)..] : text;
        }

        var name = WithoutNumber(device.Name.Replace(" ", ""));
        int start = name.IndexOf('(');
        if (start < 0) return name;
        if (!name.EndsWith(')') ||
            !WithoutNumber(name[(start + 1)..^1]).Equals("VB-AudioVirtualCable", StringComparison.OrdinalIgnoreCase))
            return "";
        return name[..start];
    }

    static bool Render(Device d) => !d.Capture && d.Id.StartsWith("out:", StringComparison.Ordinal);

    public static Device? Find16(IReadOnlyList<Device> devices) =>
        devices.FirstOrDefault(d => Render(d) && Label(d).Equals("CABLEIn16Ch", StringComparison.OrdinalIgnoreCase));

    public static bool IsStandard(Device d) =>
        Render(d) && Label(d).Equals("CABLEInput", StringComparison.OrdinalIgnoreCase);

    public static bool HasBaseCable(IReadOnlyList<Device> devices) =>
        Find16(devices) != null || devices.Any(d => IsStandard(d) ||
            d.Capture && d.Id.StartsWith("in:", StringComparison.Ordinal) &&
            Label(d).Equals("CABLEOutput", StringComparison.OrdinalIgnoreCase));

    public static void ApplyPending(Profile profile, IReadOnlyList<Device> devices)
    {
        if (profile.Read.PendingCable16 && Find16(devices) is { } cable)
            profile.Update(c => c.PendingCable16 ? c with { HostSink = cable.Id, PendingCable16 = false } : c);
    }
}
