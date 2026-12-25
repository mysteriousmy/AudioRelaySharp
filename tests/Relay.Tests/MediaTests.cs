using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Security.Cryptography;
using Relay;

namespace RelayTests;

[TestClass]
public class MediaTests
{
    [TestMethod]
    public void PendingLinksHaveNoAudioBuffersAndActiveDirectionsArePreallocated()
    {
        var send = new Route("mic", "off", EncodingMode.Opus128, 10);
        var receive = new Route("off", "speaker", EncodingMode.Opus10, 10);
        _ = new Link("warmup", "warmup", false);
        _ = new Meter(send);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var pending = new Link("id", "pending", false);
        pending.Stats.Volume = 37;
        long connected = GC.GetAllocatedBytesForCurrentThread();
        var tx = new Meter(send) { Mix = pending.Stats.Mix };
        long sent = GC.GetAllocatedBytesForCurrentThread();
        var rx = new Meter(receive);
        long prepared = GC.GetAllocatedBytesForCurrentThread();
        _ = tx.Capture.Count + rx.Playback.Count + rx.Queue.QueuedMs + tx.DeviceSkips + rx.DeviceSkips;
        long used = GC.GetAllocatedBytesForCurrentThread();
        // Allow ample overhead but catch an extra 64 KiB ring or reorder window.
        Assert.IsLessThan(8192L, connected - before);
        Assert.IsLessThan(80 * 1024L, sent - connected);
        Assert.IsLessThan(144 * 1024L, prepared - sent);
        Assert.IsLessThan(8192L, used - prepared);
        Assert.AreEqual(37, tx.Volume);
        rx.Queue.Pop(new byte[Audio.Bytes], receive.BufferMs);
        Assert.AreEqual(40, rx.Queue.TargetMs);
        Assert.AreEqual(BufferConstraint.Speech, rx.Queue.Constraint);
    }

    [TestMethod]
    public void BufferDetailsFollowTheCurrentLimiterWhenCallbackSizeChanges()
    {
        var queue = new Playout(EncodingMode.Opus128);
        Span<byte> packet = stackalloc byte[Audio.Bytes];
        queue.Pop(packet, 10, devicePackets: 18);
        Assert.AreEqual(95, queue.TargetMs);
        Assert.AreEqual(BufferConstraint.Device, queue.Constraint);
        queue.Pop(packet, 10, devicePackets: 1);
        Assert.AreEqual(10, queue.TargetMs);
        Assert.AreEqual(BufferConstraint.Requested, queue.Constraint);
        queue.Pop(packet, 0, devicePackets: 1);
        Assert.AreEqual(BufferConstraint.Adaptive, queue.Constraint);
    }

    [TestMethod]
    public void ReceiverWaitReservesADeviceBlockAndSchedulingTime()
    {
        const int ms = Audio.Rate / 1000 * Audio.Channels;
        foreach (int quantum in new[] { Audio.Samples, 1024 * Audio.Channels, 4096 * Audio.Channels })
        {
            Assert.AreEqual(1, MediaPump.PlaybackWaitMs(quantum, quantum));
            Assert.AreEqual(3, MediaPump.PlaybackWaitMs(quantum + 5 * ms, quantum));
            Assert.AreEqual(4, MediaPump.PlaybackWaitMs(quantum + 7 * ms - 1, quantum));
            Assert.AreEqual(5, MediaPump.PlaybackWaitMs(quantum + 20 * ms, quantum));
        }
    }

    [TestMethod]
    [DataRow(EncodingMode.Opus10)]
    [DataRow(EncodingMode.Opus128)]
    [DataRow(EncodingMode.Opus450)]
    public void OpusRejectsTruncatedSampleBuffersBeforeCallingTheCodec(EncodingMode mode)
    {
        using var encoder = new PacketCodec(mode, true);
        using var decoder = new PacketCodec(mode, false);
        var partial = new short[mode.PacketSamples() - 1];
        var packet = new byte[Audio.Bytes];
        Assert.Throws<ArgumentException>(() => encoder.Encode(partial, packet));
        Assert.Throws<ArgumentException>(() => encoder.Encode(new short[mode.PacketSamples()], []));
        Assert.Throws<ArgumentException>(() => decoder.Decode(packet, partial));
    }

