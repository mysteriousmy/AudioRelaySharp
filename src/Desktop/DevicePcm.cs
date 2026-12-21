namespace Relay;

// WASAPI loopback and AUHAL capture run at the hardware clock. Keep the filter
// and fractional position across callbacks. A 48 kHz device needs no resampler.
internal sealed class DevicePcm
{
    const int BatchFrames = 2048;
    readonly int channels, rate, taps, phases;
    readonly float[] kernel = [], historyL = [], historyR = [];
    readonly (float Left, float Right)[] mix = [];
    readonly short[] samples = new short[BatchFrames * 2];
    int head, next;

    internal DevicePcm(int rate, int channels, uint speakerMask = 0)
    {
        if (channels is < 1 or > 8 || rate is < 8000 or > 384000)
            throw new IOException("Unsupported device sample rate or channel count");
        this.channels = channels;
        this.rate = rate;
        if (channels > 2) mix = StereoMix(channels, speakerMask);
        if (rate == Audio.Rate) return;

        // Windowed sinc. The cutoff follows the lower Nyquist frequency when downsampling.
        // 44.1 kHz uses 160 exact phases. Bound the table for unusual clock rates.
        int gcd = rate, rest = Audio.Rate;
        while (rest != 0) (gcd, rest) = (rest, gcd % rest);
        phases = Math.Min(1024, Audio.Rate / gcd);
        taps = 64 * Math.Max(1, (int)Math.Ceiling((double)rate / Audio.Rate));
        kernel = new float[phases * taps];
        historyL = new float[taps * 2];
        historyR = new float[taps * 2];
        double cutoff = 0.94 * Math.Min(1, (double)Audio.Rate / rate);
        for (int p = 0; p < phases; p++)
        {
            double sum = 0;
            for (int i = 0; i < taps; i++)
            {
                double angle = 2 * Math.PI * i / (taps - 1);
                double window = 0.42 - 0.5 * Math.Cos(angle) + 0.08 * Math.Cos(2 * angle);
                double x = Math.PI * cutoff * (i + (double)p / phases - taps / 2);
                double value = window * (Math.Abs(x) < 1e-12 ? 1 : Math.Sin(x) / x);
                kernel[p * taps + i] = (float)value;
                sum += value;
            }
            for (int i = 0; i < taps; i++) kernel[p * taps + i] /= (float)sum;
        }
    }

    // WAVEFORMATEXTENSIBLE interleaves speakers in ascending mask order.
    // Fold center and surround down at -3 dB, omit LFE and reserve headroom.
    static (float, float)[] StereoMix(int count, uint mask)
    {
        if (mask == 0)
            mask = count switch { 3 => 7u, 4 => 0x33u, 5 => 0x37u, 6 => 0x3Fu, 7 => 0x70Fu, _ => 0x63Fu };
        if (System.Numerics.BitOperations.PopCount(mask) != count)
            throw new IOException("Invalid WASAPI speaker mask");
        var weights = new (float Left, float Right)[count];
        float l = 0, r = 0;
        const float side = 0.70710678f;
        for (int i = 0; i < count; i++, mask &= mask - 1)
        {
            weights[i] = System.Numerics.BitOperations.TrailingZeroCount(mask) switch
            {
                0 => (1, 0), 1 => (0, 1), 3 => (0, 0),
                4 or 6 or 9 or 12 or 15 => (side, 0),
                5 or 7 or 10 or 14 or 17 => (0, side),
                _ => (side, side)
            };
            l += weights[i].Left;
            r += weights[i].Right;
        }
        float scale = 1 / Math.Max(1, Math.Max(l, r));
        for (int i = 0; i < count; i++)
            weights[i] = (weights[i].Left * scale, weights[i].Right * scale);
        return weights;
    }

    internal void Silence(int frames, AudioRing ring)
    {
        Span<float> zero = stackalloc float[Audio.Samples];
        zero.Clear();
        while (frames > 0)
        {
            int n = Math.Min(frames, zero.Length / channels);
            Capture(zero[..(n * channels)], ring);
            frames -= n;
        }
    }

    static short Quantize(float value) => float.IsFinite(value)
        ? (short)Math.Clamp(MathF.Round(value * 32768f), short.MinValue, short.MaxValue) : (short)0;

    internal void Capture(ReadOnlySpan<float> input, AudioRing ring)
    {
        if (input.Length % channels != 0) throw new ArgumentException("Partial audio frame", nameof(input));
        int n = 0;
        for (int i = 0; i < input.Length; i += channels)
        {
            float left = input[i], right = input[i + channels - 1];
            if (channels > 2)
            {
                left = right = 0;
                for (int c = 0; c < channels; c++)
                {
                    float sample = input[i + c];
                    if (!float.IsFinite(sample)) continue;
                    left += sample * mix[c].Left;
                    right += sample * mix[c].Right;
                }
            }
            if (rate == Audio.Rate)
            {
                samples[n++] = Quantize(left);
                samples[n++] = Quantize(right);
                if (n == samples.Length) { ring.Write(samples); n = 0; }
                continue;
            }
            if (--head < 0) head = taps - 1;
            historyL[head] = historyL[head + taps] = float.IsFinite(left) ? left : 0;
            historyR[head] = historyR[head + taps] = float.IsFinite(right) ? right : 0;
            for (; next < Audio.Rate; next += rate)
            {
                int offset = next * phases / Audio.Rate * taps;
                float l = 0, r = 0;
                for (int k = 0; k < taps; k++)
                {
                    float coefficient = kernel[offset + k];
                    l += historyL[head + k] * coefficient;
                    r += historyR[head + k] * coefficient;
                }
                samples[n++] = Quantize(l);
                samples[n++] = Quantize(r);
                if (n == samples.Length) { ring.Write(samples); n = 0; }
            }
            next -= Audio.Rate;
        }
        if (n != 0) ring.Write(samples.AsSpan(0, n));
    }

    // AUHAL converts our 48 kHz output to the active hardware rate. Underruns are zero-filled by AudioRing.
    internal static void Play(Span<float> output, int channels, Span<short> scratch, AudioRing ring)
    {
        scratch = scratch[..(output.Length / channels * 2)];
        ring.ReadPlayback(scratch);
        if (channels == 2)
        {
            for (int i = 0; i < output.Length; i++) output[i] = scratch[i] * (1f / 32768);
        }
        else
        {
            for (int i = 0; i < output.Length; i++) output[i] = (scratch[2*i] + scratch[2*i + 1]) * (1f / 65536);
        }
    }
}
