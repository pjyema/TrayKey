// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Wave;
using TrayKey.Audio;
using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// End-to-end: synthesised audio of a known key, through the same conversion the live capture path
/// uses, into the real detector.
/// </summary>
/// <remarks>
/// These skip rather than fail when the model has not been fetched, so <c>dotnet test</c> stays
/// green offline. Everything that can be checked without the model is in the other test classes.
/// </remarks>
public class KeyDetectionPipelineTests
{
    private static SKeyOnnxKeyDetector? TryCreateDetector(out string reason) =>
        ModelLocator.TryCreateSKeyDetector(out reason);

    [Fact]
    public void Detects_CMajor_FromSynthesisedAudio()
    {
        using SKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        float[] audio = ToneFixtures.RenderProgression(
            ToneFixtures.CMajorProgression, detector!.RequiredSampleRate);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));
        Assert.Equal(new MusicalKey(0, KeyMode.Major), scores!.Best);
    }

    [Fact]
    public void Detects_AMinor_AndDoesNotConfuseItWithItsRelativeMajor()
    {
        using SKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        float[] audio = ToneFixtures.RenderProgression(
            ToneFixtures.AMinorProgression, detector!.RequiredSampleRate);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));

        // Telling A minor from C major is precisely what S-KEY improved on over STONE, so this
        // asserts the distinction rather than merely accepting the right pitch classes.
        Assert.Equal(new MusicalKey(9, KeyMode.Minor), scores!.Best);
        Assert.True(scores[new MusicalKey(9, KeyMode.Minor)] > scores[new MusicalKey(0, KeyMode.Major)]);
    }

    [Fact]
    public void Survives_TheFullDeviceCaptureConversionRatherThanOnlyCleanInput()
    {
        using SKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        // Render at a typical device rate, pack it as the device would, then run it through the
        // real MonoResampler - so this covers resampling and bit-depth handling too, not just
        // the model.
        var deviceFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        float[] mono48k = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, 48000);
        byte[] deviceBytes = ToneFixtures.ToInterleavedBytes(mono48k, deviceFormat);

        var resampler = new MonoResampler(deviceFormat, detector!.RequiredSampleRate);
        float[] converted = resampler.Process(deviceBytes).ToArray();

        Assert.True(detector.TryAnalyze(converted, out KeyScores? scores));
        Assert.Equal(new MusicalKey(9, KeyMode.Minor), scores!.Best);
    }

    [Fact]
    public void Scores_CoverAllTwentyFourKeysAndFormADistribution()
    {
        using SKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        float[] audio = ToneFixtures.RenderProgression(
            ToneFixtures.CMajorProgression, detector!.RequiredSampleRate);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));

        Assert.Equal(MusicalKey.Count, scores!.AsSpan().Length);
        Assert.All(scores.AsSpan().ToArray(), score => Assert.InRange(score, 0f, 1f));

        // The export applies softmax inside the graph, so the scores should already sum to one.
        // If this drifts, the output tensor is not what we think it is.
        float total = 0f;
        foreach (float score in scores.AsSpan())
        {
            total += score;
        }

        Assert.Equal(1.0f, total, 2);
    }

    [Fact]
    public void Reports_NoReading_ForSilenceRatherThanInventingAKey()
    {
        using SKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        var silence = new float[detector!.RequiredSampleRate * 10];

        Assert.False(detector.TryAnalyze(silence, out KeyScores? scores));
        Assert.Null(scores);
    }

    [Fact]
    public void Reports_NoReading_ForBuffersShorterThanTheModelAccepts()
    {
        using SKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        // Just under the three-second floor the model card states.
        float[] tooShort = ToneFixtures.Sine(440f, detector!.RequiredSampleRate, seconds: 2.5);

        Assert.False(detector.TryAnalyze(tooShort, out KeyScores? scores));
        Assert.Null(scores);
    }

    [Fact]
    public void RequiresExactly22050Hz_BecauseTheGraphsVqtAssumesIt()
    {
        using SKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        Assert.Equal(22050, detector!.RequiredSampleRate);
    }
}

/// <summary>
/// The whole listening path with the real model: replayed audio, buffer segmentation, smoothing.
/// </summary>
public class ListeningPipelineTests
{
    [Fact]
    public void Replay_SettlesOnEachTrackAndStartsOverBetweenThem()
    {
        using SKeyOnnxKeyDetector? detector = ModelLocator.TryCreateSKeyDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        int rate = detector!.RequiredSampleRate;
        float[] first = ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, rate, repeats: 8);
        float[] gap = new float[rate * 2];
        float[] second = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, rate, repeats: 8);
        float[] audio = [.. first, .. gap, .. second];
        double secondStarts = (double)(first.Length + gap.Length) / rate;

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(audio, detector, windowSeconds: 15);

        KeyEstimate endOfFirst = readings.Last(r => r.AtSeconds < first.Length / (double)rate).Reading.Key!;
        KeyEstimate endOfSecond = readings[^1].Reading.Key!;

        Assert.Equal(new MusicalKey(0, KeyMode.Major), endOfFirst.Key);
        Assert.True(endOfFirst.IsSettled);
        Assert.Single(readings, r => r.Reading.StartedNewSegment && r.AtSeconds >= secondStarts);
        Assert.Equal(new MusicalKey(9, KeyMode.Minor), endOfSecond.Key);
        Assert.True(endOfSecond.IsSettled);
    }
}
