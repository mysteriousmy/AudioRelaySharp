using System.Runtime.InteropServices;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Graphics;
using AwAUI.Platform;
using AwAUI.UI;
using Relay;
#if WIN32_DESKTOP
using PlatformRenderer = AwAUI.Rhi.D3D11.D3D11Renderer;
#elif !MACOS_DESKTOP
using PlatformRenderer = AwAUI.Rhi.Gles.GlesRenderer;
#endif

if (args is ["--version"])
{
#if WIN32_DESKTOP
    ParentConsole.Attach();
#endif
    LocalControl.PrintVersion();
    return 0;
}
#if WIN32_DESKTOP
DisablePowerThrottling();
#endif
if (args.Length != 0 && args is not ["gui"] &&
    (!args[0].StartsWith('-') || args[0] is "-h" or "--json" or "--help" or "--version" or "--devices" or
        "--window-service" or "--install-vb-cable" || args[0].StartsWith("--check-", StringComparison.Ordinal)))
{
    try { return CliLauncher.Forward(args); }
    catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
}
if (args is ["gui"]) args = [];

string home = Environment.GetEnvironmentVariable("ARS_PROFILE") ??
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
        Environment.SpecialFolderOption.DoNotVerify), "AudioRelaySharp");
Directory.CreateDirectory(home);
using var windowLock = TryClaim(home);
if (windowLock == null) return DesktopLifetime.Activate(home);
using var lifetime = new DesktopLifetime(home);
using var engine = new StudioClient(home, CliLauncher.StartService);
try { engine.ChangeAsync(ServiceAction.Start).GetAwaiter().GetResult(); }
catch (Exception e) { engine.Report(e.Message); }

TrayIcon? tray = null;
StudioHost host = null!;
host = new StudioHost(engine)
{
    MountWindow = Mount, Web = engine.WebAsync, Service = engine,
    Usb = command => UsbBridge.Command([command], engine.Read.Port, CancellationToken.None),
#if WIN32_DESKTOP
    Cable = engine,
#endif
};
try
{
#if MACOS_DESKTOP
    // Let AwAUI's AppKit host choose Metal or the requested software backend.
    return AwAppBuilder.Create().ConfigureFonts(StudioApp.RegisterFallback).RunApplication(new StudioApp(host), args);
#else
    using var renderer = VulkanFirstRenderer.Create(static () => PlatformRenderer.CreateDeferred(),
        !DesktopPlatform.IsGpuRendererEnabled || AppLaunchOptions.SoftwareRendererRequested);
    using var windowIcon = LoadWindowIcon();
    return AwAppBuilder.Create().UseRenderer(renderer).ConfigureFonts(StudioApp.RegisterFallback)
#if LINUX_DESKTOP
        .UseClientSideWindowDecorations().UseAppId("AudioRelaySharp")
#endif
        .UseWindow(options => options.Icon = windowIcon)
        .ConfigureHost((ui, context) => LogRenderer(ui, renderer, context.Platform.Name))
        .RunApplication(new StudioApp(host), args);
#endif
}
finally
{
    tray?.Dispose();
}

#if !MACOS_DESKTOP
static Bitmap LoadWindowIcon()
{
    using var stream = typeof(Program).Assembly.GetManifestResourceStream("Relay.Window.png")!;
    var bytes = new byte[stream.Length];
    stream.ReadExactly(bytes);
    return AwAUI.Imaging.PngCodec.Decode(bytes);
}

static void LogRenderer(UIHost ui, RenderBackend renderer, string platform)
{
    if (!OperatingSystem.IsLinux()) return;
    string? path = Environment.GetEnvironmentVariable("AWAUI_LINUX_LOG");
    bool debug = Environment.GetEnvironmentVariable("AWAUI_X11_DEBUG") == "1";
    if (string.IsNullOrWhiteSpace(path) && !debug) return;
    var device = renderer.GetFeature<AwAUI.Rhi.Vulkan.VulkanRenderBackend>()?.Device;
    string message = $"[{DateTime.UtcNow:O}] [AudioRelaySharp] renderer: {ui.BackendName} backend: {platform}";
    if (device != null) message += $" device '{device.Name}'";
    if (renderer is VulkanFirstRenderer { FallbackReason: { } reason }) message += $" (Vulkan unavailable: {reason})";
    if (debug) Console.Error.WriteLine(message);
    if (string.IsNullOrWhiteSpace(path)) return;
    try { File.AppendAllText(path, message + Environment.NewLine); }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
}

