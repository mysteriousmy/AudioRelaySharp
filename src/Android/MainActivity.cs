using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media.Projection;
using Android.Net.Wifi;
using Android.OS;
using AwAUI.Android;
using AwAUI.Graphics;
using AwAUI.Rhi.Gles;
using AwAUI.UI;
using Permission = Android.Content.PM.Permission;
using AwAUI;
using AwAUI.Platform;
using App = AwAUI.UI.Application;

namespace Relay;

[Activity(Name="org.audiorelaysharp.app.MainActivity", Label="AudioRelaySharp", MainLauncher=true,
    Exported=true, LaunchMode=LaunchMode.SingleTask,
    ConfigurationChanges=ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden |
    ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode | ConfigChanges.FontScale)]
public sealed class MainActivity : AwAUIActivity
{
    internal static RelayEngine? Engine;
    internal static AndroidAudio? AudioBackend;
    TaskCompletionSource<bool>? record;
    TaskCompletionSource<Intent?>? projectionGrant;
    WifiManager.MulticastLock? wifi;
    RenderBackend? renderer;
    const int MicRequest=221, LocalRequest=222, ScreenRequest=223;
    protected override App CreateApplication(AppHostContext context)
    {
        if (Engine == null)
        {
            var profile = new Profile(FilesDir!.AbsolutePath);
            AudioBackend = new AndroidAudio(ApplicationContext!, profile);
            Engine = new RelayEngine(profile,AudioBackend);
            // Android requires a visible activity and fresh consent for some capture modes.
            // Reopening the app must never silently start a recording.
            profile.Update(c=>c with { Host=false, AutoStart=false, Web=false });
        }
        return new StudioApp(new StudioHost(Engine)
        {
            Prepare = Prepare, StopService = StopAudio, ApplyDarkMode = SetBarContrast
        });
    }

