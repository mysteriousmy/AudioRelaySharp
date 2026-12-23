using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;
using AwAUI.Wayland;
using AwAUI.X11;

namespace Relay;

internal static class LinuxDesktop
{
    public static PlatformBackend SelectPlatform()
    {
        // AwAUI 0.3 normally switches to XWayland if the compositor cannot draw
        // title bars. Our client draws its own. Keep both explicit overrides.
        string? requested = Environment.GetEnvironmentVariable("AWAUI_LINUX_BACKEND");
        if (string.Equals(requested, "x11", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(requested, "wayland", StringComparison.OrdinalIgnoreCase) ||
            !WaylandPlatform.IsAvailable())
            return DesktopPlatform.Create();
        try { return new WaylandPlatform(); }
        catch (PlatformNotSupportedException) when (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            return new X11Platform();
        }
    }

    public static void Mount(StudioHost host, Window window, string lockPath)
    {
        var handle = window.TryGetPlatformHandle();
        if (handle is { HandleDescriptor: "XID" })
            host.BindCaption = new X11Caption(window).Bind;

        // A second launch touches the existing per-profile lock. Only enable
        // background minimization once there is a way back without a tray.
        var dispatcher = Application.Current?.Platform.Backend?.Dispatcher;
        if (dispatcher == null) return;
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(Path.GetDirectoryName(lockPath)!, Path.GetFileName(lockPath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Attributes
            };
            watcher.Changed += (_, _) => dispatcher.Post(() =>
            {
                if (!window.IsVisible || window.WindowState == WindowState.Minimized)
                    window.BringToFront();
            });
            watcher.Error += (_, _) => dispatcher.Post(() =>
            {
                host.MinimizeToBackground = false;
                if (!window.IsVisible) window.BringToFront();
            });
            watcher.EnableRaisingEvents = true;
            window.Closed += _ => watcher.Dispose();

            // niri has no traditional minimized state. Other compositors
            // continue to receive xdg_toplevel.set_minimized.
            var desktops = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.Split(':');
            host.MinimizeToBackground = handle is { HandleDescriptor: "wl_surface" } &&
                desktops?.Contains("niri", StringComparer.OrdinalIgnoreCase) == true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            watcher?.Dispose();
        }
    }

    public static bool RequestActivation(string lockPath)
    {
        try
        {
            File.SetLastWriteTimeUtc(lockPath, DateTime.UtcNow);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
