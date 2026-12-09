// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>A chord the network split into two modes of one root is joined into the mode the song plays at least twice as much. Segments are made by
/// hand: no audio, no model.</summary>
public class ChordModePairsTests
{
    private static readonly Chord A = new(9, ChordQuality.Major);
    private static readonly Chord Am = new(9, ChordQuality.Minor);
    private static readonly Chord G = new(7, ChordQuality.Major);
    private static readonly Chord C = new(0, ChordQuality.Major);
    private static readonly Chord Cm = new(0, ChordQuality.Minor);
    private static readonly Chord E = new(4, ChordQuality.Major);
    private static readonly Chord Em = new(4, ChordQuality.Minor);

    private static List<ChordSegment> Run(params (Chord? Chord, double Seconds)[] parts)
    {
        var segments = new List<ChordSegment>();
        double at = 0;
        foreach ((Chord? chord, double seconds) in parts)
        {
            segments.Add(new ChordSegment(at, at + seconds, chord));
            at += seconds;
        }

        return segments;
    }

    [Fact]
    public void AMinorChordHeardFirstAsItsMajor_IsOneMinorChord_WhenTheSongPlaysMinorMuchMore()
    {
        // An A major of 1.1 s and an A minor of 0.7 s where the song plays A minor for 20 s and A major for 4.
        List<ChordSegment> segments = Run((G, 2), (A, 1.1), (Am, 0.7), (C, 2), (Am, 20), (G, 2), (A, 3), (G, 2));

        IReadOnlyList<ChordSegment> joined = ChordModePairs.Apply(segments);

        Assert.Equal(segments.Count - 1, joined.Count);
        Assert.Equal(Am, joined[1].Chord);
        Assert.Equal(2.0, joined[1].StartSeconds, 6);
        Assert.Equal(3.8, joined[1].EndSeconds, 6);
    }

    [Fact]
    public void TheLongerStretchIsFlippedToo_WhenItIsTheOtherModeOfTheChord()
    {
        // A G-sharp minor of 1.1 s and a G-sharp major of 3.1 s, in a song that plays G-sharp minor for 22 s and G-sharp major for 8.
        var gSharpMinor = new Chord(8, ChordQuality.Minor);
        var gSharp = new Chord(8, ChordQuality.Major);
        List<ChordSegment> segments = Run((C, 20), (gSharpMinor, 1.1), (gSharp, 3.1), (E, 2), (gSharpMinor, 20), (gSharp, 5), (G, 2));

        IReadOnlyList<ChordSegment> joined = ChordModePairs.Apply(segments);

        Assert.Equal(gSharpMinor, joined[1].Chord);
        Assert.Equal(20.0, joined[1].StartSeconds, 6);
        Assert.Equal(24.2, joined[1].EndSeconds, 6);
        Assert.Equal(E, joined[2].Chord);
    }

    [Fact]
    public void AModeThatIsNotAtLeastTwiceAsCommon_LeavesThePairAlone()
    {
        // The song plays A minor 1.5 times as much as A major: it does not know which the pair was.
        List<ChordSegment> segments = Run((G, 2), (A, 1.1), (Am, 0.7), (C, 2), (Am, 4), (A, 3), (G, 2));

        Assert.Equal(segments, ChordModePairs.Apply(segments));
        Assert.Equal(segments.Count - 1, ChordModePairs.Apply(segments, dominance: 1).Count);
    }

    [Fact]
    public void TwoLongStretches_AreTwoChords_NotASplitOne()
    {
        // A C major of 5 s and a C minor of 4, side by side and both really played.
        List<ChordSegment> segments = Run((G, 5), (C, 5), (Cm, 4), (G, 5), (C, 5), (Cm, 5), (G, 5), (C, 1));

        Assert.Equal(segments, ChordModePairs.Apply(segments));
    }

    [Fact]
    public void APairOfMoreThanTheSpan_IsKept()
    {
        List<ChordSegment> segments = Run((G, 2), (A, 1.4), (Am, 3.2), (C, 2), (Am, 20), (G, 2));

        Assert.Equal(segments, ChordModePairs.Apply(segments));
        Assert.Equal(segments.Count - 1, ChordModePairs.Apply(segments, spanSeconds: 5).Count);
    }

    [Fact]
    public void AMajorChordWithAMinorOneInTheMiddle_IsOneChordOfTheCommonerMode()
    {
        // E, E minor, E: the E minor is under a second beside E majors the song plays a lot more.
        List<ChordSegment> segments = Run((G, 2), (E, 1.1), (Em, 0.9), (E, 2.4), (G, 2), (E, 20), (Em, 3));

        IReadOnlyList<ChordSegment> joined = ChordModePairs.Apply(segments);

        Assert.Equal(E, joined[1].Chord);
        Assert.Equal(2.0, joined[1].StartSeconds, 6);
        Assert.Equal(6.4, joined[1].EndSeconds, 6);
        Assert.Equal(G, joined[2].Chord);
    }

    [Fact]
    public void ADifferentRootOrNoChord_IsNeverAPair()
    {
        List<ChordSegment> segments = Run((Cm, 20), (null, 1), (C, 1), (G, 1), (Em, 1), (E, 20));

        Assert.Equal(segments, ChordModePairs.Apply(segments));
    }

    [Fact]
    public void ADominanceOfZero_AndFewerThanTwoStretches_ChangeNothing()
    {
        List<ChordSegment> segments = Run((G, 2), (A, 1.1), (Am, 0.7), (C, 2), (Am, 20), (G, 2));
        List<ChordSegment> one = Run((A, 1));

        Assert.Same(segments, ChordModePairs.Apply(segments, dominance: 0));
        Assert.Same(one, ChordModePairs.Apply(one));
    }

    [Fact]
    public void ParallelMeansTheSameRootInTheOtherMode_AndNothingElse()
    {
        Assert.True(ChordModePairs.AreParallel(A, Am));
        Assert.True(ChordModePairs.AreParallel(Am, A));
        Assert.False(ChordModePairs.AreParallel(A, A));
        Assert.False(ChordModePairs.AreParallel(Cm, new Chord(3, ChordQuality.Major)));
        Assert.False(ChordModePairs.AreParallel(C, new Chord(0, ChordQuality.Seventh)));
    }

    [Fact]
    public void TheWinnerKeepsItsConfidence_AndWhatItJoinsIsAveragedOverLengths()
    {
        List<ChordSegment> segments =
        [
            new ChordSegment(0, 6, G),
            new ChordSegment(6, 7, A, 0.9),
            new ChordSegment(7, 8, Am, 0.4),
            new ChordSegment(8, 10, Am, 0.8),
            new ChordSegment(10, 50, G),
            new ChordSegment(50, 70, Am),
        ];

        IReadOnlyList<ChordSegment> joined = ChordModePairs.Apply(segments);

        Assert.Equal(4, joined.Count);
        Assert.Equal(Am, joined[1].Chord);
        Assert.Equal(6.0, joined[1].StartSeconds, 6);
        Assert.Equal(10.0, joined[1].EndSeconds, 6);
        Assert.Equal(((0.4 * 2) + (0.8 * 2)) / 4, joined[1].Confidence, 6);
    }
}
