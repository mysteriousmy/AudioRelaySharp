using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Relay;

internal static class AudioNode
{
    internal static string Name(string peer, bool capture, bool device = true)
    {
        string suffix = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(peer)))[..12];
        return $"ars.{(device ? "device" : "stream")}.{(capture ? "tx" : "rx")}.{suffix}";
    }
}

public sealed class PipeWireBackend : IAudioBackend
{
    internal static List<Device> StandardDevices() =>
    [
        new("monitor", "系统播放声音", true), new("mic", "默认麦克风", true),
        new("virtual", "独立虚拟扬声器", true), new("default", "默认扬声器", false),
        new("virtual", "独立虚拟麦克风", false)
    ];

    public IReadOnlyList<Device> Devices()
    {
        var devices = StandardDevices();
        // pw-dump is optional and only used when refreshing the device picker.
        try
        {
            using var process = Process.Start(new ProcessStartInfo("pw-dump", "-N") { RedirectStandardOutput = true, UseShellExecute = false })!;
            var data = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(2500)) { process.Kill(); return devices; }
            if (process.ExitCode != 0) return devices;
            using var json = JsonDocument.Parse(data.GetAwaiter().GetResult());
            foreach (var item in json.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("info", out var info) || info.ValueKind != JsonValueKind.Object ||
                    !info.TryGetProperty("props", out var props) || !props.TryGetProperty("media.class", out var kind) ||
                    !props.TryGetProperty("node.name", out var name) || name.GetString() is not string id ||
                    id.StartsWith("ars.")) continue;
                string label = props.TryGetProperty("node.description", out var text) ? text.ToString() : id;
                if (kind.ToString() == "Audio/Sink")
                {
                    devices.Add(new("out:" + id, label, false));
                    devices.Add(new("loop:" + id, "监听 · " + label, true));
                }
                if (kind.ToString() == "Audio/Source") devices.Add(new("in:" + id, label, true));
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or JsonException or InvalidOperationException or IOException) { }
        return devices;
    }

    public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
        => new PipeStream(capture, id, peer, ring, fail);
}

// PipeWire 0.3.50+ C ABI. The events table and GC handle stay alive until the thread loop has stopped.
internal sealed unsafe partial class PipeStream : IDisposable
{
    const string Lib = "libpipewire-0.3.so.0";
    [LibraryImport(Lib)] private static partial void pw_init(nint argc, nint argv);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pw_thread_loop_new(string name, nint props);
    [LibraryImport(Lib)] private static partial nint pw_thread_loop_get_loop(nint loop);
    [LibraryImport(Lib)] private static partial int pw_thread_loop_start(nint loop);
    [LibraryImport(Lib)] private static partial void pw_thread_loop_stop(nint loop);
    [LibraryImport(Lib)] private static partial void pw_thread_loop_destroy(nint loop);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pw_properties_new_string(string args);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial int pw_properties_set(nint props, string key, string value);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pw_stream_new_simple(nint loop,string name,nint props,nint* events,nint data);
    [LibraryImport(Lib)] private static partial int pw_stream_connect(nint stream,int direction,uint target,uint flags,int** parameters,uint count);
    [LibraryImport(Lib)] private static partial PwBuffer* pw_stream_dequeue_buffer(nint stream);
    [LibraryImport(Lib)] private static partial int pw_stream_queue_buffer(nint stream,PwBuffer* buffer);
    [LibraryImport(Lib)] private static partial void pw_stream_destroy(nint stream);

    [StructLayout(LayoutKind.Sequential)]
    struct PwBuffer { public SpaBuffer* Buffer; public nint User; public ulong Size, Requested; }
    [StructLayout(LayoutKind.Sequential)]
    struct SpaBuffer { public uint Metas, Count; public nint Meta; public Data* Data; }
    [StructLayout(LayoutKind.Sequential)]
    struct Data { public uint Type, Flags; public long Fd; public uint Offset, Max; public byte* Bytes; public Chunk* Chunk; }
    [StructLayout(LayoutKind.Sequential)]
    struct Chunk { public uint Offset, Size; public int Stride, Flags; }

