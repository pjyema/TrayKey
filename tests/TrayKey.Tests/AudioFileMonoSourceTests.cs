// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Wave;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>
/// File input is how accuracy gets evaluated, so a decoding bug here would quietly poison every
/// number the evaluation produces.
/// </summary>
public sealed class AudioFileMonoSourceTests : IDisposable
{
    private const int TargetRate = 22050;
    private readonly string directory = Directory.CreateTempSubdirectory("traykey-tests-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static double ZeroCrossingFrequency(ReadOnlySpan<float> samples, int rate)
    {
        int crossings = 0;
        for (int i = 1; i < samples.Length; i++)
        {
            if ((samples[i - 1] < 0f) != (samples[i] < 0f))
            {
                crossings++;
            }
        }

        return crossings / 2.0 * rate / samples.Length;
    }

    private string WriteWave(WaveFormat format, float[] mono)
    {
        string path = Path.Combine(directory, $"tone-{format.SampleRate}-{format.BitsPerSample}.wav");
        byte[] bytes = ToneFixtures.ToInterleavedBytes(mono, format);
        using var writer = new WaveFileWriter(path, format);
        writer.Write(bytes, 0, bytes.Length);
        return path;
    }

    [Theory]
    [InlineData(44100, 16)]
    [InlineData(48000, 24)]
    public void ReadAll_DecodesWavAtTheAnalysisRate(int rate, int bits)
    {
        var format = new WaveFormat(rate, bits, 2);
        string path = WriteWave(format, ToneFixtures.Sine(440f, rate, seconds: 2.0));

        float[] samples = AudioFileMonoSource.ReadAll(path, TargetRate, cancellation: TestContext.Current.CancellationToken);

        Assert.InRange(samples.Length, (2 * TargetRate) - 300, (2 * TargetRate) + 300);
        Assert.InRange(ZeroCrossingFrequency(samples, TargetRate), 430, 450);
    }

    [Fact]
    public void ReadAll_WithALimit_StopsDecodingJustPastIt_SoALongFileIsNotHeldWhole()
    {
        const int rate = 22050;
        string path = WriteWave(new WaveFormat(rate, 16, 1), ToneFixtures.Sine(440f, rate, seconds: 10.0));

        float[] samples = AudioFileMonoSource.ReadAll(path, TargetRate, maxSeconds: 2.0, cancellation: TestContext.Current.CancellationToken);

        Assert.True(samples.Length > 2 * TargetRate, "past the limit, so the analyser still reports it as too long");
        Assert.True(samples.Length < 4 * TargetRate, "but nowhere near the whole ten seconds");
    }

    [Fact]
    public void ReadAll_StopsWhenCancelled()
    {
        const int rate = 22050;
        string path = WriteWave(new WaveFormat(rate, 16, 1), ToneFixtures.Sine(440f, rate, seconds: 2.0));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => AudioFileMonoSource.ReadAll(path, TargetRate, cancellation: cancelled.Token));
    }

    [Fact]
    public void ReadAll_DecodesCompressedAudioThroughMediaFoundation()
    {
        // Encode with Windows' own AAC encoder, then read it back through the same path an MP3 or
        // M4A from a music library takes. Skipped where Media Foundation is absent (Server Core).
        const int rate = 44100;
        string wav = WriteWave(new WaveFormat(rate, 16, 2), ToneFixtures.Sine(440f, rate, seconds: 3.0));
        string m4a = Path.Combine(directory, "tone.m4a");
        try
        {
            using var source = new WaveFileReader(wav);
            MediaFoundationEncoder.EncodeToAac(source, m4a);
        }
        catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
        {
            Assert.Skip($"No Media Foundation AAC encoder here: {exception.Message}");
        }

        float[] samples = AudioFileMonoSource.ReadAll(m4a, TargetRate, cancellation: TestContext.Current.CancellationToken);

        // AAC pads the start and end with a frame or two, so allow some slack on length.
        Assert.InRange(samples.Length, (3 * TargetRate) - 4000, (3 * TargetRate) + 4000);
        Assert.InRange(ZeroCrossingFrequency(samples.AsSpan(TargetRate / 2, TargetRate), TargetRate), 430, 450);
        Assert.InRange(SignalLevel.Rms(samples.AsSpan(TargetRate / 2, TargetRate)), 0.3f, 0.4f);
    }
}
