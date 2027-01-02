// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The chord path of a whole file made into the segments a chart is written from: runs of one class, the flickers folded into the longer
/// neighbour, the last one ending where the song does.</summary>
public class ChordSegmentsTests
{
    private const double Hop = 0.1;

    private static readonly int C = ChordClasses.FromChord(new Chord(0, ChordQuality.Major));
    private static readonly int F = ChordClasses.FromChord(new Chord(5, ChordQuality.Major));
    private static readonly int G = ChordClasses.FromChord(new Chord(7, ChordQuality.Major));

    private static int[] Path(params (int Class, int Frames)[] parts) => [.. parts.SelectMany(part => Enumerable.Repeat(part.Class, part.Frames))];

    [Fact]
    public void ARun_IsOneSegment_FromItsFirstFrameToTheNext()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(Path((C, 20), (G, 30)), Hop, durationSeconds: 5.0);

        Assert.Equal(2, segments.Count);
        Assert.Equal(new ChordSegment(0, 2.0, new Chord(0, ChordQuality.Major)), segments[0]);
        Assert.Equal(new ChordSegment(2.0, 5.0, new Chord(7, ChordQuality.Major)), segments[1]);
    }

    [Fact]
    public void TheLastSegment_EndsWhereTheSongDoes_NotAtTheLastFramesEdge()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(Path((C, 20), (G, 21)), Hop, durationSeconds: 4.05);

        Assert.Equal(4.05, segments[^1].EndSeconds);
    }

    [Fact]
    public void NoChord_IsASegmentWithNoChord()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(Path((C, 20), (ChordClasses.NoChord, 20)), Hop, durationSeconds: 4.0);

        Assert.Null(segments[1].Chord);
    }

    [Fact]
    public void AFlickerUnderTheShortestChord_IsFoldedIntoTheLongerNeighbour()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(Path((C, 30), (F, 2), (G, 20)), Hop, durationSeconds: 5.2);

        Assert.Equal(2, segments.Count);
        Assert.Equal(new Chord(0, ChordQuality.Major), segments[0].Chord);
        Assert.Equal(3.2, segments[0].EndSeconds, precision: 9);          // the longer neighbour took the flicker
        Assert.Equal(new Chord(7, ChordQuality.Major), segments[1].Chord);
    }

    [Fact]
    public void AChordOfThreeTenths_IsKept_AndOneOfTwoTenthsIsKeptOnlyWhenTheShortestIsLower()
    {
        int[] path = Path((C, 30), (F, 3), (G, 20));

        Assert.Equal(3, ChordSegments.FromPath(path, Hop, durationSeconds: 5.3).Count);
        Assert.Equal(2, ChordSegments.FromPath(Path((C, 30), (F, 2), (G, 20)), Hop, durationSeconds: 5.2).Count);
        Assert.Equal(3, ChordSegments.FromPath(Path((C, 30), (F, 2), (G, 20)), Hop, durationSeconds: 5.2, shortestSeconds: 0.1).Count);
    }

    [Fact]
    public void WhenTheNeighboursAreEqual_TheEarlierOneTakesTheFlicker()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(Path((C, 20), (F, 2), (G, 20)), Hop, durationSeconds: 4.2);

        Assert.Equal(2.2, segments[0].EndSeconds, precision: 9);
    }

    [Fact]
    public void AFlickerBetweenTwoRunsOfTheSameChord_JoinsThem()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(Path((C, 20), (F, 1), (C, 15)), Hop, durationSeconds: 3.6);

        ChordSegment only = Assert.Single(segments);
        Assert.Equal((0, 3.6), (only.StartSeconds, only.EndSeconds));
    }

    [Fact]
    public void ChainedFlickers_AreAllFolded()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(Path((C, 20), (F, 1), (G, 1), (F, 1), (G, 20)), Hop, durationSeconds: 4.3);

        Assert.Equal(2, segments.Count);
        Assert.All(segments, segment => Assert.True(segment.EndSeconds - segment.StartSeconds >= ChordSegments.ShortestSeconds));
    }

    [Fact]
    public void ASongShorterThanAFlicker_KeepsItsOneSegment()
    {
        ChordSegment only = Assert.Single(ChordSegments.FromPath(Path((C, 2)), Hop, durationSeconds: 0.2));

        Assert.Equal((0, 0.2), (only.StartSeconds, only.EndSeconds));
    }

    [Fact]
    public void AShift_MovesEveryInnerBoundary_AndNeitherEnd()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            Path((C, 20), (G, 30), (F, 20)), Hop, durationSeconds: 7.0, boundaryShiftSeconds: -0.05);

        Assert.Equal(3, segments.Count);
        Assert.Equal(0, segments[0].StartSeconds);
        Assert.Equal(1.95, segments[0].EndSeconds, precision: 9);
        Assert.Equal(1.95, segments[1].StartSeconds, precision: 9);
        Assert.Equal(4.95, segments[1].EndSeconds, precision: 9);
        Assert.Equal(4.95, segments[2].StartSeconds, precision: 9);
        Assert.Equal(7.0, segments[2].EndSeconds);
    }

    [Fact]
    public void AShiftPastTheStart_IsHeldAtZero_AndTheSegmentLeftWithNoLengthIsDropped()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            Path((C, 2), (G, 20)), Hop, durationSeconds: 2.2, shortestSeconds: 0, boundaryShiftSeconds: -0.5);

        ChordSegment only = Assert.Single(segments);
        Assert.Equal(new ChordSegment(0, 2.2, new Chord(7, ChordQuality.Major)), only);
    }

    [Fact]
    public void AShiftPastTheEnd_IsHeldAtTheDuration_AndTheSegmentLeftWithNoLengthIsDropped()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            Path((C, 20), (G, 1)), Hop, durationSeconds: 2.05, shortestSeconds: 0, boundaryShiftSeconds: 0.5);

        ChordSegment only = Assert.Single(segments);
        Assert.Equal(new ChordSegment(0, 2.05, new Chord(0, ChordQuality.Major)), only);
    }

    [Fact]
    public void ANoShift_GivesWhatTheDefaultsGive() =>
        Assert.Equal(
            ChordSegments.FromPath(Path((C, 20), (F, 2), (G, 20)), Hop, durationSeconds: 4.2),
            ChordSegments.FromPath(Path((C, 20), (F, 2), (G, 20)), Hop, durationSeconds: 4.2, ChordSegments.ShortestSeconds, 0));

    [Fact]
    public void NoFrames_GiveNoSegments() => Assert.Empty(ChordSegments.FromPath([], Hop, durationSeconds: 0));

    [Fact]
    public void TheRuns_AreTheClassAndTheFramesItHeld_WithNothingFolded()
    {
        var runs = ChordSegments.Runs(Path((C, 20), (F, 1), (G, 3)));

        Assert.Equal([(C, 0, 20), (F, 20, 1), (G, 21, 3)], runs);
    }

    [Fact]
    public void ASnap_MovesABoundaryToTheNearestTatumWithinTheLimit_AndNotTheSongsEnds()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            Path((C, 20), (G, 30)), Hop, durationSeconds: 5.0, snapTo: [0.05, 2.06, 4.9], snapWithin: 0.12);

        Assert.Equal(2.06, segments[0].EndSeconds);
        Assert.Equal(2.06, segments[1].StartSeconds);
        Assert.Equal(0, segments[0].StartSeconds);
        Assert.Equal(5.0, segments[1].EndSeconds);
    }

    [Fact]
    public void ABoundaryTooFarFromEveryTatum_StaysWhereItWas()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            Path((C, 20), (G, 30)), Hop, durationSeconds: 5.0, snapTo: [1.5, 2.5], snapWithin: 0.12);

        Assert.Equal(2.0, segments[0].EndSeconds);
    }

    [Fact]
    public void TwoBoundariesThatSnapToOneTime_DropTheSegmentBetweenThem()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            Path((C, 20), (F, 3), (G, 20)), Hop, durationSeconds: 4.3, shortestSeconds: 0, snapTo: [2.15], snapWithin: 0.2);

        Assert.Equal([new Chord(0, ChordQuality.Major), new Chord(7, ChordQuality.Major)], segments.Select(segment => segment.Chord));
        Assert.Equal(2.15, segments[0].EndSeconds);
        Assert.Equal(2.15, segments[1].StartSeconds);
    }

    [Fact]
    public void WhenTheDroppedSegmentLeavesTheSameChordOnBothSides_TheyAreOneSegment()
    {
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            Path((C, 20), (F, 3), (C, 20)), Hop, durationSeconds: 4.3, shortestSeconds: 0, snapTo: [2.15], snapWithin: 0.2);

        Assert.Equal(new ChordSegment(0, 4.3, new Chord(0, ChordQuality.Major)), Assert.Single(segments));
    }

    /// <summary>Posteriors for <paramref name="path"/>: at each frame the class <paramref name="of"/> names has the probability it gives, and
    /// the rest is the path's own class's (or lost, where they are the same class: only the named one is read).</summary>
    private static float[] Posteriors(int[] path, Func<int, (int Class, float Probability)> of)
    {
        var posteriors = new float[path.Length * ChordClasses.Count];
        for (int frame = 0; frame < path.Length; frame++)
        {
            (int named, float probability) = of(frame);
            posteriors[(frame * ChordClasses.Count) + path[frame]] = 1 - probability;
            posteriors[(frame * ChordClasses.Count) + named] = probability;
        }

        return posteriors;
    }

    [Fact]
    public void ASegmentsCertainty_IsTheMeanOverItsFramesOfTheProbabilityOfItsChord()
    {
        int[] path = Path((C, 20), (G, 30));
        float[] posteriors = Posteriors(path, frame => frame < 10 ? (C, 0.8f) : frame < 20 ? (C, 0.6f) : (G, 0.9f));

        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(path, Hop, durationSeconds: 5.0, posteriors: posteriors);

        Assert.Equal(0.7, segments[0].Confidence, precision: 6);
        Assert.Equal(0.9, segments[1].Confidence, precision: 6);
    }

    [Fact]
    public void TheFramesAFoldGaveToASegment_CountWithTheProbabilityOfTheChordThatTookThem()
    {
        int[] path = Path((C, 30), (F, 2), (G, 20));
        float[] posteriors = Posteriors(path, frame => frame < 30 ? (C, 0.9f) : frame < 32 ? (C, 0.1f) : (G, 1f));

        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(path, Hop, durationSeconds: 5.2, posteriors: posteriors);

        Assert.Equal(2, segments.Count);
        Assert.Equal(((30 * 0.9) + (2 * 0.1)) / 32, segments[0].Confidence, precision: 6);
        Assert.Equal(1.0, segments[1].Confidence, precision: 6);
    }

    [Fact]
    public void TwoStretchesASnapJoined_AreOneCertainty_TheMeanOverTheFramesOfBoth()
    {
        int[] path = Path((C, 20), (F, 3), (C, 20));
        float[] posteriors = Posteriors(path, frame => frame < 20 ? (C, 0.8f) : frame < 23 ? (F, 1f) : (C, 0.6f));

        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            path, Hop, durationSeconds: 4.3, shortestSeconds: 0, snapTo: [2.15], snapWithin: 0.2, posteriors: posteriors);

        Assert.Equal(0.7, Assert.Single(segments).Confidence, precision: 6);
    }

    [Fact]
    public void WithNoPosteriors_EverySegmentIsSure() =>
        Assert.All(ChordSegments.FromPath(Path((C, 20), (F, 2), (G, 20)), Hop, durationSeconds: 4.2), segment => Assert.Equal(1, segment.Confidence));

    [Fact]
    public void ThePosteriors_AreTwentyFiveForEachFrameOfThePath() =>
        Assert.Throws<ArgumentException>(
            () => ChordSegments.FromPath(Path((C, 20)), Hop, durationSeconds: 2.0, posteriors: new float[19 * ChordClasses.Count]));

    [Fact]
    public void Certainty_MovesNoBoundaryAndChangesNoChord_WhateverThePathAndTheBeats()
    {
        var random = new Random(5);
        for (int round = 0; round < 100; round++)
        {
            int[] path = [.. Enumerable.Range(0, 300).Select(frame => (frame / random.Next(3, 15)) % 4)];
            double[] tatums = [.. Enumerable.Range(0, 60).Select(i => (i * 0.5) + (random.NextDouble() * 0.2))];
            float[] posteriors = Posteriors(path, frame => (path[frame], (float)random.NextDouble()));

            IReadOnlyList<ChordSegment> without = ChordSegments.FromPath(
                path, Hop, durationSeconds: 30.0, boundaryShiftSeconds: -0.05, snapTo: tatums, snapWithin: 0.12);
            IReadOnlyList<ChordSegment> with = ChordSegments.FromPath(
                path, Hop, durationSeconds: 30.0, boundaryShiftSeconds: -0.05, snapTo: tatums, snapWithin: 0.12, posteriors: posteriors);

            Assert.Equal(without, with.Select(segment => segment with { Confidence = 1 }));
            Assert.All(with, segment => Assert.InRange(segment.Confidence, 0, 1));
        }
    }

    [Fact]
    public void ASegment_IsUnsure_UnderTheLevel_AndNotAtIt()
    {
        var chord = new Chord(0, ChordQuality.Major);

        Assert.False(new ChordSegment(0, 1, chord).Unsure);
        Assert.False(new ChordSegment(0, 1, chord, ChordSegments.UnsureBelow).Unsure);
        Assert.Equal(ChordSegments.UnsureBelow > 0, new ChordSegment(0, 1, chord, Confidence: 0).Unsure);

        // The level is read off bins of a tenth, so it is the top of one of them.
        Assert.InRange(ChordSegments.UnsureBelow, 0.0, 1.0);
        Assert.Equal(ChordSegments.UnsureBelow * 10, Math.Round(ChordSegments.UnsureBelow * 10), precision: 9);
    }

    [Fact]
    public void Snapping_NeverPutsTwoBoundariesOutOfOrder_WhateverThePathAndTheBeats()
    {
        var random = new Random(11);
        for (int round = 0; round < 200; round++)
        {
            int[] path = [.. Enumerable.Range(0, 300).Select(frame => (frame / random.Next(3, 15)) % 4)];
            double[] tatums = [.. Enumerable.Range(0, 60).Select(i => (i * 0.5) + (random.NextDouble() * 0.2))];

            IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
                path, Hop, durationSeconds: 30.0, shortestSeconds: 0, boundaryShiftSeconds: -0.05, snapTo: tatums, snapWithin: 0.12);

            Assert.Equal(0, segments[0].StartSeconds);
            Assert.Equal(30.0, segments[^1].EndSeconds);
            for (int i = 0; i < segments.Count; i++)
            {
                Assert.True(segments[i].EndSeconds > segments[i].StartSeconds);
                if (i > 0)
                {
                    Assert.Equal(segments[i - 1].EndSeconds, segments[i].StartSeconds);
                    Assert.NotEqual(segments[i - 1].Chord, segments[i].Chord);
                }
            }
        }
    }
}
