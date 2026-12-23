using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Relay;

public sealed class Link(string key, string name, bool incoming)
{
    public string Key { get; } = key;
    public volatile string Name = name, Phase = "正在连接", Error = "", Identity = "";
    public bool Incoming { get; } = incoming;
    public bool Browser { get; } = key.StartsWith("web:", StringComparison.Ordinal);
    public bool RemoteSends { get; internal set; }
    public bool RemoteReceives { get; internal set; }
    public volatile bool Connected;
    public volatile string PairingCode = "";
    public volatile Route? Route;
    public volatile Meter Stats = new();
    internal readonly CancellationTokenSource Stop = new();
    public CancellationToken Token => Stop.Token;
    internal volatile bool RetryAllowed;
    public void Disconnect() => Stop.Cancel();
    internal void Pause() { RetryAllowed = true; Stop.Cancel(); }
    public void Fail(string message) { Error = message; Disconnect(); }
}

public sealed class Request(string name, string code, string info, string address)
{
    public string Name => name;
    public string Address => address;
    public string Code => code;
    public string Description => info;
    internal TaskCompletionSource<bool> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Answer(bool accept) => Result.TrySetResult(accept);
}

public sealed class RelayEngine : IDisposable
{
    readonly ConcurrentDictionary<string, Link> links = new();
    readonly ConcurrentDictionary<long, UdpMedia> media = new();
    readonly ConcurrentDictionary<Request, byte> requests = new();
    readonly CancellationTokenSource quit = new();
    readonly Socket udp;
    readonly int udpPort;
    readonly IPAddress listenAddress;
    bool needsLocalPort;
    readonly Dictionary<string, ChannelMix> hostMix = new();
    readonly Lock state = new();
    readonly Task receiver;
    TcpListener? listener;
    public Profile Profile { get; }
    public IAudioBackend Backend { get; }
    public SharedCapture Devices { get; }
    public volatile bool Paused;
    public event Action<bool>? PauseChanged;
    public void SetPaused(bool pause)
    {
        Paused = pause;
        foreach (var link in links.Values) link.Stats.Paused = pause;
        PauseChanged?.Invoke(pause);
    }
    public Discovery? Radar { get; }
    public bool Hosting => Volatile.Read(ref listener) != null;
    public Func<Request, Task<bool>>? Approval { get; init; }
    public Link[] Links => links.Values.OrderBy(x => x.Key).ToArray();
    public Request[] Requests => requests.Keys.ToArray();
    public event Action<string>? Message;
    public volatile string Status = "";
    public void Report(string text) { Status = text; Message?.Invoke(text); }

    public void SetBuffer(PlaybackBuffer buffer)
    {
        Profile.Update(c => c with { BufferMs = buffer.Ms, CustomBuffer = buffer.Custom });
        RefreshBuffers();
    }

    public void SetRoute(string identity, Route? route)
    {
        if (!Config.Fingerprint(identity)) throw new ArgumentException(nameof(identity));
        Profile.Update(c =>
        {
            var routes = new Dictionary<string, Route>(c.Routes);
            if (route == null) routes.Remove(identity);
            else routes[identity] = route;
            return c with { Routes = routes };
        });
        RefreshBuffers();
    }

    public void ClearRoutes()
    {
        Profile.Update(c => c with { Routes = new() });
        RefreshBuffers();
    }

    // Playout reads this value on every packet. Device selection and encoding
    // stay fixed until the next handshake, including on a duplex link.
    void RefreshBuffers()
    {
        foreach (var link in links.Values) RefreshBuffer(link);
    }

    public void RefreshBuffer(Link link)
    {
        if (link.Route?.Receive != true) return;
        var c = Profile.Read;
        link.Stats.BufferMs = c.Routes.GetValueOrDefault(link.Identity)?.BufferMs ?? c.BufferMs;
    }

