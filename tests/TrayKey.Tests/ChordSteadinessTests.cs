// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>The measures of how steady chords are, which need no reference: each case is made by hand with a known answer.</summary>
public class ChordSteadinessTests
{
    private static readonly Chord C = new(0, ChordQuality.Major);
    private static readonly Chord F = new(5, ChordQuality.Major);
    private static readonly Chord Am = new(9, ChordQuality.Minor);
    private static readonly Chord CSharp = new(1, ChordQuality.Major);

    private static ChordSegment Segment(double start, double end, Chord? chord) => new(start, end, chord);

    [Fact]
    public void ChangesAMinute_CountsTheChangesOverTheLength()
    {
        ChordSteadinessScore score = ChordSteadiness.Of([Segment(0, 15, C), Segment(15, 30, F), Segment(30, 60, C)], [], null, 60);

        Assert.Equal(2, score.Changes);
        Assert.Equal(2, score.ChangesPerMinute, 9);
    }

    [Fact]
    public void AFlicker_IsAChangeToAShortChordThatTheFirstFollowsAgain()
    {
        // C, a half second of F, C again: both changes belong to the flicker, one of the two is counted as it.
        ChordSteadinessScore score = ChordSteadiness.Of([Segment(0, 5, C), Segment(5, 5.5, F), Segment(5.5, 10, C)], [], null, 10);

        Assert.Equal(2, score.Changes);
        Assert.Equal(0.5, score.ReturnShare, 9);
    }

    [Fact]
    public void AShortChordThatIsNotFollowedByTheFirst_IsNotAFlicker()
    {
        ChordSteadinessScore score = ChordSteadiness.Of([Segment(0, 5, C), Segment(5, 5.5, F), Segment(5.5, 10, Am)], [], null, 10);

        Assert.Equal(0, score.ReturnShare);
    }

    [Fact]
    public void ShortChords_AreThoseUnderTheMedianBeatInterval_OrHalfASecondWithoutBeats()
    {
        ChordSegment[] chords = [Segment(0, 0.4, C), Segment(0.4, 4, F)];

        Assert.Equal(0.5, ChordSteadiness.Of(chords, [], null, 4).ShortShare, 9);

        // A beat a second: the median interval is 1 s, so the 0.4 s chord is short and the 3.6 s one is not.
        Assert.Equal(0.5, ChordSteadiness.Of(chords, [0, 1, 2, 3, 4], null, 4).ShortShare, 9);

        // A beat every 0.25 s: nothing is shorter than that.
        Assert.Equal(0, ChordSteadiness.Of(chords, [.. Enumerable.Range(0, 17).Select(i => i * 0.25)], null, 4).ShortShare);
    }

    [Fact]
    public void ChangesOnTheBeat_AreWithin70MsOfABeatOrOfTheMiddleBetweenTwo()
    {
        double[] beats = [0, 1, 2, 3, 4];
        ChordSegment[] onBeat = [Segment(0, 1.05, C), Segment(1.05, 2.5, F), Segment(2.5, 4, C)];
        ChordSegment[] off = [Segment(0, 1.3, C), Segment(1.3, 4, F)];

        // 1.05 is within 70 ms of the beat at 1; 2.5 is the midpoint of 2 and 3.
        Assert.Equal(1.0, ChordSteadiness.Of(onBeat, beats, null, 4).OnBeatShare);
        Assert.Equal(0, ChordSteadiness.Of(off, beats, null, 4).OnBeatShare);
    }

    [Fact]
    public void ChangesOnTheBeat_AreUnknownWithoutTwoBeats()
    {
        Assert.Null(ChordSteadiness.Of([Segment(0, 1, C), Segment(1, 2, F)], [1.0], null, 2).OnBeatShare);
    }

    [Fact]
    public void NoChord_IsItsShareOfTheLength()
    {
        ChordSteadinessScore score = ChordSteadiness.Of([Segment(0, 1, null), Segment(1, 4, C)], [], null, 4);

        Assert.Equal(0.25, score.NoChordShare, 9);
    }

    [Fact]
    public void TheKeysOwnTriads_AreThoseOfItsScale()
    {
        var cMajor = new MusicalKey(0, KeyMode.Major);

        // C major and Am are in C major; C sharp major is not. 3 s in key out of 4.
        ChordSteadinessScore score = ChordSteadiness.Of([Segment(0, 2, C), Segment(2, 3, Am), Segment(3, 4, CSharp)], [], cMajor, 4);

        Assert.Equal(0.75, score.DiatonicShare!.Value, 9);
        Assert.Null(ChordSteadiness.Of([Segment(0, 2, C)], [], null, 2).DiatonicShare);
    }

    [Fact]
    public void InAMinorKey_TheTriadsAreI_III_iv_v_V_VI_AndVII()
    {
        var aMinor = new MusicalKey(9, KeyMode.Minor);
        ChordSegment[] chords =
        [
            Segment(0, 1, Am),                           // i
            Segment(1, 2, C),                            // III
            Segment(2, 3, new Chord(4, ChordQuality.Major)), // V
            Segment(3, 4, new Chord(4, ChordQuality.Minor)), // v
            Segment(4, 5, CSharp),                       // not in the key
        ];

        Assert.Equal(0.8, ChordSteadiness.Of(chords, [], aMinor, 5).DiatonicShare!.Value, 9);
    }
}
