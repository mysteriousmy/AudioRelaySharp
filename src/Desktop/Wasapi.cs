using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Relay;

// Core Audio ABI from mmdeviceapi.h and audioclient.h. Use raw COM pointers on one MTA
// worker per stream, no runtime COM marshalling or cross-apartment RCWs.
[SupportedOSPlatform("windows")]
public sealed unsafe partial class WasapiBackend : IAudioBackend
{
    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint model);
    [LibraryImport("ole32.dll")] private static partial void CoUninitialize();
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint ctx, Guid* iid, nint* result);
    [LibraryImport("ole32.dll")] private static partial int PropVariantClear(Variant* variant);
    [LibraryImport("avrt.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint AvSetMmThreadCharacteristicsW(string task, uint* index);
    [LibraryImport("avrt.dll")] private static partial int AvRevertMmThreadCharacteristics(nint handle);
    [LibraryImport("winmm.dll")] internal static partial uint timeBeginPeriod(uint ms);
    [LibraryImport("winmm.dll")] internal static partial uint timeEndPeriod(uint ms);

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
    static void Check(int hr)
    {
        if (hr < 0) throw new IOException($"Windows 音频错误 0x{hr:X8}，请检查设备、独占模式和权限");
    }
    static nint Enumerator()
    {
        var cls = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        var iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        nint result = 0;
        Check(CoCreateInstance(&cls, 0, 1, &iid, &result));
        return result;
    }

    public IReadOnlyList<Device> Devices()
    {
        List<Device> list = [new("monitor", "系统播放声音", true), new("mic", "默认麦克风", true), new("default", "默认扬声器", false)];
        int init = CoInitializeEx(0, 0);
        nint devices = 0;
        try
        {
            devices = Enumerator();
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
                            list.Add(new((flow == 0 ? "out:" : "in:") + endpoint, name, flow == 1));
                            if (flow == 0) list.Add(new("loop:" + endpoint, "监听 · " + name, true));
                        }
                        catch (IOException) { /* Endpoint removed while enumerating. */ }
                        finally { PropVariantClear(&value); Marshal.FreeCoTaskMem(id); Release(properties); Release(device); }
                    }
                }
                finally { Release(items); }
            }
        }
        finally { Release(devices); if (init >= 0) CoUninitialize(); }
        return list;
    }

    public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
        => new StreamWorker(capture, id, ring, fail);

    sealed class StreamWorker : IDisposable
    {
        readonly Thread thread;
        readonly EventWaitHandle ready = new(false, EventResetMode.AutoReset);
        volatile bool quit;
        public StreamWorker(bool capture, string id, AudioRing ring, Action<string> fail)
        {
            thread = new Thread(() =>
            {
                try { Run(capture, id, ring); }
                catch (Exception e) { if (!quit) fail(e.Message); }
            }) { Name = "ARS WASAPI", IsBackground = true };
            thread.Start();
        }
        void Run(bool capture, string id, AudioRing ring)
        {
            Check(CoInitializeEx(0, 0));
            nint enumerator = 0, endpoint = 0, client = 0, stream = 0, mmcss = 0;
            bool started = false;
            try
            {
                enumerator = Enumerator();
                bool loopback = capture && (id == "monitor" || id.StartsWith("loop:"));
                if (id.Contains(':'))
                {
                    fixed (char* ptr = id[(id.IndexOf(':') + 1)..])
                        Check(((delegate* unmanaged[Stdcall]<nint, char*, nint*, int>)Slot(enumerator, 5))(enumerator, ptr, &endpoint));
                }
                else Check(((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Slot(enumerator, 4))(
                    enumerator, capture && !loopback ? 1 : 0, 1, &endpoint));
                Guid iid = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)Slot(endpoint, 3))(endpoint, &iid, 23, 0, &client));
                var fmt = new Format { Tag = 1, Channels = 2, Rate = 48000, Bits = 16, Block = 4, BytesPerSecond = 192000 };
                var initialize = (delegate* unmanaged[Stdcall]<nint, int, uint, long, long, Format*, Guid*, int>)Slot(client, 3);
                DevicePcm? converter = null;
                // Before Windows 10 1703 a loopback stream never signals its capture event.
                // Win7 also requires the endpoint's actual floating-point mix format.
                if (loopback && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063))
                {
                    Format* mix = null;
                    Check(((delegate* unmanaged[Stdcall]<nint, Format**, int>)Slot(client, 8))(client, &mix));
                    try
                    {
                        bool floating = mix->Tag == 3 || (mix->Tag == 0xfffe && mix->Extra >= 22 &&
                            *(Guid*)((byte*)mix + 24) == new Guid("00000003-0000-0010-8000-00AA00389B71"));
                        if (!floating || mix->Bits != 32 || mix->Block != mix->Channels * sizeof(float))
                            throw new IOException("Unsupported WASAPI loopback mix format");
                        uint mask = mix->Tag == 0xfffe ? *(uint*)((byte*)mix + 20) : 0;
                        converter = new DevicePcm((int)mix->Rate, mix->Channels, mask);
                        fmt = *mix;
                        Check(initialize(client, 0, 0x00020000, 0, 0, mix, null));
                    }
                    finally { Marshal.FreeCoTaskMem((nint)mix); }
                }
                else
                {
                    // Shared, event-driven PCM with the audio engine's format converter.
                    uint flags = 0x80000000 | 0x08000000 | 0x00040000 | (loopback ? 0x00020000u : 0u);
                    Check(initialize(client, 0, flags, 0, 0, &fmt, null));
                    Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(client, 13))(client, ready.SafeWaitHandle.DangerousGetHandle()));
                }
                uint size = 0;
                Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(client, 4))(client, &size));
                iid = capture ? new("C8ADBD64-E71E-48a0-A4DE-185C395CD317") : new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(client, 14))(client, &iid, &stream));
                uint task = 0;
                mmcss = AvSetMmThreadCharacteristicsW("Audio", &task);
                if (!capture) Render(stream, ring, size);
                Check(((delegate* unmanaged[Stdcall]<nint, int>)Slot(client, 10))(client));
                started = true;
                while (!quit)
                {
                    ready.WaitOne(converter == null ? 100 : Audio.PeriodMs);
                    if (quit) break;
                    if (capture) Capture(stream, ring, converter, fmt.Channels);
                    else
                    {
                        uint padding = 0;
                        Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(client, 6))(client, &padding));
                        if (padding < size) Render(stream, ring, size - padding);
                    }
                }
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
                Check(result);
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
                finally { Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(stream, 4))(stream, frames)); }
            }
        }
        static void Render(nint stream, AudioRing ring, uint frames)
        {
            short* data = null;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, short**, int>)Slot(stream, 3))(stream, frames, &data));
            int count = checked((int)frames * 2);
            ring.ReadPlayback(new Span<short>(data, count));
            Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Slot(stream, 4))(stream, frames, 0));
        }
        public void Dispose() { quit = true; ready.Set(); thread.Join(); ready.Dispose(); }
    }
}
