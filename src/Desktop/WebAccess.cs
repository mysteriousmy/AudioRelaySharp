using System.Buffers.Binary;
using System.Buffers;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Relay;

internal sealed class WebAccess(RelayEngine engine) : IDisposable
{
    // The window owns the embedded server. ConsoleLifetime would intercept SIGTERM
    // for Kestrel and leave the desktop process (and its capture devices) running.
    sealed class DesktopLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken token) => Task.CompletedTask;
        public Task StopAsync(CancellationToken token) => Task.CompletedTask;
    }

    readonly SemaphoreSlim mutex = new(1);
    WebApplication? app;
    readonly string folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
        OperatingSystem.IsMacOS() && new DirectoryInfo(AppContext.BaseDirectory).Name == "MacOS"
            ? "../Resources/Web" : "Web"));
    public async Task Set(bool enable)
    {
        await mutex.WaitAsync().ConfigureAwait(false);
        try
        {
            if (enable == (app != null)) return;
            if (!enable)
            {
                foreach (var link in engine.Links.Where(l => l.Key.StartsWith("web:"))) link.Disconnect();
                var old = app!;
                app = null;
                using var timeout = new CancellationTokenSource(2000);
                try { await old.StopAsync(timeout.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
                finally { await old.DisposeAsync().ConfigureAwait(false); }
                return;
            }
            if (!File.Exists(Path.Combine(folder, "index.html"))) throw new IOException("未找到 Web 客户端，请使用完整发布包");
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = folder });
            builder.Services.AddSingleton<IHostLifetime>(new DesktopLifetime());
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(o =>
            {
                o.AddServerHeader = false;
                o.Limits.MaxConcurrentConnections = 100;
                o.Limits.MaxConcurrentUpgradedConnections = 16;
                o.Listen(IPAddress.Any, Config.WebPort, l => l.UseHttps(engine.Profile.Certificate, https =>
                {
                    if (OperatingSystem.IsWindows() && !OperatingSystem.IsWindowsVersionAtLeast(6, 2))
                        https.SslProtocols = System.Security.Authentication.SslProtocols.Tls12;
                }));
            });
            var next = builder.Build();
            next.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10), KeepAliveTimeout = TimeSpan.FromSeconds(10) });
            next.Run(Dispatch);
            try { await next.StartAsync().ConfigureAwait(false); app = next; }
            catch { await next.DisposeAsync().ConfigureAwait(false); throw; }
        }
        finally { mutex.Release(); }
    }

    async Task Dispatch(HttpContext context)
    {
        var req = context.Request;
        var res = context.Response;
        if (!engine.Hosting || (!HttpMethods.IsGet(req.Method) && !context.WebSockets.IsWebSocketRequest)) { res.StatusCode = 404; return; }
        res.Headers.XContentTypeOptions = "nosniff";
        res.Headers.XFrameOptions = "DENY";
        res.Headers["Referrer-Policy"] = "no-referrer";
        if (req.Path == "/listen" && context.WebSockets.IsWebSocketRequest)
        {
            if (!string.Equals(req.Headers.Origin, "https://" + req.Host, StringComparison.OrdinalIgnoreCase))
            { res.StatusCode = 403; return; }
            using var ws = await context.WebSockets.AcceptWebSocketAsync();
            await Stream(context, ws);
            return;
        }

        string resource = req.Path.Value == "/" ? "index.html" : req.Path.Value!.TrimStart('/');
        if (resource.Contains("..") || resource.Contains('\\') || resource.Contains(':') || Path.IsPathRooted(resource))
        { res.StatusCode = 404; return; }
        var path = Path.Combine(folder, resource);
        string? mime = Path.GetExtension(resource) switch
        {
            ".html" => "text/html; charset=utf-8", ".js" or ".mjs" => "text/javascript",
            ".css" => "text/css", ".wasm" => "application/wasm", ".json" => "application/json",
            ".gz" => "application/gzip", ".otf" => "font/otf", ".ttf" => "font/ttf", ".dat" => "application/octet-stream",
            ".txt" => "text/plain", ".svg" => "image/svg+xml", ".png" => "image/png", _ => null
        };
        if (mime == null || !File.Exists(path)) { res.StatusCode = 404; return; }
        if (req.Headers.AcceptEncoding.ToString().Contains("br") && File.Exists(path + ".br"))
        {
            path += ".br";
            res.Headers.ContentEncoding = "br";
            res.Headers.Vary = "Accept-Encoding";
        }
        res.Headers.CacheControl = resource.StartsWith("_framework/") && resource.EndsWith(".wasm")
            ? "private, max-age=86400" : "no-cache";
        res.ContentType = mime;
        res.ContentLength = new FileInfo(path).Length;
        await res.SendFileAsync(path, context.RequestAborted);
    }

    async Task Stream(HttpContext context, WebSocket ws)
    {
        var ip = context.Connection.RemoteIpAddress!.ToString();
        var link = engine.AddBrowser(ip + ":" + context.Connection.RemotePort);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(link.Token, context.RequestAborted);
        var token = cancel.Token;
        var payload = new byte[16384];
        try
        {
            cancel.CancelAfter(12000);
            async Task<int> Read(WebSocketMessageType type)
            {
                int offset = 0;
                while (true)
                {
                    var r = await ws.ReceiveAsync(payload.AsMemory(offset), token);
                    if (r.MessageType == WebSocketMessageType.Close) throw new EndOfStreamException();
                    if (r.MessageType != type || offset + r.Count >= payload.Length) throw new InvalidDataException();
                    offset += r.Count;
                    if (r.EndOfMessage) return offset;
                }
            }
            Task Text(string value) => ws.SendAsync(Encoding.UTF8.GetBytes(value), WebSocketMessageType.Text, true, token);
            var n = await Read(WebSocketMessageType.Text);
            // The original web player sent only a direction and always used PCM.
            // New players can append a supported Opus bitrate in kbps.
            var hello = Encoding.UTF8.GetString(payload,0,n).Split(' ', 2);
            string mode = hello[0];
            if (mode is not ("listen" or "mic" or "duplex")) return;
            EncodingMode codec = EncodingMode.Pcm;
            if (hello.Length == 2 && (!int.TryParse(hello[1], out var rate) ||
                !AudioQuality.TryFromKbps(rate, out codec))) return;
            var c = engine.Profile.Read;
            var route = new Route(mode == "mic" ? "off" : c.HostSource, mode == "listen" ? "off" : c.HostSink, codec, c.BufferMs);
            if (mode != "mic" && !route.Send || mode != "listen" && !route.Receive)
            {
                await Text("disabled");
                return;
            }
            string code = RandomNumberGenerator.GetInt32(1000000).ToString("D6");
            link.Phase = "等待浏览器确认";
            link.Route = route;
            await Text("code " + code);
            cancel.CancelAfter(55000);
            using var pending = CancellationTokenSource.CreateLinkedTokenSource(token);
            var decision = engine.Approve(new("浏览器",code,mode switch { "listen"=>"收听本机", "mic"=>"发送麦克风", _=>"双向传输" },ip), pending.Token);
            var next = Read(WebSocketMessageType.Text);
            try
            {
                if (await Task.WhenAny(decision,next) == next) return;
                if (!await decision) { await Text("denied"); return; }
                await Text("approved");
                cancel.CancelAfter(15000);
                n = await next;
            }
            finally
            {
                pending.Cancel();
                if (!next.IsCompleted) cancel.Cancel();
                try { await next; } catch (Exception) { /* Cleanup after a canceled request. */ }
            }
            var stats = link.Stats = new Meter(codec);
            using var rtc = new BrowserRtc(stats, codec);
            var offer = Encoding.UTF8.GetString(payload,0,n);
            string? answer = offer.StartsWith("v=0") ? await rtc.Answer(offer,token) : null;
            await Text(answer ?? "ws");
            n = await Read(WebSocketMessageType.Text);
            bool direct = Encoding.ASCII.GetString(payload,0,n) == "rtc" && rtc.Ready;
            cancel.CancelAfter(Timeout.Infinite);
            rtc.Receiving = direct && route.Receive;
            stats.Transport = direct ? "WebRTC" : "WSS";
            stats.Volume = c.Volume;
            stats.Paused = engine.Paused;
            link.Connected = true;
            link.Name = direct ? "浏览器 · WebRTC" : "浏览器 · WSS";
            link.Phase = "已连接";
            // One 4096-frame capture callback can enqueue 18 packets in a
            // single scheduling slice. Bound queue age separately from the
            // number of packets so a fresh batch isn't mistaken for delay.
            var outbound = Channel.CreateBounded<(ArraySegment<byte> Block, long At)>(new BoundedChannelOptions(24)
            {
                SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest
            }, static b => ArrayPool<byte>.Shared.Return(b.Block.Array!, clearArray:true));
            void Queue(ReadOnlySpan<byte> bytes)
            {
                var packet = ArrayPool<byte>.Shared.Rent(bytes.Length);
                bytes.CopyTo(packet);
                if (!outbound.Writer.TryWrite((new ArraySegment<byte>(packet,0,bytes.Length), Environment.TickCount64)))
                    ArrayPool<byte>.Shared.Return(packet,clearArray:true);
            }
            uint seq = 0;
            void Send(ReadOnlySpan<byte> audio)
            {
                Span<byte> frame = stackalloc byte[Audio.Bytes + 4];
                BinaryPrimitives.WriteUInt32LittleEndian(frame, seq++);
                audio.CopyTo(frame[4..]);
                var message = frame[..(4 + audio.Length)];
                if (direct) rtc.Send(message);
                else Queue(message);
            }
            await Text(direct ? "start rtc" : "start ws");
            using var pump = new MediaPump(engine.Devices,route,"Web " + ip + " " + code,stats,Send,link.Fail);
            engine.RefreshBuffer(link);
            async Task Writer()
            {
                try
                {
                    await foreach (var (block, queuedAt) in outbound.Reader.ReadAllAsync(token))
                    {
                        try
                        {
                            // Keep the four-byte control echo even if media was stale.
                            if (block.Count == 4 || Environment.TickCount64 - queuedAt <= 30)
                                await ws.SendAsync(block.AsMemory(), WebSocketMessageType.Binary, true, token);
                        }
                        finally { ArrayPool<byte>.Shared.Return(block.Array!,clearArray:true); }
                    }
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
                { cancel.Cancel(); }
            }
            Task sending = Writer();
            try
            {
                while (!token.IsCancellationRequested)
                {
                    n = await Read(WebSocketMessageType.Binary);
                    if (n == 4)
                    {
                        int value = BinaryPrimitives.ReadInt32LittleEndian(payload);
                        if (value == -1 && !direct) Queue(payload.AsSpan(0,4));
                        else stats.Rtt = Math.Clamp(value,0,2000);
                    }
                    else if (direct || !route.Receive || !rtc.Accept(payload.AsSpan(0,n)))
                        throw new InvalidDataException();
                }
            }
            finally
            {
                rtc.Receiving = false;
                outbound.Writer.TryComplete();
                cancel.Cancel();
                await sending;
                while (outbound.Reader.TryRead(out var leftover)) ArrayPool<byte>.Shared.Return(leftover.Block.Array!,clearArray:true);
            }
        }
        catch (Exception ex) when (ex is EndOfStreamException or OperationCanceledException or WebSocketException) { }
        catch (Exception ex) { link.Error = ex.Message; }
        finally
        {
            if (ws.State == WebSocketState.Open)
            {
                using var t = new CancellationTokenSource(700);
                try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"closed",t.Token); }
                catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
            }
            engine.Remove(link);
        }
    }
    public void Dispose() => Set(false).GetAwaiter().GetResult();
}