#endif

void Mount(Window win)
{
    lifetime.Mount(win);
#if LINUX_DESKTOP
    if (win.TryGetPlatformHandle() is { HandleDescriptor: "XID" })
#endif
        host.HoldShortcut = MicShortcut.Hold;
#if LINUX_DESKTOP
    LinuxDesktop.Mount(host, win);
#endif
    try
    {
        var provider = Application.Current!.Platform.Tray;
        if (!provider.IsSupported || tray != null) return;
        tray = provider.Create();
        tray.Title = tray.ToolTip = "AudioRelaySharp";
        var icon = new byte[32 * 32 * 4];
        int[] heights = [5,10,14,7,11,4];
        for (int x = 0; x < 32; x++)
        for (int y = 0; y < 32; y++)
        {
            int p = (y * 32 + x)*4;
            if (x == 0 || x == 31 || (x-1)%5 >= 3 || Math.Abs(y - 16) > heights[(x-1)/5]) continue;
            icon[p] = 86; icon[p+1] = 226; icon[p+2] = 194; icon[p+3] = 255;
        }
        tray.Icon = Bitmap.FromRgbaUnpremultiplied(icon, new PixelSize(32,32));
        void Show() { if (!win.IsVisible) win.Show(); win.Activate(); }
        tray.Clicked += Show;
        bool? trayEnglish = null;
        void BuildTrayMenu(bool english)
        {
            if (tray == null || trayEnglish == english) return;
            trayEnglish = english;
            var menu = new NativeMenu();
            string L(string s) => english ? Words.En(s) : s;
            menu.Items.Add(new NativeMenuItem(L("打开传输台"), Show));
            menu.Items.Add(new NativeMenuItem(L("切换麦克风静音"), () =>
            {
                if (!engine.Read.PushToTalk || !engine.Voice.Muted) engine.Voice.Mute();
            }));
            menu.Items.Add(new NativeMenuItem(L("全部静音"), () => engine.SetPaused(true)));
            menu.Items.Add(new NativeMenuItem(L("恢复声音"), () => engine.SetPaused(false)));
            menu.Items.Add(new NativeMenuItem(L("断开全部连接"), () => { foreach (var l in engine.Links) engine.Disconnect(l); }));
            menu.Items.Add(NativeMenuItem.Separator());
            menu.Items.Add(new NativeMenuItem(L("退出"), lifetime.Quit));
            tray.Menu = menu;
        }
        host.UpdateTrayLanguage = BuildTrayMenu;
        BuildTrayMenu(engine.Read.English);
        tray.IsVisible = true;
        host.TrayAvailable = true;
        win.ClosingRequested += e =>
        {
            if (engine.Read.Tray && !lifetime.Exiting && !e.IsProgrammatic) { e.Cancel = true; win.Hide(); }
        };
    }
    catch (Exception e) { engine.Report("托盘不可用 · " + e.Message); }
}


static FileStream? TryClaim(string home)
{
    string path = Path.Combine(home, "window.lock");
    try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
    catch (IOException) when (File.Exists(path)) { return null; }
}

#if WIN32_DESKTOP
static unsafe void DisablePowerThrottling()
{
    [DllImport("kernel32.dll")] static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern int SetProcessInformation(nint process, int infoClass, uint* info, uint size);
    const uint ExecutionSpeed = 0x1, IgnoreTimerResolution = 0x4;
    uint* state = stackalloc uint[3];
    state[0] = 1;
    state[1] = ExecutionSpeed | IgnoreTimerResolution;
    state[2] = 0;
    SetProcessInformation(GetCurrentProcess(), 4, state, 12);
}
#endif