    static PipeStream() => pw_init(0,0);
    readonly AudioRing ring;
    readonly bool capture;
    readonly Action<string> fail;
    GCHandle handle;
    nint loop, stream;
    nint* events;
    volatile bool started, closing;
    public PipeStream(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
    {
        this.capture = capture;
        this.ring = ring;
        this.fail = fail;
        try
        {
            loop = pw_thread_loop_new("ars-pipewire", 0);
            if (loop == 0) throw new IOException("PipeWire 线程初始化失败");
            handle = GCHandle.Alloc(this);
            events = (nint*)NativeMemory.AllocZeroed(12, (nuint)sizeof(nint));
            events[0] = 2;
            events[2] = (nint)(delegate* unmanaged[Cdecl]<nint, int, int, nint, void>)&Changed;
            events[8] = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&ProcessAudio;
            bool device = id == "virtual";
            string title = "AudioRelaySharp · " + peer;
            var props = pw_properties_new_string("media.type=Audio media.role=Music node.latency=240/48000 audio.channels=2");
            if (props == 0) throw new IOException("PipeWire 属性创建失败");
            void Set(string k, string v) => pw_properties_set(props, k, v);
            Set("media.category", capture ? "Capture" : "Playback");
            Set("media.class", device ? (capture ? "Audio/Sink" : "Audio/Source") :
                (capture ? "Stream/Input/Audio" : "Stream/Output/Audio"));
            Set("node.name", AudioNode.Name(peer, capture, device));
            Set("node.description", title);
            Set("media.name", title);
            if (device)
            {
                Set("node.virtual", "true");
                Set("priority.session", "1");
                Set("node.always-process", "true");
            }
            else
            {
                if (id == "monitor" || id.StartsWith("loop:")) Set("stream.capture.sink", "true");
                if (id.Contains(':')) Set("target.object", id[(id.IndexOf(':') + 1)..]);
            }
            stream = pw_stream_new_simple(pw_thread_loop_get_loop(loop), title, props, events, GCHandle.ToIntPtr(handle));
            if (stream == 0) throw new IOException("无法创建 PipeWire 流");
            // SPA_PARAM_EnumFormat, audio/raw, S16_LE, 48kHz, stereo FL FR.
            // Each property has a key, flags, SPA pod size/type, value and 8-byte alignment.
            int* format = stackalloc int[] {
                160, 15, 0x40003, 3, 1, 0, 4, 3, 1, 0, 2, 0, 4, 3, 1, 0,
                0x10001, 0, 4, 3, 259, 0, 0x10003, 0, 4, 4, Audio.Rate, 0,
                0x10004, 0, 4, 4, 2, 0, 0x10005, 0, 16, 13, 4, 3, 3, 4 };
            // Map buffers, RT process. Only regular application streams auto-connect.
            if (pw_stream_connect(stream, capture ? 0 : 1, uint.MaxValue, device ? 20u : 21u, &format, 1) < 0 ||
                pw_thread_loop_start(loop) < 0) throw new IOException("无法连接 PipeWire，请检查用户音频服务");
            started = true;
        }
        catch { Dispose(); throw; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void Changed(nint ptr, int previous, int current, nint reason)
    {
        var s = (PipeStream)GCHandle.FromIntPtr(ptr).Target!;
        if (!s.closing && (current == -1 || current == 0 && previous >= 2))
        {
            var message = Marshal.PtrToStringUTF8(reason) ?? "PipeWire 连接已关闭";
            ThreadPool.QueueUserWorkItem(_ => { if (!s.closing) s.fail(message); });
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void ProcessAudio(nint ptr)
    {
        var s = (PipeStream)GCHandle.FromIntPtr(ptr).Target!;
        var block = pw_stream_dequeue_buffer(s.stream);
        if (block == null) return;
        try
        {
            if (block->Buffer == null || block->Buffer->Count == 0) return;
            var d = block->Buffer->Data;
            if (d == null || d->Bytes == null || d->Chunk == null || d->Max < 4 || d->Max > 16777216) return;
            if (s.capture)
            {
                var offset = d->Chunk->Offset % d->Max;
                var bytes = Math.Min(d->Chunk->Size, d->Max - offset) & ~3u;
                s.ring.Write(new ReadOnlySpan<short>(d->Bytes + offset, (int)bytes / 2));
            }
            else
            {
                var frames = (int)Math.Min(block->Requested == 0 ? Audio.Frames : block->Requested, d->Max / 4);
                s.ring.ReadPlayback(new Span<short>(d->Bytes, frames * 2));
                d->Chunk->Offset = 0;
                d->Chunk->Size = (uint)frames * 4;
                d->Chunk->Stride = 4;
                d->Chunk->Flags = 0;
                block->Size = (uint)frames;
            }
        }
        finally { pw_stream_queue_buffer(s.stream, block); }
    }

    public void Dispose()
    {
        if (closing) return;
        closing = true;
        if (started) pw_thread_loop_stop(loop);
        if (stream != 0) pw_stream_destroy(stream);
        if (loop != 0) pw_thread_loop_destroy(loop);
        if (handle.IsAllocated) handle.Free();
        NativeMemory.Free(events);
    }
}
