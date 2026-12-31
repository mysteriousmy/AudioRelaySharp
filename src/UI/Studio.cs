using AwAUI;
using AwAUI.Platform;
using AwAUI.Threading;
using AwAUI.UI;
using AwAUI.Svg;
using AwAUI.Themes.Fluent;
using QRCoder;
using A = AwA.Arc.ArcIcons;
using Button = AwAUI.UI.Button;
using Text = AwAUI.UI.Text;
using Svg = AwAUI.UI.Svg;

namespace Relay;

// App-specific capabilities stay in the platform heads. The view never owns an audio device.
public enum BatteryPolicy { Unknown, Optimized, Exempt, Restricted }

public sealed class StudioHost(IStudioSession engine)
{
    public IStudioSession Engine => engine;
    public Func<bool, Task>? Web { get; init; }
    public Func<string, Task>? Prepare { get; init; }
    public BatteryPolicy Battery { get; set; }
    public Func<bool, bool>? OpenBatterySettings { get; init; }
    public Func<bool, bool>? FloatingMic { get; init; }
    public Func<IStudioVoice, MicGesture, CancellationToken, Task>? HoldShortcut { get; set; }
    public IWaylandKeys? WaylandKeys { get; set; }
    public Func<string, Task<string>>? Usb { get; init; }
    public ICableSetup? Cable { get; init; }
    public Action<Window>? MountWindow { get; init; }
    public Action<Div>? BindCaption { get; set; }
    public bool MinimizeToBackground { get; set; }
    public Action<bool>? ApplyDarkMode { get; init; }
    public Action<bool>? UpdateTrayLanguage { get; set; }
    public Action? StopService { get; init; }
    public Func<string>? WebUrl { get; init; }
    public IDesktopService? Service { get; init; }
    public bool TrayAvailable { get; set; }
}

public sealed class StudioApp(StudioHost host) : Application
{
    public static void RegisterFallback(AwAUI.Text.FontCollection fonts)
    {
        using var stream = typeof(StudioApp).Assembly.GetManifestResourceStream("Relay.Chinese.otf");
        if (stream == null) return;
        var bytes = GC.AllocateUninitializedArray<byte>(checked((int)stream.Length));
        stream.ReadExactly(bytes);
        fonts.Register(bytes);
    }

    protected override Node CreateMainView() => new Studio(host);
    protected override void ConfigureMainWindow(WindowOptions options)
    {
        options.Title = "AudioRelaySharp";
        options.Size = new Size(1100, 744);
        options.MinWidth = 390;
        options.MinHeight = 520;
        if (OperatingSystem.IsWindows() && Platform.Screens is { IsSupported: true } screens &&
            screens.Primary.WorkingArea is { Width: > 0, Height: > 0 } work)
        {
            // WorkingArea already excludes the taskbar and accounts for DPI.
            // Leave room for the frame so bottom navigation is visible on first launch.
            options.Size = new Size(Math.Clamp(work.Width - 32, 390, options.Size.Width),
                Math.Clamp(work.Height - 32, 520, options.Size.Height));
        }
        if (Studio.CustomTitleBar)
        {
            options.Decorations = WindowDecorations.ExtendClientArea;
            options.Theme = host.Engine.Profile.Read.Dark ? WindowTheme.Dark : WindowTheme.Light;
        }
    }
}

public sealed partial class Studio(StudioHost host) : Component
{
    IStudioSession Engine => host.Engine;
    IStudioPreferences Prefs => Engine.Profile;
    Config C => Prefs.Read;
    protected override string? GlobalStyleSheet => StudioStyle.Css;
    readonly StudioMotion motion = new();
    UpdatePanel? updates;
    Timer? timer;
    int pending, tab, tick, bufferDraft, connectionView;
    readonly float[] queueHistory = new float[96], rttHistory = new float[96];
    Meter? chartMeter;
    float chartLimit = 20;
    long chartSampleAt;
    const int ChartPeriod = 200;
    int lastFingerprint;
    long lastFullUpdate, lastMetric;
    readonly List<Action> refreshMetrics = [];
    void Tab(int value)
    {
        tab = value;
        RefreshOverview();
    }
    bool mobile, loading, refreshAgain, devicesRequested;
    string address = "", draftName = "", currentPopup = "", notice = "";
    IBackButtonService? backButton;
    string popup
    {
        get => currentPopup;
        set
        {
            if (currentPopup == value) return;
            if (backButton != null)
            {
                if (value.Length == 0) backButton.BackRequested -= Back;
                else if (currentPopup.Length == 0) backButton.BackRequested += Back;
            }
            if (currentPopup == "stats") chartMeter = null;
            ReleaseTalk();
            if (currentPopup == "trial") StopTrial();
            if (currentPopup == "shortcut") EndRecording();
            currentPopup = value;
        }
    }
    void Back()
    {
        if (Engine.Requests.Length == 0) CloseSheet();
    }
    string[] ips = [];
    long expires, scanUntil;
    const int ScanDuration = 900;
    IReadOnlyList<Device> devices = [];
    Link? editing;
    Target? selected;
    Route? custom, connecting;
    int? volumeDraft;
    long volumeChanged;
    int ipIndex;
    string Ip => ips.ElementAtOrDefault(ipIndex) ?? ips.FirstOrDefault() ?? "127.0.0.1";
    string LocalAddress => C.Port == Config.DefaultPort ? Ip : Ip + ":" + C.Port;

