// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.TempoDetection;

namespace TrayKey.Tests;

public class TempoDetectorTests
{
    private const int Rate = 22050;
    private static readonly SpectralFluxTempoDetector Detector = new(Rate);

    private static double BestBpm(float[] audio)
    {
        Assert.True(Detector.TryAnalyze(audio, out TempoScores? scores), "expected a tempo");
        return scores!.BestBpm;
    }

    [Theory]
    [InlineData(60)]
    [InlineData(90)]
    [InlineData(120)]
    [InlineData(127.3)]
    [InlineData(140)]
    [InlineData(174)]
    public void FindsAMetronomeExactly(double bpm)
    {
        double found = BestBpm(DrumFixtures.Render(DrumFixtures.Metronome, bpm, Rate, 15));

        // Within 0.5 BPM - a DJ display needs the decimal to mean something, not just the octave.
        Assert.InRange(found, bpm - 0.5, bpm + 0.5);
    }

    public static TheoryData<string, double> MidTempoGrooves()
    {
        var data = new TheoryData<string, double>();
        foreach (string pattern in new[] { "four-on-the-floor", "boom-bap", "two-step" })
        {
            foreach (double bpm in new[] { 100.0, 120, 128, 140 })
            {
                data.Add(pattern, bpm);
            }
        }

        return data;
    }

    private static DrumFixtures.Pattern PatternNamed(string name) =>
        new[] { DrumFixtures.FourOnTheFloor, DrumFixtures.BoomBap, DrumFixtures.TwoStep, DrumFixtures.Metronome }
            .Single(p => p.Name == name);

    [Theory]
    [MemberData(nameof(MidTempoGrooves))]
    public void FindsDrumGroovesInTheCommonRangeExactly(string pattern, double bpm)
    {
        double found = BestBpm(DrumFixtures.Render(PatternNamed(pattern), bpm, Rate, 15));

        Assert.InRange(found, bpm - 0.5, bpm + 0.5);
    }

    [Theory]
    [InlineData("four-on-the-floor", 60)]
    [InlineData("boom-bap", 75)]
    [InlineData("boom-bap", 90)]
    [InlineData("two-step", 174)]
    [InlineData("four-on-the-floor", 160)]
    public void GetsSlowAndFastGroovesRightAtLeastUpToAnOctave(string pattern, double bpm)
    {
        // Known limitation, pinned so a change to it is deliberate: with straight eighth-note hats,
        // slow grooves can read at double time and very fast ones at half, because the preference
        // for tempos near 120 decides when the audio supports both. Real-music evaluation decides
        // whether this needs more than the preference.
        double found = BestBpm(DrumFixtures.Render(PatternNamed(pattern), bpm, Rate, 15));

        Assert.True(TempoComparison.IsAccurateUpToOctave(bpm, found), $"{pattern} at {bpm} read as {found:F1}");
    }

    [Fact]
    public void HearsTheBeatUnderHarmony()
    {
        float[] drums = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 124, Rate, 15);
        float[] chords = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, Rate, secondsPerChord: 4 * 60.0 / 124, repeats: 2);
        float[] mix = DrumFixtures.Mix((drums, 0.5f), (chords, 3f));

        Assert.InRange(BestBpm(mix), 123.5, 124.5);
    }

    [Fact]
    public void DoesNotDependOnPlaybackVolume()
    {
        float[] loud = DrumFixtures.Render(DrumFixtures.BoomBap, 100, Rate, 15);
        float[] quiet = [.. loud.Select(s => s * 0.01f)];   // -40 dB

        Assert.Equal(BestBpm(loud), BestBpm(quiet), 1);
    }

    [Fact]
    public void WorksOnTheMinimumWindow()
    {
        float[] audio = DrumFixtures.Render(DrumFixtures.Metronome, 128, Rate, 6.5);

        Assert.InRange(BestBpm(audio), 127.5, 128.5);
    }

    [Fact]
    public void ReportsNoTempoForSilenceOrAShortWindow()
    {
        Assert.False(Detector.TryAnalyze(new float[Rate * 10], out _));
        Assert.False(Detector.TryAnalyze(DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 5), out _));
    }

    [Fact]
    public void ReportsNoTempoForASustainedTone()
    {
        // Music can have a key and no pulse. Inventing a tempo for it would be worse than blank.
        Assert.False(Detector.TryAnalyze(ToneFixtures.Sine(440f, Rate, 15), out _));
    }

    [Fact]
    public void ReportsNoTempoForNoise()
    {
        var random = new Random(3);
        float[] noise = [.. Enumerable.Range(0, Rate * 15).Select(_ => (float)((random.NextDouble() * 2) - 1) * 0.3f)];

        Assert.False(Detector.TryAnalyze(noise, out _));
    }

    [Fact]
    public void ExplainsARejectionWithItsMeasurements()
    {
        // When the display stays blank on real music, these numbers say whether the thresholds or
        // the music are to blame - which is how the thresholds get tuned.
        var random = new Random(3);
        float[] noise = [.. Enumerable.Range(0, Rate * 15).Select(_ => (float)((random.NextDouble() * 2) - 1) * 0.3f)];

        Assert.False(Detector.TryAnalyze(noise, out TempoScores? noiseScores));
        Assert.False(noiseScores!.HasPulse);
        Assert.InRange(noiseScores.PulseClarity, 0, 0.15);

        Assert.False(Detector.TryAnalyze(ToneFixtures.Sine(440f, Rate, 15), out TempoScores? toneScores));
        Assert.False(toneScores!.HasPulse);
        Assert.InRange(toneScores.OnsetStrength, 0, 0.25);
        Assert.All(toneScores.AsSpan().ToArray(), value => Assert.Equal(0, value));
    }

    [Fact]
    public void ReportsItsMeasurementsAlongsideAPulse()
    {
        Assert.True(Detector.TryAnalyze(DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 15), out TempoScores? scores));

        Assert.True(scores!.HasPulse);
        Assert.True(scores.OnsetStrength > 0.25);
    }

    [Fact]
    public void ReportsTheOtherOctaveAsARunnerUp()
    {
        // The tracker relies on every window's curve carrying both octave candidates.
        Assert.True(Detector.TryAnalyze(DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 15), out TempoScores? scores));

        Assert.Contains(scores!.Peaks(4), peak => Math.Abs(peak.Bpm - 60) < 1 || Math.Abs(peak.Bpm - 240) < 1);
    }
}

public class TempoComparisonTests
{
    [Theory]
    [InlineData(128, 128, true, true)]
    [InlineData(128, 125, true, true)]      // within 4%
    [InlineData(128, 120, false, false)]
    [InlineData(87, 174, false, true)]      // octave
    [InlineData(174, 87, false, true)]
    [InlineData(90, 60, false, false)]      // 2/3 is not an accepted relation
    [InlineData(60, 180, false, true)]      // triple
    public void AccuraciesFollowTheMirexDefinitions(double reference, double estimate, bool accurate, bool upToOctave)
    {
        Assert.Equal(accurate, TempoComparison.IsAccurate(reference, estimate));
        Assert.Equal(upToOctave, TempoComparison.IsAccurateUpToOctave(reference, estimate));
    }
}
