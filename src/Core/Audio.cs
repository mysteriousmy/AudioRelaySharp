using System.Runtime.InteropServices;
using System.Diagnostics;
using Concentus;
using Concentus.Enums;

namespace Relay;

// One writer, one reader. Neither side waits for the other or overwrites in-flight samples.
public sealed class AudioRing
{
    internal delegate bool Forward(ReadOnlySpan<short> data);
    readonly Forward? forward;
    readonly short[] buffer;
    internal AudioRing(Forward fn) { buffer = []; forward = fn; }
    public AudioRing() { buffer = new short[32768]; }
    public volatile int Quantum, HardwareUnderruns, WriteSize;
    const int Mask = 32767;
    long read, written;
    public long Underruns, Overruns, Skips;
    public int Count => (int)Math.Clamp(Volatile.Read(ref written) - Volatile.Read(ref read), 0, buffer.Length);

    public bool Write(ReadOnlySpan<short> data)
    {
        if (forward != null) return forward(data);
        WriteSize = data.Length;
        var start = written;
        if (data.Length > buffer.Length - (start - Volatile.Read(ref read)))
        {
            Interlocked.Increment(ref Overruns);
            return false;
        }
        int offset = (int)start & Mask;
        int first = Math.Min(buffer.Length - offset, data.Length);
        data[..first].CopyTo(buffer.AsSpan(offset));
        data[first..].CopyTo(buffer);
        Volatile.Write(ref written, start + data.Length);
        return true;
    }

    // A fresh output buffer may contain a full device callback plus the
    // prefetch block and one decoded packet (including clock correction).
    public int ReadPlayback(Span<short> data) =>
        Read(data, Math.Max(Audio.Samples * 8, data.Length + Audio.Samples + Math.Max(Audio.Samples, WriteSize)));

    public int Read(Span<short> data, int limit = 16384)
    {
        Quantum = data.Length;
        var start = read;
        int available = (int)(Volatile.Read(ref written) - start);
        if (available > Math.Max(data.Length, limit))
        {
            int drop = (available - Math.Max(data.Length, limit / 2)) & ~1;
            start += drop;
            available -= drop;
            Interlocked.Increment(ref Skips);
        }
        int take = Math.Min(data.Length, available);
        int offset = (int)start & Mask;
        int first = Math.Min(buffer.Length - offset, take);
        buffer.AsSpan(offset, first).CopyTo(data);
        buffer.AsSpan(0, take - first).CopyTo(data[first..]);
        if (take < data.Length)
        {
            data[take..].Clear();
            Interlocked.Increment(ref Underruns);
        }
        Volatile.Write(ref read, start + take);
        return take;
    }
}

public sealed record Device(string Id, string Name, bool Capture);

public interface IAudioBackend
{
    IReadOnlyList<Device> Devices();
    // Capture feeds a ring. Playback consumes one. The handle owns all native resources.
    IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail);
}

public sealed class PacketCodec : IDisposable
{
    readonly NativeOpus? opus;
    readonly IOpusEncoder? encoder;
    readonly IOpusDecoder? decoder;
    readonly int frames;
    public bool UsesNativeOpus => opus != null;
    public string Backend => opus?.Version ?? (encoder != null || decoder != null ? "Concentus" : "PCM");

    public PacketCodec(EncodingMode mode, bool encode)
    {
        frames = mode.PacketSamples() / Audio.Channels;
        if (mode == EncodingMode.Pcm) return;
        int bitrate = mode.Kbps() * 1000;
        bool voice = mode == EncodingMode.Opus10;
        var application = voice ? OpusApplication.OPUS_APPLICATION_VOIP : OpusApplication.OPUS_APPLICATION_RESTRICTED_LOWDELAY;
        opus = NativeOpus.TryCreate(encode, bitrate, application);
        if (opus != null) return;
        if (encode)
        {
            encoder = OpusCodecFactory.CreateEncoder(Audio.Rate, Audio.Channels, application);
            encoder.Bitrate = bitrate;
            encoder.UseVBR = true;
            if (voice) encoder.SignalType = OpusSignal.OPUS_SIGNAL_VOICE;
            // Decode speech into the same two-channel device buffers as music.
            if (bitrate <= 32_000) encoder.ForceChannels = 1;
            encoder.Complexity = 5;
        }
        else decoder = OpusCodecFactory.CreateDecoder(Audio.Rate, Audio.Channels);
    }

