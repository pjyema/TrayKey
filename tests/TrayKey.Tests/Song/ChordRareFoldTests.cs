// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>A short chord the song hardly plays, beside its relative or parallel, is taken back into that neighbour (an E♭ at the end of a C minor);
/// nothing else is. Segments are made by hand: no audio, no model.</summary>
public class ChordRareFoldTests
{
    private static readonly Chord G = new(7, ChordQuality.Major);
    private static readonly Chord D = new(2, ChordQuality.Major);
    private static readonly Chord B = new(11, ChordQuality.Major);
    private static readonly Chord Bm = new(11, ChordQuality.Minor);
    private static readonly Chord C = new(0, ChordQuality.Major);
    private static readonly Chord Cm = new(0, ChordQuality.Minor);
    private static readonly Chord Eb = new(3, ChordQuality.Major);
    private static readonly Chord Am = new(9, ChordQuality.Minor);
    private static readonly Chord F = new(5, ChordQuality.Major);

    /// <summary>Stretches one after another from 0, each with the length given.</summary>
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

    /// <summary>Verse after verse of G B C Cm, each chord 5 s, with the last second of the C minor an E♭ in the first <paramref name="blips"/>
    /// verses.</summary>
    private static List<ChordSegment> Verses(int verses, int blips)
    {
        var parts = new List<(Chord?, double)>();
        for (int verse = 0; verse < verses; verse++)
        {
            parts.AddRange([(G, 5), (B, 5), (C, 5)]);
            parts.AddRange(verse < blips ? [(Cm, 4), (Eb, 1)] : [(Cm, 5)]);
        }

        return Run([.. parts]);
    }

    [Fact]
    public void TheRelativeMajorAtTheEndOfAMinorChord_IsTakenBackIntoIt_NotIntoTheChordThatFollows()
    {
        // Each E♭ is 1 s of 6 s in all; the C minor plays four times as long. The G after it is longer than the E♭ too, but is nothing to it.
        IReadOnlyList<ChordSegment> folded = ChordRareFold.Apply(Verses(6, 6));

        Assert.DoesNotContain(folded, segment => segment.Chord == Eb);
        ChordSegment firstMinor = folded.First(segment => segment.Chord == Cm);
        Assert.Equal((15, 20), (firstMinor.StartSeconds, firstMinor.EndSeconds));
        Assert.Equal(G, folded.First(segment => segment.StartSeconds == 20).Chord);
    }

    [Fact]
    public void EveryBoundaryThatIsNotTheBlips_StaysWhereItWas()
    {
        List<ChordSegment> original = Verses(6, 6);
        IReadOnlyList<ChordSegment> folded = ChordRareFold.Apply(original);

        Assert.Equal(original.Count - 6, folded.Count);
        Assert.Equal(0, folded[0].StartSeconds);
        Assert.Equal(original[^1].EndSeconds, folded[^1].EndSeconds);
        for (int i = 1; i < folded.Count; i++)
        {
            Assert.Equal(folded[i - 1].EndSeconds, folded[i].StartSeconds);
        }

        Assert.Equal(original.Where(segment => segment.Chord != Eb).Select(segment => segment.Chord), folded.Select(segment => segment.Chord));
    }

    [Fact]
    public void AChordTheSongPlaysAsMuchAsItsNeighbour_IsKept()
    {
        // The E♭ is 1 s here and 20 s elsewhere, as much as the C minor: a chord of the song, not a slip.
        List<ChordSegment> segments = Run((G, 5), (Cm, 4), (Eb, 1), (G, 5), (Eb, 20), (Cm, 5), (G, 5));

        Assert.Equal(segments, ChordRareFold.Apply(segments));
    }

    [Fact]
    public void AParallelMajorOrMinor_IsTakenBackToo()
    {
        // B minor for 1 s between two B majors, which the song plays for 12 s.
        IReadOnlyList<ChordSegment> folded = ChordRareFold.Apply(Run((G, 5), (B, 6), (Bm, 1), (B, 6), (G, 5), (B, 8)));

        Assert.DoesNotContain(folded, segment => segment.Chord == Bm);
        ChordSegment merged = folded.First(segment => segment.Chord == B);
        Assert.Equal((5, 18), (merged.StartSeconds, merged.EndSeconds));
    }

