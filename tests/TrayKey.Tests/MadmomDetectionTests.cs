// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// madmom's key network: its class order, which differs from S-KEY's, always; and the real graph on
/// synthesised audio when the model has been fetched (skipped otherwise, like S-KEY's tests).
/// </summary>
public class MadmomDetectionTests
{
    /// <summary>madmom's <c>KEY_LABELS</c>, as <c>madmom-key-keys.json</c> carries them: majors from A, then minors from A.</summary>
    private static readonly string[] MadmomLabels =
    [
        "A major", "Bb major", "B major", "C major", "Db major", "D major", "Eb major", "E major", "F major",
        "F# major", "G major", "Ab major", "A minor", "Bb minor", "B minor", "C minor", "C# minor", "D minor",
        "D# minor", "E minor", "F minor", "F# minor", "G minor", "G# minor",
    ];

    private static MadmomOnnxKeyDetector? TryCreateDetector(out string reason) =>
        ModelLocator.TryCreateMadmomDetector(out reason);

    [Fact]
    public void TheLabels_MapMadmomsOrder_WhichIsNotSKeys()
    {
        int[] map = SKeyLabelMap.Build(MadmomLabels, "madmom");

        Assert.Equal(MusicalKey.Count, map.Distinct().Count());
        Assert.Equal(new MusicalKey(9, KeyMode.Major).Index, map[0]);   // A major
        Assert.Equal(new MusicalKey(0, KeyMode.Major).Index, map[3]);   // C major
        Assert.Equal(new MusicalKey(9, KeyMode.Minor).Index, map[12]);  // A minor: the minors start at A here, at B in S-KEY
        Assert.Equal(new MusicalKey(0, KeyMode.Minor).Index, map[15]);  // C minor
    }

    [Fact]
    public void AMislabelledFile_SaysWhichModelItIsFor()
    {
        var refused = Assert.Throws<InvalidDataException>(() => SKeyLabelMap.Build(MadmomLabels[..23], "madmom"));
        Assert.Contains("madmom", refused.Message);
    }

    [Fact]
    public void AMissingModel_IsNotAvailable_NotACrash()
    {
        DirectoryInfo empty = Directory.CreateTempSubdirectory("traykey-models-");
        try
        {
            Assert.Null(ModelLocator.TryCreateMadmomDetector(empty.FullName, out string reason));
            Assert.Contains("madmom-key.onnx", reason);
            Assert.Null(ModelLocator.TryCreateMadmomDetector(directory: null, out string none));
            Assert.Contains("fetch-models", none);
        }
        finally
        {
            empty.Delete(recursive: true);
        }
    }

    [Fact]
    public void Detects_CMajor_AndAMinor_FromSynthesisedAudio()
    {
        using MadmomOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        float[] major = ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, detector!.RequiredSampleRate);
        float[] minor = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, detector.RequiredSampleRate);

        Assert.True(detector.TryAnalyze(major, out KeyScores? majorScores));
        Assert.True(detector.TryAnalyze(minor, out KeyScores? minorScores));
        Assert.Equal(new MusicalKey(0, KeyMode.Major), majorScores!.Best);
        Assert.Equal(new MusicalKey(9, KeyMode.Minor), minorScores!.Best);
    }

    [Fact]
    public void Scores_AreADistribution_AndIndependentOfItsBufferHistory()
    {
        using MadmomOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        float[] shortWindow = ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, detector!.RequiredSampleRate, repeats: 1);
        float[] longWindow = ToneFixtures.RenderProgression(ToneFixtures.AMinorProgression, detector.RequiredSampleRate, repeats: 4);

        Assert.True(detector.TryAnalyze(shortWindow, out KeyScores? first));
        Assert.True(detector.TryAnalyze(longWindow, out _));
        Assert.True(detector.TryAnalyze(shortWindow, out KeyScores? again));

        float total = 0f;
        foreach (float score in first!.AsSpan())
        {
            total += score;
        }

        Assert.Equal(1.0f, total, 2);

        // The input buffer grows to the longest window and is reused: a shorter one after it must not see the rest.
        Assert.Equal(first.AsSpan().ToArray(), again!.AsSpan().ToArray());
    }

    [Fact]
    public void Reports_NoReading_ForSilence_OrForLessThanThreeSeconds()
    {
        using MadmomOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        Assert.False(detector!.TryAnalyze(new float[detector.RequiredSampleRate * 10], out KeyScores? silent));
        Assert.False(detector.TryAnalyze(ToneFixtures.Sine(440f, detector.RequiredSampleRate, seconds: 2.5), out KeyScores? tooShort));
        Assert.Null(silent);
        Assert.Null(tooShort);
    }

    [Fact]
    public void ItsIdentity_IsNotSKeys_SoTheyNeverShareCachedReadings()
    {
        using MadmomOnnxKeyDetector? madmom = TryCreateDetector(out string reason);
        Assert.SkipWhen(madmom is null, reason);
        using SKeyOnnxKeyDetector? skey = ModelLocator.TryCreateSKeyDetector(out string skeyReason);
        Assert.SkipWhen(skey is null, skeyReason);

        Assert.NotEqual(skey!.Identity, madmom!.Identity);
        Assert.StartsWith("madmom", madmom.Identity, StringComparison.Ordinal);
    }
}