    public int Encode(ReadOnlySpan<short> data, Span<byte> bytes)
    {
        if (data.Length < frames * Audio.Channels || bytes.IsEmpty) throw new ArgumentException("Incomplete audio frame");
        if (opus != null) return opus.Encode(data, bytes, frames);
        if (encoder != null) return encoder.Encode(data, frames, bytes, bytes.Length);
        MemoryMarshal.AsBytes(data).CopyTo(bytes);
        return Audio.Bytes;
    }

    public void Decode(ReadOnlySpan<byte> bytes, Span<short> data)
    {
        if (data.Length < frames * Audio.Channels) throw new ArgumentException("Incomplete audio frame", nameof(data));
        if (opus != null) opus.Decode(bytes, data, frames);
        else if (decoder != null)
        {
            if (decoder.Decode(bytes, data, frames, false) != frames) data.Clear();
        }
        else if (bytes.Length == Audio.Bytes) bytes.CopyTo(MemoryMarshal.AsBytes(data));
        else data.Clear();
    }
    public void Dispose() { opus?.Dispose(); encoder?.Dispose(); decoder?.Dispose(); }
}

public enum BufferConstraint { Requested, Adaptive, Device, Speech, Burst }

// A fixed, bounded reorder window. Network arrivals and the media clock use separate threads.
public sealed class Playout
{
    const int Slots = 64;
    readonly byte[] packets = new byte[Audio.Bytes * Slots];
    readonly int[] lengths = new int[Slots];
    readonly long[] indexes = new long[Slots];
    readonly object gate = new();
    bool waiting;
    long next = -1, last = -1, stable, lastArrival, lastIndex = -1;
    double jitter;
    public double JitterMs => Volatile.Read(ref jitter);
    public int PeakQueueMs { get; private set; }
    bool primed, started, openingBatch;
    readonly int period;
    int adaptive, previousSetting = -1;
    int burst = 1, recentBurst = 1, burstAge, precedingGap, observed, confirmations, sinceGroup, reserve;
    public Playout(EncodingMode mode = EncodingMode.Pcm)
    {
        period = mode.PacketMs();
        adaptive = Packets(15);
    }

    int Packets(int ms) => (ms + period - 1) / period;
    public long Missing, Late, Duplicates, Skipped, Received, Starvations;
    public int TargetMs { get; private set; }
    public BufferConstraint Constraint { get; private set; }
    public int QueuedMs { get { lock (gate) return next < 0 ? 0 : (int)Math.Max(0, last - next + 1) * period; } }

    public void Push(long seq, ReadOnlySpan<byte> packet) => PushAt(seq, packet, Stopwatch.GetTimestamp());

    // A capture callback can deliver several frames together, even on a
    // lossless LAN. Require a repeated long-gap / back-to-back packet pattern
    // before increasing the device floor. Ignore isolated scheduling stalls.
    void ObserveCadence(double interval)
    {
        // Keep the preceding window while measuring the next. Expiring a
        // single 10-packet peak must not flush a regular 8–9 packet stream.
        if (++burstAge * period >= 1000)
        {
            burst = recentBurst;
            recentBurst = 1;
            burstAge = 0;
            if (burst == 1) reserve = 0;
        }
        if (!started)
        {
            if (Received == 1) openingBatch = interval < period * 0.6;
            else if (openingBatch && interval >= period * 0.6)
            {
                // Only seed the first window if the following gap matches
                // the duration of the batch already in the queue.
                if (Received <= 24 && Math.Abs(Received * period - interval) <= Math.Max(period, interval / 3))
                    burst = Math.Max(burst, (int)Received);
                openingBatch = false;
            }
        }
        if (++sinceGroup > 4 * observed + 4) confirmations = 0;
        if (precedingGap > 1 && interval <= period * 0.6)
        {
            // Count packets between groups when the observed time gap
            // agrees. Millisecond scheduling jitter can skew the gap alone.
            int group = observed != 0 && sinceGroup <= 25 &&
                        Math.Abs(sinceGroup - precedingGap) <= Math.Max(1, precedingGap / 3)
                ? sinceGroup : precedingGap;
            if (Math.Abs(group - observed) > Math.Max(1, observed / 3)) confirmations = 0;
            if (++confirmations >= 3)
            {
                recentBurst = Math.Max(recentBurst, Math.Max(group, observed));
                burst = Math.Max(burst, recentBurst);
                confirmations = 3;
            }
            observed = group;
            sinceGroup = 0;
        }
        precedingGap = interval >= 1.65 * period && interval <= 125
            ? (int)Math.Round(interval / period) : 0;
    }

