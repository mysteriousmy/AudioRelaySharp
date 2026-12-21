using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Relay;

internal static partial class LinuxAudio
{
    [LibraryImport("libpipewire-0.3.so.0")]
    private static partial nint pw_get_library_version();

    public static IAudioBackend Create()
    {
        string? requested = Environment.GetEnvironmentVariable("ARS_LINUX_AUDIO");
        if (requested == "pulse") return new PulseAudioBackend();
        if (requested == "pipewire") return new PipeWireBackend();

        string? dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        string? remote = Environment.GetEnvironmentVariable("PIPEWIRE_REMOTE");
        string? pwDir = Environment.GetEnvironmentVariable("PIPEWIRE_RUNTIME_DIR") ?? dir;
        // On older desktops PipeWire may be installed only for screen sharing.
        // Do not run a helper process or start an audio daemon at app launch.
        if (string.IsNullOrEmpty(remote) && pwDir != null && !File.Exists(Path.Combine(pwDir, "pipewire-0")) &&
            (Environment.GetEnvironmentVariable("PULSE_SERVER") != null ||
             dir != null && File.Exists(Path.Combine(dir, "pulse", "native"))))
            return new PulseAudioBackend();
        try
        {
            if (Version.TryParse(Marshal.PtrToStringUTF8(pw_get_library_version()), out var v) &&
                v >= new Version(0, 3, 50)) return new PipeWireBackend();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        return new PulseAudioBackend();
    }
}

// pactl is only used on the control path. Playback and recording talk directly to libpulse.
internal sealed class PulseAudioBackend : IAudioBackend
{
    static string Control(params string[] arguments)
    {
        var info = new ProcessStartInfo("pactl")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.Environment["LC_ALL"] = "C";
        foreach (string arg in arguments) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException("pactl unavailable");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(2500))
        {
            process.Kill();
            throw new IOException("PulseAudio · pactl timeout");
        }
        if (process.ExitCode != 0) throw new IOException("PulseAudio · " + error.GetAwaiter().GetResult().Trim());
        return output.GetAwaiter().GetResult().Trim();
    }

    public IReadOnlyList<Device> Devices()
    {
        var devices = PipeWireBackend.StandardDevices();
        try
        {
            foreach (string type in new[] { "sinks", "sources" })
                foreach (string line in Control("list", "short", type).Split('\n'))
                {
                    var columns = line.Split('\t');
                    if (columns.Length < 2 || columns[1].StartsWith("ars.")) continue;
                    string name = columns[1];
                    if (type == "sinks")
                    {
                        devices.Add(new("out:" + name, name, false));
                        devices.Add(new("loop:" + name, "监听 · " + name, true));
                    }
                    else if (!name.EndsWith(".monitor")) devices.Add(new("in:" + name, name, true));
                }
        }
        catch (Exception ex) when (ex is Win32Exception or IOException) { }
        return devices;
    }

    public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
        => new Route(capture, id, peer, ring, fail);

    sealed class Route : IDisposable
    {
        readonly Stack<(uint Id, string Module, string Node)> modules = new();
        readonly PulseStream? stream;
        public Route(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
        {
            try
            {
                if (id == "virtual")
                {
                    string name = AudioNode.Name(peer, capture);
                    string sink = capture ? name : name + ".bus";
                    // Only alphanumerics and fixed punctuation reach the module parser.
                    string title = new(peer.Where(char.IsLetterOrDigit).Take(22).ToArray());
                    string label = $"AudioRelaySharp_{title}_{name[^6..]}";
                    Load("module-null-sink", "sink_name=" + sink, "rate=48000", "channels=2",
                        "sink_properties=device.description=" + label + (capture ? "" : "_bus"));
                    stream = new PulseStream(capture, capture ? sink + ".monitor" : sink, peer, ring, fail);
                    stream.WaitForConnection();
                    // PA 11 starts a null sink with a two-second clock interval. Reset
                    // only our new sink after negotiating latency. A remapped source
                    // inherits the master's max rewind at attach time, so add it last.
                    Control("suspend-sink", sink, "1");
                    Control("suspend-sink", sink, "0");
                    if (!capture)
                        Load("module-remap-source", "source_name=" + name, "master=" + sink + ".monitor",
                            "source_properties=device.description=" + label);
                    return;
                }
                string? device = id switch
                {
                    "mic" or "default" => null,
                    "monitor" => "@DEFAULT_MONITOR@",
                    _ when id.StartsWith("out:") => id[4..],
                    _ when id.StartsWith("in:") => id[3..],
                    _ when id.StartsWith("loop:") => id[5..] + ".monitor",
                    _ => throw new IOException("PulseAudio · unknown route")
                };
                stream = new PulseStream(capture, device, peer, ring, fail);
            }
            catch { Dispose(); throw; }
        }

        void Load(string module, string node, params string[] args)
        {
            uint id = uint.Parse(Control(["load-module", module, node, .. args]), CultureInfo.InvariantCulture);
            modules.Push((id, module, node));
        }

        public void Dispose()
        {
            stream?.Dispose();
            if (modules.Count == 0) return;
            // Module IDs may be reused after the server has restarted. Never
            // unload an unrelated module that inherited an old ID.
            string[] current;
            try { current = Control("list", "short", "modules").Split('\n'); }
            catch (Exception ex) when (ex is IOException or Win32Exception) { return; }
            while (modules.TryPop(out var owned))
            {
                string id = owned.Id.ToString(CultureInfo.InvariantCulture);
                if (!current.Any(line => line.StartsWith($"{id}\t{owned.Module}\t", StringComparison.Ordinal) &&
                    line.Split('\t')[2].Split(' ').Contains(owned.Node))) continue;
                try { Control("unload-module", id); }
                catch (Exception ex) when (ex is IOException or Win32Exception) { }
            }
        }
    }
}