    [Fact]
    public void AShortChordThatIsNeitherTheRelativeNorTheParallel_IsKept()
    {
        // An A minor is C's relative and joins it; an F beside a G or a C is a fourth or a fifth, and nothing joins it.
        List<ChordSegment> segments = Run((G, 8), (F, 1), (G, 8), (C, 8), (Am, 1), (C, 8), (F, 1), (C, 8));

        IReadOnlyList<ChordSegment> folded = ChordRareFold.Apply(segments);

        Assert.DoesNotContain(folded, segment => segment.Chord == Am);
        Assert.Equal(2, folded.Count(segment => segment.Chord == F));
        Assert.Equal(6, folded.Count);
    }

    [Fact]
    public void ARelativeIsTheMajorThreeSemitonesAboveTheMinor_AndAParallelIsTheSameRoot()
    {
        Assert.True(ChordRareFold.AreRelatedOrParallel(Cm, Eb));
        Assert.True(ChordRareFold.AreRelatedOrParallel(Eb, Cm));
        Assert.True(ChordRareFold.AreRelatedOrParallel(Cm, C));
        Assert.True(ChordRareFold.AreRelatedOrParallel(Bm, B));
        Assert.True(ChordRareFold.AreRelatedOrParallel(Bm, D));
        Assert.False(ChordRareFold.AreRelatedOrParallel(Cm, new Chord(8, ChordQuality.Major)));
        Assert.False(ChordRareFold.AreRelatedOrParallel(Cm, new Chord(9, ChordQuality.Major)));
        Assert.False(ChordRareFold.AreRelatedOrParallel(C, G));
        Assert.False(ChordRareFold.AreRelatedOrParallel(Cm, new Chord(3, ChordQuality.Minor)));
        Assert.False(ChordRareFold.AreRelatedOrParallel(Cm, new Chord(0, ChordQuality.Seventh)));
    }

    [Fact]
    public void AChordOfAtLeastTheLongestSeconds_IsKept()
    {
        List<ChordSegment> segments = Run((Cm, 20), (Eb, 1.5), (G, 5), (Cm, 20));

        Assert.Equal(segments, ChordRareFold.Apply(segments, longestSeconds: 1.5));
        Assert.Equal(3, ChordRareFold.Apply(segments, longestSeconds: 1.6).Count);
    }

    [Fact]
    public void TheNeighbourMustBeLongerThanTheChord()
    {
        // The E♭ is 1 s and the C minor beside it 0.5 s: it has no longer neighbour to go to, and the C minor, which has the E♭ as one, is a
        // chord the song plays a great deal more than the E♭.
        List<ChordSegment> segments = Run((G, 5), (Cm, 0.5), (Eb, 1), (G, 5), (Cm, 30));

        Assert.Equal(segments, ChordRareFold.Apply(segments));
    }

    [Fact]
    public void OfTwoNeighboursThatQualify_TheLongerTakesTheChord()
    {
        // B minor is D's relative and B's parallel: beside a D of 3 s and a B of 7 s, the B takes it.
        IReadOnlyList<ChordSegment> folded = ChordRareFold.Apply(Run((G, 4), (D, 3), (Bm, 1), (B, 7), (G, 4), (D, 10), (B, 10)));

        Assert.DoesNotContain(folded, segment => segment.Chord == Bm);
        Assert.Equal((4, 7), (folded[1].StartSeconds, folded[1].EndSeconds));
        Assert.Equal((B, 7.0, 15.0), (folded[2].Chord, folded[2].StartSeconds, folded[2].EndSeconds));
    }

