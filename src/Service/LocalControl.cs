using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Relay;

// Local management only. Four outstanding commands at most, one bounded
// request per connection. Use OS user identity on both ends. The endpoint
// digest disambiguates profiles, it grants no authority.
public sealed class LocalControl : IDisposable
{
    const int Clients = 4, RequestLimit = 32 * 1024, ResponseLimit = 1024 * 1024;
    const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    readonly CancellationTokenSource stop = new();
    readonly Task[] workers = new Task[Clients];

    public static void PrintVersion()
    {
        // These UTF-8 labels also identify each image to the cross-platform
        // packager. Trimming can remove all TargetFrameworkAttribute metadata.
#if NET10_0
        ReadOnlySpan<byte> edition = "Compatible  ·  .NET 10"u8;
#else
        ReadOnlySpan<byte> edition = "Standard  ·  .NET 11"u8;
#endif
        string mode = System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "NativeAOT";
        Console.WriteLine($"AudioRelaySharp {ReleaseUpdates.Installed} " +
            $"{Encoding.UTF8.GetString(edition)} · {mode} {Environment.Version} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
    }

    public static Process? StartCompanion(ProcessStartInfo info)
    {
        // A separate AppImage invocation keeps its mount alive after the parent
        // exits. An external launcher can also mount a non-executable image or
        // expose just its AppDir. In that case run the packaged sibling directly.
        if (OperatingSystem.IsLinux() &&
            Environment.GetEnvironmentVariable("APPDIR") is { Length: > 0 } mount &&
            AppContext.BaseDirectory.StartsWith(mount.TrimEnd('/') + "/", StringComparison.Ordinal) &&
            Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image && Path.IsPathFullyQualified(image))
        {
            var sibling = info.FileName;
            info.FileName = image;
            try { return Process.Start(info); }
            catch (Win32Exception e) when (e.NativeErrorCode is 2 or 8 or 13) // ENOENT, ENOEXEC, EACCES
            {
                info.FileName = sibling;
            }
        }
        return Process.Start(info);
    }

    public static string WindowEndpoint(string profile) => Endpoint(profile) + "-window";

    internal static string Endpoint(string profile)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile));
        if (OperatingSystem.IsWindows()) path = path.ToUpperInvariant();
        var bytes = Encoding.UTF8.GetBytes(Environment.UserName + "\n" + path);
        return "ars-" + Convert.ToHexString(SHA256.HashData(bytes).AsSpan(0, 16));
    }

    public LocalControl(AudioService service)
    {
        string name = Endpoint(service.Engine.Profile.DirectoryPath);
        for (int i = 0; i < workers.Length; i++)
        {
            var server = new NamedPipeServerStream(name, PipeDirection.InOut, Clients, PipeTransmissionMode.Byte, Options);
            workers[i] = Listen(server, service, stop.Token);
        }
    }

    static async Task Listen(NamedPipeServerStream server, AudioService service, CancellationToken token)
    {
        using (server)
        {
            while (!token.IsCancellationRequested)
            {
                bool accepted = false;
                try
                {
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    accepted = true;
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(4));
                    var bytes = await Read(server, RequestLimit, deadline.Token).ConfigureAwait(false);
                    var args = JsonSerializer.Deserialize(bytes, ControlJson.Default.StringArray) ?? [];
                    deadline.CancelAfter(TimeSpan.FromMinutes(2));
                    var reply = await service.ExecuteAsync(args, deadline.Token).ConfigureAwait(false);
                    var response = JsonSerializer.SerializeToUtf8Bytes(reply, ControlJson.Default.ServiceReply);
                    deadline.CancelAfter(TimeSpan.FromSeconds(4));
                    await Write(server, response, ResponseLimit, deadline.Token).ConfigureAwait(false);
                    // DisconnectNamedPipe discards unread bytes on Windows.
                    // The client closes after reading the reply. Wait for
                    // that close with a deadline, even for small responses.
                    if (OperatingSystem.IsWindows())
                    {
                        try { await server.ReadAsync(bytes.AsMemory(0, 1), deadline.Token).ConfigureAwait(false); }
                        catch (IOException) { }
                    }
                    if (reply.Ok && args is ["shutdown"]) service.Shutdown?.Invoke();
                }
                catch (Exception e) when (e is IOException or JsonException or InvalidDataException or OperationCanceledException
                    or UnauthorizedAccessException) { /* A client can terminate between any two bytes. */ }
                finally
                {
                    // A peer can close halfway through a request. IsConnected
                    // is already false for a broken pipe, but the instance
                    // still needs Disconnect before it can accept a new one.
                    if (accepted)
                    {
                        try { server.Disconnect(); }
                        catch (IOException) { }
                    }
                }
            }
        }
    }

    public static async Task<ServiceReply> SendAsync(string profile, string[] args, CancellationToken token, int connectMs = 1500)
    {
        using var pipe = new NamedPipeClientStream(".", Endpoint(profile), PipeDirection.InOut, Options);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(130));
        try { await pipe.ConnectAsync(connectMs, deadline.Token).ConfigureAwait(false); }
        catch (TimeoutException e) { throw new IOException("No service for this profile. Start AudioRelaySharp serve, tui or the desktop app.", e); }
        await Write(pipe, JsonSerializer.SerializeToUtf8Bytes(args, ControlJson.Default.StringArray), RequestLimit, deadline.Token)
            .ConfigureAwait(false);
        var data = await Read(pipe, ResponseLimit, deadline.Token).ConfigureAwait(false);
        return JsonSerializer.Deserialize(data, ControlJson.Default.ServiceReply) ?? throw new InvalidDataException();
    }

    static async ValueTask<byte[]> Read(Stream stream, int limit, CancellationToken token)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > limit) throw new InvalidDataException();
        byte[] bytes = GC.AllocateUninitializedArray<byte>(length);
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }

    static async ValueTask Write(Stream stream, byte[] body, int limit, CancellationToken token)
    {
        if (body.Length > limit) throw new InvalidDataException();
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    public void Dispose()
    {
        stop.Cancel();
        try { Task.WaitAll(workers, TimeSpan.FromSeconds(6)); }
        finally { stop.Dispose(); }
    }
}
