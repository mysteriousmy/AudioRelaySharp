using System.Runtime.InteropServices;
using Concentus.Enums;
using Microsoft.Win32.SafeHandles;

namespace Relay;

internal sealed partial class NativeOpus : SafeHandleZeroOrMinusOneIsInvalid
{
#if ARS_BUNDLED_OPUS
    // DirectPInvoke resolves these symbols at link time, without a DLL search.
    const string Library = "arsopus";
    const string EncoderControl = "ars_opus_encoder_ctl";
#else
    // Debian and Ubuntu ship the versioned SONAME without the development symlink.
    const string Library = "libopus.so.0";
    const string EncoderControl = "opus_encoder_ctl";
#endif
    readonly bool encoder;

    [LibraryImport(Library)] private static partial nint opus_get_version_string();
    [LibraryImport(Library)] private static partial nint opus_encoder_create(int rate, int channels, int application, out int error);
    [LibraryImport(Library)] private static partial nint opus_decoder_create(int rate, int channels, out int error);
    [LibraryImport(Library)] private static partial void opus_encoder_destroy(nint state);
    [LibraryImport(Library)] private static partial void opus_decoder_destroy(nint state);
    [LibraryImport(Library, EntryPoint = EncoderControl)] private static partial int opus_encoder_ctl(NativeOpus state, int request, int value);
    [LibraryImport(Library)] private static partial int opus_encode(NativeOpus state, ReadOnlySpan<short> pcm, int frames, Span<byte> data, int capacity);
    [LibraryImport(Library)] private static partial int opus_decode(NativeOpus state, ReadOnlySpan<byte> data, int size, Span<short> pcm, int frames, int fec);

    public string Version { get; }

    NativeOpus(bool encoder, int bitrate, OpusApplication application) : base(true)
    {
        Version = Marshal.PtrToStringUTF8(opus_get_version_string()) ?? "libopus";
        this.encoder = encoder;
        SetHandle(encoder ? opus_encoder_create(Audio.Rate, Audio.Channels, (int)application, out int error)
            : opus_decoder_create(Audio.Rate, Audio.Channels, out error));
        if (IsInvalid || error != 0) throw new IOException($"Opus initialization failed ({error})");
        if (!encoder) return;

        try
        {
            Set(4002, bitrate); // OPUS_SET_BITRATE
            Set(4006, 1);       // OPUS_SET_VBR
            Set(4010, 5);       // OPUS_SET_COMPLEXITY
            if (bitrate <= 32000) Set(4022, 1); // OPUS_SET_FORCE_CHANNELS
            if (application == OpusApplication.OPUS_APPLICATION_VOIP)
                Set(4024, (int)OpusSignal.OPUS_SIGNAL_VOICE);
        }
        catch { Dispose(); throw; }
    }

    internal static NativeOpus? TryCreate(bool encoder, int bitrate, OpusApplication application)
    {
#if ARS_BUNDLED_OPUS
        return new NativeOpus(encoder, bitrate, application);
#else
        if (!OperatingSystem.IsLinux() || OperatingSystem.IsAndroid()) return null;
        try { return new NativeOpus(encoder, bitrate, application); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
#endif
    }

    void Set(int request, int value)
    {
        int error = opus_encoder_ctl(this, request, value);
        if (error != 0) throw new IOException($"Opus request {request} failed ({error})");
    }

    internal int Encode(ReadOnlySpan<short> pcm, Span<byte> data, int frames)
    {
        if (!encoder || pcm.Length < frames * Audio.Channels || data.IsEmpty)
            throw new ArgumentException("Invalid Opus encoder buffers");
        int n = opus_encode(this, pcm, frames, data, data.Length);
        return n > 0 ? n : throw new IOException($"Opus encoding failed ({n})");
    }

    internal void Decode(ReadOnlySpan<byte> data, Span<short> pcm, int frames)
    {
        if (encoder || pcm.Length < frames * Audio.Channels)
            throw new ArgumentException("Invalid Opus decoder buffer");
        if (opus_decode(this, data, data.Length, pcm, frames, 0) != frames) pcm.Clear();
    }

    protected override bool ReleaseHandle()
    {
        if (encoder) opus_encoder_destroy(handle);
        else opus_decoder_destroy(handle);
        return true;
    }
}
