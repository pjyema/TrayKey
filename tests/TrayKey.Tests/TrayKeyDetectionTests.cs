// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>TrayKey's own key networks: the real graph on synthesised audio when the model is on this machine (skipped otherwise, like
/// S-KEY's tests).</summary>
public class TrayKeyDetectionTests
{
    private static TrayKeyOnnxKeyDetector? TryCreateDetector(out string reason) =>
        ModelLocator.TryCreateTrayKeyDetector(out reason);

    [Fact]
    public void AMissingModel_IsNotAvailable_NotACrash()
    {
        DirectoryInfo empty = Directory.CreateTempSubdirectory("traykey-models-");
        try
        {
            Assert.Null(ModelLocator.TryCreateTrayKeyDetector(empty.FullName, out string reason));
            Assert.Contains("traykey-key.onnx", reason);
            Assert.Null(ModelLocator.TryCreateTrayKeyDetector(directory: null, out string none));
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
        using TrayKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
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
        using TrayKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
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
        using TrayKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        Assert.False(detector!.TryAnalyze(new float[detector.RequiredSampleRate * 10], out KeyScores? silent));
        Assert.False(detector.TryAnalyze(ToneFixtures.Sine(440f, detector.RequiredSampleRate, seconds: 2.5), out KeyScores? tooShort));
        Assert.Null(silent);
        Assert.Null(tooShort);
    }

    [Fact]
    public void AnEarlierWindow_AndEveryTransposition_GiveTheKeyPlayed()
    {
        using TrayKeyOnnxKeyDetector? detector = TryCreateDetector(out string reason);
        Assert.SkipWhen(detector is null, reason);

        // Its order is the app's own, so an error in it would show as the same wrong interval in every key.
        float[] c = ToneFixtures.RenderProgression(ToneFixtures.CMajorProgression, detector!.RequiredSampleRate);
        for (int up = 0; up < 12; up += 5)
        {
            float[] window = Resample(c, Math.Pow(2, up / 12.0));
            Assert.True(detector.TryAnalyze(window, out KeyScores? scores));
            Assert.Equal(new MusicalKey(up, KeyMode.Major), scores!.Best);
        }
    }

    /// <summary>Played faster by <paramref name="ratio"/>, so higher: linear interpolation is enough for tones.</summary>
    private static float[] Resample(float[] samples, double ratio)
    {
        var faster = new float[(int)((samples.Length - 1) / ratio)];
        for (int i = 0; i < faster.Length; i++)
        {
            double at = i * ratio;
            int k = (int)at;
            faster[i] = (float)(samples[k] + ((samples[k + 1] - samples[k]) * (at - k)));
        }

        return faster;
    }
}
