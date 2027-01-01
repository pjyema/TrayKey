// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.ChordDetection;
using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// madmom's chord network over ONNX Runtime: the scores it promises for a window, and a whole synthetic progression read the way a whole file is. They
/// run when the model
/// has been fetched (<c>models/fetch-models.ps1</c>) and are skipped otherwise, like the key models' tests.
/// </summary>
public class ChordDetectionTests
{
    private const int Rate = MadmomOnnxChordDetector.ModelSampleRate;

    private static MadmomOnnxChordDetector? TryCreate(out ChordCrf? crf, out string reason)
    {
        crf = null;
        if (!ModelLocator.TryReadChordModel(out ChordModelData? model, out reason))
        {
            return null;
        }

        crf = model.Crf;
        return new MadmomOnnxChordDetector(model);
    }

    [Fact]
    public void AWindow_IsScoredForTwentyFiveChordsAFrame_AndNothingElseIsAWindow()
    {
        using MadmomOnnxChordDetector? detector = TryCreate(out _, out string reason);
        Assert.SkipWhen(detector is null, reason);
        int samples = ((detector!.WindowFrames - 1) * detector.HopSamples) + detector.FrameSamples;

        ChordFrames found = detector.Score(ToneFixtures.Sine(440f, Rate, seconds: 60).AsSpan(0, samples));

        Assert.Equal(detector.WindowFrames * ChordClasses.Count, found.Chords.Length);
        Assert.All(found.Chords, score => Assert.True(float.IsFinite(score)));
        Assert.Empty(found.Keys);
        Assert.Throws<ArgumentException>(() => detector.Score(new float[samples - 1]));
    }

    [Fact]
    public void ASyntheticProgression_AmDmEAm_IsFoundInOrder_ReadAsAWholeFile()
    {
        using MadmomOnnxChordDetector? detector = TryCreate(out ChordCrf? crf, out string reason);
        Assert.SkipWhen(detector is null, reason);
        float[] audio = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, Rate, secondsPerChord: 2.0, repeats: 3);

        int[] path = ChordOffline.Decode(crf!, ChordOffline.Scores(detector!, audio, TestContext.Current.CancellationToken).Chords);

        // A run of half a second or more is a chord and not a flicker; a frame is a tenth of a second.
        string[] shown = [.. ChordSegments.Runs(path).Where(run => run.Length >= 5).Select(run => ChordClasses.Labels[run.Class])];
        string[] progression = ["A:min", "D:min", "E:maj", "A:min"];
        Assert.True(IsInOrder(progression, shown), $"the progression Am Dm E Am was not found in order in: {string.Join(' ', shown)}");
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
