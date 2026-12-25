using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using AwAUI.Browser;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Relay;

await JSHost.ImportAsync("audio", "/audio.js");
await JSHost.ImportAsync("appearance", "/appearance.js");
return await BrowserAppBuilder.Create().UseFallbackFont("Chinese.otf",true).RunAsync<WebPlayer>(args);

internal static partial class WebAppearance
{
    [JSImport("updates","appearance")] public static partial string Updates();
    [JSImport("saveUpdates","appearance")] public static partial bool SaveUpdates(string settings);
    [JSImport("theme","appearance")] public static partial string Theme();
    [JSImport("dark","appearance")] public static partial bool Dark();
    [JSImport("reduced","appearance")] public static partial bool Reduced();
    [JSImport("tint","appearance")] public static partial void Tint(string color);
    [JSImport("save","appearance")] public static partial void Save(string key, bool dark, bool reduced);
}

[JsonSerializable(typeof(UpdateSettings))]
internal partial class BrowserJson : JsonSerializerContext;

internal static partial class WebAudio
{
    [JSImport("connect","audio")] public static partial void Connect(string mode, int kbps);
    [JSImport("stop","audio")] public static partial void Stop();
    [JSImport("state","audio")] public static partial string State();
    [JSImport("peak","audio")] public static partial double Peak();
    [JSImport("buffer","audio")] public static partial int Buffer();
    [JSImport("isCustom","audio")] public static partial bool IsCustom();
    [JSImport("setBuffer","audio")] public static partial void SetBuffer(int ms, bool custom);
    [JSImport("quality","audio")] public static partial int Quality();
    [JSImport("setQuality","audio")] public static partial void SetQuality(int kbps);
    [JSImport("volume","audio")] public static partial void Volume(int value);
    [JSImport("mute","audio")] public static partial void Mute(bool muted);
}

public sealed class WebPlayer : Component
{
    protected override string? GlobalStyleSheet => StudioStyle.Css;
    Timer? timer;
    string status = "idle";
    int mode, volume=100;
    bool muted, english, reduceMotion, dark = true;
    StudioTheme theme = StudioTheme.All[0];
    readonly StudioMotion motion = new();
    UpdatePanel? updates;
    PlaybackPicker Picker => picker ??= new(L);
    PlaybackPicker? picker;
    PlaybackBuffer buffer;
    EncodingMode quality = AudioQuality.Default;
    int bufferDraft;
    int columns, errorView;
    int PaletteColumns => ThemePicker.Columns(Root?.ViewportSize.Width ?? 0);
    string popup = "";

    protected override void OnMount()
    {
        motion.Mount(Root?.Host);
        // A visitor on a local URL should not contact GitHub without opting in.
        var settings = new UpdateSettings(Disabled: true);
        var saved = WebAppearance.Updates();
        if (saved.Length > 0)
        {
            try { settings = JsonSerializer.Deserialize(saved, BrowserJson.Default.UpdateSettings); }
            catch (JsonException) { }
        }
        updates = new UpdatePanel(settings, updated =>
        {
            if (!WebAppearance.SaveUpdates(JsonSerializer.Serialize(updated, BrowserJson.Default.UpdateSettings)))
                throw new IOException();
        }, L, Invalidate, Platform, Root?.Host?.Dispatcher);
        theme = StudioTheme.Find(WebAppearance.Theme());
        dark = WebAppearance.Dark();
        reduceMotion = WebAppearance.Reduced();
        SetVariant();
        WebAppearance.Tint(theme.Background(dark).Hex);
        buffer = new(WebAudio.Buffer(), WebAudio.IsCustom());
        AudioQuality.TryFromKbps(WebAudio.Quality(), out quality);
        Invalidate();
        timer = new Timer(_ =>
        {
            motion.SlowTick();
            string next = WebAudio.State();
            if (next == "idle") updates?.Tick();
            if (next == status && (popup != "appearance" || columns == PaletteColumns)) return;
            if (next != status && next.StartsWith("failed|", StringComparison.Ordinal)) errorView++;
            status = next;
            Invalidate();
        },null,100,100);
    }

