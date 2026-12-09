// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// The fusion of key models: the arithmetic with fake models, always; with the real ones, when fetched.
/// </summary>
public sealed class FusedKeyDetectorTests
{
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    /// <summary>A model that answers the same distribution for any window it accepts.</summary>
    private sealed class FixedModel(float[] distribution, string name = "fixed", int minimumSamples = 3000) : IKeyDetector
    {
        public string Name => name;

        public string Identity => $"{name} identity";

        public int RequiredSampleRate => 1000;

        public int MinimumSampleCount => minimumSamples;

        public int Calls { get; private set; }

        public bool Disposed { get; private set; }

        public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
        {
            Calls++;
            scores = monoSamples.Length >= minimumSamples ? new KeyScores([.. distribution]) : null;
            return scores is not null;
        }

        public void Dispose() => Disposed = true;
    }

    private static float[] Peaked(MusicalKey key, float peak)
    {
        float[] p = [.. Enumerable.Repeat((1f - peak) / (MusicalKey.Count - 1), MusicalKey.Count)];
        p[key.Index] = peak;
        return p;
    }

    [Fact]
    public void TheFusion_IsTheNormalisedProductOfTheModels()
    {
        float[] first = Peaked(CMajor, 0.5f);
        float[] second = Peaked(AMinor, 0.6f);
        using var fused = new FusedKeyDetector([(new FixedModel(first, "one"), 1.0), (new FixedModel(second, "two"), 1.0)]);

        Assert.True(fused.TryAnalyze(new float[4000], out KeyScores? scores));

        double[] product = [.. first.Zip(second, (a, b) => (a + (double)FusedKeyDetector.ProbabilityFloor) * (b
            + FusedKeyDetector.ProbabilityFloor))];
        double total = product.Sum();
        for (int k = 0; k < MusicalKey.Count; k++)
        {
            Assert.Equal(product[k] / total, scores![k], 5);
        }

        Assert.Equal(1.0, scores!.AsSpan().ToArray().Sum(), 4);
    }

    [Fact]
    public void AKeyBothModelsFindLikely_BeatsAKeyOneIsSureOfAndTheOtherRulesOut()
    {
        float[] sure = Peaked(CMajor, 0.7f);
        sure[AMinor.Index] = 0.25f;
        float[] other = Peaked(AMinor, 0.5f);
        other[CMajor.Index] = 0.0001f;
        using var fused = new FusedKeyDetector([(new FixedModel(sure, "sure"), 1.0), (new FixedModel(other, "other"), 1.0)]);

        Assert.True(fused.TryAnalyze(new float[4000], out KeyScores? scores));
        Assert.Equal(AMinor, scores!.Best);
    }

    [Fact]
    public void OneModel_GivesItsOwnAnswer()
    {
        float[] own = Peaked(AMinor, 0.4f);
        using var fused = new FusedKeyDetector([(new FixedModel(own), 1.0)]);

        Assert.True(fused.TryAnalyze(new float[4000], out KeyScores? scores));
        for (int k = 0; k < MusicalKey.Count; k++)
        {
            Assert.Equal(own[k], scores![k], 4);
        }
    }

    [Fact]
    public void AModelThatCannotReadTheWindow_DropsOutOfIt()
    {
        var longOnly = new FixedModel(Peaked(CMajor, 0.9f), "long", minimumSamples: 10_000);
        var shortToo = new FixedModel(Peaked(AMinor, 0.6f), "short", minimumSamples: 3000);
        using var fused = new FusedKeyDetector([(longOnly, 1.0), (shortToo, 1.0)]);

        Assert.Equal(3000, fused.MinimumSampleCount);
        Assert.True(fused.TryAnalyze(new float[5000], out KeyScores? early));
        Assert.Equal(AMinor, early!.Best);
        Assert.False(fused.TryAnalyze(new float[1000], out KeyScores? none));
        Assert.Null(none);
    }

