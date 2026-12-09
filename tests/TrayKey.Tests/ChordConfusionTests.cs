// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>Where the wrong time of a chord estimate goes: one test for each kind of mistake, and the time that is not a mistake.</summary>
public class ChordConfusionTests
{
    private static ChordConfusionSeconds Confuse(string reference, string estimate) =>
        ChordConfusion.Of([new LabeledInterval(0, 4, reference)], [new LabeledInterval(0, 4, estimate)]);

    [Fact]
    public void TheSameRootInTheOtherMode_IsParallel() => Assert.Equal(4, Confuse("C:maj", "C:min").Parallel);

    [Fact]
    public void AMajorForItsRelativeMinor_IsRelative_BothWays()
    {
        Assert.Equal(4, Confuse("C:maj", "A:min").Relative);
        Assert.Equal(4, Confuse("A:min", "C:maj").Relative);
    }

    [Fact]
    public void ARootAFifthAway_IsFifth_EitherWay()
    {
        Assert.Equal(4, Confuse("C:maj", "G:maj").Fifth);
        Assert.Equal(4, Confuse("C:maj", "F:min").Fifth);
    }

    [Fact]
    public void ARootASemitoneAway_IsSemitone_EitherWay()
    {
        Assert.Equal(4, Confuse("C:maj", "C#:maj").Semitone);
        Assert.Equal(4, Confuse("C:maj", "B:maj").Semitone);
    }

    [Fact]
    public void NoChordWhereThereIsOne_IsMissed_AndAChordWhereThereIsNone_IsFalse()
    {
        Assert.Equal(4, Confuse("C:maj", "N").MissedChord);
        Assert.Equal(4, Confuse("N", "C:maj").FalseChord);
    }

    [Fact]
    public void AnyOtherMistake_IsOther() => Assert.Equal(4, Confuse("C:maj", "D:maj").Other);

    [Fact]
    public void RightTime_AndTimeTheScoreLeavesOut_AreNotMistakes()
    {
        Assert.Equal(0, Confuse("C:maj", "C:maj").Wrong);
        Assert.Equal(0, Confuse("C:maj7", "C:maj").Wrong);
        Assert.Equal(0, Confuse("C:sus4", "G:min").Wrong);
    }

    [Fact]
    public void TheTimeIsCountedOverTheStretchesTheTwoDisagree()
    {
        ChordConfusionSeconds seconds = ChordConfusion.Of(
            [new LabeledInterval(0, 2, "C:maj"), new LabeledInterval(2, 4, "A:min")],
            [new LabeledInterval(0, 3, "C:maj")]);

        // From 2 s to 3 s the estimate says C for A minor (relative); after 3 s it is "no chord" for the A minor (missed).
        Assert.Equal(2, seconds.Wrong, 9);
        Assert.Equal(1, seconds.Relative, 9);
        Assert.Equal(1, seconds.MissedChord, 9);
    }

    [Fact]
    public void Shares_AreOfTheWrongTime()
    {
        var seconds = new ChordConfusionSeconds(1, 1, 2, 0, 0, 0, 0);

        Assert.Equal([0.25, 0.25, 0.5, 0, 0, 0, 0], seconds.Shares());
        Assert.All(new ChordConfusionSeconds(0, 0, 0, 0, 0, 0, 0).Shares(), share => Assert.Equal(0, share));
    }
}
