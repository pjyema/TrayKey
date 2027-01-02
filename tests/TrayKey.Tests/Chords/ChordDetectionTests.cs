// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.ChordDetection;
using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// The chord networks over ONNX Runtime: the scores each promises for a window, and a whole synthetic progression read the way a whole file is. Each
/// runs when its model has been fetched (<c>models/fetch-models.ps1</c>) and is skipped otherwise, like the key models' tests.
/// </summary>
public class ChordDetectionTests
{
    private const int Rate = TrayKeyOnnxChordDetector.ModelSampleRate;

    /// <summary>TrayKey's own network, or madmom's, which the command line can compare it with. Both are optional files.</summary>
    private static IChordDetector? TryCreate(bool madmom, out ChordCrf? crf, out string reason)
    {
        crf = null;
        if (madmom)
        {
            if (!ModelLocator.TryReadMadmomChordModel(out MadmomChordModelData? theirs, out reason))
            {
                return null;
            }

            crf = theirs.Crf;
            return new MadmomOnnxChordDetector(theirs);
        }

        if (!ModelLocator.TryReadChordModel(out ChordModelData? own, out reason))
        {
            return null;
        }

        crf = own.Crf;
        return new TrayKeyOnnxChordDetector(own);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWindow_IsScoredForTwentyFiveChordsAFrame_AtAnyWholeNumberOfFramesUpToItsOwn(bool madmom)
    {
        IChordDetector? detector = TryCreate(madmom, out _, out string reason);
        Assert.SkipWhen(detector is null, reason);
        using var owner = (IDisposable)detector!;
        int samples = ((detector!.WindowFrames - 1) * detector.HopSamples) + detector.FrameSamples;

        ChordFrames found = detector.Score(ToneFixtures.Sine(440f, Rate, seconds: 60).AsSpan(0, samples));

        Assert.Equal(detector.WindowFrames * ChordClasses.Count, found.Chords.Length);
        Assert.All(found.Chords, score => Assert.True(float.IsFinite(score)));
        Assert.Equal(madmom ? 0 : detector.WindowFrames * MusicalKey.Count, found.Keys.Length);
        Assert.Throws<ArgumentException>(() => detector.Score(new float[samples - 1]));
        Assert.Throws<ArgumentException>(() => detector.Score(new float[samples + detector.HopSamples]));
        foreach (int frames in (int[])[1, 2, 7])
        {
            Assert.Equal(
                frames * ChordClasses.Count,
                detector.Score(new float[((frames - 1) * detector.HopSamples) + detector.FrameSamples]).Chords.Length);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASyntheticProgression_AmDmEAm_IsFoundInOrder_ReadAsAWholeFile(bool madmom)
    {
        IChordDetector? detector = TryCreate(madmom, out ChordCrf? crf, out string reason);
        Assert.SkipWhen(detector is null, reason);
        using var owner = (IDisposable)detector!;
        float[] audio = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, Rate, secondsPerChord: 2.0, repeats: 3);

        int[] path = ChordOffline.Decode(crf!, ChordOffline.Scores(detector!, audio, TestContext.Current.CancellationToken).Chords);

        // A run of half a second or more is a chord and not a flicker; a frame is a tenth of a second.
        string[] shown = [.. ChordSegments.Runs(path).Where(run => run.Length >= 5).Select(run => ChordClasses.Labels[run.Class])];
        string[] progression = ["A:min", "D:min", "E:maj", "A:min"];
        Assert.True(IsInOrder(progression, shown), $"the progression Am Dm E Am was not found in order in: {string.Join(' ', shown)}");
    }

    /// <summary>The keys leave the graph in the order of <see cref="MusicalKey.Index"/>, which no shape says: another order would name another key
    /// for every song.</summary>
    [Theory]
    [InlineData(0, "A minor")]
    [InlineData(3, "C minor")]
    [InlineData(-4, "F minor")]
    public void TheKeysOfOurOwnNetwork_AreInTheOrderOfMusicalKey(int semitones, string expected)
    {
        IChordDetector? detector = TryCreate(madmom: false, out _, out string reason);
        Assert.SkipWhen(detector is null, reason);
        using var owner = (IDisposable)detector!;
        (int Bass, int[] Chord)[] progression =
            [.. ToneFixtures.AMinorProgression.Select(part => (part.Bass + semitones, part.Chord.Select(note => note + semitones).ToArray()))];
        float[] audio = ToneFixtures.RenderProgression(progression, Rate, secondsPerChord: 2.0, repeats: 3);

        float[] keys = ChordOffline.Scores(detector!, audio, TestContext.Current.CancellationToken).Keys;

        float[] total = [.. Enumerable.Range(0, MusicalKey.Count).Select(key => keys.Where((_, i) => i % MusicalKey.Count == key).Sum())];
        Assert.Equal(KeyNotation.Parse(expected), MusicalKey.FromIndex(Array.IndexOf(total, total.Max())));
    }

    /// <summary>Whether <paramref name="wanted"/> occurs as a subsequence of <paramref name="shown"/>: the chords it hears in the order they are
    /// played, with others between.</summary>
    private static bool IsInOrder(string[] wanted, string[] shown)
    {
        int next = 0;
        foreach (string label in shown)
        {
            if (next < wanted.Length && label == wanted[next])
            {
                next++;
            }
        }

        return next == wanted.Length;
    }
}