    protected override void OnUnmount()
    {
        timer?.Dispose();
        updates?.Dispose();
        updates = null;
        motion.Dispose();
        WebAudio.Stop();
    }
    string L(string value) => english ? Words.En(value) : value;
    void SetVariant()
    {
        if (Root != null) FluentTheme.SetVariant(Root, dark ? FluentThemeVariant.Dark : FluentThemeVariant.Light);
    }
    void ChangeAppearance(string? key = null, bool? night = null, bool? reduced = null)
    {
        if (key != null) theme = StudioTheme.Find(key);
        if (night is { } value)
        {
            dark = value;
            SetVariant();
        }
        if (reduced.HasValue) reduceMotion = reduced.Value;
        WebAppearance.Tint(theme.Background(dark).Hex);
        WebAppearance.Save(theme.Key, dark, reduceMotion);
        Invalidate();
    }
    Node Appearance()
    {
        var themes = new ThemePicker(L, motion);
        columns = PaletteColumns;
        var content = D("sheetbody", themes.Gallery(columns,
                key => ChangeAppearance(key), value => ChangeAppearance(night: value)),
            D("split", themes.Toggle("减少动态效果", reduceMotion, value => ChangeAppearance(reduced: value))));
        var sheet = D(columns == 6 ? "sheet dialog appearance-wide" : "sheet dialog",
            D("split", T("外观","h2 grow"), B("完成","btn small solid", Back)), content);
        sheet.Key = "appearance";
        sheet.Role = Role.Dialog;
        sheet.AriaLabel = L("外观");
        return D("overlay", sheet);
    }
    void Apply(PlaybackBuffer selected)
    {
        buffer = selected;
        WebAudio.SetBuffer(buffer.Ms, buffer.Custom);
        popup = "";
        Invalidate();
    }
    void Back()
    {
        popup = popup == "buffer" ? "modes" : "";
        Invalidate();
    }
    void SelectQuality(EncodingMode selected)
    {
        quality = selected;
        WebAudio.SetQuality(quality.Kbps());
        Back();
    }
    Node Options()
    {
        bool custom = popup == "buffer";
        var title = popup switch { "quality" => "音频质量", "buffer" => "自定义播放缓冲", _ => "播放缓冲" };
        var items = popup == "quality" ? D("sheetbody",
            T("Opus 为目标码率。发起连接的一端选择音质，双向共用。","quiet"),
            Picker.Quality(quality, SelectQuality))
            : custom ? D("sheetbody",
            Picker.Slider(bufferDraft, ms => { bufferDraft = ms; Invalidate(); }),
            B("应用缓冲", "btn main", () => Apply(new(bufferDraft, true))))
            : D("sheetbody", Picker.Modes(buffer, Apply, () =>
            {
                bufferDraft = buffer.Ms == 0 ? 20 : buffer.Ms;
                popup = "buffer";
                Invalidate();
            }));
        var back = B("返回", "btn ghost small", Back);
        back.AriaLabel = L(custom ? "返回" : "关闭窗口");
        var sheet = D("sheet dialog", D("split", T(title, "h2 grow"), back), items);
        sheet.Key = popup;
        sheet.Role = Role.Dialog;
        sheet.AriaLabel = L(title);
        return D("overlay", sheet);
    }
    static Div D(string cls,params Node?[] nodes) => new(){Class=cls,Children=new NodeList(nodes.AsSpan())};
    Text T(string label,string cls="")=>new(english ? Words.En(label) : label){Class=cls};
    Button B(string label,string cls,Action act)=>new(){Class=cls,Children=[T(label)],OnClick=_=>{act();Invalidate();}};
    Button Choice(string label,int i)=>B(label,mode==i?"radio active":"radio",()=>mode=i);
    protected override Node Build()
    {
        motion.Begin(reduceMotion, theme, dark);
        var parts = status.Split('|');
        bool live = parts[0]=="live", waiting=parts[0]=="code", busy=live||waiting||parts[0]=="working";
        string title = parts[0] switch
        {
            "working"=>"正在建立连接", "code"=>"在电脑上确认配对", "live"=>"音频已连接", "failed"=>"连接中断", _=>"连接本机音频"
        };
        string sub = parts[0] switch
        {
            "working"=>"正在准备音频设备和传输通道…", "code"=>"请核对数字，确认一致后在电脑上允许本次连接。",
            "live"=> $"{parts[1]}    /    {quality.Label()}    /    48 kHz", "failed"=>parts[1], _=>"选择传输方向，即可通过浏览器连接到共享设备。"
        };
        var card=D("card",T("传输方向","h2"),
            busy ? T(new[]{"收听电脑","发送麦克风","双向传输"}[mode],"bright") :
            D("tabs",Choice("收听",0),Choice("麦克风",1),Choice("双向",2)),
            mode!=0 ? T("麦克风需要浏览器授权。双向传输建议佩戴耳机。","quiet"):null,
            waiting?D("blank",T(parts[1],"code")):null,
            mode!=1? D("split",T("播放音量","strong"),T(volume+"%","bright")):null,
            mode!=1?new AwAUI.Controls.Slider{Value=volume,ValueChanged=v=>{volume=(int)v;WebAudio.Volume(volume);Invalidate();}}:null,
            mode!=1 ? Picker.Field("播放缓冲", Picker.Summary(buffer), () => { popup="modes"; Invalidate(); }) : null,
            Picker.Field("音频质量", quality.Label(), () => { popup="quality"; Invalidate(); },
                busy ? "断开连接后可切换音质。" : null),
            live&&mode!=0?B(muted?"恢复麦克风":"静音麦克风","btn",()=>{muted=!muted;WebAudio.Mute(muted);}):null,
            B(busy?"断开连接":"开始连接",busy?"btn stop":"btn main",()=>
            {
                if (busy) {WebAudio.Stop();status="idle";}
                else {status="working"; muted=false;WebAudio.Connect(new[]{"listen","mic","duplex"}[mode],quality.Kbps());}
            }));
        var body = D("body", busy ? null : updates?.Announcement(true),
            D("hero",T("WEB PLAYER   /   浏览器","tag"),T(title,"h1"),T(sub,"quiet"),
                motion.Wave(live ? static () => (float)WebAudio.Peak() : null)),
            card, T("本地直连 · 关闭页面将停止传输","quiet"),
            updates?.Card(new ThemePicker(L, motion), true));
        body.Style="max-width:660px;";
        var colors = new Button
        {
            Class = "btn small",
            AriaLabel = L("外观"),
            Children = [D("palette-icon", D("chip"), D("chip center"), D("chip last"))],
            OnClick = _ => { popup = "appearance"; Invalidate(); }
        };
        var top = D("top",D("brand",D("brandbadge",StudioArt.Mark(theme)),T("AudioRelaySharp","wordmark")),
            D("row web-tools", colors, B(english?"中文":"EN","btn small",()=>english=!english)));
        var stage = D("stage",body);
        // On short screens the connect button can be a full scroll away from the
        // failure message. Reveal it once, then leave scrolling to the user.
        stage.Key = errorView;
        if (popup != "")
        {
            motion.Begin(reduceMotion, theme, dark);
            top.Attributes["inert"] = "";
            stage.Attributes["inert"] = "";
        }
        var app = D("app mobile hue-" + theme.Key + (dark ? "" : " light") + (reduceMotion ? " still" : ""),
            top, stage, popup switch { "appearance" => Appearance(), "" => null, _ => Options() });
        app.OnKeyDown = e => { if (popup != "" && e.Key == "Escape") Back(); };
        return app;
    }
}
