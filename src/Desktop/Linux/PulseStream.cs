using System.Runtime.InteropServices;

namespace Relay;

// A worker owns the context and stream for their entire lifetime. The main loop
// can be interrupted even when a source is suspended and produces no samples.
internal sealed unsafe partial class PulseStream : IDisposable
{
    const string Lib = "libpulse.so.0";
    const StringMarshalling Utf8 = StringMarshalling.Utf8;

    [StructLayout(LayoutKind.Sequential)]
    struct SampleSpec { public int Format; public uint Rate; public byte Channels; }
    [StructLayout(LayoutKind.Sequential)]
    struct BufferAttr { public uint MaxLength, TargetLength, Prebuffer, MinRequest, FragmentSize; }

    [LibraryImport(Lib)] private static partial nint pa_mainloop_new();
    [LibraryImport(Lib)] private static partial nint pa_mainloop_get_api(nint loop);
    [LibraryImport(Lib)] private static partial int pa_mainloop_iterate(nint loop, int block, nint result);
    [LibraryImport(Lib)] private static partial void pa_mainloop_wakeup(nint loop);
    [LibraryImport(Lib)] private static partial void pa_mainloop_free(nint loop);
    [LibraryImport(Lib, StringMarshalling = Utf8)] private static partial nint pa_context_new(nint api, string name);
    [LibraryImport(Lib)] private static partial int pa_context_connect(nint context, nint server, uint flags, nint spawn);
    [LibraryImport(Lib)] private static partial int pa_context_get_state(nint context);
    [LibraryImport(Lib)] private static partial void pa_context_disconnect(nint context);
    [LibraryImport(Lib)] private static partial void pa_context_unref(nint context);
    [LibraryImport(Lib)] private static partial int pa_context_errno(nint context);
    [LibraryImport(Lib)] private static partial nint pa_strerror(int error);
    [LibraryImport(Lib, StringMarshalling = Utf8)] private static partial nint pa_stream_new(nint context, string name, SampleSpec* spec, nint map);
    [LibraryImport(Lib, StringMarshalling = Utf8)] private static partial int pa_stream_connect_playback(nint stream, string? device, BufferAttr* attr, uint flags, nint volume, nint sync);
    [LibraryImport(Lib, StringMarshalling = Utf8)] private static partial int pa_stream_connect_record(nint stream, string? device, BufferAttr* attr, uint flags);
    [LibraryImport(Lib)] private static partial int pa_stream_get_state(nint stream);
    [LibraryImport(Lib)] private static partial nuint pa_stream_writable_size(nint stream);
    [LibraryImport(Lib)] private static partial int pa_stream_write(nint stream, short* data, nuint bytes, nint free, long offset, int seek);
    [LibraryImport(Lib)] private static partial int pa_stream_peek(nint stream, short** data, nuint* bytes);
    [LibraryImport(Lib)] private static partial int pa_stream_drop(nint stream);
    [LibraryImport(Lib)] private static partial int pa_stream_disconnect(nint stream);
    [LibraryImport(Lib)] private static partial void pa_stream_unref(nint stream);

    readonly Thread worker;
    readonly object gate = new();
    readonly TaskCompletionSource<string?> connection = new(TaskCreationOptions.RunContinuationsAsynchronously);
    volatile bool stopped;
    nint loop, context, stream;

    internal PulseStream(bool capture, string? device, string peer, AudioRing ring, Action<string> fail)
    {
        worker = new Thread(() =>
        {
            try { Run(capture, device, peer, ring); }
            catch (Exception ex)
            {
                connection.TrySetResult(ex.Message);
                if (!stopped) ThreadPool.QueueUserWorkItem(_ => { if (!stopped) fail(ex.Message); });
            }
            finally
            {
                if (stream != 0) { pa_stream_disconnect(stream); pa_stream_unref(stream); }
                if (context != 0) { pa_context_disconnect(context); pa_context_unref(context); }
                lock (gate)
                {
                    if (loop != 0) pa_mainloop_free(loop);
                    loop = 0;
                }
            }
        }) { Name = "ARS PulseAudio", IsBackground = true };
        worker.Start();
    }

    internal void WaitForConnection()
    {
        string? error = connection.Task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        if (error != null) throw new IOException(error);
    }

    void Check(bool ok)
    {
        if (ok) return;
        var reason = context == 0 ? null : Marshal.PtrToStringUTF8(pa_strerror(pa_context_errno(context)));
        throw new IOException("PulseAudio · " + (reason ?? "initialization failed"));
    }

    void Run(bool capture, string? device, string peer, AudioRing ring)
    {
        lock (gate)
        {
            if (stopped) return;
            loop = pa_mainloop_new();
        }
        Check(loop != 0);
        context = pa_context_new(pa_mainloop_get_api(loop), "AudioRelaySharp");
        Check(context != 0 && pa_context_connect(context, 0, 0, 0) == 0);
        const int contextReady = 4, streamReady = 2;
        const uint adjustLatency = 0x2000;
        while (!stopped)
        {
            int state = pa_context_get_state(context);
            Check(state <= contextReady);
            if (state == contextReady)
            {
                if (stream == 0)
                {
                    var spec = new SampleSpec { Format = 3 /* PA_SAMPLE_S16LE */, Rate = Audio.Rate, Channels = Audio.Channels };
                    var attr = new BufferAttr { MaxLength = uint.MaxValue, TargetLength = Audio.Bytes * 3,
                        Prebuffer = uint.MaxValue, MinRequest = Audio.Bytes, FragmentSize = Audio.Bytes };
                    stream = pa_stream_new(context, "AudioRelaySharp · " + peer, &spec, 0);
                    Check(stream != 0);
                    Check((capture ? pa_stream_connect_record(stream, device, &attr, adjustLatency) :
                        pa_stream_connect_playback(stream, device, &attr, adjustLatency, 0, 0)) == 0);
                }
                int status = pa_stream_get_state(stream);
                Check(status <= streamReady);
                if (status == streamReady)
                {
                    if (!connection.Task.IsCompleted) connection.TrySetResult(null);
                    if (capture) Read(ring);
                    else Write(ring);
                }
            }
            if (!stopped) Check(pa_mainloop_iterate(loop, 1, 0) >= 0);
        }
    }

    void Read(AudioRing ring)
    {
        Span<short> silence = stackalloc short[Audio.Samples];
        silence.Clear();
        while (!stopped)
        {
            short* data = null;
            nuint bytes = 0;
            Check(pa_stream_peek(stream, &data, &bytes) == 0);
            if (bytes == 0) return;
            // A null pointer with a positive length represents a hole in the source.
            int count = checked((int)bytes) / sizeof(short);
            for (int n = 0; n < count; n += Audio.Samples)
            {
                int length = Math.Min(Audio.Samples, count - n);
                ring.Write(data == null ? silence[..length] : new ReadOnlySpan<short>(data + n, length));
            }
            Check(pa_stream_drop(stream) == 0);
        }
    }

    void Write(AudioRing ring)
    {
        nuint bytes = pa_stream_writable_size(stream);
        Check(bytes != nuint.MaxValue);
        short* samples = stackalloc short[Audio.Samples];
        while (!stopped && bytes > 0)
        {
            int n = (int)Math.Min(bytes, Audio.Bytes);
            ring.ReadPlayback(new Span<short>(samples, n / sizeof(short)));
            Check(pa_stream_write(stream, samples, (nuint)n, 0, 0, 0) == 0);
            bytes -= (nuint)n;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            stopped = true;
            if (loop != 0) pa_mainloop_wakeup(loop);
        }
        worker.Join();
    }
}
