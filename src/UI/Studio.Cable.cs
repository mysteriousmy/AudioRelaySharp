using AwAUI;
using AwAUI.UI;
using A = AwA.Arc.ArcIcons;

namespace Relay;

public sealed partial class Studio
{
    CableStep? cableStep;
    CableResult? cableResult;

    Node? CableRecovery(string status)
    {
        if (host.Cable == null || cableStep != null || !status.Contains("0x8889000A", StringComparison.Ordinal) ||
            !devices.Any(d => d.Id == C.HostSink && CableRoute.IsStandard(d) && status.Contains(d.Name, StringComparison.Ordinal)) ||
            CableRoute.Find16(devices) is not { } target) return null;

        return B("切换到 CABLE In 16 Ch", A.Check, () =>
        {
            Prefs.Update(c => c with { HostSink = target.Id, PendingCable16 = false });
            Engine.Status = "";
            Toast("已切换到 CABLE In 16 Ch，请重新连接。");
        }, "small");
    }

    Node CableAction()
    {
        bool ordinary = devices.Any(d => d.Id == C.HostSink && CableRoute.IsStandard(d));
        bool alternative = ordinary && CableRoute.Find16(devices) != null;
        string label = cableStep != null ? "正在安装 VB-CABLE…" : alternative ? "切换到 CABLE In 16 Ch" : "配置 VB-CABLE 虚拟麦克风";
        return D("stack",
            alternative ? T("普通 CABLE Input 连接出错时，请改用 16 声道端点。","quiet") : null,
            B(label, A.ShieldCheck, () =>
            {
                cableResult = null;
                popup = "cable";
            }));
    }

    void InstallCable()
    {
        if (cableStep != null || host.Cable is not { } setup || Root?.Host?.Dispatcher is not { } dispatcher) return;
        cableStep = CableStep.Checking;
        cableResult = null;
        _ = Task.Run(async () =>
        {
            CableResult result;
            try
            {
                result = await setup.InstallAsync(step => dispatcher.Post(() =>
                {
                    cableStep = step;
                    Invalidate();
                }));
            }
            catch (Exception e) { result = new(CableStatus.Failed, e.HResult); }
            dispatcher.Post(() =>
            {
                cableStep = null;
                cableResult = result;
                RefreshDevices();
                if (popup != "cable") Toast(CableMessage(result));
                Invalidate();
            });
        });
    }

    string CableMessage(CableResult result)
    {
        string status = result.Status switch
        {
            CableStatus.Ready => "已将接收设备切换为 CABLE In 16 Ch。",
            CableStatus.Cancelled => "已取消授权，原路由保持不变。",
            CableStatus.Pending => "正在等待 16 声道设备。请重启 Windows，再打开本应用自动切换。",
            CableStatus.No16Channels => "未找到 CABLE In 16 Ch，已保留原路由。请检查播放设备是否已启用。旧版驱动可能仅提供普通输入。",
            CableStatus.InvalidPackage => "驱动包缺失或校验失败。请重新下载完整的 Windows 版。",
            CableStatus.DownloadFailed => "下载失败，请检查网络连接后重试。",
            CableStatus.Busy => "另一项安装正在进行。",
            CableStatus.DeviceError => "无法确认音频设备，请检查 Windows 音频服务和驱动安装状态。",
            CableStatus.RouteChanged => "已保留你在安装期间选择的接收设备。",
            _ => "未能完成安装，请检查系统授权后重试。"
        };
        return L(status) + (result.Error is int code ? $"  ({code})" : "");
    }

    Node CableSheet()
    {
        if (cableStep is { } step)
        {
            string caption = step switch
            {
                CableStep.Downloading => "正在从 VB-Audio 下载驱动…",
                CableStep.Installing => "正在安装 VB-CABLE…",
                CableStep.Waiting => "正在刷新音频设备…",
                _ => "正在检查音频设备…"
            };
            return Sheet("使用虚拟麦克风",
                D("blank", motion.Canvas("radar", ctx => StudioArt.Radar(ctx.DrawingContext, ctx.ContentBox,
                    motion.Reduced ? 0 : Environment.TickCount64 % 1600 / 1600f, motion.Theme, motion.Dark)),
                    T(caption,"h3"), T("如有 Windows 安全提示，请确认后等待安装完成。","quiet")));
        }

        var target = CableRoute.Find16(devices);
        bool ready = target?.Id == C.HostSink;
        bool missing = target == null && (C.PendingCable16 || CableRoute.HasBaseCable(devices) ||
            cableResult?.Status == CableStatus.No16Channels);
        bool legacy = target == null && !OperatingSystem.IsWindowsVersionAtLeast(10);
        string detail = ready ? "在会议或录音应用中选择 CABLE Output 作为麦克风。已连接的手机请重新连接。" :
            legacy && missing ? "已检测到 VB-CABLE。此版本只提供普通 CABLE Input，已保留原路由。如需使用，请手动选择。" :
            missing ? CableMessage(new(C.PendingCable16 ? CableStatus.Pending : CableStatus.No16Channels)) :
            legacy ? "此系统的驱动只提供普通 CABLE Input。安装后保留原路由，可在音频路由中手动选择。" :
            "将「其他设备连接我」的接收设备设为 CABLE In 16 Ch。语音应用的麦克风请选择 CABLE Output。";
        bool download = !host.Cable!.Bundled;
        return Sheet("使用虚拟麦克风",
            D("row",D("iconbox",I(ready ? A.Check : A.Volume2)),
                T(ready ? "正在使用 CABLE In 16 Ch" : missing ? "VB-CABLE" : "手机麦克风 → 电脑","h3 grow")),
            T(detail),
            target == null && !missing ? T("安装需要管理员授权，完成后可能需要重启 Windows。","quiet") : null,
            !ready && cableResult is { Status: not (CableStatus.Ready or CableStatus.No16Channels or CableStatus.Pending) } error
                ? T(CableMessage(error), "quiet") : null,
            T("VB-CABLE 由 VB-Audio 提供，属于 Donationware，欢迎捐赠支持。专业或机构使用须遵守原厂许可。","tiny"),
            B("许可与捐赠 · www.vb-cable.com",A.ExternalLink,()=>Run(async()=>
                await Platform.Launcher.LaunchUriAsync(new Uri("https://www.vb-cable.com/")))),
            ready ? B("完成", A.Check, CloseSheet, "main") :
            target != null ? B("切换到 CABLE In 16 Ch", A.Check, () =>
                Update(c => c with { HostSink = target.Id, PendingCable16 = false }), "main") :
            legacy && missing ? B("完成", A.Check, CloseSheet, "main") :
            missing ? B("重新检测设备", A.RefreshCw, () => { cableResult = null; RefreshDevices(); }, "main") :
            B(download ? "下载并安装 VB-CABLE" : "安装 VB-CABLE", A.Download, InstallCable, "main"),
            C.PendingCable16 ? B("取消自动切换", A.X, () => Update(c => c with { PendingCable16 = false })) : null);
    }
}
