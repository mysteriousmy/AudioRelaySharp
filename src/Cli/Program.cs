using System.Diagnostics;
using System.Runtime.InteropServices;
using Relay;

static IAudioBackend CreateBackend(Func<bool>? english = null)
{
#if MACOS_DESKTOP
    if (OperatingSystem.IsMacOSVersionAtLeast(15)) return new CoreAudioBackend();
    throw new PlatformNotSupportedException("AudioRelaySharp requires macOS 15 or later.");
#elif LINUX_DESKTOP
    return LinuxAudio.Create();
#else
    if (OperatingSystem.IsWindows()) return new WasapiBackend(english);
    throw new PlatformNotSupportedException("WASAPI requires Windows.");
#endif
}

#if WIN32_DESKTOP
if (args.Length != 0 && args[0] is not ("--install-vb-cable" or "--window-service")) ParentConsole.Attach();
#endif
if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
{
    Console.WriteLine(AudioService.Help);
    return 0;
}
if (args.FirstOrDefault() == "--version")
{
    LocalControl.PrintVersion();
    return 0;
}
if (args.FirstOrDefault() == "--check-rtc")
{
    try { return BrowserRtc.CheckLibrary(); }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
}
if (args.FirstOrDefault() == "--check-opus")
{
    try { return Diagnostics.OpusCheck(); }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
}
if (args.FirstOrDefault() == "--check-local")
{
    try
    {
#if MACOS_DESKTOP
        var unit = AudioUnit.Create();
        AudioHardware.Check(AudioUnit.AudioComponentInstanceDispose(unit), "close AUHAL");
        Console.WriteLine($"Core Audio · AUHAL available, {AudioHardware.Endpoints().Count} hardware routes");
#endif
        return Diagnostics.LocalCheck();
    }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
}
#if LINUX_DESKTOP
if (args.FirstOrDefault() is "--check-pipewire" or "--check-pulse")
{
    var quality = args.FirstOrDefault(a => a.StartsWith("--opus=", StringComparison.Ordinal));
    EncodingMode mode = args.Contains("--opus") ? AudioQuality.Default : EncodingMode.Pcm;
    if (quality != null)
    {
        if (!int.TryParse(quality.AsSpan(7), out int rate) ||
            !AudioQuality.TryFromKbps(rate, out mode) || mode == EncodingMode.Pcm)
        {
            Console.Error.WriteLine("Unknown Opus bitrate");
            return 2;
        }
    }
    var buffer = args.FirstOrDefault(a => a.StartsWith("--buffer=", StringComparison.Ordinal));
    int bufferMs = PlaybackBuffer.LowLatencyMs;
    if (buffer != null && (!int.TryParse(buffer.AsSpan(9), out bufferMs) ||
        bufferMs is < 0 or > PlaybackBuffer.Maximum || bufferMs % PlaybackBuffer.Step != 0))
    {
        Console.Error.WriteLine("Use --buffer=0 for automatic, or 5–200 in steps of 5 ms.");
        return 2;
    }
    int duration = 5;
    if (args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal) &&
        (!int.TryParse(args[1], out duration) || duration < 1))
    {
        Console.Error.WriteLine("Expected a positive duration in seconds.");
        return 2;
    }
    IAudioBackend backend = args[0] == "--check-pulse" ? new PulseAudioBackend() : new PipeWireBackend();
    return Diagnostics.LinuxCheck(backend, duration, mode, bufferMs,
        args.Contains("--tcp") ? TransportMode.Tcp : TransportMode.Auto);
}
#endif
if (OperatingSystem.IsWindows() && args.FirstOrDefault() == "--check-wasapi")
{
    WasapiBackend.timeBeginPeriod(1);
    try { return Diagnostics.WindowsCheck(); }
    finally { WasapiBackend.timeEndPeriod(1); }
}
if (args.FirstOrDefault() == "--devices")
{
    try
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var backend = CreateBackend();
        foreach (var d in backend.Devices())
            Console.WriteLine($"{(d.Capture ? "IN " : "OUT")} {d.Id}   {d.Name}");
        return 0;
    }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
}

string home = Environment.GetEnvironmentVariable("ARS_PROFILE") ??
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "AudioRelaySharp");
#if WIN32_DESKTOP
if (args.FirstOrDefault() is "--install-vb-cable" or "--check-vb-cable")
{
    try
    {
        if (args[0] == "--check-vb-cable")
            return CablePackage.RunAsync(_ => { }, download: false, verifyOnly: true).GetAwaiter().GetResult();
        Directory.CreateDirectory(home);
        using var claim = TryClaim(home);
        if (claim == null) return (int)CableStatus.Busy;
        var settings = new Profile(home);
        using var certificate = settings.Certificate;
        var setup = CableInstaller.Create(settings, CreateBackend(), allowDownload: false);
        var result = setup.InstallAsync(_ => { }).GetAwaiter().GetResult();
        return (int)result.Status;
    }
    catch (Exception e) { Console.Error.WriteLine(e.Message); return (int)CableStatus.Failed; }
}
#endif
bool managed = args is ["--window-service"];
if (managed && !OperatingSystem.IsWindows()) ServiceProcess.Detach();
bool serve = args[0] == "serve";
bool tui = args[0] == "tui";
if (args is ["gui"])
{
    try { OpenWindow(); return 0; }
    catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
}
if (!serve && !tui && !managed)
    return Terminal.Command(home, args.Where(x => x != "--json").ToArray(), args.Contains("--json"));