    public void ForgetAll()
    {
        // Serialize revocation with connection admission and persistence. A delayed
        // acceptance from the previous list of devices must never restore a grant.
        lock (state)
        {
            foreach (var l in links.Values) l.Disconnect();
            foreach (var request in requests.Keys) request.Answer(false);
            hostMix.Clear();
            Profile.Update(c => c with { Saved = [], Trusted = [], Routes = new() });
        }
    }

    public RelayEngine(Profile profile, IAudioBackend backend, bool discovery = true, bool loopbackOnly = false)
    {
        Profile = profile;
        Backend = backend;
        Devices = new SharedCapture(backend);
        listenAddress = loopbackOnly ? IPAddress.Loopback : IPAddress.Any;
        needsLocalPort = loopbackOnly;
        udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try { udp.Bind(new IPEndPoint(listenAddress, loopbackOnly ? 0 : profile.Read.Port)); }
        catch (SocketException) { udp.Bind(new IPEndPoint(listenAddress, 0)); }
        udpPort = ((IPEndPoint)udp.LocalEndPoint!).Port;
        udp.ReceiveBufferSize = 256 * 1024;
        udp.SendTimeout = 100;
        // On Darwin, closing the socket cannot abort a blocking UDP receive.
        // Bound the wait even if the local wake-up datagram is dropped.
        if (OperatingSystem.IsMacOS()) udp.ReceiveTimeout = 1000;
        receiver = Task.Factory.StartNew(Receive, TaskCreationOptions.LongRunning);
        if (discovery && !loopbackOnly) Radar = new Discovery(profile, () => Hosting, Report);
    }

    public void Start()
    {
        var cfg = Profile.Read;
        if (cfg.Host) Serve(true);
        if (cfg.AutoStart) foreach (var target in cfg.Saved) Connect(target);
    }

    public void Serve(bool on)
    {
        lock (state)
        {
            if (on == Hosting) return;
            if (on)
            {
                // A test peer asks the OS for a port exactly once. Keep the listener
                // bound while advertising its address to the other local test peer.
                var server = new TcpListener(listenAddress, needsLocalPort ? 0 : Profile.Read.Port);
                try
                {
                    server.Start(16);
                    if (needsLocalPort)
                    {
                        Profile.Update(c => c with { Port = ((IPEndPoint)server.LocalEndpoint).Port });
                        needsLocalPort = false;
                    }
                }
                catch { server.Stop(); throw; }
                listener = server;
                _ = Task.Run(() => Accept(server));
                Radar?.HostEnabled();
            }
            else
            {
                listener?.Stop();
                listener = null;
                foreach (var l in links.Values.Where(x => x.Incoming)) l.Pause();
            }
        }
    }

    async Task Accept(TcpListener server)
    {
        while (listener == server)
        {
            try
            {
                var tcp = await server.AcceptTcpClientAsync(quit.Token);
                string key = tcp.Client.RemoteEndPoint!.ToString()!;
                var link = new Link(key, key, true);
                lock (state)
                {
                    if (listener != server || links.Count >= 16 || !links.TryAdd(key, link)) { tcp.Dispose(); continue; }
                }
                _ = Task.Run(async () =>
                {
                    using (tcp)
                    {
                        try { await Run(tcp, link, null); }
                        catch (Exception e) { if (!link.Token.IsCancellationRequested) link.Error = e.Message; }
                        finally { Remove(link); }
                    }
                });
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                if (listener == server && !quit.IsCancellationRequested) await Task.Delay(300);
            }
        }
    }

    public Link Connect(Target target, Route? desired = null)
    {
        lock (state)
        {
            if (links.TryGetValue(target.Key, out var old)) return old;
            if (links.Count >= 16) throw new InvalidOperationException("最多同时连接 16 台设备");
            var link = new Link(target.Key, target.Name, false);
            links[target.Key] = link;
            _ = Task.Run(() => Dial(link, target, desired));
            return link;
        }
    }