    [TestMethod]
    public void AudioRingWrapsAndPadsWithoutOverwritingUnreadFrames()
    {
        var q = new AudioRing();
        var input = Enumerable.Range(0, 18000).Select(x => (short)x).ToArray();
        Assert.IsTrue(q.Write(input));
        Assert.IsFalse(q.Write(input));
        short[] block = new short[16000];
        Assert.AreEqual(16000, q.Read(block, 32768));
        CollectionAssert.AreEqual(input[..16000], block);
        Assert.IsTrue(q.Write(input));
        short[] rest = new short[21000];
        Array.Fill(rest, (short)1);
        Assert.AreEqual(20000, q.Read(rest, 32768));
        CollectionAssert.AreEqual(input[16000..].Concat(input).Concat(new short[1000]).ToArray(), rest);
        Assert.AreEqual(1L, q.Overruns);
        Assert.AreEqual(1L, q.Underruns);
    }

    [TestMethod]
    public void AndroidWaitsOnlyWhenThePlaybackHeadLeavesRoomForAnotherWrite()
    {
        const int capacity = 3264, frames = 1088;
        Assert.AreEqual(0, PlaybackClock.ExtraWaitMs(1088, 0, capacity, frames));
        Assert.AreEqual(0, PlaybackClock.ExtraWaitMs(1183, 0, capacity, frames));
        Assert.AreEqual(20, PlaybackClock.ExtraWaitMs(3264, 0, capacity, frames));
        Assert.AreEqual(20, PlaybackClock.ExtraWaitMs(500, unchecked(500u - 2176u), capacity, frames));
        Assert.AreEqual(0, PlaybackClock.ExtraWaitMs(500, 501, capacity, frames));
        Assert.AreEqual(0, PlaybackClock.ExtraWaitMs(100000, 0, capacity, frames));
    }

    [TestMethod]
    public void GainSaturatesAndMutes()
    {
        short[] data = [short.MinValue, short.MaxValue, -40, 100];
        Audio.Gain(data, 200);
        CollectionAssert.AreEqual(new short[] { -32768, 32767, -80, 200 }, data);
        Audio.Gain(data, 0);
        Assert.AreEqual(0f, Audio.Peak(data));
    }

    [TestMethod]
    public void PlayoutReordersConcealsAndBoundsLatency()
    {
        var q = new Playout();
        Span<byte> read = stackalloc byte[Audio.Bytes];
        q.Push(1, [1]); q.Push(0, [9]); q.Push(1, [1]);
        Assert.AreEqual(-1, q.Pop(read, 15));
        q.Push(3, [3]);
        Assert.AreEqual(1, q.Pop(read, 15));
        Assert.AreEqual(9, (int)read[0]);
        Assert.AreEqual(1, q.Pop(read, 15));
        Assert.AreEqual(1, (int)read[0]);
        Assert.AreEqual(0, q.Pop(read, 15));
        Assert.AreEqual(1L, q.Missing);
        Assert.AreEqual(1L, q.Duplicates);
        q.Push(2, [2]);
        Assert.AreEqual(1L, q.Late);
        for (int i = 4; i < 48; i++) q.Push(i, [(byte)i]);
        Assert.AreEqual(1, q.Pop(read, 15));
        Assert.AreEqual(45, (int)read[0]);
        Assert.AreEqual(10, q.QueuedMs);
        q.Push(200, [123]);
        Assert.AreEqual(-1, q.Pop(read, 15));
        Assert.IsGreaterThan(100L, q.Skipped);
    }

