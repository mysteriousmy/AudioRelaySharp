using System.Runtime.InteropServices;
using static Relay.AudioHardware;
using static Relay.AudioUnit;

namespace Relay;

internal sealed class CoreAudioBackend : IAudioBackend
{
    public IReadOnlyList<Device> Devices() =>
    [
        new("monitor", "系统播放声音", true), new("mic", "默认麦克风", true),
        new("default", "默认扬声器", false), .. Endpoints().Select(x => x.Device)
    ];

    public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail) =>
        new Stream(capture, id, ring, fail);

    sealed unsafe class Stream : IDisposable
    {
        readonly Lock gate = new();
        readonly AudioRing ring;
        readonly Action<string> fail;
        readonly bool capture, followDefault;
        readonly uint device, channels, maxFrames;
        readonly Format hardware;
        readonly float[] input = [];
        readonly short[] output = [];
        readonly DevicePcm? converter;
        readonly Timer? watchdog;
        readonly ProcessTap? tap;
        GCHandle context;
        nint unit;
        bool initialized, started, failed;
        int error, callbacks, previous, stalled;

        Format DeviceFormat() => capture ? Get<Format>(unit, StreamFormat, Input, 1) :
            Get<Format>(unit, StreamFormat, Output, 0);

        internal Stream(bool capture, string id, AudioRing ring, Action<string> fail)
        {
            this.capture = capture;
            this.ring = ring;
            this.fail = fail;
            followDefault = id == (capture ? "mic" : "default");
            try
            {
                bool monitor = capture && id == "monitor";
                if (!monitor) device = Resolve(capture, id);
                if (capture && !monitor) MacPermissions.RequireInput();
                unit = Create();
                if (capture)
                {
                    Set(unit, EnableIo, Input, 1, 1u);
                    Set(unit, EnableIo, Output, 0, 0u);
                }
                if (monitor)
                {
                    tap = new ProcessTap();
                    device = tap.Device;
                }
                Set(unit, CurrentDevice, Global, 0, device);
                hardware = DeviceFormat();
                if (hardware.Channels == 0 || !double.IsFinite(hardware.Rate) || hardware.Rate is < 8000 or > 384000)
                    throw new IOException("Core Audio · unsupported device format");
                channels = Math.Min(2u, hardware.Channels);
                // Input rate must match the HAL. The output unit supports rate conversion on its input scope.
                var format = Format.Pcm(capture ? hardware.Rate : Audio.Rate, channels);
                Set(unit, StreamFormat, capture ? Output : Input, capture ? 1u : 0u, format);
                context = GCHandle.Alloc(this);
                Callback callback = new() { Function = &Render, Context = GCHandle.ToIntPtr(context) };
                Set(unit, capture ? InputCallback : RenderCallback, capture ? Global : Input, 0, callback);
                Check(AudioUnitInitialize(unit), "initialize AUHAL");
                initialized = true;
                maxFrames = Math.Max(4096u, Get<uint>(unit, MaxFrames, Global, 0));
                if (maxFrames > 16384) throw new IOException("Core Audio · invalid frame limit");
                if (capture)
                {
                    input = new float[maxFrames * channels];
                    converter = new DevicePcm((int)Math.Round(hardware.Rate), (int)channels);
                }
                else output = new short[maxFrames * 2];

                int result = AudioOutputUnitStart(unit);
                if (capture && result == -10847) // kAudioUnitErr_Unauthorized
                    throw new IOException(monitor ? MacPermissions.TapDenied : MacPermissions.Denied);
                Check(result, monitor ? "start system audio capture" : "start AUHAL");
                started = true;
                watchdog = new Timer(Poll, null, 1000, 1000);
            }
            catch { Dispose(); throw; }
        }

        [UnmanagedCallersOnly]
        static int Render(nint context, uint* flags, nint time, uint bus, uint frames, BufferList* buffers)
        {
            var stream = (Stream)GCHandle.FromIntPtr(context).Target!;
            int result;
            try { result = stream.Transfer(time, frames, buffers); }
            catch { result = -50; } // Never unwind a managed exception through the HAL.
            if (result != 0) Volatile.Write(ref stream.error, result);
            else Interlocked.Increment(ref stream.callbacks);
            return result;
        }

        int Transfer(nint timestamp, uint frames, BufferList* buffers)
        {
            if (frames == 0) return 0;
            if (frames > maxFrames) return -10874; // kAudioUnitErr_TooManyFramesToProcess
            int count = (int)(frames * channels);
            uint bytes = (uint)count * sizeof(float);
            if (capture)
            {
                fixed (float* data = input)
                {
                    BufferList list = new() { Count = 1, Channels = channels, Bytes = bytes, Data = data };
                    uint flags = 0;
                    int status = AudioUnitRender(unit, &flags, timestamp, 1, frames, &list);
                    if (status != 0) return status;
                    if ((flags & (1u << 4)) != 0) // kAudioUnitRenderAction_OutputIsSilence
                    {
                        // A unit may mark silence without replacing the previous callback's samples.
                        input.AsSpan(0, count).Clear();
                        converter!.Capture(input.AsSpan(0, count), ring);
                        return 0;
                    }
                    if (list.Count != 1 || list.Data == null || list.Channels != channels || list.Bytes < bytes) return -50;
                    converter!.Capture(new ReadOnlySpan<float>(list.Data, count), ring);
                }
            }
            else
            {
                if (buffers == null || buffers->Count != 1 || buffers->Data == null ||
                    buffers->Channels != channels || buffers->Bytes < bytes) return -50;
                DevicePcm.Play(new Span<float>(buffers->Data, count), (int)channels, output, ring);
                buffers->Bytes = bytes;
            }
            return 0;
        }

        // No device queries, allocations, locks or calls to user code on the audio thread.
        void Poll(object? state)
        {
            string message;
            lock (gate)
            {
                if (unit == 0 || failed) return;
                try
                {
                    Check(Volatile.Read(ref error), "audio callback");
                    int current = Volatile.Read(ref callbacks);
                    stalled = current == previous ? stalled + 1 : 0;
                    previous = current;
                    var format = DeviceFormat();
                    // Some taps produce no callbacks while every other process is silent.
                    // Silence alone is neither a device failure nor a reliable TCC denial signal.
                    if ((tap == null && stalled >= 5) || !IsAlive(device)) message = "音频设备已断开";
                    else if (format.Rate != hardware.Rate || format.Channels != hardware.Channels ||
                        (followDefault && device != Default(capture))) message = "音频设备已更改，请重新连接";
                    else return;
                }
                catch (Exception ex) { message = ex.Message; }
                failed = true;
            }
            fail(message);
        }

        public void Dispose()
        {
            lock (gate)
            {
                watchdog?.Dispose();
                if (unit != 0)
                {
                    if (started) AudioOutputUnitStop(unit);
                    if (initialized) AudioUnitUninitialize(unit);
                    // Keep the context rooted until HAL can no longer call the function pointer.
                    int disposed = AudioComponentInstanceDispose(unit);
                    if (context.IsAllocated && disposed == 0) context.Free();
                    unit = 0;
                }
                tap?.Dispose();
            }
        }
    }
}
