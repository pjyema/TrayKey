// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>The notes view's measurement, on synthesised audio with a known answer. Needs no model and no device.</summary>
public class ChromaProfilerTests
{
    private const int Rate = 22050;

    /// <summary>C, F and G: the roots of the chords of a C major progression (I, IV, V), as pitch classes.</summary>
    private static readonly int[] CMajorTriadRoots = [0, 5, 7];

    private static ChromaProfiler CreateProfiler() => new(Rate);

    private static PitchProfile ProfileOf(float[] audio)
    {
        Assert.True(CreateProfiler().TryProfile(audio, out PitchProfile? profile));
        return profile!;
    }

    /// <summary>The share of a profile's total strength that falls on the notes of <paramref name="key"/>'s scale.</summary>
    private static double ShareInScale(PitchProfile profile, MusicalKey key)
    {
        double inside = 0, total = 0;
        for (int pitchClass = 0; pitchClass < PitchProfile.Count; pitchClass++)
        {
            total += profile[pitchClass];
            if (key.IsInScale(pitchClass))
            {
                inside += profile[pitchClass];
            }
        }

        return inside / total;
    }

    [Fact]
    public void ACMajorProgression_IsHeardAsTheNotesOfCMajor()
    {
        PitchProfile profile = ProfileOf(ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, Rate));

        Assert.True(ShareInScale(profile, KeyNotation.Parse("C major")) > 0.85, "most of what was heard is in the scale");

        // The triads of I, IV and V are C E G, F A C and G B D: C is in two of the three and the loudest bass.
        Assert.Contains(profile.Strongest, CMajorTriadRoots);
    }

    [Fact]
    public void AnAMinorProgression_HearsTheLeadingToneAsAnAccidental_NotAsPartOfTheScale()
    {
        PitchProfile profile = ProfileOf(ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, Rate));

        // The E major chord carries G sharp (pitch class 8), which the natural minor scale does not have. It is
        // heard, and it is weaker than the tonic and the fifth: the notes view is meant to show exactly this.
        Assert.True(profile[8] > 0.05f, "the raised seventh is present");
        Assert.True(profile[8] < profile[9], "and quieter than A");
        Assert.True(profile[8] < profile[4], "and quieter than E");
        Assert.True(ShareInScale(profile, KeyNotation.Parse("A minor")) > 0.8);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(10)]
    public void TransposingTheMusic_MovesTheNotesWithIt(int semitones)
    {
        PitchProfile original = ProfileOf(ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, Rate));
        PitchProfile moved = ProfileOf(ToneFixtures.RenderProgression(ToneFixtures.Transpose(ToneFixtures.CMajorProgression, semitones), Rate));

        // The same shape, turned by the transposition: every note within a modest tolerance of where it should be.
        for (int pitchClass = 0; pitchClass < PitchProfile.Count; pitchClass++)
        {
            Assert.InRange(moved[(pitchClass + semitones) % 12], original[pitchClass] - 0.15f, original[pitchClass] + 0.15f);
        }
    }

    [Fact]
    public void ARecordingTunedAQuarterToneFlat_IsStillHeardOnTheRightNotes()
    {
        // 25 cents flat: the tuning estimate has to absorb it, or every note would smear across two bins.
        PitchProfile flat = ProfileOf(ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, Rate, detuneCents: -25));

        Assert.True(ShareInScale(flat, KeyNotation.Parse("C major")) > 0.85);
    }

    [Fact]
    public void ThePitchOfASingleSine_IsTheOnlyNoteThatIsLoud()
    {
        // 440 Hz is A. Its harmonics fall on A, E, A, C sharp..., so A leads by a wide margin.
        PitchProfile profile = ProfileOf(ToneFixtures.Sine(440f, Rate, seconds: 4));

        Assert.Equal(9, profile.Strongest);
    }

    [Fact]
    public void Silence_HasNoNotes()
    {
        Assert.False(CreateProfiler().TryProfile(new float[Rate * 4], out PitchProfile? profile));
        Assert.Null(profile);
    }

    [Fact]
    public void TooLittleAudio_HasNoNotes()
    {
        ChromaProfiler profiler = CreateProfiler();

        Assert.False(profiler.TryProfile(new float[profiler.MinimumSampleCount - 1].Select(_ => 0.3f).ToArray(), out _));
    }

    [Fact]
    public void TheMinimumIsTwoSecondsOfAudio()
    {
        Assert.Equal(Rate * 2, CreateProfiler().MinimumSampleCount);
    }

    [Fact]
    public void ASampleRateTooLowForTheFrames_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChromaProfiler(sampleRate: 4000));
    }

    [Fact]
    public void TheKeyFallback_SeesTheSameNotesTheNotesViewDoes()
    {
        // Both are the same front end, so a key the fallback names has notes the view shows. A wrong answer here
        // would mean the panel contradicts itself in "basic" mode.
        using var detector = new ChromaTemplateKeyDetector(Rate);
        float[] audio = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, Rate);

        Assert.True(detector.TryAnalyze(audio, out KeyScores? scores));
        PitchProfile profile = ProfileOf(audio);

        Assert.Equal(KeyNotation.Parse("A minor"), scores!.Best);
        Assert.True(ShareInScale(profile, scores.Best) > 0.8);
    }

    [Fact]
    public void TheExportedFeatures_HearTheBassApart_AndTheChromaTheNotesViewShows()
    {
        float[] audio = ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, Rate);
        Assert.True(CreateProfiler().TryMeasure(audio, out ChromaFeatures? features));

        // The bass notes (C, F, G) sit below 250 Hz and the chords above: the bass chroma is loudest on C, the bass of
        // two chords in four, and has next to no E, which only the chords play.
        Assert.Equal(0, Array.IndexOf(features!.Bass, features.Bass.Max()));
        Assert.True(features.Bass[4] < 0.3 * features.Bass[0], "E is in the chords, not the bass");

        // The chroma is the notes view's, before it is scaled for display.
        PitchProfile profile = ProfileOf(audio);
        double loudest = features.Chroma.Max();
        for (int pitchClass = 0; pitchClass < PitchProfile.Count; pitchClass++)
        {
            Assert.Equal(profile[pitchClass], features.Chroma[pitchClass] / loudest, 5);
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(30.0)]
    [InlineData(-20.0)]
    public void TheExportedTuning_IsInCents(double cents)
    {
        float[] audio = ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, Rate, detuneCents: cents);

        Assert.True(CreateProfiler().TryMeasure(audio, out ChromaFeatures? features));
        Assert.InRange(features!.TuningCents, cents - 5, cents + 5);
    }

    [Fact]
    public void Silence_HasNoFeatures()
    {
        Assert.False(CreateProfiler().TryMeasure(new float[Rate * 5], out ChromaFeatures? features));
        Assert.Null(features);
    }
}