    async Task Dial(Link link, Target target, Route? desired)
    {
        int delay = 300;
        try
        {
            while (!link.Token.IsCancellationRequested)
            {
                try
                {
                    using var tcp = new TcpClient(AddressFamily.InterNetwork);
                    using var attempt = CancellationTokenSource.CreateLinkedTokenSource(link.Token);
                    attempt.CancelAfter(5000);
                    link.Phase = "正在连接";
                    var found = Radar?.Devices.FirstOrDefault(d => d.Device.Id == target.Id)?.Device;
                    var address = found ?? target;
                    await tcp.ConnectAsync(IPAddress.Parse(address.Address), address.Port, attempt.Token);
                    await Run(tcp, link, target with { Address = address.Address, Port = address.Port }, desired);
                    desired = null;
                }
                catch (Exception e) when (e is AuthenticationException or InvalidDataException or CryptographicException)
                {
                    link.Error = e.Message;
                    break;
                }
                catch (Exception e)
                {
                    if (link.Token.IsCancellationRequested) break;
                    link.Error = e is OperationCanceledException ? "连接超时" : e.Message;
                }
                if (!Profile.Read.AutoReconnect || link.Token.IsCancellationRequested) break;
                if (link.Identity.Length > 0)
                {
                    target = target with { Id = link.Identity };
                    if (link.Stats.HasAudio) delay = 300;
                }
                link.Phase = "等待重连";
                await Task.Delay(delay, link.Token);
                delay = Math.Min(5000, delay * 2);
            }
        }
        catch (OperationCanceledException) { }
        finally { Remove(link); }
    }

    public async Task<bool> Approve(Request request, CancellationToken token)
    {
        if (Approval != null) return await Approval(request).WaitAsync(token);
        if (requests.Count >= 8) return false;
        requests[request] = 0;
        try { return await request.Result.Task.WaitAsync(TimeSpan.FromSeconds(45), token); }
        catch (TimeoutException) { return false; }
        finally { requests.TryRemove(request, out _); }
    }

    public Link AddBrowser(string address)
    {
        var link = new Link("web:" + address, "浏览器", true);
        lock (state)
        {
            if (!Hosting || links.Count >= 16 || !links.TryAdd(link.Key, link))
                throw new InvalidOperationException("无法建立浏览器会话");
        }
        return link;
    }

    public string? Remove(Link link)
    {
        links.TryRemove(new KeyValuePair<string, Link>(link.Key, link));
        if (link.Error.Length == 0) return null;
        string message = link.Name + " · " + link.Error;
        Report(message);
        return message;
    }

