using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Relay;

internal static class Diagnostics
{
    // No device, network, profile or UI required. Fail a release check if a
    // tier falls back to the factory or a linked codec produces only silence.
    public static int OpusCheck()
    {
        Span<short> tone = stackalloc short[EncodingMode.Opus10.PacketSamples()];
        Span<short> output = stackalloc short[tone.Length];
        Span<byte> packet = stackalloc byte[Audio.Bytes];
        for (int i = 0; i < tone.Length; i++)
            tone[i] = (short)(Math.Sin(Math.PI * (i / Audio.Channels) / 24) * 12000);
        foreach (var mode in AudioQuality.Choices)
        {
            if (mode == EncodingMode.Pcm) continue;
            using var encoder = new PacketCodec(mode, true);
            using var decoder = new PacketCodec(mode, false);
            int samples = mode.PacketSamples();
            float peak = 0;
            for (int i = 0; i < 12; i++)
            {
                int n = encoder.Encode(tone[..samples], packet);
                decoder.Decode(packet[..n], output[..samples]);
                peak = Math.Max(peak, Audio.Peak(output[..samples]));
            }
            Console.WriteLine($"{mode.Label()} · {encoder.Backend} / {decoder.Backend} · peak {peak:F3}");
            if (!encoder.UsesNativeOpus || !decoder.UsesNativeOpus || peak < 0.01f) return 1;
        }
        return 0;
    }

    // Exercise the published runtime, identity persistence, pairing and audio path with no LAN listener
    // and no physical recording or playback. Useful on a clean Mac without any virtual audio devices.
    sealed class LocalAudio : IAudioBackend, IDisposable
    {
        public volatile AudioRing? Source, Sink;
        public IReadOnlyList<Device> Devices() => [];
        public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
        {
            if (capture) Source = ring; else Sink = ring;
            return this;
        }
        public void Dispose() { }
    }

    public static int LocalCheck()
    {
        var dir = Directory.CreateTempSubdirectory("ars-check-");
        var testKeys = new List<string>();
        try
        {
            var audio = new LocalAudio();
            RelayEngine Peer(string name, bool host)
            {
                var folder = Path.Combine(dir.FullName, name);
                var first = new Profile(folder);
                if (OperatingSystem.IsWindows() && !OperatingSystem.IsWindowsVersionAtLeast(6, 2))
                {
                    using var signer = first.Certificate.GetECDsaPrivateKey();
                    if (signer is ECDsaCng cng && cng.Key.KeyName is { } nameOfKey)
                        testKeys.Add(nameOfKey);
                }
                first.Certificate.Dispose();
                var profile = new Profile(folder);
                if (first.Id != profile.Id) throw new IOException("Identity did not survive reload");
                profile.Update(c => c with { Name = name, Host = host, HostSource = "test", HostSink = "off",
                    ClientSource = "off", ClientSink = "test", AutoReconnect = false });
                return new RelayEngine(profile, audio, loopbackOnly: true)
                {
                    Approval = r => Task.FromResult(r.Address == "127.0.0.1")
                };
            }
            using var server = Peer("Source", true);
            using var client = Peer("Receiver", false);
            server.Start();
            client.Start();
            var session = client.Connect(new Target("127.0.0.1", server.Profile.Read.Port, "Source"));
            if (!SpinWait.SpinUntil(() => audio.Source != null && audio.Sink != null && session.Connected, 10000))
                throw new IOException($"Local connection failed · {server.Status} {client.Status} {session.Error}");
            var tone = new short[Audio.Samples];
            for (int i = 0; i < tone.Length; i++)
                tone[i] = (short)(Math.Sin(Math.PI * (i/2) / 24) * 12000);
            var received = new short[tone.Length];
            int audible = 0, crossings = 0, last = 0;
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 3000 && audible < 120 && session.Connected)
            {
                audio.Source!.Write(tone);
                Thread.Sleep(Audio.PeriodMs);
                while (audio.Sink!.Count >= received.Length)
                {
                    audio.Sink.ReadPlayback(received);
                    if (Audio.Peak(received) < .1f) continue;
                    audible++;
                    for (int i = 0; i < received.Length; i += 2)
                    {
                        if (last <= 0 && received[i] > 0) crossings++;
                        last = received[i];
                    }
                }
            }
            double hz = crossings * 200.0 / Math.Max(1, audible);
            Console.WriteLine($"Local audio · {session.Stats.Transport} · {session.Route?.Codec} · {session.Stats.CodecBackend} · {audible} blocks · {hz:F2} Hz");
            return audible >= 100 && Math.Abs(hz - 1000) < 25 ? 0 : 1;
        }
        finally
        {
            if (OperatingSystem.IsWindows())
                foreach (string name in testKeys)
                {
                    using var key = CngKey.Open(name);
                    key.Delete();
                }
            dir.Delete(recursive: true);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static int WindowsCheck()
    {
        // A test harness must explicitly supply an isolated virtual endpoint. Never fall
        // back to the user's default speakers or capture their everyday playback.
        if (Environment.GetEnvironmentVariable("ARS_PRIVATE_AUDIO_TEST") != "1") return 2;
        var audio = new WasapiBackend();
        var sink = audio.Devices().FirstOrDefault(d => d.Id.StartsWith("out:") &&
            d.Name.Contains("ARS_Loopback_Test", StringComparison.Ordinal));
        if (sink == null) { Console.Error.WriteLine("Private test endpoint not found."); return 2; }
        string error = "";
        var input = new AudioRing();
        var output = new AudioRing();
        using var play = audio.Open(false,sink.Id,"Signal",input,e => Volatile.Write(ref error,e));
        using var record = audio.Open(true,"loop:" + sink.Id[4..],"Recorder",output,e => Volatile.Write(ref error,e));
        short[] tone = new short[Audio.Samples], result = new short[Audio.Samples];
        for (int i = 0; i < tone.Length; i++) tone[i] = (short)(Math.Sin(Math.PI * (i/2) / 24) * 12000);
        int blocks=0, audible=0, crossings=0, last=0;
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 5000 && Volatile.Read(ref error).Length == 0)
        {
            while (input.Count < 5 * Audio.Samples) input.Write(tone);
            while (output.Count >= Audio.Samples)
            {
                output.Read(result);
                blocks++;
                if (Audio.Peak(result) < .1f) continue;
                audible++;
                for (int i=0; i<result.Length; i+=2)
                {
                    if (last<=0 && result[i]>0) crossings++;
                    last=result[i];
                }
            }
            Thread.Sleep(1);
        }
        var hz = crossings * 200.0 / Math.Max(1,audible);
        Console.WriteLine($"WASAPI loopback: {audible}/{blocks} audible, {hz:F2} Hz. {error}");
        return audible>800 && Math.Abs(hz-1000)<15 ? 0 : 1;
    }