    [TestMethod]
    public void DecoderPrefetchWaitsForOutOfOrderDataWithoutReportingFalseLoss()
    {
        var q = new Playout();
        var data = new byte[1];
        q.Push(0, [10]); q.Push(2, [12]);
        Assert.AreEqual(1, q.Pop(data, 0));
        Assert.AreEqual(-1, q.Pop(data, 0, due:false));
        q.Push(1, [11]);
        Assert.AreEqual(1, q.Pop(data, 0, due:false));
        Assert.AreEqual((byte)11, data[0]);
        Assert.AreEqual(1, q.Pop(data, 0));
        Assert.AreEqual(-1, q.Pop(data, 0, due:false));
        Assert.AreEqual(-1, q.Pop(data, 0, waitForPacket:true));
        q.Push(4, [14]);
        Assert.AreEqual(0, q.Pop(data, 0, waitForPacket:true));
        Assert.AreEqual(1, q.Pop(data, 0, waitForPacket:true));
        Assert.AreEqual((byte)14, data[0]);
        Assert.AreEqual(1L, q.Missing);
        Assert.AreEqual(0L, q.Late);
        Assert.AreEqual(15, q.TargetMs);
    }

    [TestMethod]
    public void ChangingBufferReprimesAndTrimsWithoutWaitingForClockDrift()
    {
        var q = new Playout();
        byte[] data = [0];
        for (int i=0; i<4; i++) q.Push(i,[(byte)i]);
        Assert.AreEqual(1,q.Pop(data,10));
        Assert.AreEqual(-1,q.Pop(data,30));
        q.Push(0,[10]);
        Assert.AreEqual(1L,q.Late);
        for (int i=4; i<7; i++) q.Push(i,[(byte)i]);
        Assert.AreEqual(1,q.Pop(data,30));
        Assert.AreEqual((byte)1,data[0]);
        Assert.AreEqual(1,q.Pop(data,10));
        Assert.AreEqual((byte)5,data[0]);
        Assert.AreEqual(3L,q.Skipped);
    }

    [TestMethod]
    public void RepeatedCaptureBatchesRaiseTheDeviceFloorOnlyWhilePresent()
    {
        foreach (int batch in new[] { 2, 4, 17 })
        {
            var queue = new Playout(EncodingMode.Opus128);
            byte[] block = [1];
            long sequence = 0;
            void Deliver(int size)
            {
                long now = sequence * System.Diagnostics.Stopwatch.Frequency / 200;
                for (int i = 0; i < size; i++) queue.PushAt(sequence++, block, now);
                while (queue.Pop(block, 10, waitForPacket: true) > 0) { }
            }
            Deliver(batch);
            Deliver(batch);
            Assert.AreEqual(10, queue.TargetMs, "A single scheduling gap must not change the requested target");
            Deliver(batch);
            Deliver(batch);
            Assert.AreEqual((batch + 1) * 5, queue.TargetMs);
            Assert.AreEqual(BufferConstraint.Burst, queue.Constraint);
            for (int i = 0; i < 410; i++) Deliver(1);
            Assert.AreEqual(10, queue.TargetMs, "The capture device returned to regular 5 ms callbacks");
        }
    }

    [TestMethod]
    public void AnOpeningPairWaitsOnceForTheNextBatchButAnIsolatedSoundStillPlays()
    {
        var queue = new Playout(EncodingMode.Opus128);
        byte[] packet = [0];
        long tick = System.Diagnostics.Stopwatch.GetTimestamp();
        queue.PushAt(0, [1], tick);
        queue.PushAt(1, [2], tick);
        Assert.AreEqual(-1, queue.Pop(packet, 10, waitForPacket: true));
        queue.PushAt(2, [3], tick + System.Diagnostics.Stopwatch.Frequency / 100);
        Assert.AreEqual(1, queue.Pop(packet, 10, waitForPacket: true));
        Assert.AreEqual((byte)1, packet[0]);
        var isolated = new Playout();
        long old = tick - System.Diagnostics.Stopwatch.Frequency;
        isolated.PushAt(0, [4], old);
        isolated.PushAt(1, [5], old);
        Assert.AreEqual(1, isolated.Pop(packet, 10, waitForPacket: true));
        Assert.AreEqual((byte)4, packet[0]);
    }

