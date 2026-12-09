// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Wave;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>
/// The conversion from device bytes to model input is the stage most likely to be silently wrong -
/// a mix format can be 44.1/48/96 kHz, float32 or 16/24/32-bit PCM, stereo or more. A bug here
/// presents as "the model is bad", so it is tested across every format combination directly.
/// </summary>
public class MonoResamplerTests
{
    private const int TargetRate = 22050;

    public static TheoryData<WaveFormat> DeviceFormats() =>
    [
        WaveFormat.CreateIeeeFloatWaveFormat(48000, 2),
        WaveFormat.CreateIeeeFloatWaveFormat(44100, 2),
        WaveFormat.CreateIeeeFloatWaveFormat(96000, 2),
        WaveFormat.CreateIeeeFloatWaveFormat(48000, 6),
        new WaveFormat(44100, 16, 2),
        new WaveFormat(48000, 24, 2),
        new WaveFormat(48000, 32, 2),
        new WaveFormat(22050, 16, 1),
    ];

    [Theory]
    [MemberData(nameof(DeviceFormats))]
    public void Process_ProducesRoughlyTheExpectedNumberOfSamples(WaveFormat format)
    {
        var resampler = new MonoResampler(format, TargetRate);
        float[] mono = ToneFixtures.Sine(440f, format.SampleRate, seconds: 1.0);
        byte[] input = ToneFixtures.ToInterleavedBytes(mono, format);

        int produced = resampler.Process(input).Length;

        // One second in, so about one second out. The tolerance covers the sinc filter's warm-up,
        // which withholds a few samples on the very first block.
        Assert.InRange(produced, TargetRate - 200, TargetRate + 200);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Process_TurnsANonFiniteSampleIntoSilence_SoNothingDownstreamIsPoisoned(float bad)
    {
        WaveFormat format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var resampler = new MonoResampler(format, TargetRate);
        float[] mono = ToneFixtures.Sine(440f, format.SampleRate, seconds: 0.5, amplitude: 0.5f);
        mono[1000] = bad;
        byte[] input = ToneFixtures.ToInterleavedBytes(mono, format);

        ReadOnlySpan<float> first = resampler.Process(input);
        Assert.False(first.IsEmpty);
        foreach (float sample in first)
        {
            Assert.True(float.IsFinite(sample));
        }

        // The filter's history must be clean too: the next, clean block stays finite.
        foreach (float sample in resampler.Process(ToneFixtures.ToInterleavedBytes(ToneFixtures.Sine(440f, format.SampleRate, seconds: 0.5), format)))
        {
            Assert.True(float.IsFinite(sample));
        }
    }

    [Theory]
    [MemberData(nameof(DeviceFormats))]
    public void Process_PreservesSignalLevelAcrossEveryDeviceFormat(WaveFormat format)
    {
        var resampler = new MonoResampler(format, TargetRate);
        float[] mono = ToneFixtures.Sine(440f, format.SampleRate, seconds: 1.0, amplitude: 0.5f);
        byte[] input = ToneFixtures.ToInterleavedBytes(mono, format);

        ReadOnlySpan<float> output = resampler.Process(input);
        float rms = SignalLevel.Rms(output);

        // A 0.5-amplitude sine has RMS 0.5/sqrt(2) ~= 0.354. Getting this wrong by a factor of
        // two or 256 is what a bit-depth or sign-extension bug looks like.
        Assert.InRange(rms, 0.33f, 0.37f);
    }

    [Theory]
    [MemberData(nameof(DeviceFormats))]
    public void Process_PreservesFrequencyAcrossEveryDeviceFormat(WaveFormat format)
    {
        var resampler = new MonoResampler(format, TargetRate);
        float[] mono = ToneFixtures.Sine(440f, format.SampleRate, seconds: 1.0);
        byte[] input = ToneFixtures.ToInterleavedBytes(mono, format);

        ReadOnlySpan<float> output = resampler.Process(input);

        // Counting zero crossings is a crude pitch check, but it is exactly the thing that breaks
        // when a rate ratio is inverted: 440 Hz would become 880 or 220 and the key would shift
        // by an octave without any other symptom.
        int crossings = 0;
        for (int i = 1; i < output.Length; i++)
        {
            if ((output[i - 1] < 0f) != (output[i] < 0f))
            {
                crossings++;
            }
        }

        double measuredHz = crossings / 2.0 * (TargetRate / (double)output.Length);
        Assert.InRange(measuredHz, 430, 450);
    }

    [Fact]
    public void Process_DownmixesChannelsRatherThanTakingOnlyTheFirst()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(TargetRate, 2);
        var resampler = new MonoResampler(format, TargetRate);

        // Hard-panned opposite constants: an average gives zero, taking channel 0 gives +1.
        var input = new byte[2 * 4 * 100];
        for (int frame = 0; frame < 100; frame++)
        {
            BitConverter.TryWriteBytes(input.AsSpan((frame * 8) + 0, 4), 1.0f);
            BitConverter.TryWriteBytes(input.AsSpan((frame * 8) + 4, 4), -1.0f);
        }

        ReadOnlySpan<float> output = resampler.Process(input);

        Assert.All(output.ToArray(), sample => Assert.Equal(0f, sample, 5));
    }

