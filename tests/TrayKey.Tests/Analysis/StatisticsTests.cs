// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The one median and the one percentile the program's tools share. Each takes values already sorted.</summary>
public class StatisticsTests
{
    [Theory]
    [InlineData(new[] { 3.0 }, 3.0)]
    [InlineData(new[] { 1.0, 2.0, 9.0 }, 2.0)]
    [InlineData(new[] { 1.0, 2.0, 4.0, 10.0 }, 3.0)]
    public void Median_IsTheMiddleValue_OrTheMeanOfTheTwoMiddleOnes(double[] sorted, double expected)
    {
        Assert.Equal(expected, Statistics.Median(sorted));
    }

    [Theory]
    [InlineData(new[] { 5.0 }, 5.0)]
    [InlineData(new[] { 1.0, 2.0, 9.0 }, 2.0)]
    [InlineData(new[] { 1.0, 2.0, 4.0, 10.0 }, 4.0)]
    public void UpperMedian_IsTheMiddleValue_OrTheUpperOfTheTwoMiddleOnes(double[] sorted, double expected)
    {
        Assert.Equal(expected, Statistics.UpperMedian(sorted));
    }

    [Theory]
    [InlineData(0.0, 1.0)]
    [InlineData(0.25, 2.0)]
    [InlineData(0.5, 3.0)]
    [InlineData(0.9, 4.6)]
    [InlineData(1.0, 5.0)]
    public void Percentile_InterpolatesBetweenTheTwoNearestRanks(double fraction, double expected)
    {
        Assert.Equal(expected, Statistics.Percentile([1.0, 2.0, 3.0, 4.0, 5.0], fraction), 12);
    }

    [Fact]
    public void Percentile_OfOneValue_IsThatValue()
    {
        Assert.Equal(7.5, Statistics.Percentile([7.5], 0.95));
    }

    [Fact]
    public void ThePercentileAtHalf_IsTheMedian()
    {
        double[] sorted = [1.0, 2.0, 4.0, 10.0];

        Assert.Equal(Statistics.Median(sorted), Statistics.Percentile(sorted, 0.5));
    }

    [Fact]
    public void NothingHasNoMedianAndNoPercentile()
    {
        Assert.Throws<ArgumentException>(() => Statistics.Median([]));
        Assert.Throws<ArgumentException>(() => Statistics.UpperMedian([]));
        Assert.Throws<ArgumentException>(() => Statistics.Percentile([], 0.5));
    }
}