    [TestMethod]
    public void ExpiringOnePeakDoesNotResetTheFloorOfALargeDevice()
    {
        var queue = new Playout(EncodingMode.Opus128);
        long seq = 0;
        byte[] block = [1];
        for (int group = 0; group < 125; group++)
        {
            // One peak, followed by 2048-frame callbacks with scheduling
            // variation greater than the duration of a single packet.
            long end = (group + 1L) * 2048 / Audio.Frames + (group == 4 ? 1 : 0);
            long tick = group * 2048L * System.Diagnostics.Stopwatch.Frequency / Audio.Rate;
            if (group % 4 == 2) tick += System.Diagnostics.Stopwatch.Frequency * 7 / 1000;
            while (seq < end) queue.PushAt(seq++, [1], tick);
            while (queue.Pop(block, 10, waitForPacket: true) > 0) { }
            if (group > 5) Assert.IsTrue(queue.TargetMs is >= 45 and <= 60, $"group {group} at {queue.TargetMs} ms");
        }
        Assert.AreEqual(0L, queue.Missing + queue.Skipped + queue.Late);
    }

    [TestMethod]
    public void AlternatingCallbackSizesKeepTheirLargerFloorAndRecoverAfterStarvation()
    {
        var queue = new Playout(EncodingMode.Opus128);
        byte[] block = [1];
        long seq = 0;
        void Send(int batch)
        {
            long now = seq * System.Diagnostics.Stopwatch.Frequency / 200;
            for (int i = 0; i < batch; i++) queue.PushAt(seq++, block, now);
            while (queue.Pop(block, 10, waitForPacket: true) > 0) { }
        }

        foreach (int n in new[] { 2, 3, 2, 3, 2, 2, 2 }) Send(n);
        Assert.AreEqual(20, queue.TargetMs);
        queue.Starved();
        Send(2);
        Assert.AreEqual(25, queue.TargetMs, "Keep an extra packet after the device has actually run dry");
        for (int i = 0; i < 405; i++) Send(1);
        Assert.AreEqual(10, queue.TargetMs);
        Assert.AreEqual(1L, queue.Starvations);
        Assert.AreEqual(0L, queue.Missing + queue.Skipped + queue.Late);
    }

    [TestMethod]
    public void LargeDeviceBurstDoesNotTriggerBacklogTrimOrSkipIdleSequences()
    {
        var q = new Playout();
        byte[] data = [0];
        for (int i = 0; i < 34; ++i) q.Push(i, [(byte)i]);
        for (int i = 0; i < 34; ++i)
        {
            Assert.AreEqual(1, q.Pop(data, 0, waitForPacket:true, devicePackets:18));
            Assert.AreEqual((byte)i, data[0]);
        }
        Assert.AreEqual(-1,q.Pop(data,0,waitForPacket:true,devicePackets:18));
        q.Starved();
        q.Starved();
        Assert.AreEqual(1L,q.Starvations);
        for (int i=34;i<54;i++) q.Push(i,[(byte)i]);
        Assert.AreEqual(1,q.Pop(data,0,waitForPacket:true,devicePackets:18));
        Assert.AreEqual((byte)34,data[0]);
        Assert.AreEqual(0L,q.Missing + q.Late + q.Skipped);
    }

