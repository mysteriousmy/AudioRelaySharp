using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.UI;
using A = AwA.Arc.ArcIcons;

namespace Relay;

public sealed partial class Studio
{
    static bool LinuxDesktop => OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid();
    static bool CaptionButtons => OperatingSystem.IsWindows() || LinuxDesktop;
    internal static bool CustomTitleBar => CaptionButtons || OperatingSystem.IsMacOS();
    Window? titleWindow;

    void AttachTitleBar(Window window)
    {
        titleWindow = window;
        window.StateChanged += WindowChanged;
        window.TitleBarInsetsChanged += WindowChanged;
    }

    void DetachTitleBar()
    {
        if (titleWindow == null) return;
        titleWindow.StateChanged -= WindowChanged;
        titleWindow.TitleBarInsetsChanged -= WindowChanged;
        titleWindow = null;
    }

    void WindowChanged(Window _) => Invalidate();

    Div TitleBar(StudioTheme theme, Div nav, bool connected, bool modal)
    {
        var mark = D("brandbadge", StudioArt.Mark(theme));
        var brand = D("brand", mark, T("AudioRelaySharp", "wordmark"));
        var actions = D("row top-actions",
            mobile ? null : Badge(ips.Length != 0 ? "局域网在线" : "本机模式", ips.Length > 0),
            connected ? B("", Engine.Paused ? A.Play : A.Pause, () => Engine.SetPaused(!Engine.Paused), "square solid") : null,
            B("", C.Dark ? A.Sun : A.Moon, () => SetDark(!C.Dark), "square ghost"));
        if (modal)
        {
            LockActions(nav);
            LockActions(actions);
        }

        var top = D("top" + (CaptionButtons ? " with-controls" : "") + (modal ? " locked" : ""), brand, mobile ? null : nav,
            CaptionButtons ? D("row window-tools", actions, WindowButtons()) : actions);
        if (!CustomTitleBar) return top;

        // AwAUI excludes interactive descendants from caption dragging and forwards
        // native button hit tests to the window manager (including Windows Snap).
        if (host.BindCaption is { } bind) bind(top);
        else top.Attributes["data-window-region"] = "caption";
        if (OperatingSystem.IsWindows()) mark.Attributes["data-window-region"] = "sysmenu";
        if (OperatingSystem.IsMacOS() && titleWindow?.WindowState != WindowState.FullScreen)
        {
            // AppKit owns the traffic lights. Their inset changes with window state.
            double leading = titleWindow?.TitleBarInsets.Left ?? 0;
            top.Style = $"padding-left: {(leading > 0 ? (int)Math.Ceiling(leading) : 78)}px;";
        }
        return top;
    }

    // The sheet starts below the custom title bar. AwAUI's inert attribute
    // blocks focus but can still deliver pointer clicks to exposed buttons.
    static void LockActions(Div group)
    {
        group.Attributes["inert"] = "";
        foreach (var child in group.Children)
        {
            if (child is not Button button) continue;
            button.Disabled = true;
            button.OnClick = null;
        }
    }

    // Without a server frame both Linux backends need explicit resize regions.
    // Keep them above sheets. AwAUI passes the original press to the window
    // manager, including the Wayland input serial, which owns the drag.
    static void AddResizeHandles(Div app)
    {
        Add("resize-n",  "resize horizontal north");
        Add("resize-s",  "resize horizontal south");
        Add("resize-w",  "resize vertical west");
        Add("resize-e",  "resize vertical east");
        Add("resize-nw", "resize corner north west");
        Add("resize-ne", "resize corner north east");
        Add("resize-sw", "resize corner south west");
        Add("resize-se", "resize corner south east");

        void Add(string region, string classes)
        {
            var handle = new Div { Class = classes };
            handle.Attributes["data-window-region"] = region;
            app.Children.Add(handle);
        }
    }

    Div WindowButtons()
    {
        bool maximized = titleWindow?.IsMaximized == true;
        bool toTray = host.TrayAvailable && C.Tray;
        return D("caption-buttons", D("caption-divider"),
            CaptionButton("minimize", host.MinimizeToBackground ? "最小化到后台，再次启动应用可恢复窗口" : "最小化", A.Minus, () =>
            {
                if (host.MinimizeToBackground) titleWindow?.Hide();
                else titleWindow?.Minimize();
            }),
            CaptionButton("maximize", maximized ? "还原窗口" : "最大化", maximized ? A.Copy : A.Square,
                () => titleWindow?.ToggleMaximize()),
            CaptionButton("close", toTray ? "隐藏到托盘" : "关闭主窗口", A.X, () =>
            {
                if (toTray) titleWindow?.Hide();
                else titleWindow?.Close();
            }));
    }

    Button CaptionButton(string region, string label, SvgDocument icon, Action click)
    {
        var button = new Button
        {
            Class = "caption-button " + region,
            AriaLabel = L(label),
            Children = [D("caption-face", I(icon))],
            OnClick = _ => click()
        };
        button.Attributes["title"] = L(label);
        button.Attributes["data-window-region"] = region;
        return button;
    }
}
