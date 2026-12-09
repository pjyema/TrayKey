// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Dsp;
using NAudio.Wave;

namespace TrayKey.Audio;

/// <summary>Turns interleaved device-format bytes into mono float samples at a fixed target rate.</summary>
/// <remarks>
/// Separate from capture on purpose: it holds no device handles, so the byte-format-to-model-input conversion can be tested without an
/// audio endpoint. It is the stage most likely to be silently wrong (a mix format can be 44.1/48/96 kHz, float32 or 16/24/32-bit PCM,
/// stereo or 5.1) and a bug here looks like "the model is bad". Not thread-safe: one instance per capture stream.
/// </remarks>
public sealed class MonoResampler
{
    private readonly WaveFormat sourceFormat;
    private readonly int bytesPerSample;
    private readonly bool isFloat;
    private readonly WdlResampler? resampler;
    private readonly double rateRatio;

    private float[] monoScratch = [];
    private float[] outputScratch = [];

    public MonoResampler(WaveFormat sourceFormat, int targetSampleRate)
    {
        ArgumentNullException.ThrowIfNull(sourceFormat);
        ArgumentOutOfRangeException.ThrowIfLessThan(targetSampleRate, 1);

        // WASAPI hands back WAVE_FORMAT_EXTENSIBLE for most mix formats; unwrap it so that the
        // encoding check below sees IeeeFloat or Pcm rather than Extensible.
        if (sourceFormat is WaveFormatExtensible extensible)
        {
            sourceFormat = extensible.ToStandardWaveFormat();
        }

        this.sourceFormat = sourceFormat;
        TargetSampleRate = targetSampleRate;

        isFloat = sourceFormat.Encoding == WaveFormatEncoding.IeeeFloat;
        bytesPerSample = sourceFormat.BitsPerSample / 8;

        if (!isFloat && sourceFormat.Encoding != WaveFormatEncoding.Pcm)
        {
            throw new NotSupportedException(
                $"Unsupported capture encoding {sourceFormat.Encoding}. Expected IeeeFloat or Pcm.");
        }

        if (bytesPerSample is not (2 or 3 or 4))
        {
            throw new NotSupportedException(
                $"Unsupported bit depth {sourceFormat.BitsPerSample}. Expected 16, 24 or 32.");
        }

        rateRatio = (double)targetSampleRate / sourceFormat.SampleRate;

        if (sourceFormat.SampleRate != targetSampleRate)
        {
            resampler = new WdlResampler();
            // Sinc interpolation: this runs twice a second on a few thousand samples, so the
            // cheaper modes would save nothing measurable while risking aliasing in exactly the
            // upper harmonics a chroma model cares about.
            resampler.SetMode(interp: true, filtercnt: 1, sinc: true, sinc_size: 64, sinc_interpsize: 32);
            resampler.SetFilterParms();
            resampler.SetFeedMode(wantInputDriven: true);
            resampler.SetRates(sourceFormat.SampleRate, targetSampleRate);
        }
    }

    public int TargetSampleRate { get; }

    public bool IsPassthrough => resampler is null;

    /// <summary>Converts one block of captured bytes. When WASAPI flagged the packet silent its contents are undefined and treated as zeros, but
    /// the samples are still emitted: dropping them would shorten the timeline and corrupt tempo estimation. The span returned points into
    /// an internal buffer and is valid only until the next call.</summary>
    public ReadOnlySpan<float> Process(ReadOnlySpan<byte> input, bool silent = false)
    {
        int frameCount = input.Length / sourceFormat.BlockAlign;
        if (frameCount == 0)
        {
            return ReadOnlySpan<float>.Empty;
        }

        EnsureCapacity(ref monoScratch, frameCount);
        Span<float> mono = monoScratch.AsSpan(0, frameCount);

        if (silent)
        {
            mono.Clear();
        }
        else
        {
            DownmixToMono(input, mono);
            ZeroNonFinite(mono);
        }

        if (resampler is null)
        {
            return mono;
        }

        return Resample(mono);
    }

    /// <summary>A player can write a NaN or an infinity into a float stream. One would poison the sinc filter's history and every running
    /// average downstream for good, so it becomes silence here, as on the microphone path.</summary>
    private static void ZeroNonFinite(Span<float> mono)
    {
        for (int i = 0; i < mono.Length; i++)
        {
            if (!float.IsFinite(mono[i]))
            {
                mono[i] = 0f;
            }
        }
    }

    private void DownmixToMono(ReadOnlySpan<byte> input, Span<float> mono)
    {
        int channels = sourceFormat.Channels;
        int blockAlign = sourceFormat.BlockAlign;
        float scale = 1f / channels;

        for (int frame = 0; frame < mono.Length; frame++)
        {
            ReadOnlySpan<byte> frameBytes = input.Slice(frame * blockAlign, blockAlign);
            float sum = 0f;
            for (int channel = 0; channel < channels; channel++)
            {
                sum += ReadSample(frameBytes.Slice(channel * bytesPerSample, bytesPerSample));
            }

            mono[frame] = sum * scale;
        }
    }

    private float ReadSample(ReadOnlySpan<byte> bytes)
    {
        if (isFloat)
        {
            return BitConverter.ToSingle(bytes);
        }

        switch (bytesPerSample)
        {
            case 2:
                return BitConverter.ToInt16(bytes) / 32768f;

            case 3:
                // 24-bit PCM is little-endian three-byte two's complement. Shift left into the
                // top of an int and arithmetic-shift back to sign-extend.
                int packed = (bytes[2] << 24) | (bytes[1] << 16) | (bytes[0] << 8);
                return (packed >> 8) / 8388608f;

            default:
                return BitConverter.ToInt32(bytes) / 2147483648f;
        }
    }

    private ReadOnlySpan<float> Resample(ReadOnlySpan<float> mono)
    {
        // In input-driven mode the first argument is how many input samples we have, and the
        // return value is how many the resampler actually wants right now.
        int wanted = resampler!.ResamplePrepare(mono.Length, nch: 1, out Span<float> resamplerInput);
        int toCopy = Math.Min(wanted, mono.Length);
        mono[..toCopy].CopyTo(resamplerInput);

        // Ratio plus slack: the sinc filter can flush more than the steady-state count when its
        // internal history drains.
        int maxOutput = (int)Math.Ceiling(mono.Length * rateRatio) + 64;
        EnsureCapacity(ref outputScratch, maxOutput);

        int produced = resampler.ResampleOut(
            outputScratch.AsSpan(0, maxOutput), toCopy, maxOutput, nch: 1);

        return outputScratch.AsSpan(0, produced);
    }

    private static void EnsureCapacity(ref float[] buffer, int required)
    {
        if (buffer.Length < required)
        {
            buffer = new float[required];
        }
    }
}
