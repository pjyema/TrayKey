// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public class PairedBootstrapTests
{
    [Fact]
    public void AConstantDifference_HasNoSpread()
    {
        BootstrapInterval interval = PairedBootstrap.MeanDifference([0.3, 0.3, 0.3, 0.3], resamples: 500);

        Assert.Equal(0.3, interval.Delta, 12);
        Assert.Equal(0.3, interval.Low, 12);
        Assert.Equal(0.3, interval.High, 12);
        Assert.True(interval.IsAboveZero);
    }

    [Fact]
    public void AChangeThatHelpsAsOftenAsItHurts_IsNotCalledAGain()
    {
        // One track up a whole point, one down: the mean is zero and the interval straddles it.
        double[] differences = [.. Enumerable.Repeat(1.0, 50), .. Enumerable.Repeat(-1.0, 50), .. new double[400]];

        BootstrapInterval interval = PairedBootstrap.MeanDifference(differences);

        Assert.Equal(0.0, interval.Delta, 12);
        Assert.True(interval.Low < 0 && interval.High > 0);
        Assert.False(interval.IsAboveZero);
        Assert.False(interval.IsBelowZero);
    }

    [Fact]
    public void TheIntervalMatchesTheNormalApproximation_OnALargeSample()
    {
        // 1,000 tracks, 10 % improved by 0.5: mean 0.05, standard error sqrt(0.1 * 0.9 / 1000) * 0.5 = 0.0047.
        double[] differences = [.. Enumerable.Range(0, 1000).Select(i => i % 10 == 0 ? 0.5 : 0.0)];

        BootstrapInterval interval = PairedBootstrap.MeanDifference(differences);

        Assert.Equal(0.05, interval.Delta, 12);
        Assert.InRange(interval.Low, 0.05 - (1.96 * 0.0047) - 0.002, 0.05 - (1.96 * 0.0047) + 0.002);
        Assert.InRange(interval.High, 0.05 + (1.96 * 0.0047) - 0.002, 0.05 + (1.96 * 0.0047) + 0.002);
    }

    [Fact]
    public void TheSameSeed_GivesTheSameInterval()
    {
        double[] differences = [0.5, 0, 0, -0.3, 1, 0, 0.2, 0, 0, -1, 0.7];

        Assert.Equal(PairedBootstrap.MeanDifference(differences, seed: 7), PairedBootstrap.MeanDifference(differences, seed: 7));
        Assert.NotEqual(PairedBootstrap.MeanDifference(differences, seed: 7), PairedBootstrap.MeanDifference(differences, seed: 8));
    }

    [Fact]
    public void Pooled_EveryCorpusWeighsTheSame()
    {
        // A big corpus that did not move and a small one that gained 0.1 on every track: the pooled change is the
        // average of the two corpora's means, not the mean over all tracks, so the small corpus is not drowned.
        double[] big = new double[900];
        double[] small = [.. Enumerable.Repeat(0.1, 100)];

        BootstrapInterval pooled = PairedBootstrap.PooledMeanDifference([big, small], resamples: 1000);

        Assert.Equal(0.05, pooled.Delta, 12);
        Assert.Equal(0.05, pooled.Low, 12);
        Assert.Equal(0.05, pooled.High, 12);
    }

    [Fact]
    public void Pooled_LeavesEmptyCorporaOut_AndRefusesNothingAtAll()
    {
        BootstrapInterval pooled = PairedBootstrap.PooledMeanDifference([[], [0.2, 0.2]], resamples: 100);
        Assert.Equal(0.2, pooled.Delta, 12);

        Assert.Throws<ArgumentException>(() => PairedBootstrap.PooledMeanDifference([[], []]));
    }
}

public class SignTestTests
{
    [Theory]
    [InlineData(0, 0, 1.0)]
    [InlineData(5, 5, 1.0)]
    [InlineData(10, 0, 0.001953125)]      // 2 * 0.5^10
    [InlineData(0, 10, 0.001953125)]
    [InlineData(9, 1, 0.021484375)]       // 2 * (1 + 10) / 1024
    [InlineData(10, 7, 0.629058837890625)]    // a real case on GiantSteps Key: 10 tracks up a class, 7 down
    public void TwoSidedPValue_IsTheExactBinomialTail(int up, int down, double expected)
    {
        Assert.Equal(expected, SignTest.TwoSidedPValue(up, down), 9);
    }

    [Fact]
    public void TwoSidedPValue_StaysFiniteForAThousandMovedTracks()
    {
        double p = SignTest.TwoSidedPValue(600, 400);

        Assert.InRange(p, 1e-12, 1e-8);
    }

    [Fact]
    public void Weighted_WithEqualWeights_IsTheUnweightedInterval()
    {
        double[] differences = [.. Enumerable.Range(0, 200).Select(i => (i % 7) / 10.0 - 0.2)];

        BootstrapInterval plain = PairedBootstrap.MeanDifference(differences, resamples: 2000);
        BootstrapInterval weighted = PairedBootstrap.WeightedMeanDifference(differences, [.. Enumerable.Repeat(3.0, 200)], resamples: 2000);

        Assert.Equal(plain.Delta, weighted.Delta, 12);
        Assert.Equal(plain.Low, weighted.Low, 12);
        Assert.Equal(plain.High, weighted.High, 12);
    }

    [Fact]
    public void Weighted_ALongTrackCountsForMore_SoItsDifferenceDecidesTheMean()
    {
        // Ten short tracks that gained nothing and one track a hundred times as long that gained 0.5: per track the mean is 0.045, by the
        // second it is almost 0.5.
        double[] differences = [.. new double[10], 0.5];
        double[] seconds = [.. Enumerable.Repeat(1.0, 10), 100.0];

        BootstrapInterval weighted = PairedBootstrap.WeightedMeanDifference(differences, seconds);

        Assert.Equal(50.0 / 110.0, weighted.Delta, 12);
        Assert.Equal(0.5 / 11.0, PairedBootstrap.MeanDifference(differences).Delta, 12);
    }

    [Fact]
    public void Weighted_IsSeeded_SoTheSameNumbersGiveTheSameInterval_AndRefusesMismatchedInput()
    {
        double[] differences = [0.1, -0.2, 0.3, 0.0, 0.4];
        double[] seconds = [10, 20, 30, 40, 50];

        Assert.Equal(PairedBootstrap.WeightedMeanDifference(differences, seconds), PairedBootstrap.WeightedMeanDifference(differences, seconds));
        Assert.Throws<ArgumentException>(() => PairedBootstrap.WeightedMeanDifference(differences, seconds[..4]));
        Assert.Throws<ArgumentException>(() => PairedBootstrap.WeightedMeanDifference([], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => PairedBootstrap.WeightedMeanDifference([0.1, 0.2], [1.0, 0.0]));
    }

    [Fact]
    public void WeightedAndPooled_EveryCorpusWeighsTheSame_WhateverItsSeconds()
    {
        // Corpus one: one track, difference 1. Corpus two: a hundred tracks, difference 0. By the corpus the mean is 0.5, however many
        // seconds the second has.
        (IReadOnlyList<double> Differences, IReadOnlyList<double> Weights)[] corpora =
        [
            ([1.0], [5.0]),
            ([.. new double[100]], [.. Enumerable.Repeat(1000.0, 100)]),
        ];

        BootstrapInterval pooled = PairedBootstrap.PooledWeightedMeanDifference(corpora);

        Assert.Equal(0.5, pooled.Delta, 12);
    }
}
