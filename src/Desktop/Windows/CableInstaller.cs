using System.ComponentModel;
using Microsoft.Win32;

namespace Relay;

internal sealed class CableInstaller(Profile profile, Func<IReadOnlyList<Device>> devices,
    Func<Action<CableStep>, Task<int>> install, Func<bool> installed, bool bundled, bool supports16) : ICableSetup
{
    int running;
    public bool Bundled => bundled;

    internal static CableInstaller Create(Profile profile, IAudioBackend audio, bool allowDownload)
    {
        bool bundled = CablePackage.Bundled;
        return new(profile, audio.Devices, progress => CablePackage.RunAsync(progress, allowDownload && !bundled),
            DriverPresent, bundled, OperatingSystem.IsWindowsVersionAtLeast(10));
    }

    static bool DriverPresent()
    {
        // The endpoints can be disabled or still starting after a reboot.
        if (!OperatingSystem.IsWindows()) return false;
        using var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\VBAudioVACMME");
        return service != null;
    }

    public async Task<CableResult> InstallAsync(Action<CableStep> progress)
    {
        if (Interlocked.Exchange(ref running, 1) != 0) return new(CableStatus.Busy);
        try
        {
            progress(CableStep.Checking);
            string original = profile.Read.HostSink;
            var list = devices();
            if (CableRoute.Find16(list) is { } existing) return Select(existing, original);
            if (CableRoute.HasBaseCable(list) || installed())
                return new(profile.Read.PendingCable16 ? CableStatus.Pending : CableStatus.No16Channels);

            int code;
            try { code = await install(progress); }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return new(CableStatus.Cancelled); }
            catch (Win32Exception e) { return new(CableStatus.Failed, e.NativeErrorCode); }
            catch (InvalidDataException) { return new(CableStatus.InvalidPackage); }
            catch (FileNotFoundException) { return new(CableStatus.InvalidPackage); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            { return new(CableStatus.DownloadFailed); }
            if (code == 1223) return new(CableStatus.Cancelled);
            if (code is not (0 or 3010 or 1641)) return new(CableStatus.Failed, code);

            progress(CableStep.Waiting);
            // A successful exit is not evidence of a usable device. WASAPI may first
            // publish just the ordinary input, or drop an endpoint during enumeration.
            for (int attempt = 0; attempt < 24; attempt++)
            {
                if (attempt != 0) await Task.Delay(500);
                try { list = devices(); }
                catch (IOException) { continue; }
                if (CableRoute.Find16(list) is { } cable) return Select(cable, original);
                if (!supports16 && CableRoute.HasBaseCable(list)) return new(CableStatus.No16Channels);
                if (code is 3010 or 1641) break;
            }

            if (!CableRoute.HasBaseCable(list) && !installed() && code == 0)
                return new(CableStatus.DeviceError);
            if (!supports16) return new(CableStatus.No16Channels);
            // Finish once, on the next device refresh (also runs after a reboot).
            profile.Update(c => c.HostSink == original ? c with { PendingCable16 = true } : c);
            return new(profile.Read.PendingCable16 ? CableStatus.Pending : CableStatus.RouteChanged);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return new(CableStatus.DeviceError, e.HResult); }
        finally { Volatile.Write(ref running, 0); }
    }

    CableResult Select(Device cable, string original)
    {
        // A manual route change during UAC or enumeration takes precedence.
        profile.Update(c => c.HostSink == original ? c with { HostSink = cable.Id, PendingCable16 = false } : c);
        return new(profile.Read.HostSink == cable.Id ? CableStatus.Ready : CableStatus.RouteChanged);
    }
}