Directory.CreateDirectory(home);
using var instance = TryClaim(home);
if (instance == null)
{
    if (tui) return Terminal.RunAsync(home, CancellationToken.None).GetAwaiter().GetResult();
    Console.Error.WriteLine("This profile already has a running service.");
    return 1;
}

var profile = new Profile(home);
bool local = Environment.GetEnvironmentVariable("ARS_LOCAL_ONLY") == "1";
using var engine = new RelayEngine(profile, CreateBackend(() => profile.Read.English), loopbackOnly: local);
using var web = new WebAccess(engine);
using var stop = new CancellationTokenSource();
if (!managed) Console.CancelKeyPress += Interrupt;
using var terminate = OperatingSystem.IsWindows() ? null :
    PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => { context.Cancel = true; stop.Cancel(); });
ICableSetup? cable = null;
#if WIN32_DESKTOP
cable = CableInstaller.Create(profile, engine.Backend, allowDownload: true);
#endif
var service = new AudioService(engine, web.Set)
{
    Activate = OpenWindow, Shutdown = stop.Cancel,
#if MACOS_DESKTOP
    Prepare = MacPermissions.Prepare,
#endif
    InstallCable = cable == null ? null : () => cable.InstallAsync(_ => { })
};
try
{
    if (OperatingSystem.IsWindows())
    {
        WasapiBackend.DisablePowerThrottling();
        WasapiBackend.timeBeginPeriod(1);
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException) { }
    }
    try
    {
#if WIN32_DESKTOP
        // Complete a pending driver install before an auto-started host can accept requests.
        if (profile.Read.PendingCable16)
        {
            try { CableRoute.ApplyPending(profile, engine.Backend.Devices()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { engine.Report(e.Message); }
        }
#endif
        service.StartAsync().GetAwaiter().GetResult();
    }
    catch (Exception e)
    {
        profile.Update(cfg=>cfg with { Web = false });
        engine.Report(e.Message);
    }
    using var control = new LocalControl(service);
    if (serve && args.Length > 1)
    {
        var reply = service.ExecuteAsync(args[1..], stop.Token).GetAwaiter().GetResult();
        Console.WriteLine(Terminal.Plain(reply.Text));
        if (!reply.Ok) return 1;
    }
    using var studio = new StudioServer(service, managed, cable);
    if (managed)
    {
        // A failed launch must not leave a newly created audio service behind.
        if (!studio.WaitForFirstWindow(TimeSpan.FromSeconds(15), stop.Token)) return 1;
    }
    else if (tui)
    {
        int result = Terminal.RunAsync(home, stop.Token, service).GetAwaiter().GetResult();
        if (!studio.Attached) return result;
    }
    else
    {
        Console.WriteLine($"AudioRelaySharp {ReleaseUpdates.Installed} ready • {home}");
        Console.WriteLine("Use status, gui, tui or shutdown from another terminal.");
        if (engine.Status.Length > 0) Console.Error.WriteLine(Terminal.Plain(engine.Status));
    }
    stop.Token.WaitHandle.WaitOne();
    return 0;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
finally
{
    if (!managed) Console.CancelKeyPress -= Interrupt;
    if (OperatingSystem.IsWindows()) WasapiBackend.timeEndPeriod(1);
}

void Interrupt(object? sender, ConsoleCancelEventArgs e)
{
    e.Cancel = true;
    stop.Cancel();
}

static void OpenWindow()
{
    if (OperatingSystem.IsLinux() && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY")) &&
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) &&
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_SOCKET")))
        throw new InvalidOperationException("This session has no display. Use tui or run gui in a graphical session.");
    string exe = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "AudioRelaySharp.exe" : "AudioRelaySharp");
    // Keep a long-lived window from holding a caller's pipes open after
    // 'gui' returns, including when invoked by a script capturing output.
    using var window = LocalControl.StartCompanion(new ProcessStartInfo(exe)
    {
        UseShellExecute = false, CreateNoWindow = true,
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
    }) ?? throw new IOException("Cannot start AudioRelaySharp.");
}

static FileStream? TryClaim(string home)
{
    string path = Path.Combine(home, "instance.lock");
    try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
    catch (IOException) when (File.Exists(path)) { return null; }
}
