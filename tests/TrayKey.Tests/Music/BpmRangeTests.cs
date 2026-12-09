// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class BpmRangeTests
{
    [Theory]
    [InlineData(BpmRange.From60To120, 60, 120)]
    [InlineData(BpmRange.From70To140, 70, 140)]
    [InlineData(BpmRange.From80To160, 80, 160)]
    [InlineData(BpmRange.From90To180, 90, 180)]
    public void EveryFoldingRange_SpansExactlyOneOctave(BpmRange range, double low, double high)
    {
        Assert.Equal((low, high), BpmRanges.Bounds(range));
        Assert.Equal(2.0, high / low);
    }

    [Theory]
    [InlineData(BpmRange.From60To120, 64, 64)]       // already inside
    [InlineData(BpmRange.From60To120, 128, 64)]      // one octave too fast: halved
    [InlineData(BpmRange.From60To120, 250, 62.5)]    // two octaves too fast
    [InlineData(BpmRange.From60To120, 45, 90)]       // too slow: doubled
    [InlineData(BpmRange.From60To120, 120, 120)]     // the ends belong to the range
    [InlineData(BpmRange.From60To120, 60, 60)]
    [InlineData(BpmRange.From70To140, 68, 136)]
    [InlineData(BpmRange.From80To160, 174, 87)]      // drum and bass, as half time
    [InlineData(BpmRange.From90To180, 87, 174)]      // the same tune, as full time
    [InlineData(BpmRange.From90To180, 200, 100)]
    public void Fold_MovesTheTempoByWholeOctavesIntoTheRange(BpmRange range, double bpm, double expected)
    {
        Assert.Equal(expected, BpmRanges.Fold(bpm, range), precision: 6);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(64)]
    [InlineData(128)]
    [InlineData(240)]
    public void Auto_LeavesTheTempoAlone(double bpm)
    {
        Assert.Equal(bpm, BpmRanges.Fold(bpm, BpmRange.Auto));
    }

    [Fact]
    public void Fold_NeverLeavesTheRange_ForAnyTempoTheDetectorCanSay()
    {
        foreach (BpmRange range in Enum.GetValues<BpmRange>().Where(r => r != BpmRange.Auto))
        {
            (double low, double high) = BpmRanges.Bounds(range);
            for (double bpm = 40; bpm <= 240; bpm += 0.5)
            {
                double folded = BpmRanges.Fold(bpm, range);
                Assert.InRange(folded, low, high);

                // Only ever by whole octaves: the ratio is a power of two.
                double octaves = Math.Log2(folded / bpm);
                Assert.Equal(Math.Round(octaves), octaves, precision: 9);
            }
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.PositiveInfinity)]
    public void Fold_LeavesNonsenseAlone_RatherThanLoopingForever(double bpm)
    {
        Assert.Equal(bpm, BpmRanges.Fold(bpm, BpmRange.From60To120));
    }

    [Fact]
    public void Auto_IsTheDetectorsOwnRange()
    {
        Assert.Equal((40.0, 240.0), BpmRanges.Bounds(BpmRange.Auto));
    }

    [Theory]
    [InlineData(BpmRange.Auto, "Auto (40-240)")]
    [InlineData(BpmRange.From60To120, "60-120")]
    [InlineData(BpmRange.From90To180, "90-180")]
    public void EveryRange_HasALabelForTheLog(BpmRange range, string expected)
    {
        Assert.Equal(expected, BpmRanges.Label(range));
    }

    [Theory]
    [InlineData(BpmRange.Auto, "40-240")]      // the word "Auto" is the tray's, in the person's language
    [InlineData(BpmRange.From60To120, "60-120")]
    [InlineData(BpmRange.From90To180, "90-180")]
    public void EveryRange_HasItsNumbersApartFromAnyWord(BpmRange range, string expected)
    {
        Assert.Equal(expected, BpmRanges.Numbers(range));
    }
}