    // Local test peers use loopback only. No network-discoverable auto-approval mode.
    public static int LinuxCheck(IAudioBackend backend, int seconds, EncodingMode codec, int bufferMs, TransportMode transport)
    {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("ARS_PRIVATE_AUDIO_TEST") != "1")
            throw new InvalidOperationException("Run scripts/test-pipewire.sh or scripts/test-pulse.sh with an isolated server.");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            RelayEngine Peer(string name, bool server)
            {
                var p = new Profile(Path.Combine(dir.FullName, name));
                p.Update(c => c with { Name = name, Host = server, HostSource = "virtual", HostSink = "off",
                    ClientSink = "virtual", ClientSource = "off", Codec = codec, BufferMs = bufferMs,
                    Transport = transport, AutoReconnect = false });
                var peer = new RelayEngine(p, backend, loopbackOnly:true) { Approval = r => Task.FromResult(r.Address == "127.0.0.1") };
                peer.Message += Console.Error.WriteLine;
                peer.Start();
                return peer;
            }
            using var a = Peer("Studio", true);
            using var b = Peer("Headset", false);
            var rx = b.Connect(new Target("127.0.0.1", a.Profile.Read.Port, "Studio"));
            if (!SpinWait.SpinUntil(() => rx.Connected && a.Links.Any(x => x.Connected), 4000))
                throw new IOException("Pairing failed: " + a.Status + b.Status);
            var tx = a.Links.Single();
            string Node(string peer, string id, string dir) => AudioNode.Name(peer + " · " + id[..4], dir == "tx");
            Thread.Sleep(650);
            var input = new AudioRing();
            var output = new AudioRing();
            var monitor = new AudioRing();
            using var source = backend.Open(false, "out:" + Node("Headset",tx.Identity,"tx"), "Signal", input, Console.Error.WriteLine);
            using var sink = backend.Open(true, "in:" + Node("Studio",rx.Identity,"rx"), "Recorder", output, Console.Error.WriteLine);
            using var tap = backend.Open(true, "loop:" + Node("Headset",tx.Identity,"tx"), "Monitor", monitor, Console.Error.WriteLine);
            Thread.Sleep(500);
            Span<short> pulse = stackalloc short[Audio.Samples];
            Span<short> result = stackalloc short[Audio.Samples];
            for (int i=0;i<pulse.Length;i++) pulse[i] = (short)(Math.Sin(Math.PI * (i/2) / 24) * 14000);
            int loud = 0, count = 0, crossings = 0, last = 0, monitored = 0;
            string preference = bufferMs == 0 ? "adaptive" : $"{bufferMs} ms";
            Console.WriteLine($"Private {backend.GetType().Name}, {codec} / {rx.Stats.Transport} / 48 kHz device / {codec.PacketMs()} ms frames / {preference} buffer");
            using var process = Process.GetCurrentProcess();
            var cpu = process.TotalProcessorTime;
            long allocated = GC.GetTotalAllocatedBytes();
            int gen0 = GC.CollectionCount(0);
            // The virtual nodes may have reconfigured the graph before the first
            // tone. Separate that interval from underflows during playback.
            var m = rx.Stats;
            long warmRebuffers = m.Queue.Starvations, warmUnderruns = m.Playback.Underruns;
            int quietFrames = 0, longestQuiet = 0;
            bool toneStarted = false;
            var timer = Stopwatch.StartNew();
            double first = -1;
            while (timer.Elapsed.TotalSeconds < seconds)
            {
                while (input.Count < Math.Max(Audio.Samples * 3,input.Quantum + Audio.Samples)) input.Write(pulse);
                while (monitor.Count >= Audio.Samples)
                {
                    monitor.Read(result);
                    if (Audio.Peak(result) > .2f) monitored++;
                }
                while (output.Count >= Audio.Samples)
                {
                    output.Read(result);
                    // A 1 kHz tone crosses zero repeatedly. Track consecutive quiet
                    // samples across block boundaries, including sub-block gaps.
                    for (int i = 0; i < result.Length; i += Audio.Channels)
                    {
                        int amplitude = Math.Abs((int)result[i]);
                        if (amplitude > 6553) toneStarted = true;
                        if (toneStarted && amplitude < 512) longestQuiet = Math.Max(longestQuiet, ++quietFrames);
                        else quietFrames = 0;
                    }
                    if (Audio.Peak(result) > 0.2f)
                    {
                        if (first < 0) first = timer.Elapsed.TotalMilliseconds;
                        loud++;
                        for (int i=0;i<result.Length;i+=2)
                        {
                            if (last <= 0 && result[i] > 0) crossings++;
                            last = result[i];
                        }
                    }
                    count++;
                }
                Thread.Sleep(1);
            }
            var freq = crossings * 200.0 / Math.Max(1,loud);
            Console.WriteLine($"Loopback {seconds}s, first tone {first:F2} ms, active blocks {loud}/{count}, {freq:F2} Hz, tx {tx.Stats.Sent}, rx {rx.Stats.Received}, missing {rx.Stats.Queue.Missing}, skipped {rx.Stats.Queue.Skipped}, RTT {rx.Stats.Rtt}ms");
            Console.WriteLine($"Monitor active blocks {monitored}, callback {input.Quantum/2} frames, capture/playback skips {tx.Stats.Capture.Skips}/{m.Playback.Skips}, rebuffer {m.Queue.Starvations}");
            Console.WriteLine($"Rebuffers at warm-up {warmRebuffers}, during tone {m.Queue.Starvations - warmRebuffers}, short playback reads during tone {m.Playback.Underruns - warmUnderruns}, longest quiet span {longestQuiet * 1000d / Audio.Rate:F2} ms");
            var usage = (process.TotalProcessorTime - cpu).TotalSeconds / timer.Elapsed.TotalSeconds * 100;
            Console.WriteLine($"Peak queue {m.Queue.PeakQueueMs} ms, jitter {m.Queue.JitterMs:F2} ms, target {m.Queue.TargetMs} ms, late {m.Queue.Late}, drift {m.Drift.Ppm:F0} ppm");
            Console.WriteLine($"Both peers + generator + recorder: CPU {usage:F1}% of one core, allocated {(GC.GetTotalAllocatedBytes()-allocated)/1024.0/timer.Elapsed.TotalSeconds:F2} KiB/s, GC0 {GC.CollectionCount(0)-gen0}");
            return monitored >= seconds * 170 && loud >= seconds * 170 && Math.Abs(freq - 1000) < 15 && rx.Connected ? 0 : 1;
        }
        finally { dir.Delete(true); }
    }
}
