using System.Buffers;
using System.Buffers.Binary;
using System.Threading.Channels;

namespace Relay;

// Only one writer touches SslStream. The heartbeat runs independently of audio, including
// when the sound card is idle. A congested TCP connection must not build a long backlog.
internal sealed class Control(Link link, Stream tls, UdpMedia? udp)
{
    const int Header = 10;
    const short Ping = 0, Pong = -1, Goodbye = -2, Pause = -3, Gain = -4;
    readonly Meter meter = link.Stats;
    long sent;
    readonly Channel<ArraySegment<byte>> writes = Channel.CreateBounded<ArraySegment<byte>>(
        new BoundedChannelOptions(8) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest },
        static item => ArrayPool<byte>.Shared.Return(item.Array!, clearArray: true));

    public void Send(ReadOnlySpan<byte> packet) => Enqueue((short)packet.Length, sent++, packet);

    void Enqueue(short type, long value, ReadOnlySpan<byte> body = default)
    {
        int count = Header + body.Length;
        var data = ArrayPool<byte>.Shared.Rent(count);
        BinaryPrimitives.WriteInt16LittleEndian(data, type);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(2), value);
        body.CopyTo(data.AsSpan(Header));
        if (!writes.Writer.TryWrite(new ArraySegment<byte>(data, 0, count)))
            ArrayPool<byte>.Shared.Return(data, clearArray: true);
    }

    public async Task Run()
    {
        using var lifetime = new CancellationTokenSource();
        using var cancel = link.Token.Register(() => writes.Writer.TryComplete());
        var read = ReadLoop(lifetime.Token);
        var write = WriteLoop(lifetime.Token);
        var pulse = Pulse(lifetime.Token);
        try
        {
            var completed = await Task.WhenAny(write, read, pulse);
            await completed;
        }
        finally
        {
            writes.Writer.TryComplete();
            lifetime.Cancel();
            try { await Task.WhenAll(read, write, pulse); }
            catch (Exception) when (lifetime.IsCancellationRequested) { }
            while (writes.Reader.TryRead(out var leftover)) ArrayPool<byte>.Shared.Return(leftover.Array!, clearArray: true);
        }
    }

    async Task Pulse(CancellationToken token)
    {
        int round = 0;
        while (!token.IsCancellationRequested)
        {
            Enqueue(Ping, Environment.TickCount64);
            if (link.Route?.Send == true) Enqueue(Gain,meter.PeerGain);
            // Control may still be healthy when a Wi-Fi roam loses the UDP mapping.
            // Re-dial to re-negotiate a path, even when the source is currently silent.
            if (!link.Incoming && udp != null && ++round % 2 == 0)
            {
                if (udp.Expired(Environment.TickCount64)) throw new IOException("UDP 传输已中断");
                udp.Probe();
            }
            await Task.Delay(700, token);
        }
    }

    async Task WriteLoop(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Run completes the channel before cancelling its lifetime.
        // Completion also wakes an empty reader during link shutdown.
        while (await writes.Reader.WaitToReadAsync())
        {
            while (writes.Reader.TryRead(out var item))
            {
                try
                {
                    if (link.Token.IsCancellationRequested) continue;
                    timeout.CancelAfter(3500);
                    await tls.WriteAsync(item.AsMemory(), timeout.Token);
                }
                finally { ArrayPool<byte>.Shared.Return(item.Array!, clearArray: true); }
            }
        }
        if (!link.Token.IsCancellationRequested) return;
        var close = new byte[Header];
        BinaryPrimitives.WriteInt16LittleEndian(close, link.RetryAllowed ? Pause : Goodbye);
        timeout.CancelAfter(400);
        await tls.WriteAsync(close, timeout.Token);
    }

    async Task ReadLoop(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        var head = new byte[Header];
        var data = new byte[Audio.Bytes];
        long epoch = Environment.TickCount64;
        int count = 0;
        while (true)
        {
            timeout.CancelAfter(5500);
            await tls.ReadExactlyAsync(head, timeout.Token);
            long now = Environment.TickCount64;
            if (now - epoch >= 1000) { count = 0; epoch = now; }
            if (++count > 600) throw new InvalidDataException("控制帧过于频繁");
            short n = BinaryPrimitives.ReadInt16LittleEndian(head);
            long value = BinaryPrimitives.ReadInt64LittleEndian(head.AsSpan(2));
            switch (n)
            {
                case Ping: Enqueue(Pong, value); break;
                case Pong: meter.Rtt = (int)Math.Clamp(now - value, 0, 60000); break;
                case Gain: meter.RemoteGain = (int)Math.Clamp(value, 0, 100); break;
                case Goodbye: link.Disconnect(); return;
                case Pause: return;
                default:
                    if (udp != null || n < 1 || n > Audio.Bytes || link.Route?.Receive != true || value < 0)
                        throw new InvalidDataException("无效的音频帧");
                    await tls.ReadExactlyAsync(data.AsMemory(0, n), timeout.Token);
                    meter.Queue.Push(value, data.AsSpan(0, n));
                    meter.LastAudio = now;
                    meter.Received++;
                    break;
            }
        }
    }
}