    [Fact]
    public void WhenTheFoldLeavesTheSameChordBesideItself_TheyAreOneStretch_WithTheirConfidencesAveragedOverTheirLengths()
    {
        List<ChordSegment> segments =
        [
            new ChordSegment(0, 6, G),
            new ChordSegment(6, 10, Cm, 0.9),
            new ChordSegment(10, 11, Eb, 0.3),
            new ChordSegment(11, 12, Cm, 0.5),
            new ChordSegment(12, 40, G),
            new ChordSegment(40, 70, Cm),
        ];

        IReadOnlyList<ChordSegment> folded = ChordRareFold.Apply(segments);

        Assert.Equal(4, folded.Count);
        ChordSegment merged = folded[1];
        Assert.Equal((6.0, 12.0, Cm), (merged.StartSeconds, merged.EndSeconds, merged.Chord));
        Assert.Equal(((0.9 * 5) + (0.5 * 1)) / 6, merged.Confidence, 6);
    }

    [Fact]
    public void NoChordIsNeverFolded_AndNeverTakesAChord()
    {
        List<ChordSegment> segments = Run((Cm, 30), (null, 4), (Eb, 1), (null, 4), (Cm, 30));

        IReadOnlyList<ChordSegment> folded = ChordRareFold.Apply(segments);

        Assert.Equal(segments, folded);
        Assert.Equal(2, folded.Count(segment => segment.Chord is null));
    }

    [Fact]
    public void AZeroLongestSeconds_AndFewerThanThreeStretches_ChangeNothing()
    {
        List<ChordSegment> segments = Verses(6, 6);
        List<ChordSegment> two = Run((Cm, 20), (Eb, 1));

        Assert.Same(segments, ChordRareFold.Apply(segments, longestSeconds: 0));
        Assert.Same(two, ChordRareFold.Apply(two));
    }

    [Fact]
    public void WithNothingToFold_TheSameListComesBack()
    {
        List<ChordSegment> clean = Verses(6, 0);

        Assert.Same(clean, ChordRareFold.Apply(clean));
    }

    [Fact]
    public void ASmallerShare_FoldsLess()
    {
        // The E♭ is 4 s of the song in all, the C minor 20 s: a fifth of it, so it folds at a share of a half and not at a tenth. Only the first
        // stands beside a C minor.
        List<ChordSegment> segments = Run((G, 5), (Cm, 20), (Eb, 1), (G, 5), (Eb, 1), (G, 5), (Eb, 1), (G, 5), (Eb, 1), (G, 5));

        Assert.Equal(3, ChordRareFold.Apply(segments, share: 0.5).Count(segment => segment.Chord == Eb));
        Assert.Equal(4, ChordRareFold.Apply(segments, share: 0.1).Count(segment => segment.Chord == Eb));
    }

    [Fact]
    public void ARelativeThatTakesMoreThanTwoFifthsOfItsNeighboursStretch_IsARealChordAndIsKept()
    {
        // A G-sharp minor of 1.1 s after a B of 2.2 s is a vi after a I, as the progression has it; an Eb of 1 s after a C minor of 4 s is a tail.
        List<ChordSegment> progression = Run((B, 30), (G, 2), (B, 2.2), (new Chord(8, ChordQuality.Minor), 1.1), (G, 5), (B, 30));
        List<ChordSegment> tail = Run((B, 30), (G, 2), (Cm, 4), (Eb, 1), (G, 5), (Cm, 30));

        Assert.Equal(progression, ChordRareFold.Apply(progression));
        Assert.DoesNotContain(ChordRareFold.Apply(tail), segment => segment.Chord == Eb);
        Assert.DoesNotContain(ChordRareFold.Apply(progression, lengthShare: 0.5), segment => segment.Chord == new Chord(8, ChordQuality.Minor));
    }

    [Fact]
    public void TheDefaultsAreTheMeasuredOnes()
    {
        Assert.Equal(1.5, ChordRareFold.DefaultSeconds);
        Assert.Equal(0.35, ChordRareFold.DefaultShare);
        Assert.Equal(0.4, ChordRareFold.DefaultLength);
        Assert.Equal(ChordRareFold.DefaultSeconds, ChordOptions.Default.FoldRareSeconds);
        Assert.Equal(ChordRareFold.DefaultShare, ChordOptions.Default.FoldRareShare);
        Assert.Equal(ChordRareFold.DefaultLength, ChordOptions.Default.FoldRareLength);
    }
}