    [TestMethod]
    public void AdaptiveQueueGrowsOnStarvationAndShrinksAfterStability()
    {
        var q = new Playout();
        byte[] b = new byte[1];
        for (int i = 0; i < 3; i++) q.Push(i, [1]);
        for (int i = 0; i < 3; i++) Assert.AreEqual(1, q.Pop(b, 0));
        Assert.AreEqual(0, q.Pop(b, 0));
        Assert.AreEqual(-1, q.Pop(b, 0));
        Assert.AreEqual(20, q.TargetMs);
        for (int i = 4; i < 2014; i++) { q.Push(i, [1]); q.Pop(b, 0); }
        Assert.AreEqual(15, q.TargetMs);
    }

    [TestMethod]
    public void DatagramAuthenticationAllowsReorderingButRejectsTamperAndReplay()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        using var tx = new DatagramCipher(key, 17);
        using var rx = new DatagramCipher(key, 17);
        byte[] first = new byte[36], second = new byte[36], read = new byte[4];
        tx.Seal([1,2,3,4], first); tx.Seal([5,6,7,8], second);
        first[17] ^= 1;
        Assert.AreEqual(-1L, rx.Open(first, read));
        first[17] ^= 1;
        Assert.AreEqual(1L, rx.Open(second, read));
        Assert.AreEqual(0L, rx.Open(first, read));
        CollectionAssert.AreEqual(new byte[] {1,2,3,4}, read);
        Assert.AreEqual(-1L, rx.Open(first, read));
        Assert.AreEqual(-1L, rx.Open([1], read));
        using var wrong = new DatagramCipher(key, 18);
        Assert.AreEqual(-1L, wrong.Open(second, read));
    }

    [TestMethod]
    public void DriftTracksClockSkewWithoutCrossChannelLeakage()
    {
        foreach (int dir in new[] { -1, 1 })
        {
            var clock = new DriftCorrector();
            short[] data = new short[Audio.Samples], result = new short[Audio.Samples+4];
            for (int i = 0; i < data.Length; i += 2) data[i] = 1000;
            double frames = 0;
            for (int i = 0; i < 12000; i++)
            {
                int n = clock.Process(data, result, frames);
                frames += n / 2 - Audio.Frames * (1 - 0.0002 * dir);
                Assert.AreEqual((short)0, result[n - 1]);
            }
            Assert.IsLessThan(60d, Math.Abs(frames));
            Assert.AreEqual(dir, Math.Sign(clock.Ppm));
        }
    }

    [TestMethod]
    public void CodecRoundTripsPcmAndOpusWithLossConcealment()
    {
        foreach (var mode in Enum.GetValues<EncodingMode>())
        {
            using var enc = new PacketCodec(mode, true);
            using var dec = new PacketCodec(mode, false);
            var data = new short[mode.PacketSamples()];
            var result = new short[data.Length];
            var packet = new byte[Audio.Bytes];
            for (int i = 0; i < data.Length; i++) data[i] = (short)(Math.Sin(i / 2 * Math.PI / 24) * 10000);
            for (int i = 0; i < 50; i++)
            {
                int n = enc.Encode(data, packet);
                Assert.IsTrue(n > 0 && n <= Audio.Bytes);
                dec.Decode(packet.AsSpan(0,n), result);
            }
            if (mode == EncodingMode.Pcm) CollectionAssert.AreEqual(data, result);
            Assert.IsGreaterThan(0.1f, Audio.Peak(result));
            dec.Decode([], result);
            if (mode == EncodingMode.Pcm) Assert.AreEqual(0f, Audio.Peak(result));
        }
    }

    [TestMethod]
    public void TargetValidatesHostsAndPorts()
    {
        Assert.AreEqual(24832, Target.Parse("192.168.1.2").Port);
        Assert.AreEqual("127.0.0.1:1", Target.Parse("127.0.0.1:1").Key);
        foreach (string bad in new[] { "123", "0x7f000001", "127.0.1", "0.0.0.0", "239.0.0.1", "bad", "1.2.3.4:0", "1.2.3.4:65536" })
            Assert.Throws<FormatException>(() => Target.Parse(bad));
    }
}