    [Fact]
    public void AMinorBias_TipsATieTowardsMinor_AndIsPartOfTheIdentity()
    {
        float[] tied = Peaked(CMajor, 0.4f);
        tied[AMinor.Index] = 0.4f;
        using var plain = new FusedKeyDetector([(new FixedModel(tied, "one"), 1.0)]);
        using var biased = new FusedKeyDetector([(new FixedModel(tied, "one"), 1.0)], minorBias: 0.2);

        Assert.True(biased.TryAnalyze(new float[4000], out KeyScores? scores));
        Assert.Equal(AMinor, scores!.Best);
        Assert.Equal(Math.Exp(0.2), scores[AMinor] / scores[CMajor], 3);
        Assert.NotEqual(plain.Identity, biased.Identity);
    }

    [Fact]
    public void TheDefault_IsTheFittedFusion_TheTrayRuns()
    {
        using FusedKeyDetector fused = FusedKeyDetector.Default(new FixedModel(Peaked(CMajor, 0.5f), "S-KEY"), new FixedModel(Peaked(CMajor,
            0.5f), "madmom"));

        Assert.Equal(2, fused.ModelCount);
        Assert.Equal("S-KEY + madmom", fused.Name);
        Assert.Contains("0.387 x S-KEY identity", fused.Identity);
        Assert.Contains("0.445 x madmom identity", fused.Identity);
        Assert.Contains("0.202 on minor", fused.Identity);
    }

    [Fact]
    public void ItsIdentity_ChangesWithAnyModelOrWeight()
    {
        string Identity(double weight, string second) =>
            new FusedKeyDetector([(new FixedModel(Peaked(CMajor, 0.5f), "one"), 1.0), (new FixedModel(Peaked(CMajor, 0.5f), second),
                weight)]).Identity;

        Assert.Equal(Identity(1.0, "two"), Identity(1.0, "two"));
        Assert.NotEqual(Identity(1.0, "two"), Identity(1.25, "two"));
        Assert.NotEqual(Identity(1.0, "two"), Identity(1.0, "three"));
    }

    [Fact]
    public void ItOwnsItsModels_UnlessToldOtherwise()
    {
        var one = new FixedModel(Peaked(CMajor, 0.5f));
        var two = new FixedModel(Peaked(CMajor, 0.5f));
        new FusedKeyDetector([(one, 1.0), (two, 1.0)]).Dispose();
        Assert.True(one.Disposed && two.Disposed);

        var kept = new FixedModel(Peaked(CMajor, 0.5f));
        new FusedKeyDetector([(kept, 1.0)], ownsModels: false).Dispose();
        Assert.False(kept.Disposed);
    }

    [Fact]
    public void Nonsense_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => new FusedKeyDetector([]));
        Assert.Throws<ArgumentException>(() => new FusedKeyDetector([(new FixedModel(Peaked(CMajor, 0.5f)), 0.0)]));
        Assert.Throws<ArgumentException>(() => new FusedKeyDetector([(new FixedModel(Peaked(CMajor, 0.5f)), double.NaN)]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(7)]
    public void TheRealFusion_FollowsATransposition(int semitones)
    {
        SKeyOnnxKeyDetector? skey = ModelLocator.TryCreateSKeyDetector(out string reason);
        MadmomOnnxKeyDetector? madmom = ModelLocator.TryCreateMadmomDetector(out string madmomReason);
        Assert.SkipWhen(skey is null, reason);
        Assert.SkipWhen(madmom is null, madmomReason);

        using var fused = new FusedKeyDetector([(skey!, 1.0), (madmom!, 1.0)]);
        float[] audio = ToneFixtures.RenderProgression(
            ToneFixtures.Transpose(ToneFixtures.AMinorProgression, semitones), fused.RequiredSampleRate);

        Assert.True(fused.TryAnalyze(audio, out KeyScores? scores));
        Assert.Equal(new MusicalKey((9 + semitones) % 12, KeyMode.Minor), scores!.Best);
    }
}