    [Fact]
    public void Process_TreatsSilentFlaggedPacketsAsZerosWithoutDroppingThem()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(TargetRate, 2);
        var resampler = new MonoResampler(format, TargetRate);
        float[] loud = ToneFixtures.Sine(440f, TargetRate, seconds: 0.1, amplitude: 1.0f);
        byte[] input = ToneFixtures.ToInterleavedBytes(loud, format);

        ReadOnlySpan<float> output = resampler.Process(input, silent: true);

        // The samples must still be emitted - dropping them would shorten the timeline and
        // corrupt tempo estimation - but their content must be ignored.
        Assert.Equal(loud.Length, output.Length);
        Assert.True(SignalLevel.IsSilent(output));
    }

    [Fact]
    public void Process_BypassesTheResamplerWhenRatesAlreadyMatch()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(TargetRate, 1);
        var resampler = new MonoResampler(format, TargetRate);

        Assert.True(resampler.IsPassthrough);

        float[] mono = ToneFixtures.Sine(440f, TargetRate, seconds: 0.5);
        ReadOnlySpan<float> output = resampler.Process(ToneFixtures.ToInterleavedBytes(mono, format));

        Assert.Equal(mono.Length, output.Length);
        for (int i = 0; i < mono.Length; i++)
        {
            Assert.Equal(mono[i], output[i], 5);
        }
    }

    [Fact]
    public void Process_HandlesAPartialFrameAtTheEndOfABlock()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var resampler = new MonoResampler(format, TargetRate);
        float[] mono = ToneFixtures.Sine(440f, 48000, seconds: 0.1);
        byte[] input = ToneFixtures.ToInterleavedBytes(mono, format);

        // Three bytes short of a whole frame: the trailing partial frame must be ignored rather
        // than read past the end or misaligned into the next call.
        ReadOnlySpan<float> output = resampler.Process(input.AsSpan(0, input.Length - 3));

        Assert.NotEqual(0, output.Length);
    }

    [Fact]
    public void Process_ReturnsEmptyForABlockShorterThanOneFrame()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var resampler = new MonoResampler(format, TargetRate);

        Assert.True(resampler.Process(new byte[4]).IsEmpty);
    }

    [Fact]
    public void Constructor_RejectsEncodingsTheCaptureLayerCannotDecode()
    {
        WaveFormat unsupported = WaveFormat.CreateMuLawFormat(8000, 1);

        Assert.Throws<NotSupportedException>(() => new MonoResampler(unsupported, TargetRate));
    }
}