    protected override void OnMount()
    {
        draftName = C.Name;
        if (HostWindow is { } win)
        {
            host.MountWindow?.Invoke(win);
            if (!OperatingSystem.IsAndroid() && Root is { } root) AttachKeyboard(root, win);
            if (CustomTitleBar) AttachTitleBar(win);
        }
        SetTheme();
        if (C.MicHotkeys && !OperatingSystem.IsAndroid()) BindShortcut(true, false);
        motion.Mount(Root?.Host);
        backButton = Root?.Host?.Window.GetFeature<IBackButtonService>();
        RefreshOverview();
        var dispatcher = Root?.Host?.Dispatcher;
        updates = new UpdatePanel(C.Updates, value => Prefs.Update(c => c with { Updates = value }),
            L, Invalidate, Platform, dispatcher, automatic =>
            {
                if (popup.Length != 0 || Engine.Requests.Length > 0 || automatic && Engine.Links.Length > 0) return;
                popup = "updates";
                Invalidate();
            });
        timer = new Timer(_ =>
        {
            if (dispatcher == null || Interlocked.Exchange(ref pending, 1) != 0) return;
            dispatcher.Post(() =>
            {
                Interlocked.Exchange(ref pending, 0);
                if (Root == null) return;
                var now = Environment.TickCount64;
                if (volumeDraft != null && now - volumeChanged > 350) FlushVolume();
                if (host.Service?.Tick(motion.Visible) == true) ServiceChanged();
                host.UpdateTrayLanguage?.Invoke(C.English);
                if (!motion.Visible) { ReleaseTalk(); EndLocal(); return; }
                bool finishedScan = scanUntil != 0 && now >= scanUntil;
                if (finishedScan) scanUntil = 0;
                motion.SlowTick();
                if (++tick % 60 == 0) RefreshIps();

                var links = Engine.Links;
                if (!devicesRequested && NeedsDevices(links)) RefreshDevices();
                var request = Engine.Requests.FirstOrDefault();
                if (host.Service?.Running != false && links.Length == 0 && request == null) updates?.Tick();
                bool stats = popup == "stats" && request == null && editing?.Connected == true;
                bool sampled = stats && now - chartSampleAt >= ChartPeriod;
                if (sampled)
                {
                    var m = editing!.Stats;
                    if (m != chartMeter) ResetChart(m);
                    if (editing.Route?.Receive == true) Sample(queueHistory, m.Reading.QueuedMs);
                    Sample(rttHistory, m.Rtt);
                    float max = Math.Max(queueHistory.Max(), rttHistory.Max());
                    chartLimit = Math.Max(20f, MathF.Ceiling(max / 10) * 10);
                    chartSampleAt = now;
                }

                // Sparse updates for text, status and discovery. Graph animation
                // runs independently, including while these values are constant.
                var fingerprint = HashCode.Combine(request, Engine.Status, Engine.Hosting, C, NarrowLayout,
                    now < expires, LocalAddress, Engine.Paused);
                fingerprint = HashCode.Combine(fingerprint, Engine.Voice.Muted, Engine.Voice.Warning, voiceProgress);
                if (tab == 2) fingerprint = HashCode.Combine(fingerprint, PaletteColumns, ShortSettings, host.Battery);
                foreach (var item in Engine.Nearby)
                    fingerprint = HashCode.Combine(fingerprint, item.Device, item.Sends, item.Receives);
                foreach (var l in links)
                {
                    var m = l.Stats;
                    fingerprint = HashCode.Combine(fingerprint, l, l.Connected, l.Name, l.Phase, l.PairingCode, l.Error);
                    fingerprint = HashCode.Combine(fingerprint, l.Route, m, m.MicSource, m.MicSink, m.RepairNegotiated, l.RoutingRequested);
                    // The CLI/TUI can adjust the same mixer while this window is open.
                    fingerprint = HashCode.Combine(fingerprint, m.Volume, m.SendVolume, m.PeerGain, m.RemoteGain, m.Mute, m.MuteInput);
                }
                if (finishedScan || fingerprint != lastFingerprint || now - lastFullUpdate >= 30000)
                {
                    lastFingerprint = fingerprint;
                    lastFullUpdate = now;
                    Invalidate();
                }
                else if (sampled || (popup.Length == 0 && request == null && now - lastMetric >= 300))
                {
                    lastMetric = now;
                    foreach (var refresh in refreshMetrics) refresh();
                }
            });
        }, null, 60, 100);
        Invalidate();
    }

