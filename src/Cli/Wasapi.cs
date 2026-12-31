using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Relay;

internal sealed class WasapiError(int code, string stage) : IOException($"WASAPI {stage} 0x{code:X8}", code)
{
    internal const int InUse = unchecked((int)0x8889000A);
    internal const int Invalidated = unchecked((int)0x88890004);
    internal const int NotFound = unchecked((int)0x80070490);
    internal bool Opening => stage is "Activate" or "GetMixFormat" or "Initialize";

    internal string Describe(string device, bool english)
    {
        string tip = HResult switch
        {
            InUse => english ? "Device busy. Close apps using exclusive audio and reconnect." : "设备正被占用，请关闭独占音频的应用后重连。",
            unchecked((int)0x88890004) => english ? "Device disconnected. Refresh the device list." : "设备已断开，请刷新设备列表。",
            unchecked((int)0x88890008) => english ? "Unsupported audio format. Check the Windows device format." : "不支持此音频格式，请检查 Windows 设备格式。",
            unchecked((int)0x88890010) => english ? "Start the Windows Audio service." : "请启动 Windows 音频服务。",
            _ => english ? "Check the device and audio permissions." : "请检查音频设备和权限。"
        };
        return $"{device} · {Message} · {tip}";
    }

    // Brief overlap while a previous stream releases the endpoint is recoverable.
    // Recreate the COM objects on each attempt. Never retry a running stream.
    internal static void RetryOpen(Action run, Func<int, bool> stopped)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { run(); return; }
            catch (WasapiError e) when (e.HResult == InUse && e.Opening && attempt < 3)
            {
                if (stopped(80 << attempt)) return;
            }
        }
    }
}

