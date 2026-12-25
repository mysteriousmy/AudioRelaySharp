using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public sealed class WriterStopTests
{
    sealed class Duplex(bool blocked = false) : MemoryStream
    {
        public readonly TaskCompletionSource FirstWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource PeerGone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Sends;
        public short LastType;

        public override async ValueTask<int> ReadAsync(Memory<byte> bytes, CancellationToken token = default)
        {
            await PeerGone.Task.WaitAsync(token);
            return 0;
        }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken token = default)
        {
            Interlocked.Increment(ref Sends);
            LastType = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.Span);
            FirstWrite.TrySetResult();
            if (blocked) await Task.Delay(Timeout.Infinite, token);
        }
    }

    [TestMethod]
    public async Task LocalStopWhileEmptyDrainsAndSignalsClose()
    {
        for (int i = 0; i < 32; i++)
        {
            var link = new Link("id", "local", true);
            using var socket = new Duplex();
            var loop = new Control(link, socket, null).Run();
            await socket.FirstWrite.Task.WaitAsync(TimeSpan.FromSeconds(2));
            link.Disconnect();
            await loop.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.IsTrue(socket.Sends >= 2);
            Assert.AreEqual((short)-2, socket.LastType); // Goodbye
        }
    }

    [TestMethod]
    public async Task RemoteEofWithIdleWriterCompletes()
    {
        for (int i = 0; i < 32; i++)
        {
            var link = new Link("id", "peer", false);
            using var socket = new Duplex();
            var loop = new Control(link, socket, null).Run();
            await socket.FirstWrite.Task.WaitAsync(TimeSpan.FromSeconds(2));
            socket.PeerGone.SetResult();
            await Assert.ThrowsAsync<EndOfStreamException>(() => loop.WaitAsync(TimeSpan.FromSeconds(2)));
        }
    }

    [TestMethod]
    public async Task BlockedWriteTimesOutWithFullQueue()
    {
        var link = new Link("id", "blocked", false);
        using var socket = new Duplex(true);
        var control = new Control(link, socket, null);
        var loop = control.Run();
        await socket.FirstWrite.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var payload = new byte[80];
        for (int i = 0; i < 400; i++) control.Send(payload);
        await Assert.ThrowsAsync<OperationCanceledException>(() => loop.WaitAsync(TimeSpan.FromSeconds(7)));
    }
}