    void ResetChart(Meter meter)
    {
        chartMeter = meter;
        Array.Clear(queueHistory);
        Array.Clear(rttHistory);
        chartLimit = 20;
        chartSampleAt = 0;
    }

    static void Sample(float[] samples, float value)
    {
        Array.Copy(samples,1,samples,0,samples.Length-1);
        samples[^1] = value;
    }

    protected override void OnUnmount()
    {
        ReleaseTalk();
        UnbindShortcut();
        StopTrial();
        voiceJob?.Cancel();
        timer?.Dispose();
        viewContext = null;
        updates?.Dispose();
        updates = null;
        DetachKeyboard();
        DetachTitleBar();
        motion.Dispose();
        refreshMetrics.Clear();
        chartMeter = null;
        if (backButton != null) backButton.BackRequested -= Back;
        backButton = null;
        FlushVolume();
    }

    void RefreshIps()
    {
        ips = Lan.Addresses().Select(x => x.ToString()).ToArray();
        if (ipIndex >= ips.Length) ipIndex = 0;
    }
    bool NeedsDevices(Link[] links) => host.Service == null || tab == 1 || links.Length != 0 ||
        host.Cable != null && (C.PendingCable16 || Engine.Status.Contains("0x8889000A", StringComparison.Ordinal));

    // Discovery is independent of local audio hardware. A fresh desktop
    // dashboard needs neither a PipeWire graph dump nor a WASAPI enumeration.
    void RefreshOverview()
    {
        if (host.Service?.Running == false || serviceBusy) return;
        RefreshIps();
        Engine.Scan();
        if (NeedsDevices(Engine.Links)) RefreshDevices();
    }
    void RefreshDevices()
    {
        if (host.Service?.Running == false || serviceBusy) return;
        devicesRequested = true;
        if (loading) { refreshAgain = true; return; }
        loading = true;
        var dispatcher = Root?.Host?.Dispatcher;
        _ = Task.Run(() =>
        {
            try
            {
                var list = Engine.Devices();
                dispatcher?.Post(() => Loaded(list, null));
            }
            catch (Exception e) { dispatcher?.Post(() => Loaded(null, e)); }
        });

        void Loaded(IReadOnlyList<Device>? list, Exception? error)
        {
            loading = false;
            if (!devicesRequested) return; // Service stopped or replaced during enumeration.
            // A scan started before driver setup may no longer describe this machine.
            if (refreshAgain) { refreshAgain = false; RefreshDevices(); return; }
            if (list == null) { Toast(error!.Message); return; }
            devices = list;
            if (host.Cable != null && C.PendingCable16)
                Do(() => CableRoute.ApplyPending(Prefs, list));
            Invalidate();
        }
    }
    void SetTheme()
    {
        if (Root != null) FluentTheme.SetVariant(Root, C.Dark ? FluentThemeVariant.Dark : FluentThemeVariant.Light);
        if (titleWindow != null) titleWindow.Theme = C.Dark ? WindowTheme.Dark : WindowTheme.Light;
        host.ApplyDarkMode?.Invoke(C.Dark);
    }
    void SetDark(bool value)
    {
        Update(c => c with { Dark = value });
        SetTheme();
    }