    void SetBarContrast(bool dark)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return;
        const int lightBars = (int)(Android.Views.WindowInsetsControllerAppearance.LightStatusBars |
                                    Android.Views.WindowInsetsControllerAppearance.LightNavigationBars);
        // The first theme callback can precede decor creation. OnResume reapplies it.
        Window?.PeekDecorView()?.WindowInsetsController?.SetSystemBarsAppearance(dark ? 0 : lightBars, lightBars);
    }

    protected override void Configure(AndroidAppBuilder builder)
    {
        builder.ConfigureFonts(StudioApp.RegisterFallback);
        // An emulator without usable Vulkan may still report a valid GLES
        // context that presents black frames. Keep its bitmap fallback.
        bool emulator = Build.Hardware?.Contains("ranchu") == true || Build.Fingerprint?.Contains("generic") == true;
        renderer = VulkanFirstRenderer.Create(() =>
            emulator ? new AndroidBitmapRenderer(Platform!) : GlesRenderer.CreateDeferred());
        builder.UseRenderer(renderer);
        if (renderer is VulkanFirstRenderer preferred)
            builder.ConfigureHost(ui => AndroidFrameCheck.Attach(ui, Platform!.CurrentWindow!.View, preferred));
    }

    protected override void OnDestroy()
    {
        try { base.OnDestroy(); }
        finally { renderer?.Dispose(); }
    }

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        List<string> permissions = [];
        if (OperatingSystem.IsAndroidVersionAtLeast(37)) permissions.Add(Android.Manifest.Permission.AccessLocalNetwork);
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) permissions.Add(Android.Manifest.Permission.PostNotifications);
        var missing = permissions.Where(p=>CheckSelfPermission(p)!=Permission.Granted).ToArray();
        if (missing.Length > 0) RequestPermissions(missing,LocalRequest);
    }
    protected override void OnResume()
    {
        base.OnResume();
        if (Engine != null) SetBarContrast(Engine.Profile.Read.Dark);
        if (ApplicationContext?.GetSystemService(WifiService) is WifiManager manager)
        {
            wifi ??= manager.CreateMulticastLock("AudioRelaySharp.discovery");
            if (wifi?.IsHeld == false) wifi.Acquire();
        }
        Engine?.Radar?.Refresh();
    }
    protected override void OnPause()
    {
        if (wifi?.IsHeld == true) wifi.Release();
        base.OnPause();
    }

    async Task Prepare(string source)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(37) && CheckSelfPermission(Android.Manifest.Permission.AccessLocalNetwork) != Permission.Granted)
        {
            RequestPermissions([Android.Manifest.Permission.AccessLocalNetwork],LocalRequest);
            throw new InvalidOperationException("请允许访问局域网后重试");
        }
        if (source != "off" && CheckSelfPermission(Android.Manifest.Permission.RecordAudio) != Permission.Granted)
        {
            if (record != null) throw new InvalidOperationException("正在等待录音权限");
            record = new();
            RequestPermissions([Android.Manifest.Permission.RecordAudio],MicRequest);
            if (!await record.Task) throw new InvalidOperationException("需要录音权限，请在系统设置中允许");
        }
        Intent? grant = null;
        if (source == "monitor" && AudioBackend!.Projection == null)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(29)) throw new NotSupportedException("系统内录需要 Android 10 或更高版本");
            var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
            if (projectionGrant != null) throw new InvalidOperationException("请先完成系统授权");
            projectionGrant = new();
            StartActivityForResult(manager.CreateScreenCaptureIntent(),ScreenRequest);
            grant = await projectionGrant.Task ?? throw new InvalidOperationException("未授权系统内录");
        }
        var result = new TaskCompletionSource<bool>();
        Relay.AudioService.Ready = result;
        var intent = new Intent(this,typeof(AudioService));
        intent.PutExtra("source",source);
        if (grant != null) intent.PutExtra("grant",grant);
        StartForegroundService(intent);
        await result.Task.WaitAsync(TimeSpan.FromSeconds(6));
    }

    void StopAudio() => StopService(new Intent(this,typeof(AudioService)));

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode,resultCode,data);
        if (requestCode != ScreenRequest) return;
        var grant=projectionGrant;
        projectionGrant=null;
        grant?.TrySetResult(resultCode==Result.Ok?data:null);
    }
    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode,permissions,grantResults);
        if (requestCode == MicRequest)
        {
            var pending=record;
            record=null;
            pending?.TrySetResult(grantResults.FirstOrDefault(Permission.Denied)==Permission.Granted);
        }
        if (requestCode == LocalRequest) Engine?.Radar?.Refresh();
    }
}

[Service(Name="org.audiorelaysharp.app.AudioService", Exported=false,
    ForegroundServiceType=ForegroundService.TypeMediaPlayback|ForegroundService.TypeMicrophone|ForegroundService.TypeMediaProjection)]
public sealed class AudioService : Service
{
    internal static TaskCompletionSource<bool>? Ready;
    ForegroundService types;
    const string Channel = "relay-active";
    PowerManager.WakeLock? wake;
    Timer? idle;
    long lastBusy;
    ProjectionCallback? callback;

