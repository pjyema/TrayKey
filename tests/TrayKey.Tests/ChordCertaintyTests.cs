// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>How sure a chord was against how often it was right: the bins the "unsure" level is read off. Each case is made by hand.</summary>
public class ChordCertaintyTests
{
    private static LabeledInterval Chord(double start, double end, string label) => new(start, end, label);

    private static ChordCertainty Bin(double certainty, double seconds, double rightSeconds) =>
        ChordCertainty.Of(
            [Chord(0, seconds, "C:maj")],
            [certainty],
            [Chord(0, rightSeconds, "C:maj"), Chord(rightSeconds, seconds, "F:maj")]);

    [Fact]
    public void ASecond_GoesToTheBinOfItsChordsCertainty_AndIsRightWhenTheMajorMinorScoreSaysSo()
    {
        ChordCertainty bins = ChordCertainty.Of(
            [Chord(0, 10, "C:maj"), Chord(10, 20, "A:min")],
            [0.95, 0.35],
            [Chord(0, 10, "C:maj"), Chord(10, 15, "A:min"), Chord(15, 20, "F:maj")]);

        Assert.Equal(ChordCertainty.Bins, bins.ScoredSeconds.Count);
        Assert.Equal((10, 10, 10), (bins.ShownSeconds[9], bins.ScoredSeconds[9], bins.RightSeconds[9]));
        Assert.Equal((10, 10, 5), (bins.ShownSeconds[3], bins.ScoredSeconds[3], bins.RightSeconds[3]));
        Assert.Equal(1.0, bins.ShareRight[9]);
        Assert.Equal(0.5, bins.ShareRight[3]);
        Assert.Null(bins.ShareRight[0]);
    }

    [Fact]
    public void ACertaintyOfExactlyOne_IsInTheTopBin_AndOneOfExactlyATenthInTheBinItStarts()
    {
        ChordCertainty bins = ChordCertainty.Of([Chord(0, 4, "C:maj"), Chord(4, 6, "G:maj")], [1.0, 0.4], null);

        Assert.Equal(4, bins.ShownSeconds[9]);
        Assert.Equal(2, bins.ShownSeconds[4]);
    }

    [Fact]
    public void AChordTheReferenceCannotScore_IsShownButNotScored()
    {
        ChordCertainty bins = ChordCertainty.Of([Chord(0, 10, "C:maj")], [0.75], [Chord(0, 4, "C:maj"), Chord(4, 10, "X")]);

        Assert.Equal(10, bins.ShownSeconds[7]);
        Assert.Equal(4, bins.ScoredSeconds[7]);
        Assert.Equal(4, bins.RightSeconds[7]);
    }

    [Fact]
    public void WithNoReference_OnlyTheTimeShownIsCounted()
    {
        ChordCertainty bins = ChordCertainty.Of([Chord(0, 10, "C:maj"), Chord(10, 12, "N")], [0.55, 0.15], null);

        Assert.Equal(10, bins.ShownSeconds[5]);
        Assert.Equal(2, bins.ShownSeconds[1]);
        Assert.Equal(0, bins.ScoredSeconds.Sum());
    }

    [Fact]
    public void TheBins_HoldExactlyWhatTheMajorMinorScoreCounts_WhenTheEstimateCoversTheReference()
    {
        LabeledInterval[] reference = [Chord(0, 3.2, "C:maj"), Chord(3.2, 7.9, "A:min7"), Chord(7.9, 9, "D:sus4"), Chord(9, 12.5, "N")];
        LabeledInterval[] estimate = [Chord(0, 2.5, "C:maj"), Chord(2.5, 8.4, "A:min"), Chord(8.4, 11, "N"), Chord(11, 12.5, "G:maj")];

        ChordScore score = ChordScoring.Score(reference, estimate);
        ChordCertainty bins = ChordCertainty.Of(estimate, [0.9, 0.3, 0.3, 0.6], reference);

        Assert.Equal(score.ScoredSeconds, bins.ScoredSeconds.Sum(), precision: 9);
        Assert.Equal(score.MajMinSeconds, bins.RightSeconds.Sum(), precision: 9);
        Assert.Equal(12.5, bins.ShownSeconds.Sum(), precision: 9);
    }

    [Fact]
    public void UnsureBelow_IsTheTopOfTheHighestBinThatWasRightLessThanHalfTheTime()
    {
        // Right 5 % of the time in the lowest bin, 15 % in the next, up to 95 %: under half up to the bin from 0.4 (45 %).
        ChordCertainty bins = ChordCertainty.Sum(Enumerable.Range(0, 10).Select(bin => Bin((bin + 0.5) / 10, 100, 5 + (bin * 10))));

        Assert.Equal(0.5, bins.UnsureBelow(), precision: 9);
        Assert.Equal(0.5, bins.ShareShownBelow(0.5), precision: 9);
        Assert.Equal(0, bins.ShareShownBelow(0));
        Assert.Equal(1, bins.ShareShownBelow(1), precision: 9);
    }

    [Fact]
    public void ABinRightExactlyHalfTheTime_IsNotUnsure()
    {
        ChordCertainty bins = ChordCertainty.Sum([Bin(0.25, 100, 50), Bin(0.15, 100, 49), Bin(0.85, 100, 90)]);

        Assert.Equal(0.2, bins.UnsureBelow(), precision: 9);
    }

    [Fact]
    public void ABinWithUnderAHundredthOfTheScoredTime_DoesNotDecide_AndNothingIsUnsureWhenNoBinWasMostlyWrong()
    {
        // 0.9 s of 100.9 at a high certainty, all wrong: too little to say.
        ChordCertainty sparse = ChordCertainty.Sum([Bin(0.95, 0.9, 0), Bin(0.35, 50, 10), Bin(0.75, 50, 45)]);
        Assert.Equal(0.4, sparse.UnsureBelow(), precision: 9);

        ChordCertainty enough = ChordCertainty.Sum([Bin(0.95, 1.1, 0), Bin(0.35, 50, 10), Bin(0.75, 50, 45)]);
        Assert.Equal(1.0, enough.UnsureBelow(), precision: 9);

        Assert.Equal(0, Bin(0.7, 100, 80).UnsureBelow());
        Assert.Equal(0, ChordCertainty.Of([Chord(0, 10, "C:maj")], [0.1], null).UnsureBelow());
    }

    [Fact]
    public void TheSum_AddsTheSecondsOfEveryTrack()
    {
        ChordCertainty sum = ChordCertainty.Sum([Bin(0.15, 10, 10), Bin(0.15, 30, 0)]);

        Assert.Equal(40, sum.ScoredSeconds[1]);
        Assert.Equal(0.25, sum.ShareRight[1]);
        Assert.Equal(0, ChordCertainty.Sum([]).ShownSeconds.Sum());
    }

    [Fact]
    public void EveryChord_NeedsItsCertainty() =>
        Assert.Throws<ArgumentException>(() => ChordCertainty.Of([Chord(0, 10, "C:maj")], [], null));
}