    internal void PushAt(long seq, ReadOnlySpan<byte> packet, long now)
    {
        if (seq < 0 || seq > long.MaxValue / 2 || packet.Length is 0 or > Audio.Bytes) return;
        lock (gate)
        {
            if (seq > lastIndex)
            {
                if (lastIndex >= 0 && seq - lastIndex < Slots)
                {
                    var interval = Stopwatch.GetElapsedTime(lastArrival,now).TotalMilliseconds;
                    var delta = interval - (seq - lastIndex) * period;
                    jitter += (Math.Min(1000,Math.Abs(delta)) - jitter) / 16;
                    if (seq == lastIndex + 1) ObserveCadence(interval);
                    else { precedingGap = 0; openingBatch = false; }
                }
                lastIndex = seq;
                lastArrival = now;
            }
            if (next < 0) next = seq;
            if (seq < next)
            {
                if (!started && last - seq < Slots) next = seq;
                else { Late++; return; }
            }
            int slot = (int)seq & (Slots - 1);
            if (lengths[slot] != 0 && indexes[slot] == seq) { Duplicates++; return; }
            if (seq - next >= Slots)
            {
                Skipped += seq - next;
                next = seq;
                primed = false;
                Array.Clear(lengths);
            }
            packet.CopyTo(packets.AsSpan(slot * Audio.Bytes));
            lengths[slot] = packet.Length;
            indexes[slot] = seq;
            last = Math.Max(last, seq);
            PeakQueueMs = Math.Max(PeakQueueMs,(int)(last - next + 1) * period);
            Received++;
            if (waiting) Monitor.Pulse(gate);
        }
    }

    // Only the media worker waits here, never a hardware callback. Check the
    // counter under the same lock as Push so a packet arriving between Pop and
    // Wait cannot leave the decoder asleep until the next polling interval.
    internal void WaitForArrival(long previouslyReceived, int timeoutMs)
    {
        lock (gate)
        {
            if (Received != previouslyReceived) return;
            waiting = true;
            try { Monitor.Wait(gate, timeoutMs); }
            finally { waiting = false; }
        }
    }

    // A render callback has already supplied zeroes. Re-prime once, without advancing
    // the network sequence: an idle WASAPI source may not have sent another packet yet.
    public void Starved()
    {
        lock (gate)
        {
            if (!primed) return;
            Starvations++;
            if (burst > 1) reserve = Math.Min(reserve + 1, 2);
            stable = 0;
            primed = false;
            adaptive = Math.Min(Packets(80), adaptive + 1);
        }
    }

