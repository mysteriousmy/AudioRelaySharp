using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public sealed class NetworkTests
{
    sealed class DeviceSet : IAudioBackend
    {
        public int Opened, Closed;
        public string? PlaybackError;
        public readonly ConcurrentDictionary<string, AudioRing> Rings = new();
        public IReadOnlyList<Device> Devices() => [];
        public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
        {
            Interlocked.Increment(ref Opened);
            if (!capture && PlaybackError != null) fail(PlaybackError);
            Rings[peer + (capture ? ".in" : ".out")] = ring;
            return new Handle(this);
        }
        sealed class Handle(DeviceSet parent) : IDisposable
        {
            public void Dispose() => Interlocked.Increment(ref parent.Closed);
        }
    }
    string root = "";
    readonly List<RelayEngine> engines = new();
    readonly ConcurrentBag<string> messages = new();

    [TestInitialize]
    public void Setup() => root = Directory.CreateTempSubdirectory().FullName;
    [TestCleanup]
    public void Cleanup()
    {
        foreach (var e in engines) e.Dispose();
        Directory.Delete(root, true);
    }

    RelayEngine Make(string name, bool host = false, bool allow = true, bool reconnect = false)
    {
        var p = new Profile(Path.Combine(root, name));
        p.Update(c => c with { Name = name, Host = host, HostSource = "virtual", HostSink = "virtual",
            ClientSource = "mic", ClientSink = "default", Codec = EncodingMode.Pcm, AutoReconnect = reconnect });
        var engine = new RelayEngine(p, new DeviceSet(), loopbackOnly:true) { Approval = r => { messages.Add(r.Code); return Task.FromResult(allow); } };
        engine.Message += messages.Add;
        engines.Add(engine);
        engine.Start();
        return engine;
    }
    static Target Address(RelayEngine server) => new("127.0.0.1", server.Profile.Read.Port, "server");
    void Until(Func<bool> ok) => Assert.IsTrue(SpinWait.SpinUntil(ok, 5500), string.Join(" / ", messages));
    static DeviceSet Devices(RelayEngine e) => (DeviceSet)e.Backend;

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task BrowserWaitsForFragmentedMessagesAndExitsWithAnIdleWriter(bool approve, bool closeFromBrowser)
    {
        var desktop = Make("desktop", true, approve);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var web = new WebAccess(desktop);
        using var client = new TcpClient { NoDelay = true };
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
        using var server = await listener.AcceptTcpClientAsync(token);
        using var browser = WebSocket.CreateFromStream(client.GetStream(), false, null, Timeout.InfiniteTimeSpan);
        using var host = WebSocket.CreateFromStream(server.GetStream(), true, null, Timeout.InfiniteTimeSpan);
        var context = new DefaultHttpContext { RequestAborted = token };
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        var session = web.Stream(context, host);
        var buffer = new byte[128];

        async Task Send(byte[] data, WebSocketMessageType type)
        {
            await browser.SendAsync(data.AsMemory(0, 1), type, false, token);
            await browser.SendAsync(data.AsMemory(1), type, true, token);
        }
        async Task<string> Read()
        {
            var result = await browser.ReceiveAsync(buffer.AsMemory(), token);
            Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
            return Encoding.UTF8.GetString(buffer, 0, result.Count);
        }

        await Send("mic 128"u8.ToArray(), WebSocketMessageType.Text);
        StringAssert.StartsWith(await Read(), "code ");
        Assert.AreEqual(approve ? "approved" : "denied", await Read());
        if (approve)
        {
            await Send("ws"u8.ToArray(), WebSocketMessageType.Text);
            Assert.AreEqual("ws", await Read());
            await Send("ws"u8.ToArray(), WebSocketMessageType.Text);
            Assert.AreEqual("start ws", await Read());
            byte[] ping = [255, 255, 255, 255];
            for (int i = 0; i < 16; i++)
            {
                await Send(ping, WebSocketMessageType.Binary);
                var echo = await browser.ReceiveAsync(buffer.AsMemory(), token);
                Assert.AreEqual(WebSocketMessageType.Binary, echo.MessageType);
                CollectionAssert.AreEqual(ping, buffer[..echo.Count]);
            }
            if (closeFromBrowser)
                await browser.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "done", token);
            else
                desktop.Links.Single().Disconnect();
        }
        await session.WaitAsync(token);
        if (closeFromBrowser)
        {
            Assert.AreEqual(WebSocketState.Closed, host.State);
            var close = await browser.ReceiveAsync(buffer.AsMemory(), token);
            Assert.AreEqual(WebSocketMessageType.Close, close.MessageType);
            Assert.AreEqual(WebSocketCloseStatus.NormalClosure, browser.CloseStatus);
        }
        Assert.AreEqual(0, desktop.Links.Length);
        Assert.AreEqual(approve ? 1 : 0, Devices(desktop).Opened);
        Assert.AreEqual(Devices(desktop).Opened, Devices(desktop).Closed);
    }

    [TestMethod]
    public void PlaybackFailureWhileOpeningTheRouteReachesTheHost()
    {
        var desktop = Make("desktop", true);
        var phone = Make("phone");
        const string error = "CABLE Input · WASAPI Initialize 0x88890008";
        Devices(desktop).PlaybackError = error;
        phone.Connect(Address(desktop));
        Until(() => messages.Any(message => message.Contains(error, StringComparison.Ordinal)));
        Until(() => desktop.Links.Length == 0);
    }

    [TestMethod]
    public async Task BrowserReceivesBusyNoticeWithoutTheWindowsDeviceName()
    {
        var desktop = Make("desktop", true);
        string error = new WasapiError(WasapiError.InUse, "Initialize").Describe("Private audio device", true);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        using var web = new WebAccess(desktop);

        async Task Session(string direction, IPAddress address, bool busy)
        {
            Devices(desktop).PlaybackError = busy ? error : null;
            using var client = new TcpClient();
            await client.ConnectAsync((IPEndPoint)socket.LocalEndpoint, token);
            using var server = await socket.AcceptTcpClientAsync(token);
            using var browser = WebSocket.CreateFromStream(client.GetStream(), false, null, Timeout.InfiniteTimeSpan);
            using var host = WebSocket.CreateFromStream(server.GetStream(), true, null, Timeout.InfiniteTimeSpan);
            var context = new DefaultHttpContext { RequestAborted = token };
            context.Connection.RemoteIpAddress = address;
            var session = web.Stream(context, host);

            async Task<string> Read()
            {
                var bytes = new byte[256];
                var result = await browser.ReceiveAsync(bytes.AsMemory(), token);
                Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
                return Encoding.UTF8.GetString(bytes, 0, result.Count);
            }
            Task Send(string text) => browser.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)),
                WebSocketMessageType.Text, true, token);

            await Send(direction + " 128");
            StringAssert.StartsWith(await Read(), "code ");
            Assert.AreEqual("approved", await Read());
            await Send("ws");
            Assert.AreEqual("ws", await Read());
            await Send("ws");
            Assert.AreEqual("start ws", await Read());
            if (busy)
            {
                Assert.AreEqual("audio-busy", await Read());
                var close = await browser.ReceiveAsync(new byte[256].AsMemory(), token);
                Assert.AreEqual(WebSocketMessageType.Close, close.MessageType);
                Assert.AreEqual(WebSocketCloseStatus.InternalServerError, browser.CloseStatus);
                Assert.AreEqual("audio-busy", browser.CloseStatusDescription);
            }
            await browser.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", token);
            await session.WaitAsync(token);
            Assert.AreEqual(0, desktop.Links.Length);
            Assert.AreEqual(Devices(desktop).Opened, Devices(desktop).Closed);
        }

        await Session("mic", IPAddress.Loopback, true);
        Assert.IsTrue(desktop.Status.Contains(error, StringComparison.Ordinal));
        string notice = desktop.Status;
        await Session("mic", IPAddress.Parse("127.0.0.2"), false);
        await Session("listen", IPAddress.Loopback, false);
        Assert.AreEqual(notice, desktop.Status);
        await Session("mic", IPAddress.Loopback, false);
        Assert.AreEqual("", desktop.Status);

        await Session("mic", IPAddress.Loopback, true);
        desktop.Report("A different error");
        await Session("mic", IPAddress.Loopback, false);
        Assert.AreEqual("A different error", desktop.Status);
    }

    [TestMethod]
    public async Task IdleReceiverStopsWithoutWaitingForAnotherPeer()
    {
        var engine = Make("Idle");
        engines.Remove(engine);
        // Let the dedicated reader enter ReceiveFrom without generating any traffic.
        await Task.Delay(100);
        await Task.Run(engine.Dispose).WaitAsync(TimeSpan.FromSeconds(4));
    }

    [TestMethod]
    public void SinglePacketBufferUsesInitialDeviceHeadroomOnlyOnce()
    {
        var meter = new Meter();
        const int callbackFrames = 128;
        meter.Playback.Quantum = callbackFrames * Audio.Channels;
        var route = new Route("off", "default", EncodingMode.Pcm, 5);
        using var pump = new MediaPump(new DeviceSet(), route, "speaker", meter, _ => { }, messages.Add);
        var packet = new byte[Audio.Bytes];
        Array.Fill(packet, (byte)12);
        meter.Queue.Push(0, packet);
        Until(() => meter.Playback.Count >= Audio.Samples);
        Assert.AreEqual(5, meter.Queue.TargetMs);
        int lead = meter.Playback.Count - Audio.Samples;
        Assert.IsTrue(lead >= callbackFrames * Audio.Channels && lead <= Audio.Samples);
        var callback = new short[callbackFrames * Audio.Channels];
        Assert.AreEqual(callback.Length, meter.Playback.ReadPlayback(callback));
        Assert.AreEqual(0f, Audio.Peak(callback));
        int remaining = meter.Playback.Count;
        meter.Queue.Push(1, packet);
        Until(() => meter.Playback.Count > remaining);
        var output = new short[meter.Playback.Count];
        Assert.AreEqual(output.Length, meter.Playback.ReadPlayback(output));
        // A single stereo frame of history precedes the first interpolated sample.
        Assert.IsTrue(output.Skip(lead - callback.Length + Audio.Channels).All(s => s > 0));
        Assert.AreEqual(0L, meter.Playback.Underruns + meter.Queue.Missing + meter.Queue.Starvations);
        Assert.AreEqual(0, messages.Count);
    }

    [TestMethod]
    public void InitiatorChoosesDuplexQualityButReceiversOwnTheirBuffers()
    {
        var desktop = Make("desktop", true);
        var phone = Make("phone");
        var second = Make("tablet");
        desktop.Profile.Update(c => c with { Codec = EncodingMode.Opus96, BufferMs = 25, Transport = TransportMode.Tcp });
        phone.Profile.Update(c => c with { Codec = EncodingMode.Opus128, BufferMs = 10, Transport = TransportMode.Udp });
        second.Profile.Update(c => c with { Codec = EncodingMode.Opus10 });
        var a = phone.Connect(Address(desktop));
        var b = second.Connect(Address(desktop), second.Profile.Read.Defaults(false) with
            { Codec = EncodingMode.Opus450, BufferMs = 60, CustomBuffer = true });
        Until(() => a.Connected && b.Connected && desktop.Links.Count(l => l.Connected) == 2);
        var first = desktop.Links.Single(l => l.Name == "phone");
        var other = desktop.Links.Single(l => l.Name == "tablet");
        Assert.IsTrue(first.Route!.Send && first.Route.Receive);
        Assert.AreEqual(EncodingMode.Opus128, first.Route.Codec);
        Assert.AreEqual(EncodingMode.Opus128, a.Route!.Codec);
        Assert.AreEqual(EncodingMode.Opus450, other.Route!.Codec);
        Assert.AreEqual(EncodingMode.Opus450, b.Route!.Codec);
        Assert.AreEqual("TCP", a.Stats.Transport);
        Assert.AreEqual(25, first.Stats.BufferMs);
        Assert.AreEqual(10, a.Stats.BufferMs);
        Assert.AreEqual(60, b.Stats.BufferMs);
        desktop.SetRoute(first.Identity, first.Route with { BufferMs = 45, CustomBuffer = true });
        desktop.SetBuffer(new PlaybackBuffer(100));
        second.SetBuffer(new PlaybackBuffer(25));
        phone.SetBuffer(new PlaybackBuffer(0));
        Assert.AreEqual(45, first.Stats.BufferMs);
        Assert.AreEqual(100, other.Stats.BufferMs);
        Assert.AreEqual(60, b.Stats.BufferMs);
        Assert.AreEqual(0, a.Stats.BufferMs);
        desktop.SetRoute(first.Identity, null);
        Assert.AreEqual(100, first.Stats.BufferMs);
        second.ClearRoutes();
        Assert.AreEqual(25, b.Stats.BufferMs);
        Assert.AreEqual(EncodingMode.Opus450, b.Route.Codec);
        Assert.AreEqual(EncodingMode.Opus96, desktop.Profile.Read.Codec);
    }

    [TestMethod]
    public void SpeechGroupsFourDeviceBlocksPerPacketOverUdp()
    {
        var desktop = Make("desktop", true);
        var phone = Make("phone");
        var rx = phone.Connect(Address(desktop), phone.Profile.Read.Defaults(false) with { Codec = EncodingMode.Opus10 });
        Until(() => rx.Connected && desktop.Links.Any(l => l.Connected));
        var tx = desktop.Links.Single();
        var block = new short[Audio.Samples];
        for (int i = 0; i < block.Length; i++) block[i] = (short)(13000 * Math.Sin(i / 2 * Math.PI / 24));
        for (int i = 1; i <= 3; i++)
        {
            for (int j = 0; j < 4; j++) Assert.IsTrue(tx.Stats.Capture.Write(block));
            Until(() => tx.Stats.Sent == i);
        }
        Until(() => rx.Stats.Received == 3 && rx.Stats.Playback.Count >= Audio.Samples);
        Assert.AreEqual("UDP", rx.Stats.Transport);
        Assert.AreEqual(3L, tx.Stats.Sent);
        Assert.AreEqual(40, rx.Stats.Queue.TargetMs);
        var result = new short[Audio.Samples * 4];
        Assert.IsGreaterThan(0, rx.Stats.Playback.Read(result));
        Assert.IsGreaterThan(.1f, Audio.Peak(result));
        Assert.AreEqual(0L, rx.Stats.Errors);
    }

    [TestMethod]
    public void MutualPairingAndTwoIndependentDuplexRoutes()
    {
        var server = Make("desktop", true);
        var a = Make("phone"); var b = Make("tablet");
        var la = a.Connect(Address(server));
        Until(() => la.Connected && Devices(server).Opened == 2);
        Assert.AreEqual(2, messages.Count);
        Assert.AreEqual(1, messages.Distinct().Count());
        var lb = b.Connect(Address(server));
        Until(() => lb.Connected && Devices(server).Opened == 4);
        var host = Devices(server).Rings;
        short[] tone = Enumerable.Repeat((short)1137, 4 * Audio.Samples).ToArray();
        host.First(x => x.Key.StartsWith("phone") && x.Key.EndsWith(".in")).Value.Write(tone);
        Devices(b).Rings.First(x => x.Key.EndsWith(".in")).Value.Write(tone);
        var phone = Devices(a).Rings.First(x => x.Key.EndsWith(".out")).Value;
        var tablet = host.First(x => x.Key.StartsWith("tablet") && x.Key.EndsWith(".out")).Value;
        Until(() => phone.Count >= Audio.Samples && tablet.Count >= Audio.Samples);
        Assert.AreEqual(0L, lb.Stats.Received);
        Assert.AreEqual(0, host.First(x => x.Key.StartsWith("phone") && x.Key.EndsWith(".out")).Value.Count);
        short[] pcm = new short[Audio.Samples];
        phone.Read(pcm);
        Assert.AreEqual((short)1137, pcm[^1]);
        tablet.Read(pcm);
        Assert.AreEqual((short)1137, pcm[^1]);
        la.Disconnect();
        Until(() => server.Links.Length == 1 && Devices(server).Closed == 2);
        Assert.IsTrue(lb.Connected);
    }

    [TestMethod]
    public void RejectionAndWrongPinNeverOpenAudio()
    {
        var s = Make("host", true, false);
        var client = Make("client");
        var link = client.Connect(Address(s) with { Id = new string('A',64) });
        Until(() => client.Links.Length == 0);
        Assert.IsFalse(link.Connected);
        client.Connect(Address(s));
        Until(() => client.Links.Length == 0 && s.Links.Length == 0);
        Assert.AreEqual(0, Devices(s).Opened);
        Assert.AreEqual(0, Devices(client).Opened);
        Assert.AreEqual(0, client.Profile.Read.Trusted.Length);
    }

    [TestMethod]
    public void ReconnectPinsExistingIdentityAndReleasesEndpoints()
    {
        var s = Make("host", true);
        var c = Make("listener", reconnect:true);
        var link = c.Connect(Address(s));
        Until(() => link.Connected);
        var first = link.Stats;
        first.MuteInput = true;
        first.Mute = true;
        first.Volume = 42;
        first.SendVolume = 23;
        first.PeerGain = 65;
        Until(() => s.Links.Any(l => l.Connected));
        s.Links.Single().Stats.MuteInput = true;
        s.Serve(false);
        Until(() => !link.Connected && Devices(c).Closed == 2);
        s.Serve(true);
        Until(() => link.Connected && link.Stats != first);
        Assert.IsTrue(link.Stats.MuteInput && link.Stats.Mute);
        Assert.AreEqual(42, link.Stats.Volume);
        Assert.AreEqual(23, link.Stats.SendVolume);
        Assert.AreEqual(65, link.Stats.PeerGain);
        Until(() => s.Links.Any(l => l.Connected));
        Assert.IsTrue(s.Links.Single(l => l.Connected).Stats.MuteInput);
        Assert.AreEqual(s.Profile.Id, c.Profile.Read.Saved.Single().Id);
        Assert.AreEqual(2, messages.Count(m => m.Length == 6));
    }

    [TestMethod]
    public void ForgetAllCancelsInProgressApprovalAndRevokesSavedRoutes()
    {
        var p = new Profile(Path.Combine(root, "manual"));
        var c = new RelayEngine(p, new DeviceSet(), loopbackOnly:true);
        engines.Add(c);
        var s = Make("studio", true);
        var t = Address(s);
        var route = new Route("off", "default", EncodingMode.Pcm, 25);
        var first = c.Connect(t, route);
        Until(() => c.Requests.Length > 0);
        c.Requests.Single().Answer(true);
        Until(() => first.Connected);
        Assert.AreEqual(1, p.Read.Trusted.Length);
        first.Disconnect();
        Until(() => c.Links.Length == 0 && s.Links.Length == 0);
        var second = c.Connect(t, route with { Source = "mic" });
        Until(() => c.Requests.Length > 0);
        var pending = c.Requests.Single();
        Assert.AreEqual(pending.Code, s.Links.Single().PairingCode);
        c.ForgetAll();
        pending.Answer(true);
        Until(() => c.Links.Length == 0 && s.Links.Length == 0);
        Assert.IsFalse(second.Connected);
        Assert.AreEqual(1, Devices(c).Opened);
        Assert.AreEqual(0, p.Read.Routes.Count);
        Assert.AreEqual(0, p.Read.Saved.Length);
        Assert.AreEqual(0, p.Read.Trusted.Length);
    }

    [TestMethod]
    public void TcpDuplexCarriesAudioAndManualDisconnectDoesNotRedial()
    {
        var s = Make("Studio", true);
        var c = Make("Phone", reconnect:true);
        c.Profile.Update(p => p with { Transport = TransportMode.Tcp });
        var link = c.Connect(Address(s));
        Until(() => link.Connected && s.Links.Any(l => l.Connected));
        var host = s.Links.Single();
        Assert.AreEqual("TCP", link.Stats.Transport);
        Assert.AreEqual("TCP", host.Stats.Transport);
        link.Stats.PeerGain = 50;
        Until(() => host.Stats.RemoteGain == 50);
        short[] audio = Enumerable.Repeat((short)3200,Audio.Samples * 5).ToArray();
        link.Stats.Capture.Write(audio);
        host.Stats.Capture.Write(audio);
        Until(() => link.Stats.Playback.Count >= Audio.Samples && host.Stats.Playback.Count >= Audio.Samples);
        short[] block = new short[Audio.Samples];
        host.Stats.Playback.Read(block);
        Assert.AreEqual((short)1600,block[^1]);
        link.Stats.Playback.Read(block);
        Assert.AreEqual((short)3200,block[^1]);
        host.Disconnect();
        Until(() => c.Links.Length == 0 && s.Links.Length == 0);
        Assert.AreEqual("", link.Error);
    }

    [TestMethod]
    public void ExplicitDenialCancelsPendingPromptAndNeverRedials()
    {
        var p = new Profile(Path.Combine(root,"waiting"));
        p.Update(c => c with { ClientSource = "off", ClientSink = "default",AutoReconnect = true });
        var c = new RelayEngine(p, new DeviceSet(), loopbackOnly:true);
        engines.Add(c);
        var s = Make("deny", true, false);
        var link = c.Connect(Address(s));
        Until(() => c.Links.Length == 0 && s.Links.Length == 0);
        Assert.AreEqual(0, c.Requests.Length);
        Assert.AreEqual(0, Devices(c).Opened);
        StringAssert.Contains(link.Error, "拒绝");
    }

    [TestMethod]
    public void RouteOverrideSurvivesReconnectWithoutChangingOtherHosts()
    {
        var s = Make("original", true);
        var c = Make("desktop");
        var r = new Route("off","custom-monitor",EncodingMode.Opus96,35);
        var link = c.Connect(Address(s),r);
        Until(() => link.Connected);
        Assert.AreEqual("UDP",link.Stats.Transport);
        Assert.AreEqual(r,link.Route);
        Assert.AreEqual(r,c.Profile.Read.Routes[s.Profile.Id]);
        Assert.AreEqual("mic",c.Profile.Read.ClientSource);
        link.Disconnect();
        Until(() => s.Links.Length == 0 && c.Links.Length == 0);
        link = c.Connect(Address(s));
        Until(() => link.Connected);
        Assert.AreEqual(r,link.Route);
        Assert.AreEqual(2,messages.Count(m => m.Length == 6));
        var second = Make("other", true);
        var other = c.Connect(Address(second));
        Until(() => other.Connected);
        Assert.AreEqual("mic",other.Route!.Source);
        Assert.AreEqual(EncodingMode.Pcm,other.Route.Codec);
    }

    [TestMethod]
    public void PermissionIsScopedToTheSelectedInputAndOutput()
    {
        var s = Make("host", true);
        var c = Make("headset");
        var link = c.Connect(Address(s));
        Until(() => link.Connected);
        link.Disconnect();
        Until(() => s.Links.Length == 0 && c.Links.Length == 0);
        s.Profile.Update(p => p with { HostSource = "mic" });
        var second = c.Connect(Address(s));
        Until(() => second.Connected);
        Assert.AreEqual(3,messages.Count(m => m.Length == 6));
        Assert.AreEqual(2,s.Profile.Read.Trusted.Length);
        Assert.AreEqual(1,c.Profile.Read.Trusted.Length);
    }

    [TestMethod]
    public void SamePhysicalCaptureFansOutWithoutSharingBackpressure()
    {
        var dev = new DeviceSet();
        var backend = new SharedCapture(dev);
        var slow = new AudioRing();
        var fast = new AudioRing();
        using var one = backend.Open(true,"mic","slow",slow,e=>Assert.Fail(e));
        using var two = backend.Open(true,"mic","fast",fast,e=>Assert.Fail(e));
        Assert.AreEqual(1,dev.Opened);
        var source = dev.Rings.Values.Single();
        var samples = new short[Audio.Samples];
        var block = new short[Audio.Samples];
        for (short i = 1; i <= 150; i++)
        {
            samples[42] = i;
            source.Write(samples);
            fast.Read(block);
            Assert.AreEqual(i,block[42]);
        }
        Assert.IsGreaterThan(0L,slow.Overruns);
        Assert.AreEqual(0L,fast.Overruns);
        one.Dispose();
        Assert.AreEqual(0,dev.Closed);
        two.Dispose();
        Assert.AreEqual(1,dev.Closed);
    }

    [TestMethod]
    public void PauseSilencesAudioWithoutChangingUserMuteOrTearingDownTheRoute()
    {
        var s = Make("host",true);
        var c = Make("listener");
        var link = c.Connect(Address(s));
        Until(() => link.Connected && s.Links.Any(l => l.Connected));
        c.SetPaused(true);
        var live = s.Links.Single();
        link.Stats.MuteInput = true;
        live.Stats.Capture.Write(Enumerable.Repeat((short)9000, Audio.Samples*5).ToArray());
        Until(() => link.Stats.Playback.Count >= Audio.Samples);
        var block = new short[Audio.Samples];
        link.Stats.Playback.Read(block);
        Assert.AreEqual(0f,Audio.Peak(block));
        c.SetPaused(false);
        Assert.IsTrue(link.Connected && link.Stats.MuteInput && !link.Stats.Paused);
        Assert.AreEqual(2,Devices(c).Opened);
    }
}