    async Task Run(TcpClient tcp, Link link, Target? target, Route? desired = null)
    {
        bool server = target == null;
        tcp.NoDelay = true;
        using var tls = new SslStream(tcp.GetStream(), false);
        // Win7's Schannel defaults predate TLS 1.2. Specify it for this connection
        // only, keeping OS protocol selection (including TLS 1.3) on newer systems.
        bool win7 = OperatingSystem.IsWindows() && !OperatingSystem.IsWindowsVersionAtLeast(6, 2);
        var protocols = win7 ? SslProtocols.Tls12 : SslProtocols.None;
        using var handshake = CancellationTokenSource.CreateLinkedTokenSource(link.Token);
        handshake.CancelAfter(10000);
        var ct = handshake.Token;
        var cfg = Profile.Read;
        var ip = ((IPEndPoint)tcp.Client.RemoteEndPoint!).Address;
        string name = Config.Clean(cfg.Name);
        Hello other;
        string fingerprint, clientId, serverId, challenge;
        Route local;
        if (server)
        {
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                { ServerCertificate = Profile.Certificate, EnabledSslProtocols = protocols }, ct);
            serverId = Profile.Id;
            challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            // 0.1 peers validate the (unused) server codec. Keep it readable by
            // those peers and advertise the whole supported set separately.
            await Write(tls, new Hello(name, cfg.HostSource != "off", cfg.HostSink != "off",
                udpPort, EncodingMode.Opus160, challenge, Transport: cfg.Transport,
                Encodings: AudioQuality.Choices.ToArray()), RelayJson.Default.Hello, ct);
            other = await Read(tls, RelayJson.Default.Hello, ct);
            if (other.PublicKey == null || other.Proof == null || other.Nonce != challenge)
                throw new AuthenticationException("缺少设备凭据");
            using var pub = ECDsa.Create();
            pub.ImportSubjectPublicKeyInfo(other.PublicKey, out int consumed);
            if (consumed != other.PublicKey.Length || !pub.VerifyData(Proof(serverId, challenge), other.Proof, HashAlgorithmName.SHA256))
                throw new AuthenticationException("设备身份验证失败");
            fingerprint = clientId = Convert.ToHexString(SHA256.HashData(other.PublicKey));
            var preferred = cfg.Preferred(fingerprint, true);
            if (OperatingSystem.IsAndroid() && preferred.Send && cfg.HostSource != preferred.Source)
                preferred = preferred with { Source = cfg.HostSource };
            local = preferred with { Source = other.Receive && cfg.HostSource != "off" ? preferred.Source : "off",
                Sink = other.Send && cfg.HostSink != "off" ? preferred.Sink : "off", Codec = other.Codec };
            await Write(tls, new Offer(local.Send, local.Receive), RelayJson.Default.Offer, ct);
        }
        else
        {
            // Self-hosted LAN identity. Pin on reconnect. Unknown identities must be compared
            // on both screens before any device is opened or media keys are accepted.
            var saved = cfg.Saved.FirstOrDefault(x => x.Key == target!.Key);
            string pin = saved?.Id ?? target!.Id;
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions {
                TargetHost = "AudioRelaySharp",
                EnabledSslProtocols = protocols,
                // Private LAN identities never need public CA downloads. Bound the
                // offline root lookup on Win7 without changing our fingerprint check.
                CertificateChainPolicy = win7 ? new X509ChainPolicy {
                    DisableCertificateDownloads = true, UrlRetrievalTimeout = TimeSpan.FromMilliseconds(250)
                } : null,
                RemoteCertificateValidationCallback = (_, cert, _, _) => cert != null &&
                    (pin.Length == 0 || cert.GetCertHashString(HashAlgorithmName.SHA256) == pin)
            }, ct);
            fingerprint = serverId = tls.RemoteCertificate!.GetCertHashString(HashAlgorithmName.SHA256);
            other = await Read(tls, RelayJson.Default.Hello, ct);
            if (other.Nonce is not { Length: 64 }) throw new InvalidDataException("无效的配对请求");
            challenge = other.Nonce;
            using var privateKey = Profile.Certificate.GetECDsaPrivateKey()!;
            var key = privateKey.ExportSubjectPublicKeyInfo();
            clientId = Convert.ToHexString(SHA256.HashData(key));
            var preferred = desired ?? cfg.Preferred(fingerprint, false);
            if (!(other.Encodings?.Contains(preferred.Codec) ?? preferred.Codec <= EncodingMode.Opus256))
                throw new InvalidDataException("共享端不支持此音质，请更新对方应用或选择 PCM、96、160、256 kbps");
            local = preferred with { Source = other.Receive ? preferred.Source : "off", Sink = other.Send ? preferred.Sink : "off" };
            await Write(tls, new Hello(name, local.Send, local.Receive, udpPort, local.Codec, challenge, key,
                privateKey.SignData(Proof(serverId, challenge), HashAlgorithmName.SHA256), cfg.Transport), RelayJson.Default.Hello, ct);
            var offer = await Read(tls, RelayJson.Default.Offer, ct);
            local = local with { Source = offer.Receive ? local.Source : "off", Sink = offer.Send ? local.Sink : "off" };
        }
        if (other.Port is <= 0 or > 65535 || !Enum.IsDefined(other.Codec) || !Enum.IsDefined(other.Transport) || !local.Send && !local.Receive)
            throw new InvalidDataException("没有可用的音频方向，请检查双方的输入与输出");
        if (fingerprint == Profile.Id) throw new InvalidDataException("不能连接本机");
        link.Name = Config.Clean(other.Name);
        link.RemoteSends = other.Send;
        link.RemoteReceives = other.Receive;
        link.Phase = "等待确认";
        link.Route = local;
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(serverId + clientId + challenge));
        string code = (BinaryPrimitives.ReadUInt32LittleEndian(hash) % 1000000).ToString("D6");
        link.PairingCode = code;
        handshake.CancelAfter(55000);
        string scope = $"{fingerprint}.{local.Source.Length}.{local.Source}.{local.Sink}";
        bool trusted = cfg.Trusted.Contains(scope);
        var prompt = new Request(link.Name, code, local.Send && local.Receive ? "双向传输" :
            local.Send ? "发送本机音频" : "接收音频", ip.ToString());
        // Read the peer's choice while the local prompt is open. Cancellation and rejection
        // on either screen must also dismiss the other one before any audio is opened.
        using (var promptTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            var decision = trusted ? Task.FromResult(true) : Approve(prompt, promptTimeout.Token);
            var response = ReadDecision(tls, ct);
            try
            {
                if (await Task.WhenAny(response, decision) == response && !await response)
                    throw new AuthenticationException("对方拒绝了配对");
                bool agreed = await decision;
                await tls.WriteAsync(new byte[] { agreed ? (byte)1 : (byte)0 }, ct);
                if (!agreed) throw new AuthenticationException("配对已取消");
                if (!await response) throw new AuthenticationException("对方拒绝了配对");
            }
            finally
            {
                promptTimeout.Cancel();
                if (!response.IsCompleted) handshake.Cancel();
                try { await response; } catch (Exception) { /* Original error propagates above. */ }
            }
        }
        link.PairingCode = "";
        Welcome accepted;
        handshake.CancelAfter(8000);
        if (server)
        {
            accepted = new Welcome(BinaryPrimitives.ReadInt64LittleEndian(RandomNumberGenerator.GetBytes(8)),
                RandomNumberGenerator.GetBytes(64));
            await Write(tls, accepted, RelayJson.Default.Welcome, ct);
        }
        else
        {
            accepted = await Read(tls, RelayJson.Default.Welcome, ct);
            if (accepted.Keys is not { Length: 64 }) throw new InvalidDataException("会话密钥无效");
        }
        var mix = link.Stats.Mix;
        if (link.Identity != fingerprint) mix.Volume = cfg.Volume;
        lock (state)
        {
            ct.ThrowIfCancellationRequested();
            link.Identity = fingerprint;
            if (!trusted || desired != null || target != null && !cfg.Saved.Any(x => x.Id == fingerprint && x.Key == target.Key))
                Profile.Update(c => c with
                {
                    Routes = desired == null ? c.Routes : new(c.Routes) { [fingerprint] = desired },
                    Trusted = c.Trusted.Append(scope).Distinct().TakeLast(128).ToArray(),
                    Saved = target == null ? c.Saved : c.Saved.Where(t => t.Id != fingerprint && t.Key != target.Key)
                        .Append(target with { Id = fingerprint, Name = link.Name }).TakeLast(16).ToArray()
                });
            if (server)
            {
                if (hostMix.Count >= 128)
                    foreach (var expired in hostMix.Keys.Except(Profile.Read.Trusted).ToArray()) hostMix.Remove(expired);
                if (trusted && hostMix.TryGetValue(scope, out var remembered)) mix = remembered;
                else hostMix[scope] = mix;
            }
        }

        // Fresh timing and codec state on every transport, with the same local mixer.
        var meter = link.Stats = new Meter(local.Codec) { Mix = mix };
        meter.Paused = Paused;
        using var transport = new UdpMedia(udp, new IPEndPoint(ip, other.Port), accepted.Session, accepted.Keys, server, meter);
        CryptographicOperations.ZeroMemory(accepted.Keys);
        transport.Listening = local.Receive;
        if (!media.TryAdd(accepted.Session, transport)) throw new InvalidDataException("重复的会话");
        try
        {
            var mode = (TransportMode)Math.Max((int)cfg.Transport, (int)other.Transport);
            var direct = await transport.Negotiate(tls, mode, ct);
            ct.ThrowIfCancellationRequested();
            handshake.CancelAfter(Timeout.Infinite);
            if (!direct) media.TryRemove(accepted.Session, out _);
            meter.Transport = direct ? "UDP" : "TCP";
            var control = new Control(link, tls, direct ? transport : null);
            // A device can report failure synchronously from Open or on its audio thread.
            link.Error = "";
            using var pump = new MediaPump(Devices, local, link.Name + " · " + fingerprint[..4], meter,
                direct ? transport.Send : control.Send, link.Fail);
            RefreshBuffer(link);
            link.Connected = true;
            link.Phase = "已连接 · " + meter.Transport;
            await control.Run();
        }
        finally { link.Connected = false; media.TryRemove(accepted.Session, out _); }
    }

    static async Task<bool> ReadDecision(Stream stream, CancellationToken token)
    {
        var data = new byte[1];
        await stream.ReadExactlyAsync(data, token);
        return data[0] == 1;
    }

    static byte[] Proof(string id, string nonce) => Encoding.ASCII.GetBytes("ARS1|" + id + "|" + nonce);

    static async Task Write<T>(Stream stream, T value, JsonTypeInfo<T> type, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, type);
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await stream.WriteAsync(header, token);
        await stream.WriteAsync(bytes, token);
    }

    static async Task<T> Read<T>(Stream stream, JsonTypeInfo<T> type, CancellationToken token)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, token);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 1 or > 4096) throw new InvalidDataException("控制帧长度错误");
        var data = new byte[length];
        await stream.ReadExactlyAsync(data, token);
        return JsonSerializer.Deserialize(data, type) ?? throw new InvalidDataException("控制帧无效");
    }

    void Receive()
    {
        var bytes = new byte[DatagramCipher.Max + 1];
        var sender = new SocketAddress(AddressFamily.InterNetwork);
        while (!quit.IsCancellationRequested)
        {
            try
            {
                int size = udp.ReceiveFrom(bytes, SocketFlags.None, sender);
                if (size is <= 32 or > DatagramCipher.Max) continue;
                if (media.TryGetValue(BinaryPrimitives.ReadInt64LittleEndian(bytes), out var pipe))
                    pipe.Receive(sender, bytes.AsSpan(0, size));
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.TimedOut or SocketError.WouldBlock) { }
            catch (SocketException) { if (!quit.IsCancellationRequested) Thread.Sleep(5); }
        }
    }

    public void Dispose()
    {
        quit.Cancel();
        if (OperatingSystem.IsMacOS() && !receiver.IsCompleted)
        {
            // Wake our own receive thread before disposing its handle. A one-byte
            // datagram is always ignored, even if it arrives during a live stream.
            try { udp.SendTo("\0"u8, new IPEndPoint(IPAddress.Loopback, udpPort)); }
            catch (SocketException) { /* ReceiveTimeout is the fallback. */ }
            catch (ObjectDisposedException) { }
        }
        Serve(false);
        Radar?.Dispose();
        foreach (var link in links.Values) link.Disconnect();
        udp.Dispose();
        receiver.Wait(1000);
        SpinWait.SpinUntil(() => links.IsEmpty, 2000);
        Profile.Certificate.Dispose();
    }
}