// Core Audio ABI from mmdeviceapi.h and audioclient.h. Use raw COM pointers on one MTA
// worker per stream, no runtime COM marshalling or cross-apartment RCWs.
[SupportedOSPlatform("windows")]
public sealed unsafe partial class WasapiBackend(Func<bool>? english = null) : IAudioBackend
{
    volatile IReadOnlyList<Device> known = [];
    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint model);
    [LibraryImport("ole32.dll")] private static partial void CoUninitialize();
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint ctx, Guid* iid, nint* result);
    [LibraryImport("ole32.dll")] private static partial int PropVariantClear(Variant* variant);
    [LibraryImport("avrt.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint AvSetMmThreadCharacteristicsW(string task, uint* index);
    [LibraryImport("avrt.dll")] private static partial int AvRevertMmThreadCharacteristics(nint handle);
    [LibraryImport("winmm.dll")] internal static partial uint timeBeginPeriod(uint ms);
    [LibraryImport("winmm.dll")] internal static partial uint timeEndPeriod(uint ms);
    [LibraryImport("kernel32.dll")] private static partial nint GetCurrentProcess();
    [LibraryImport("kernel32.dll")] private static partial int SetProcessInformation(nint process, int infoClass, ProcessPowerThrottlingState* info, uint size);

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessPowerThrottlingState { public uint Version, ControlMask, StateMask; }

    // Opt out of Windows 11 EcoQoS and timer-resolution throttling when the
    // desktop window is hidden in the system tray.
    internal static void DisablePowerThrottling()
    {
        const uint ExecutionSpeed = 0x1, IgnoreTimerResolution = 0x4;
        var state = new ProcessPowerThrottlingState { Version = 1, ControlMask = ExecutionSpeed | IgnoreTimerResolution, StateMask = 0 };
        SetProcessInformation(GetCurrentProcess(), 4, &state, (uint)sizeof(ProcessPowerThrottlingState));
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Ptr; }
    [StructLayout(LayoutKind.Sequential)]
    struct Key { public Guid Id; public uint Index; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort Block, Bits, Extra;
    }
    static nint Slot(nint instance, int n) => (*(nint**)instance)[n];
    static void Release(nint p) { if (p != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(p, 2))(p); }
    static void Check(int hr, string stage = "Devices")
    {
        if (hr < 0) throw new WasapiError(hr, stage);
    }
    static nint Enumerator()
    {
        var cls = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        var iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        nint result = 0;
        Check(CoCreateInstance(&cls, 0, 1, &iid, &result));
        return result;
    }

    static string? EndpointId(nint endpoint)
    {
        nint id = 0;
        try
        {
            return ((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(endpoint, 5))(endpoint, &id) < 0
                ? null : Marshal.PtrToStringUni(id);
        }
        finally { Marshal.FreeCoTaskMem(id); }
    }

    static string? DefaultEndpointId(nint devices, int flow)
    {
        nint endpoint = 0;
        try
        {
            if (((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Slot(devices, 4))(
                    devices, flow, 1, &endpoint) < 0) return null;
            return EndpointId(endpoint);
        }
        finally { Release(endpoint); }
    }

    public bool IsMicrophoneSink(string id)
    {
        if (!id.StartsWith("out:", StringComparison.Ordinal)) return false;
        var list = known.Any(d => d.Id == id) ? known : Devices();
        return CableRoute.Find16(list)?.Id == id || list.Any(d => d.Id == id && CableRoute.IsStandard(d));
    }

    public IReadOnlyList<Device> Devices()
    {
        List<Device> list = [new("monitor", "系统播放声音", true), new("mic", "默认麦克风", true), new("default", "默认扬声器", false)];
        int init = CoInitializeEx(0, 0);
        nint devices = 0;
        try
        {
            devices = Enumerator();
            string? playback = DefaultEndpointId(devices, 0);
            for (int flow = 0; flow < 2; flow++)
            {
                nint items = 0;
                Check(((delegate* unmanaged[Stdcall]<nint, int, uint, nint*, int>)Slot(devices, 3))(devices, flow, 1, &items));
                try
                {
                    uint count = 0;
                    Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(items, 3))(items, &count));
                    for (uint i = 0; i < count; i++)
                    {
                        nint device = 0, id = 0, properties = 0;
                        Variant value = default;
                        try
                        {
                            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(items, 4))(items, i, &device));
                            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(device, 5))(device, &id));
                            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(device, 4))(device, 0, &properties));
                            var friendly = new Key { Id = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Index = 14 };
                            Check(((delegate* unmanaged[Stdcall]<nint, Key*, Variant*, int>)Slot(properties, 5))(properties, &friendly, &value));
                            string endpoint = Marshal.PtrToStringUni(id)!;
                            string name = value.Type == 31 ? Marshal.PtrToStringUni(value.Ptr)! : endpoint;
                            list.Add(new((flow == 0 ? "out:" : "in:") + endpoint, name, flow == 1) { Primary = flow == 0 && playback == endpoint });
                            if (flow == 0) list.Add(new("loop:" + endpoint, "监听 · " + name, true) { Primary = playback == endpoint });
                        }
                        catch (IOException) { /* Endpoint removed while enumerating. */ }
                        finally { PropVariantClear(&value); Marshal.FreeCoTaskMem(id); Release(properties); Release(device); }
                    }
                }
                finally { Release(items); }
            }
        }
        finally { Release(devices); if (init >= 0) CoUninitialize(); }
        known = list;
        return list;
    }

    public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
        => new StreamWorker(capture, id, ring, e =>
        {
            var name = known.FirstOrDefault(d => d.Id == id)?.Name ?? (capture ? "IN" : "OUT");
            fail(e is WasapiError error ? error.Describe(name, english?.Invoke() == true) : e.Message);
        });

    sealed class StreamWorker : IDisposable
    {
        const int DefaultPollMs = 250;
        readonly Thread thread;
        readonly EventWaitHandle ready = new(false, EventResetMode.AutoReset);
        volatile bool quit;
        public StreamWorker(bool capture, string id, AudioRing ring, Action<Exception> fail)
        {
            thread = new Thread(() =>
            {
                bool followsDefault = !id.Contains(':');
                while (!quit)
                {
                    try
                    {
                        bool reopen = false;
                        WasapiError.RetryOpen(() => reopen = Run(capture, id, ring, followsDefault), ready.WaitOne);
                        if (!reopen) return;
                    }
                    catch (WasapiError e) when (followsDefault && e.HResult is WasapiError.Invalidated or WasapiError.NotFound)
                    {
                        if (quit || ready.WaitOne(150)) return;
                    }
                    catch (Exception e) { if (!quit) fail(e); return; }
                }
            }) { Name = "ARS WASAPI", IsBackground = true };
            thread.Start();
        }
        bool Run(bool capture, string id, AudioRing ring, bool followsDefault)
        {
            Check(CoInitializeEx(0, 0));
            nint enumerator = 0, endpoint = 0, client = 0, stream = 0, mmcss = 0;
            bool started = false;
            try
            {
                enumerator = Enumerator();
                bool loopback = capture && (id == "monitor" || id.StartsWith("loop:"));
                int flow = capture && !loopback ? 1 : 0;
                string? activeId = null;
                if (!followsDefault)
                {
                    fixed (char* ptr = id[(id.IndexOf(':') + 1)..])
                        Check(((delegate* unmanaged[Stdcall]<nint, char*, nint*, int>)Slot(enumerator, 5))(enumerator, ptr, &endpoint), "GetDevice");
                }
                else
                {
                    Check(((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Slot(enumerator, 4))(
                        enumerator, flow, 1, &endpoint), "GetDefaultAudioEndpoint");
                    activeId = EndpointId(endpoint);
                }
                Guid iid = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)Slot(endpoint, 3))(endpoint, &iid, 23, 0, &client), "Activate");
                var fmt = new Format { Tag = 1, Channels = 2, Rate = 48000, Bits = 16, Block = 4, BytesPerSecond = 192000 };
                var initialize = (delegate* unmanaged[Stdcall]<nint, int, uint, long, long, Format*, Guid*, int>)Slot(client, 3);
                DevicePcm? converter = null;
                // Before Windows 10 1703 a loopback stream never signals its capture event.
                // Win7 also requires the endpoint's actual floating-point mix format.
                if (loopback && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063))
                {
                    Format* mix = null;
                    Check(((delegate* unmanaged[Stdcall]<nint, Format**, int>)Slot(client, 8))(client, &mix), "GetMixFormat");
                    try
                    {
                        bool floating = mix->Tag == 3 || (mix->Tag == 0xfffe && mix->Extra >= 22 &&
                            *(Guid*)((byte*)mix + 24) == new Guid("00000003-0000-0010-8000-00AA00389B71"));
                        if (!floating || mix->Bits != 32 || mix->Block != mix->Channels * sizeof(float))
                            throw new IOException("Unsupported WASAPI loopback mix format");
                        uint mask = mix->Tag == 0xfffe ? *(uint*)((byte*)mix + 20) : 0;
                        converter = new DevicePcm((int)mix->Rate, mix->Channels, mask);
                        fmt = *mix;
                        Check(initialize(client, 0, 0x00020000, 0, 0, mix, null), "Initialize");
                    }
                    finally { Marshal.FreeCoTaskMem((nint)mix); }
                }
                else
                {
                    // Shared, event-driven PCM with the audio engine's format converter.
                    uint flags = 0x80000000 | 0x08000000 | 0x00040000 | (loopback ? 0x00020000u : 0u);
                    Check(initialize(client, 0, flags, 0, 0, &fmt, null), "Initialize");
                    Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(client, 13))(client, ready.SafeWaitHandle.DangerousGetHandle()), "SetEventHandle");
                }
                uint size = 0;
                Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(client, 4))(client, &size), "GetBufferSize");
                iid = capture ? new("C8ADBD64-E71E-48a0-A4DE-185C395CD317") : new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(client, 14))(client, &iid, &stream), "GetService");
                uint task = 0;
                mmcss = AvSetMmThreadCharacteristicsW("Audio", &task);
                if (!capture) Render(stream, ring, size);
                Check(((delegate* unmanaged[Stdcall]<nint, int>)Slot(client, 10))(client), "Start");
                started = true;
                long nextCheck = Environment.TickCount64 + DefaultPollMs;
                while (!quit)
                {
                    ready.WaitOne(converter == null ? 100 : Audio.PeriodMs);
                    if (quit) break;
                    if (followsDefault && activeId != null && Environment.TickCount64 >= nextCheck)
                    {
                        nextCheck = Environment.TickCount64 + DefaultPollMs;
                        string? current = DefaultEndpointId(enumerator, flow);
                        if (current != null && !string.Equals(current, activeId, StringComparison.Ordinal))
                            return true;
                    }
                    if (capture) Capture(stream, ring, converter, fmt.Channels);
                    else
                    {
                        uint padding = 0;
                        Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(client, 6))(client, &padding), "GetCurrentPadding");
                        if (padding < size) Render(stream, ring, size - padding);
                    }
                }
                return false;
            }
            finally
            {
                if (started) ((delegate* unmanaged[Stdcall]<nint, int>)Slot(client, 11))(client);
                if (mmcss != 0) AvRevertMmThreadCharacteristics(mmcss);
                Release(stream); Release(client); Release(endpoint); Release(enumerator);
                CoUninitialize();
            }
        }
        static void Capture(nint stream, AudioRing ring, DevicePcm? converter, int channels)
        {
            Span<short> silence = stackalloc short[Audio.Samples];
            silence.Clear();
            while (true)
            {
                uint frames = 0, flags = 0;
                short* data = null;
                int result = ((delegate* unmanaged[Stdcall]<nint, short**, uint*, uint*, ulong*, ulong*, int>)Slot(stream, 3))(
                    stream, &data, &frames, &flags, null, null);
                Check(result, "GetBuffer");
                if (frames == 0) return;
                try
                {
                    int count = checked((int)frames * channels);
                    if (converter != null)
                    {
                        if ((flags & 2) == 0 && data != null) converter.Capture(new ReadOnlySpan<float>(data, count), ring);
                        else converter.Silence((int)frames, ring);
                    }
                    else if ((flags & 2) == 0 && data != null) ring.Write(new ReadOnlySpan<short>(data, count));
                    else for (int n = count; n > 0; n -= silence.Length) ring.Write(silence[..Math.Min(n, silence.Length)]);
                }
                finally { Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(stream, 4))(stream, frames), "ReleaseBuffer"); }
            }
        }
        static void Render(nint stream, AudioRing ring, uint frames)
        {
            short* data = null;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, short**, int>)Slot(stream, 3))(stream, frames, &data), "GetBuffer");
            int count = checked((int)frames * 2);
            ring.ReadPlayback(new Span<short>(data, count));
            Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Slot(stream, 4))(stream, frames, 0), "ReleaseBuffer");
        }
        public void Dispose() { quit = true; ready.Set(); thread.Join(); ready.Dispose(); }
    }
}