    // -1 means waiting for pre-roll; 0 requests codec loss concealment.
    public int Pop(Span<byte> destination, int bufferMs, bool due = true, bool waitForPacket = false, int devicePackets = 1)
    {
        lock (gate)
        {
            int target = bufferMs == 0 ? adaptive : Packets(Math.Clamp(bufferMs, 1, PlaybackBuffer.Maximum));
            var constraint = bufferMs == 0 ? BufferConstraint.Adaptive : BufferConstraint.Requested;
            // Hardware may deliver 4096 frames (~17 packets) in a single callback.
            // Budget for a complete callback and tolerate one burst in either phase.
            devicePackets = Math.Clamp(devicePackets, 1, 24);
            int tolerance = Math.Max(burst, devicePackets);
            int deviceFloor = devicePackets + (devicePackets > 1 ? 1 : 0);
            if (deviceFloor > target) { target = deviceFloor; constraint = BufferConstraint.Device; }
            // A single 20 ms speech packet is exhausted before the next can
            // arrive on a jittery capture clock. Keep one packet in reserve.
            if (period > Audio.PeriodMs && target < 2) { target = 2; constraint = BufferConstraint.Speech; }
            if (burst > 1 && burst + 1 + reserve > target)
            {
                target = burst + 1 + reserve;
                constraint = BufferConstraint.Burst;
            }
            bool trim = false;
            if (previousSetting >= 0 && bufferMs != previousSetting)
            {
                if (TargetMs < target * period) primed = false;
                else trim = true;
            }
            previousSetting = bufferMs;
            TargetMs = target * period;
            Constraint = constraint;
            if (next < 0) return -1;
            long ahead = last - next + 1;
            if (!primed && ahead < target) return -1;
            // A first batch can fill the whole queue with no headroom
            // for the next capture callback. Bound the initial wait so an
            // isolated system sound still plays if the source goes idle.
            if (waitForPacket && !started && openingBatch && period == Audio.PeriodMs &&
                ahead is >= 2 and <= 24 && Stopwatch.GetElapsedTime(lastArrival).TotalMilliseconds < (ahead + 2) * period)
                return -1;
            if (ahead <= 0 && waitForPacket) return -1;
            // A burst may be larger than the normal backlog limit. Protect
            // the current batch during detection, without changing the
            // requested playout target on a single scheduling pause.
            if (waitForPacket && !started && openingBatch && ahead <= 24)
                tolerance = Math.Max(tolerance, (int)ahead);
            if (confirmations > 0 && sinceGroup <= observed + 1)
                tolerance = Math.Max(tolerance, observed);
            if (ahead > target + (trim ? 0 : Math.Max(Packets(25), tolerance + 2)))
            {
                Skipped += ahead - target;
                next = last - target + 1;
            }
            primed = started = true;
            int i = (int)next & (Slots - 1);
            int n = indexes[i] == next ? lengths[i] : 0;
            // A speculative read while the output already has a full device quantum
            // must not turn a packet that is still in flight into an audible gap.
            if (n == 0 && !due) return -1;
            if (n > 0)
            {
                packets.AsSpan(i * Audio.Bytes, n).CopyTo(destination);
                lengths[i] = 0;
                if (++stable * period >= 10000)
                {
                    stable = 0;
                    if (adaptive > Packets(10)) adaptive--;
                    if (reserve > 0) reserve--;
                }
            }
            else
            {
                Missing++;
                stable = 0;
                if (ahead <= 0)
                {
                    adaptive = Math.Min(Packets(80), adaptive + 1);
                    primed = false;
                }
            }
            next++;
            return n;
        }
    }
}

// Correct small independent clock errors with continuous fractional stereo interpolation.
public sealed class DriftCorrector
{
    double phase, average;
    short previousL, previousR;
    public double Ppm { get; private set; }
    public int Process(ReadOnlySpan<short> input, Span<short> output, double excessFrames)
    {
        average += (excessFrames - average) * 0.015;
        Ppm = Math.Clamp(average * 4, -3000, 3000);
        double step = 1 + Ppm / 1_000_000;
        int count = 0;
        for (; phase < input.Length / 2; phase += step)
        {
            int i = (int)phase;
            double f = phase - i;
            int l = i == 0 ? previousL : input[2 * i - 2];
            int r = i == 0 ? previousR : input[2 * i - 1];
            output[count++] = (short)(l + f * (input[2 * i] - l));
            output[count++] = (short)(r + f * (input[2 * i + 1] - r));
        }
        phase -= input.Length / 2;
        previousL = input[^2];
        previousR = input[^1];
        return count;
    }
}
