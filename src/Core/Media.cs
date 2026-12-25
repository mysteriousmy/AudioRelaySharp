using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Relay;

// Key material comes from the authenticated TLS control channel. New keys for each direction
// and connection; never reset a counter with a live key. Header is authenticated as AAD.
public sealed class DatagramCipher(byte[] key, long session) : IDisposable
{
    const int Header = 16, Tag = 16;
    public const int Max = Audio.Bytes + Header + Tag;
    readonly AesGcm cipher = new(key, Tag);
    long sequence, highest = -1;
    ulong seen;

    public int Seal(ReadOnlySpan<byte> payload, Span<byte> target)
    {
        BinaryPrimitives.WriteInt64LittleEndian(target, session);
        BinaryPrimitives.WriteInt64LittleEndian(target[8..], checked(sequence++));
        cipher.Encrypt(target[4..16], payload, target.Slice(Header, payload.Length),
            target.Slice(Header + payload.Length, Tag), target[..Header]);
        return Header + payload.Length + Tag;
    }

    public long Open(ReadOnlySpan<byte> wire, Span<byte> output)
    {
        if (wire.Length is <= Header + Tag or > Max || BinaryPrimitives.ReadInt64LittleEndian(wire) != session) return -1;
        long seq = BinaryPrimitives.ReadInt64LittleEndian(wire[8..]);
        if (seq < 0 || seq > long.MaxValue / 2 || seq <= highest - 64 ||
            (seq <= highest && (seen & (1UL << (int)(highest - seq))) != 0)) return -1;
        try
        {
            cipher.Decrypt(wire[4..16], wire[Header..^Tag], wire[^Tag..],
                output[..(wire.Length - Header - Tag)], wire[..Header]);
        }
        catch (CryptographicException) { return -1; }
        if (seq > highest)
        {
            seen = seq - highest >= 64 ? 0 : seen << (int)(seq - highest);
            highest = seq;
        }
        seen |= 1UL << (int)(highest - seq);
        return seq;
    }
    public void Dispose() => cipher.Dispose();
}

public record Route(string Source, string Sink, EncodingMode Codec, int BufferMs)
{
    public bool CustomBuffer { get; init; }
    public bool Send => Source != "off";
    public bool Receive => Sink != "off";
}

internal sealed class ChannelMix
{
    public volatile int Volume = 100, SendVolume = 100, PeerGain = 100;
    public volatile bool Mute, MuteInput;
}

public sealed class Meter(EncodingMode mode = EncodingMode.Pcm)
{
    // A pending link needs mixer state but has no negotiated direction yet.
    // Prepare the active buffers before publishing a session to the network or
    // opening a device. Standalone meters can still be used by individual transports.
    AudioRing? capture, playback;
    Playout? queue;
    public Meter(Route route) : this(route.Codec)
    {
        if (route.Send) capture = new AudioRing();
        if (route.Receive)
        {
            playback = new AudioRing();
            queue = new Playout(route.Codec);
        }
    }

    internal ChannelMix Mix { get; init; } = new();
    public int Volume { get => Mix.Volume; set => Mix.Volume = value; }
    public int SendVolume { get => Mix.SendVolume; set => Mix.SendVolume = value; }
    public int PeerGain { get => Mix.PeerGain; set => Mix.PeerGain = value; }
    public bool Mute { get => Mix.Mute; set => Mix.Mute = value; }
    public bool MuteInput { get => Mix.MuteInput; set => Mix.MuteInput = value; }
    public volatile float Input, Output;
    public volatile int Rtt, Bitrate, BufferMs;
    public volatile string Transport = "", CodecBackend = "";
    public volatile bool Paused;
    // Remote adjustments are per stream and can only attenuate local playback.
    public volatile int RemoteGain = 100;
    public long Sent, Received, LastAudio, Errors;
    public Playout Queue => Volatile.Read(ref queue) ?? LazyInitializer.EnsureInitialized(ref queue, () => new Playout(mode));
    public AudioRing Capture => LazyInitializer.EnsureInitialized(ref capture, static () => new AudioRing());
    public AudioRing Playback => LazyInitializer.EnsureInitialized(ref playback, static () => new AudioRing());
    public long DeviceSkips => (capture?.Skips ?? 0) + (playback?.Skips ?? 0);
    public readonly DriftCorrector Drift = new();
    public long Started { get; } = Environment.TickCount64;
    public bool HasAudio => LastAudio != 0 && Environment.TickCount64 - LastAudio < 1500;
}

public delegate void SendAudio(ReadOnlySpan<byte> packet);

// The device callbacks only move samples. One worker per route handles all codec work,
// independent of the UI and the network receive loop.
public sealed class MediaPump : IDisposable
{
    readonly Meter meter;
    readonly Route route;
    readonly Action<string> fail;
    readonly SendAudio send;
    readonly Thread worker;
    readonly IDisposable? capture, playback;
    volatile bool stopping;
    public MediaPump(IAudioBackend backend, Route route, string peer, Meter meter, SendAudio send, Action<string> fail)
    {
        this.route = route;
        this.meter = meter;
        this.send = send;
        this.fail = fail;
        meter.BufferMs = route.BufferMs;
        try
        {
            if (route.Send) capture = backend.Open(true, route.Source, peer, meter.Capture, fail);
            if (route.Receive) playback = backend.Open(false, route.Sink, peer, meter.Playback, fail);
            string name = route.Send ? (route.Receive ? "ARS media duplex" : "ARS media Tx") : "ARS media Rx";
            worker = new Thread(Run) { Name = name, IsBackground = true };
            worker.Start();
        }
        catch { playback?.Dispose(); capture?.Dispose(); throw; }
    }