    void Toast(string text)
    {
        notice = text;
        expires = Environment.TickCount64 + 5500;
        Invalidate();
    }
    void Do(Action action)
    {
        try { action(); }
        catch (Exception ex) { Toast(ex.Message); }
        Invalidate();
    }
    // Desktop AwAUI does not install a SynchronizationContext. Scope one
    // to UI actions so their continuations (including inside the lambda)
    // can update controls, register shortcuts and call platform services.
    sealed class ViewContext(IDispatcher dispatcher) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) =>
            dispatcher.Post(() => Invoke(callback, state));

        public void Invoke(SendOrPostCallback callback, object? state)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try { callback(state); }
            finally { SetSynchronizationContext(previous); }
        }
    }

    ViewContext? viewContext;
    void Run(Func<Task> action)
    {
        if (Root?.Host?.Dispatcher is not { } dispatcher) return;
        if (SynchronizationContext.Current != null) Execute(action);
        else (viewContext ??= new(dispatcher)).Invoke(_ => Execute(action), null);
    }

    async void Execute(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) { if (Root != null) Toast(e.Message); }
        if (Root != null) Invalidate();
    }
    void Update(Func<Config,Config> update) => Do(() => { Prefs.Update(update); host.UpdateTrayLanguage?.Invoke(C.English); });

    static Div D(string cls, params Node?[] nodes) => new() { Class = cls, Children = new NodeList(nodes.AsSpan()) };
    string L(string value) => C.English ? Words.En(value) : value;
    Text T(string label, string cls = "") => new(L(label)) { Class = cls };
    static Svg I(SvgDocument icon, string cls = "icon") => new(icon) { Class = cls };
    static Div Line() => D("rule");
    Div Badge(string text, bool active = false) => D(active ? "pill on" : "pill", D("dot"), T(text));
    Button B(string label, SvgDocument? icon, Action click, string cls = "") => new()
    {
        Class = "btn " + cls, OnClick = _ => Do(click),
        Children = [icon != null ? I(icon) : null, label.Length == 0 ? null : T(label)]
    };
    Button Nav(string name, SvgDocument icon, int index) => new()
    {
        Class = tab == index ? "navbtn active" : "navbtn",
        OnClick = _ => Do(() => Tab(index)),
        Children = [I(icon), T(name)]
    };

    Node Edit(string id, string text, string placeholder, Action<string> changed, Action submit) =>
        new AwAUI.Controls.TextBox { Id = id, Class = "entry", Text = text, Watermark = L(placeholder),
            TextChanged = changed, OnSubmit = _ => submit() };

    Node Tabs(string[] labels, int index, Action<int> change, bool enabled = true)
    {
        var tabs = D(enabled ? "tabs" : "tabs dim");
        for (int i = 0; i < labels.Length; i++)
        {
            int slot = i;
            tabs.Children.Add(new Button { Class = index == i ? "radio active" : "radio",
                Disabled = !enabled, OnClick = enabled ? _ => Do(() => change(slot)) : null, Children = [T(labels[i])] });
        }
        return tabs;
    }

    bool NarrowLayout => OperatingSystem.IsAndroid() || Root?.ViewportSize.Width is > 0 and < 900;
    int PaletteColumns => ThemePicker.Columns(Root?.ViewportSize.Width ?? 0);
    bool ShortSettings => NarrowLayout && PaletteColumns == 6 && Root?.ViewportSize.Height is > 0 and < 465;

    protected override Node Build()
    {
        refreshMetrics.Clear();
        var cfg = C;
        var theme = StudioTheme.Find(cfg.Theme);
        motion.Begin(cfg.ReduceMotion, theme, cfg.Dark);
        mobile = NarrowLayout;
        var links = Engine.Links;
        var request = Engine.Requests.FirstOrDefault();
        if (request != null) { EndRecording(); EndLocal(); }
        if (request != null || !C.PushToTalk || links.Length == 0 && popup != "voice") ReleaseTalk();
        var nav = D("nav", Nav("传输台", A.Activity, 0), Nav("音频路由", A.SlidersHorizontal, 1), Nav("设置", A.Settings, 2));
        var body = D("body");
        bool notifying = Environment.TickCount64 < expires;
        var status = notifying ? notice : Engine.Status;
        if (status.Length > 0)
        {
            var action = notifying ? null : CableRecovery(status);
            body.Children.Add(D("split notice", action == null ? T(status,"grow") : D("stack grow",T(status),action),
                B("",A.X,() => { Engine.Status = ""; expires = 0; }, "square ghost")));
        }
        if (host.Service is { } service && (!service.Running || serviceBusy))
            body.Children.Add(ServiceCard(service));
        else switch (tab)
        {
            case 0:
                if (updates?.Announcement(mobile) is { } update) body.Children.Add(update);
                body.Children.Add(Hero(links));
                body.Children.Add(Shortcuts());
                foreach (var link in links) body.Children.Add(Session(link));
                body.Children.Add(D(mobile ? "col" : "columns console", Peers(links), Quick(links)));
                body.Children.Add(D("split wrap", D("row", I(A.ShieldCheck), T("本地直连 · 原生传输使用加密","quiet")),
                    T("48 kHz   /   16 bit   /   Opus + PCM","tiny")));
                break;
            case 1: Routing(body); break;
            case 2: Settings(body); break;
        }
        if (request != null || popup.Length > 0)
        {
            refreshMetrics.Clear();
            motion.Begin(cfg.ReduceMotion, theme, cfg.Dark);
        }
        Node? overlay = request != null ? Pair(request) : popup switch
        {
            "service" => ServiceSheet(), "shortcut" => ShortcutSheet(),
            "scene" => SceneSheet(), "voice" => VoiceSheet(), "models" => ModelsSheet(),
            "trial" => TrialSheet(), "equalizer" => EqualizerSheet(), "uplink" => UplinkSheet(),
            "updates" => updates?.Dialog(CloseSheet),
            "stats" => StatsSheet(), "buffer" => BufferSheet(),
            "quality" => QualitySheet(), "modes" => ModeSheet(),
            "web" => WebSheet(), "connect" => ConnectSheet(), "route" => RouteSheet(),
            "cable" => CableSheet(), "usb" => UsbSheet(), "mac" => MacSheet(), "forget" => ForgetSheet(), _ => null
        };
        bool resize = LinuxDesktop && titleWindow is { Resizable: true, WindowState: WindowState.Normal };
        var stage = D(resize ? "stage inset-scroll" : "stage", body);
        var top = TitleBar(theme, nav, links.Any(x => x.Connected), overlay != null);
        // A manual connection can start from well below the fold. Bring the
        // new session card into view once, without disturbing later scrolling.
        // Changing the number of columns moves the first row of settings.
        // Start at its top on rotation, but preserve scrolling when changing colors.
        stage.Key = tab switch { 0 => -connectionView, 2 => ShortSettings ? 9 : 2 + PaletteColumns, _ => tab };
        if (overlay != null) stage.Attributes["inert"] = "";
        var app = D("app hue-" + theme.Key + (cfg.ReduceMotion ? " still" : "") + (mobile ? " mobile" : "") + (OperatingSystem.IsAndroid() ? " android" : "") + (CustomTitleBar ? " extended" : "") + (cfg.Dark ? "" : " light"),
            top, stage, mobile ? nav : null, overlay);
        if (resize) AddResizeHandles(app);
        if (!OperatingSystem.IsAndroid())
        {
            app.TabIndex = -1;
            app.Ref = keyTarget;
            app.OnKeyUpCapture = ShortcutUp;
        }
        app.OnKeyDown = e =>
        {
            if (e.Key == "Escape" && popup.Length != 0 && request == null && !e.DefaultPrevented)
            {
                e.PreventDefault();
                CloseSheet();
            }
        };
        return app;
    }

    Node Hero(Link[] links)
    {
        bool on = Engine.Hosting;
        int active = links.Count(l => l.Connected);
        string detail = on ? $"{C.Name}   ·   {LocalAddress}" : "让手机或另一台电脑接收声音，也可以用作麦克风。";
        if (!on && active > 0)
        {
            bool sending = links.Any(l => l.Connected && l.Route?.Send == true);
            bool receiving = links.Any(l => l.Connected && l.Route?.Receive == true);
            var direction = sending ? (receiving ? "双向传输" : "发送本机音频") : "接收音频";
            detail = L(direction) + "   ·   " + string.Join(C.English ? ", " : "、",
                links.Where(l => l.Connected).Take(3).Select(l => l.Name));
        }
        float Peak()
        {
            float peak = 0;
            foreach (var link in links)
            {
                var m = link.Stats;
                if (link.Connected && m.HasAudio) peak = Math.Max(peak, Math.Max(m.Input, m.Output));
            }
            return peak;
        }
        var art = D("visual", motion.Wave(active > 0 ? Peak : null));
        var left = D("col grow", T(on ? "SHARING   /   正在共享" :
            active > 0 ? "LIVE AUDIO   /   实时传输" : "LOCAL AUDIO   /   本机", "tag"),
            T(Engine.Paused && active > 0 ? "音频已暂停" : active > 0 ? (C.English ? active == 1 ? "1 device connected" : $"{active} devices connected" : $"{active} 台设备已连接") : on ? "等待设备接入" : "共享本机音频", "h1"),
            T(detail,"quiet"),
            mobile ? art : null,
            D("row wrap heroaction",
                B(on ? "停止共享" : "开启共享", on ? A.Square : A.ArrowUpFromLine,
                    () => Run(() => Serve(!on)), on ? "stop" : "main"),
                host.Web != null ? B("浏览器连接", A.Globe, () => popup = "web", "secondary") :
                    B("USB 连接", A.Link, () => popup = "usb", "secondary")));
        return D(mobile ? "hero" : "hero desktophero", D("split", left, mobile ? null : art));
    }

    async Task Serve(bool enable)
    {
        if (enable && C.HostSink == "off" && C.HostSource == "off")
        { tab = 1; Toast("请先选择要共享的音频源或接收设备"); return; }
        if (enable && host.Prepare != null) await host.Prepare(C.HostSource);
        await Engine.ShareAsync(enable);
        if (!enable)
        {
            if (Engine.Links.All(x => x.Incoming)) host.StopService?.Invoke();
        }
    }
    Node Peers(Link[] links)
    {
        bool scanning = scanUntil > Environment.TickCount64;
        var nearby = Engine.Nearby;
        var list = nearby.Select(x => x.Device).Concat(C.Saved).DistinctBy(d => d.Id.Length > 0 ? d.Id : d.Key)
            .Where(t => links.All(l => l.Key != t.Key && (t.Id.Length == 0 || t.Id != l.Identity))).ToArray();
        var card = D("card", D("split", D("row", T("附近设备","h2"), T(list.Length.ToString(), "pill")),
            B(scanning ? "搜索中" : "刷新", A.RefreshCw, () =>
            {
                scanUntil = Environment.TickCount64 + ScanDuration;
                RefreshOverview();
            }, scanning ? "small ghost refreshing" : "small ghost")));
        if (list.Length == 0)
        {
            Node radar = scanning && !motion.Reduced
                ? motion.Canvas("radar", context => StudioArt.Radar(context.DrawingContext, context.ContentBox,
                    1 - Math.Clamp((scanUntil - Environment.TickCount64) / (float)ScanDuration, 0, 1), motion.Theme, motion.Dark))
                : new PaintSurface((ctx, r) => StudioArt.Radar(ctx, r, 0, motion.Theme, motion.Dark)) { Class = "radar" };
            card.Children.Add(D("blank", radar,
                T(scanning ? "正在重新发现局域网设备" : links.Length > 0 ? "没有其他设备" : "尚未发现共享设备", "h3"),
                T("在同一局域网的另一台设备上开启共享","quiet")));
        }
        foreach (var t in list)
        {
            var device = D("split peer",D("row grow", D("iconbox",I(A.Laptop)), D("stack grow", T(t.Name,"strong"),
                T(t.Address + L(nearby.Any(x => x.Device.Key == t.Key) ? " · 在线" : " · 已保存"), "quiet"))),
                B("连接",A.ArrowRight,() => Choose(t),"small solid"));
            device.Key = t.Id.Length == 0 ? t.Key : t.Id;
            card.Children.Add(device);
        }
        card.Children.Add(Line());
        void Manual() => Do(() => Choose(Target.Parse(address)));
        card.Children.Add(D("row", Edit("address",address,"输入 IP 地址或 IP:端口",s => address = s,Manual),
            B("连接",A.Link,Manual)));
        return card;
    }
    void Choose(Target t)
    {
        selected = t.Id.Length > 0 ? t : C.Saved.FirstOrDefault(s => s.Key == t.Key) ?? t;
        connecting = C.Preferred(selected.Id, false);
        popup = "connect";
        if (!devicesRequested || !loading) RefreshDevices();
    }
    void ChangeVolume(int value)
    {
        foreach (var l in Engine.Links) if (l.Route?.Receive == true) Engine.Mix(l, MixControl.Receive, value);
        volumeDraft = value;
        volumeChanged = Environment.TickCount64;
        Invalidate();
    }
    void FlushVolume()
    {
        if (volumeDraft is not int value) return;
        volumeDraft = null;
        try { Prefs.Update(c => c with { Volume = value }); }
        catch (Exception e) { Engine.Report("音量未保存 · " + e.Message); }
    }
}
