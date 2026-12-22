using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public class PreferenceTests
{
    [TestMethod]
    public void NewProfilesDefaultTo128AndLowBufferInBothDirections()
    {
        var cfg = new Config();
        foreach (var incoming in new[] { true, false })
        {
            var r = cfg.Defaults(incoming);
            Assert.AreEqual(EncodingMode.Opus128, r.Codec);
            Assert.AreEqual(10, r.BufferMs);
            Assert.AreEqual(BufferPreset.Movies, new PlaybackBuffer(r.BufferMs, r.CustomBuffer).Preset);
        }
    }

    [TestMethod]
    public void PartialProfilesKeepInitializersAndExplicitZeroValuesAcrossEditions()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "settings.json"),
                """{"Name":"Studio","Volume":0,"Dark":false,"BufferMs":0,"Future":{"x":1}}""");
            var profile = new Profile(dir.FullName);
            using var certificate = profile.Certificate;
            var settings = profile.Read;
            Assert.AreEqual("Studio", settings.Name);
            Assert.AreEqual(0, settings.Volume);
            Assert.AreEqual(0, settings.BufferMs);
            Assert.IsFalse(settings.Dark);
            Assert.IsTrue(settings.AutoReconnect);
            Assert.IsTrue(settings.LowLatency);
            Assert.IsFalse(settings.Host);
            Assert.AreEqual(EncodingMode.Opus128, settings.Codec);
            Assert.AreEqual(new Config().HostSink, settings.HostSink);
            Assert.AreEqual(0, settings.Routes.Count);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void OldProfileAndWireNumbersRetainTheirMeaning()
    {
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, new[] { (int)EncodingMode.Pcm, (int)EncodingMode.Opus96,
            (int)EncodingMode.Opus160, (int)EncodingMode.Opus256 });
        CollectionAssert.AreEqual(new[] { 10, 24, 32, 64, 96, 128, 160, 256, 450, 1536 },
            AudioQuality.Choices.ToArray().Select(AudioQuality.Kbps).ToArray());
        CollectionAssert.AreEquivalent(Enum.GetValues<EncodingMode>(), AudioQuality.Choices.ToArray());
        foreach (var codec in AudioQuality.Choices)
        {
            Assert.IsTrue(AudioQuality.TryFromKbps(codec.Kbps(), out var parsed));
            Assert.AreEqual(codec, parsed);
        }
        foreach (var invalid in new[] { -1, 0, 1, 127, 451, 512, 1537 })
        {
            Assert.IsFalse(AudioQuality.TryFromKbps(invalid, out var parsed));
            Assert.AreEqual(EncodingMode.Opus128, parsed);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new PacketCodec((EncodingMode)1234, true));
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "settings.json"), """{"Codec":1,"BufferMs":50,"Volume":81}""");
            var p = new Profile(dir.FullName);
            using var cert = p.Certificate;
            Assert.AreEqual(EncodingMode.Opus96, p.Read.Codec);
            Assert.AreEqual(BufferPreset.Custom, new PlaybackBuffer(p.Read.BufferMs, p.Read.CustomBuffer).Preset);
            Assert.AreEqual(81, p.Read.Volume);
            var route = new Route("mic", "default", EncodingMode.Opus450, 10) { CustomBuffer = true };
            p.Update(c => c with { Codec = EncodingMode.Opus10, BufferMs = 100, CustomBuffer = true,
                Routes = new() { [p.Id] = route } });
            var copy = new Profile(dir.FullName);
            using var cert2 = copy.Certificate;
            Assert.AreEqual(EncodingMode.Opus10, copy.Read.Codec);
            Assert.IsTrue(copy.Read.Defaults(false).CustomBuffer);
            Assert.AreEqual(route, copy.Read.Preferred(p.Id, false));
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void SpeechAndMusicTiersProduceDistinctDecodablePayloadRates()
    {
        var packet = new byte[Audio.Bytes];
        double previous = 0;
        foreach (var mode in AudioQuality.Choices)
        {
            var samples = new short[mode.PacketSamples()];
            var restored = new short[samples.Length];
            int count = 1000 / mode.PacketMs();
            using var enc = new PacketCodec(mode, true);
            using var dec = new PacketCodec(mode, false);
            var random = new Random(401);
            int bytes = 0;
            double energy = 0;
            for (int j = 0; j < count; j++)
            {
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = (short)(random.Next(-2500, 2500) +
                        11000 * Math.Sin((j * samples.Length / 2 + i / 2) * .07));
                int n = enc.Encode(samples, packet);
                Assert.IsTrue(n > 0 && n <= packet.Length, mode.ToString());
                bytes += n;
                dec.Decode(packet.AsSpan(0, n), restored);
                energy += Audio.Peak(restored);
            }
            double kbps = bytes * 8d / 1000;
            Console.WriteLine($"{mode}: {kbps:F1} kbps, peak {energy / count:F2}");
            Assert.IsGreaterThan(previous, kbps, mode.ToString());
            Assert.IsGreaterThan(.1d, energy / count, mode.ToString());
            // Opus is VBR. Enforce separation without assuming constant packet lengths.
            Assert.IsTrue(kbps > mode.Kbps() * .6 && kbps < mode.Kbps() * 1.4, $"{mode}: {kbps} kbps");
            previous = kbps;
        }
    }

    [TestMethod]
    public void LargeHardwareCallbacksAcceptSpeechPacketsWithoutDiscardingFreshSamples()
    {
        var ring = new AudioRing();
        var callback = new short[1088 * 2];
        var packet = new short[EncodingMode.Opus10.PacketSamples() + 6];
        Assert.IsTrue(ring.Write(new short[callback.Length + Audio.Samples - 2]));
        Assert.IsTrue(ring.Write(packet));
        Assert.AreEqual(callback.Length, ring.ReadPlayback(callback));
        Assert.AreEqual(0L, ring.Skips);
        for (int i = 0; i < 4; ++i) Assert.IsTrue(ring.Write(packet));
        Assert.AreEqual(callback.Length, ring.ReadPlayback(callback));
        Assert.AreEqual(1L, ring.Skips);
    }

    [TestMethod]
    public void SpeechFramesAreReorderedAndRoundedUpToWholePackets()
    {
        var q = new Playout(EncodingMode.Opus10);
        var output = new byte[1];
        q.Push(1, [1]);
        Assert.AreEqual(-1, q.Pop(output, 25));
        Assert.AreEqual(40, q.TargetMs);
        q.Push(0, [0]);
        q.Push(1, [1]);
        Assert.AreEqual(40, q.QueuedMs);
        Assert.AreEqual(1, q.Pop(output, 25));
        Assert.AreEqual(0, output[0]);
        Assert.AreEqual(-1, q.Pop(output, 100));
        for (int i = 2; i <= 5; i++) q.Push(i, [(byte)i]);
        Assert.AreEqual(1, q.Pop(output, 100));
        Assert.AreEqual(1, output[0]);
        Assert.AreEqual(1, q.Pop(output, 10));
        Assert.AreEqual(4, output[0]);
        Assert.AreEqual(40, q.TargetMs);
        Assert.AreEqual(2L, q.Skipped);
        Assert.AreEqual(1L, q.Duplicates);
        Assert.AreEqual(0L, q.Missing);
    }

    [TestMethod]
    public void PresetsAndCustomChoicesPrimeTheRequestedNumberOfPackets()
    {
        CollectionAssert.AreEqual(new[] { 0, 10, 25, 100 }, PlaybackBuffer.Presets.ToArray().Select(b => b.Ms).ToArray());
        Assert.AreEqual(5, PlaybackBuffer.FromSlider(0).Ms);
        Assert.AreEqual(200, PlaybackBuffer.FromSlider(41).Ms);
        for (int i = 1; i <= 40; i++)
        {
            var b = PlaybackBuffer.FromSlider(i);
            Assert.AreEqual(i * 5, b.Ms);
            Assert.IsTrue(b.Custom);
            var q = new Playout();
            var output = new byte[1];
            for (int j = 0; j < i; j++)
            {
                q.Push(j, [(byte)j]);
                Assert.AreEqual(j == i - 1 ? 1 : -1, q.Pop(output, b.Ms));
            }
            Assert.AreEqual(b.Ms, q.TargetMs);
            Assert.AreEqual(0, output[0]);
        }
    }

    [TestMethod]
    public void ControlsTrackLiveDirectionAndLocalOwnershipIncludingMixedSessions()
    {
        var cfg = new Config { HostSource = "monitor", HostSink = "off", ClientSource = "mic", ClientSink = "default" };
        var waiting = TransferContext.For(cfg, true, []);
        Assert.IsFalse(waiting.CanReceive || waiting.UsesMic || waiting.CanChooseQuality);
        Assert.IsTrue(waiting.HasNative);
        var host = new Link("host","host",true) { Connected = true, Route = cfg.Defaults(true) };
        var client = new Link("peer","peer",false) { Connected = true, Identity = "saved", Route = cfg.Defaults(false) };
        var browser = new Link("web:local","web",true) { Connected = true, Route = new("off","virtual",EncodingMode.Pcm,0) };
        var web = TransferContext.For(cfg, true, [browser]);
        Assert.IsTrue(web.CanReceive && web.HasDefaultBuffer);
        Assert.IsFalse(web.CanChooseQuality || web.HasNative);
        var native = TransferContext.For(cfg, true, [host, client]);
        Assert.IsTrue(native.HasNative && native.CanChooseQuality && native.CanReceive && native.UsesMic);
        cfg = cfg with { Routes = new() { [client.Identity] = client.Route } };
        var custom = TransferContext.For(cfg, true, [host, client]);
        Assert.IsFalse(custom.HasDefaultQuality || custom.HasDefaultBuffer);
        var mixed = TransferContext.For(cfg, true, [host, client, browser]);
        Assert.IsTrue(mixed.HasDefaultBuffer);
        Assert.IsFalse(mixed.HasDefaultQuality);
    }
}