    // The device consumes a callback at a time, while the network queue counts
    // whole packets. Correcting toward zero decoded samples at 5 ms causes the
    // two clocks to underrun periodically even on loopback. Allow one callback
    // plus up to two 1 ms scheduling intervals, capped at one packet. At
    // 10 ms leave one callback plus one scheduling interval for the decoder.
    internal static int RenderMarginFrames(int targetMs, int callbackSamples)
    {
        int frames = Math.Min(Audio.Frames, callbackSamples / Audio.Channels);
        if (frames <= 0) return 0;
        return targetMs switch
        {
            Audio.PeriodMs => Math.Min(Audio.Frames, frames + 2 * (Audio.Rate / 1000)),
            PlaybackBuffer.LowLatencyMs => Math.Min(Audio.Frames, frames + Audio.Rate / 1000),
            _ => 0
        };
    }

    // Only an idle, receive-only stream may use this delay. Keep a full
    // device block plus 2 ms of scheduling headroom and recheck within 5 ms.
    internal static int PlaybackWaitMs(int ready, int quantum)
    {
        int spareMs = (ready - quantum) / (Audio.Channels * (Audio.Rate / 1000));
        return Math.Clamp(spareMs - 2, 1, Audio.PeriodMs);
    }

    void Run()
    {
        try
        {
            using var enc = route.Send ? new PacketCodec(route.Codec, true) : null;
            using var dec = route.Receive ? new PacketCodec(route.Codec, false) : null;
            meter.CodecBackend = enc?.Backend ?? dec?.Backend ?? "";
            var input = route.Send ? meter.Capture : null;
            var output = route.Receive ? meter.Playback : null;
            var queue = route.Receive ? meter.Queue : null;
            int packetMs = route.Codec.PacketMs();
            int packetSamples = route.Codec.PacketSamples();
            Span<short> samples = stackalloc short[packetSamples];
            // 3000 ppm correction can add up to three stereo frames at 20 ms.
            Span<short> adjusted = stackalloc short[packetSamples + 8 + Audio.Samples];
            Span<byte> packet = stackalloc byte[Audio.Bytes];
            long window = Environment.TickCount64;
            long underruns = 0;
            bool firstOutput = true;
            int bytes = 0;
            while (!stopping)
            {
                bool busy = false;
                long received = queue == null ? 0 : Volatile.Read(ref queue.Received);
                if (enc != null && input != null && input.Count >= packetSamples)
                {
                    input.Read(samples, Math.Max(Audio.Samples * 10, input.WriteSize + packetSamples * 2));
                    Audio.Gain(samples, meter.MuteInput || meter.Paused ? 0 : meter.SendVolume);
                    meter.Input = Math.Max(Audio.Peak(samples), meter.Input * 0.94f);
                    int n = enc.Encode(samples, packet);
                    if (n > 0)
                    {
                        send(packet[..n]);
                        bytes += n;
                        meter.Sent++;
                        meter.LastAudio = Environment.TickCount64;
                    }
                    busy = true;
                }
                int callbackSamples = output?.Quantum ?? 0;
                int quantum = Math.Clamp(callbackSamples, Audio.Samples, Audio.Samples * 24);
                int ready = output?.Count ?? 0;
                // Decode ahead by one device block. Two 20 ms Opus packets plus
                // drift correction would overflow the playback freshness limit.
                if (dec != null && output != null && queue != null && ready < quantum + Audio.Samples)
                {
                    long current = Volatile.Read(ref output.Underruns);
                    if (current != underruns) queue.Starved();
                    underruns = current;
                    int n = queue.Pop(packet, meter.BufferMs, ready < quantum,
                        waitForPacket:true, devicePackets:(quantum + packetSamples - 1) / packetSamples);
                    if (n >= 0)
                    {
                        try { dec.Decode(packet[..n], samples); }
                        catch (Exception ex) when (ex is ArgumentException or Concentus.OpusException)
                        { samples.Clear(); meter.Errors++; }
                        Audio.Gain(samples, meter.Mute || meter.Paused ? 0 : meter.Volume * meter.RemoteGain / 100);
                        meter.Output = Math.Max(Audio.Peak(samples), meter.Output * 0.94f);
                        int target = queue.TargetMs;
                        int margin = RenderMarginFrames(target, callbackSamples);
                        int lead = firstOutput && target == Audio.PeriodMs ? margin * Audio.Channels : 0;
                        firstOutput = false;
                        adjusted[..lead].Clear();
                        double delta = (queue.QueuedMs + packetMs - target) * (Audio.Rate / 1000)
                                     + (ready + lead) / Audio.Channels - margin;
                        int count = meter.Drift.Process(samples, adjusted[lead..], delta);
                        output.Write(adjusted[..(lead + count)]);
                        bytes += n;
                        busy = true;
                    }
                }
                long now = Environment.TickCount64;
                if (now - window >= 1000)
                {
                    meter.Bitrate = (int)(bytes * 8L / (now - window));
                    bytes = 0;
                    window = now;
                    if (!meter.HasAudio) meter.Input = meter.Output = 0;
                }
                if (!busy)
                {
                    // A duplex worker still has to service capture every millisecond.
                    if (queue != null && ready < quantum + Audio.Samples)
                        queue.WaitForArrival(received, enc == null && ready < quantum ? packetMs : 1);
                    else if (enc == null && queue != null)
                        Thread.Sleep(PlaybackWaitMs(ready, quantum));
                    else Thread.Sleep(1);
                }
            }
        }
        catch (Exception ex) { if (!stopping) fail(ex.Message); }
    }

    public void Dispose()
    {
        stopping = true;
        worker.Join();
        try { capture?.Dispose(); }
        finally { playback?.Dispose(); }
    }
}

