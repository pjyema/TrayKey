// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// The model-less fallback detector, exercised on synthesised audio only - unlike
/// <see cref="KeyDetectionPipelineTests"/>, none of this needs <c>skey.onnx</c>, so it always runs.
/// </summary>
public class ChromaTemplateKeyDetectorTests
{
    private static ChromaTemplateKeyDetector CreateDetector() => new(sampleRate: 22050);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public void Detects_EveryMajorKey_FromATransposedProgression(int pitchClass)
    {
        using ChromaTemplateKeyDetector detector = CreateDetector();
        float[] audio = ToneFixtures.RenderProgression(
            ToneFixtures.Transpose(ToneFixtures.CMajorProgression, pitchClass), detector.RequiredSampleRate);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));
        Assert.Equal(new MusicalKey(pitchClass, KeyMode.Major), scores!.Best);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public void Detects_EveryMinorKey_FromATransposedProgression(int pitchClass)
    {
        using ChromaTemplateKeyDetector detector = CreateDetector();

        // AMinorProgression's tonic is pitch class 9 (A); shifting by (pitchClass - 9) semitones
        // moves its tonic to the pitch class under test.
        float[] audio = ToneFixtures.RenderProgression(
            ToneFixtures.Transpose(ToneFixtures.AMinorProgression, pitchClass - 9), detector.RequiredSampleRate);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));
        Assert.Equal(new MusicalKey(pitchClass, KeyMode.Minor), scores!.Best);
    }

    [Fact]
    public void Detects_ADetunedRecording_BecauseOfTheTuningOffsetEstimate()
    {
        using ChromaTemplateKeyDetector detector = CreateDetector();

        // +30 cents: comfortably inside the documented ±50-cent tuning estimate, and enough to move
        // every note roughly a sixth of a semitone off the 12-TET grid the untuned detector assumes.
        float[] audio = ToneFixtures.RenderProgression(
            ToneFixtures.AMinorProgression, detector.RequiredSampleRate, detuneCents: 30.0);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));
        Assert.Equal(new MusicalKey(9, KeyMode.Minor), scores!.Best);
    }

    [Fact]
    public void Scores_CoverAllTwentyFourKeysAndFormADistribution()
    {
        using ChromaTemplateKeyDetector detector = CreateDetector();
        float[] audio = ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, detector.RequiredSampleRate);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));

        Assert.Equal(MusicalKey.Count, scores!.AsSpan().Length);
        float total = 0f;
        foreach (float score in scores.AsSpan())
        {
            Assert.InRange(score, 0f, 1f);
            total += score;
        }

        Assert.Equal(1.0f, total, 3);
    }

    [Fact]
    public void ReportsNoReading_ForSilenceRatherThanInventingAKey()
    {
        using ChromaTemplateKeyDetector detector = CreateDetector();
        var silence = new float[detector.RequiredSampleRate * 5];

        Assert.False(detector.TryAnalyze(silence, out KeyScores? scores));
        Assert.Null(scores);
    }

    [Fact]
    public void ReportsNoReading_ForBuffersShorterThanItsMinimum()
    {
        using ChromaTemplateKeyDetector detector = CreateDetector();
        float[] tooShort = ToneFixtures.Sine(440f, detector.RequiredSampleRate, seconds: 1.0);

        Assert.False(detector.TryAnalyze(tooShort, out KeyScores? scores));
        Assert.Null(scores);
    }

    [Fact]
    public void NeedsNoModelFile_UnlikeSKey()
    {
        using ChromaTemplateKeyDetector detector = CreateDetector();
        Assert.Equal("Chroma template (no model)", detector.Name);
    }
}

/// <summary>
/// The same end-to-end scenario as <see cref="ListeningPipelineTests"/>, but through the model-less
/// detector, so it exercises buffering/segmenting/smoothing in CI without needing <c>skey.onnx</c>.
/// </summary>
public class ChromaListeningPipelineTests
{
    [Fact]
    public void Replay_SettlesOnEachTrackAndStartsOverBetweenThem()
    {
        using var detector = new ChromaTemplateKeyDetector(sampleRate: 22050);
        int rate = detector.RequiredSampleRate;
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