    public override IBinder? OnBind(Intent? intent) => null;
    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == "stop" || MainActivity.Engine == null)
        {
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        try
        {
            var manager = (NotificationManager)GetSystemService(NotificationService)!;
            manager.CreateNotificationChannel(new Android.App.NotificationChannel(Channel,"音频传输",NotificationImportance.Low));
            if (intent?.Action == "pause")
            {
                MainActivity.Engine.SetPaused(!MainActivity.Engine.Paused);
                return StartCommandResult.NotSticky;
            }
            string source = intent?.GetStringExtra("source") ?? "off";
            var notification = NotificationFor(MainActivity.Engine.Paused);
            MainActivity.Engine.PauseChanged -= Refresh;
            MainActivity.Engine.PauseChanged += Refresh;
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                types |= ForegroundService.TypeMediaPlayback;
                if (source == "monitor") types |= ForegroundService.TypeMediaProjection;
                else if (source != "off" && OperatingSystem.IsAndroidVersionAtLeast(30)) types |= ForegroundService.TypeMicrophone;
                StartForeground(42,notification!,types);
            }
            else StartForeground(42,notification!);
            if (source == "monitor" && MainActivity.AudioBackend!.Projection == null)
            {
                var projectionManager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
                var data = (OperatingSystem.IsAndroidVersionAtLeast(33) ? intent?.GetParcelableExtra("grant", Java.Lang.Class.FromType(typeof(Intent))) : intent?.GetParcelableExtra("grant")) as Intent ?? throw new InvalidOperationException("缺少系统授权");
                var projection = projectionManager.GetMediaProjection((int)Result.Ok,data)!;
                callback = new ProjectionCallback();
                projection.RegisterCallback(callback,new Handler(Looper.MainLooper!));
                MainActivity.AudioBackend.Projection = projection;
            }
            if (wake == null)
            {
                wake = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial,"AudioRelaySharp:Stream");
                wake?.Acquire();
            }
            lastBusy=System.Environment.TickCount64;
            idle ??= new Timer(_ =>
            {
                if (MainActivity.Engine is { } e && (e.Hosting || e.Links.Length>0)) Interlocked.Exchange(ref lastBusy,System.Environment.TickCount64);
                else if (System.Environment.TickCount64-Interlocked.Read(ref lastBusy)>15000) StopSelf();
            },null,5000,5000);
            Ready?.TrySetResult(true);
        }
        catch(Exception e) { Ready?.TrySetException(e); StopSelf(); }
        return StartCommandResult.NotSticky;
    }

    Notification NotificationFor(bool paused)
    {
        var open = PendingIntent.GetActivity(this,0,new Intent(this,typeof(MainActivity)),PendingIntentFlags.Immutable);
        var stop = PendingIntent.GetService(this,1,new Intent(this,typeof(AudioService)).SetAction("stop"),PendingIntentFlags.Immutable);
        var pause = PendingIntent.GetService(this,2,new Intent(this,typeof(AudioService)).SetAction("pause"),PendingIntentFlags.Immutable);
        bool en = MainActivity.Engine?.Profile.Read.English == true;
        return new Notification.Builder(this,Channel)
            .SetSmallIcon(paused ? Android.Resource.Drawable.IcMediaPause : Android.Resource.Drawable.IcMediaPlay)!
            .SetContentTitle("AudioRelaySharp")!
            .SetContentText(paused ? (en ? "Audio paused" : "收发声音已暂停") : (en ? "Audio service active" : "音频服务运行中 · 点击返回传输台"))!
            .SetContentIntent(open)!.SetOngoing(true)!.SetOnlyAlertOnce(true)!
            .AddAction(new Notification.Action.Builder((Android.Graphics.Drawables.Icon?)null,
                paused ? (en ? "Resume" : "继续") : (en ? "Pause" : "暂停"),pause).Build())!
            .AddAction(new Notification.Action.Builder((Android.Graphics.Drawables.Icon?)null,en ? "Stop all" : "停止全部",stop).Build())!
            .Build()!;
    }

    void Refresh(bool paused)
    {
        if (!paused) MainActivity.AudioBackend?.ResumeFocus();
        ((NotificationManager)GetSystemService(NotificationService)!).Notify(42, NotificationFor(paused));
    }

    sealed class ProjectionCallback : MediaProjection.Callback
    {
        public override void OnStop()
        {
            if (MainActivity.AudioBackend != null) MainActivity.AudioBackend.Projection=null;
            if (MainActivity.Engine is not { } engine) return;
            foreach(var l in engine.Links.Where(l=>l.Route?.Source=="monitor")) l.Disconnect();
            if (engine.Profile.Read.HostSource=="monitor") engine.Serve(false);
            engine.Report("系统音频授权已结束");
        }
    }

    public override void OnDestroy()
    {
        idle?.Dispose();
        if (MainActivity.Engine is { } engine)
        {
            engine.PauseChanged -= Refresh;
            engine.Serve(false);
            engine.SetPaused(false);
            foreach(var l in engine.Links) l.Disconnect();
        }
        if (MainActivity.AudioBackend?.Projection is { } p)
        {
            if (callback != null) p.UnregisterCallback(callback);
            p.Stop();
            MainActivity.AudioBackend.Projection=null;
        }
        if (wake?.IsHeld==true) wake.Release();
        base.OnDestroy();
    }
}
