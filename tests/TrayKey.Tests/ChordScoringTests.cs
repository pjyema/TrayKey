// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>
/// The chord scorer: weighted chord symbol recall for major and minor, root, and the segmentation scores, as mir_eval computes them
/// Fixtures made by <c>tools/research/chords/mireval_fixtures.py</c> pin it to mir_eval to 1e-9.
/// </summary>
public class ChordScoringTests
{
    private const double Tolerance = 1e-9;

    private static readonly Lazy<JsonElement> Fixtures = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chord-scoring.json"))).RootElement);

    private static LabeledInterval Iv(double start, double end, string label) => new(start, end, label);

    private static IReadOnlyList<LabeledInterval> Intervals(JsonElement list) =>
        [.. list.EnumerateArray().Select(item => new LabeledInterval(item[0].GetDouble(), item[1].GetDouble(), item[2].GetString()!))];

    [Fact]
    public void EveryLabelPair_ScoresAsMirEvalDoes_ForMajMinAndRoot()
    {
        int checkedPairs = 0;
        foreach (JsonElement pair in Fixtures.Value.GetProperty("pairs").EnumerateArray())
        {
            string reference = pair[0].GetString()!;
            string estimate = pair[1].GetString()!;

            Assert.Equal(pair[2].GetDouble(), ChordScoring.CompareMajMin(reference, estimate), Tolerance);
            Assert.Equal(pair[3].GetDouble(), ChordScoring.CompareRoot(reference, estimate), Tolerance);
            checkedPairs++;
        }

        Assert.True(checkedPairs > 2000, "the fixture has gone missing or small");
    }

    [Fact]
    public void EveryTrack_ScoresAsMirEvalDoes_ForMajMinRootAndSegmentation()
    {
        int checkedTracks = 0;
        foreach (JsonElement track in Fixtures.Value.GetProperty("tracks").EnumerateArray())
        {
            ChordScore score = ChordScoring.Score(Intervals(track.GetProperty("reference")), Intervals(track.GetProperty("estimate")));

            Assert.Equal(track.GetProperty("majmin").GetDouble(), score.MajMin, Tolerance);
            Assert.Equal(track.GetProperty("root").GetDouble(), score.Root, Tolerance);
            Assert.Equal(track.GetProperty("overseg").GetDouble(), score.OverSegmentation, Tolerance);
            Assert.Equal(track.GetProperty("underseg").GetDouble(), score.UnderSegmentation, Tolerance);
            Assert.Equal(track.GetProperty("seg").GetDouble(), score.Segmentation, Tolerance);
            checkedTracks++;
        }

        Assert.True(checkedTracks >= 80);
    }

    [Fact]
    public void AnEstimateThatIsRightThroughout_ScoresOne_AndANoChordReferenceCountsToo()
    {
        IReadOnlyList<LabeledInterval> reference = [Iv(0, 2, "N"), Iv(2, 6, "A:min"), Iv(6, 8, "C:maj7")];
        IReadOnlyList<LabeledInterval> estimate = [Iv(0, 2, "N"), Iv(2, 6, "A:min"), Iv(6, 8, "C:maj")];

        ChordScore score = ChordScoring.Score(reference, estimate);

        Assert.Equal(1.0, score.MajMin, Tolerance);      // a reference C7 or Cmaj7 counts as C
        Assert.Equal(1.0, score.Root, Tolerance);
        Assert.Equal(1.0, score.Segmentation, Tolerance);
        Assert.Equal(8.0, score.ReferenceSeconds, Tolerance);
    }

    [Fact]
    public void TheScoreIsTheShareOfTimeTheChordIsRight()
    {
        IReadOnlyList<LabeledInterval> reference = [Iv(0, 4, "A:min")];
        IReadOnlyList<LabeledInterval> estimate = [Iv(0, 1, "A:min"), Iv(1, 4, "C:maj")];

        ChordScore score = ChordScoring.Score(reference, estimate);

        Assert.Equal(0.25, score.MajMin, Tolerance);
        Assert.Equal(0.25, score.Root, Tolerance);
        Assert.Equal(1.0, score.MajMinSeconds, Tolerance);
        Assert.Equal(4.0, score.ScoredSeconds, Tolerance);
    }

    [Fact]
    public void ARightRootAndTheWrongQuality_ScoresForRootAndNotForMajMin()
    {
        ChordScore score = ChordScoring.Score([Iv(0, 4, "A:min")], [Iv(0, 4, "A:maj")]);

        Assert.Equal(0.0, score.MajMin, Tolerance);
        Assert.Equal(1.0, score.Root, Tolerance);
    }

    [Fact]
    public void WhatTheMajMinScoreCannotCompare_IsLeftOut_NotCountedWrong()
    {
        IReadOnlyList<LabeledInterval> reference = [Iv(0, 2, "C:sus4"), Iv(2, 4, "A:min"), Iv(4, 6, "X")];
        IReadOnlyList<LabeledInterval> estimate = [Iv(0, 2, "G:maj"), Iv(2, 4, "A:min"), Iv(4, 6, "D:maj")];

        ChordScore score = ChordScoring.Score(reference, estimate);

        Assert.Equal(1.0, score.MajMin, Tolerance);
        Assert.Equal(2.0, score.ScoredSeconds, Tolerance);
    }

    [Fact]
    public void AReferenceWithNothingToScore_ScoresZero_AsMirEvalDoes()
    {
        ChordScore score = ChordScoring.Score([Iv(0, 4, "C:sus4")], [Iv(0, 4, "C:maj")]);

        Assert.Equal(0.0, score.MajMin);
        Assert.Equal(0.0, score.ScoredSeconds);
    }

    [Fact]
    public void AnEstimateThatStopsEarly_IsNoChordAfterwards_AndOneThatRunsOnIsCropped()
    {
        IReadOnlyList<LabeledInterval> reference = [Iv(0, 4, "A:min")];

        Assert.Equal(0.5, ChordScoring.Score(reference, [Iv(0, 2, "A:min")]).MajMin, Tolerance);
        Assert.Equal(1.0, ChordScoring.Score(reference, [Iv(0, 4, "A:min"), Iv(4, 9, "C:maj")]).MajMin, Tolerance);
        Assert.Equal(0.5, ChordScoring.Score(reference, [Iv(2, 4, "A:min")]).MajMin, Tolerance);     // and before it starts
    }

    [Fact]
    public void ARunOfOneChord_ChoppedIntoPieces_IsOverSegmented_AndNotUnder()
    {
        IReadOnlyList<LabeledInterval> reference = [Iv(0, 4, "A:min")];
        IReadOnlyList<LabeledInterval> estimate = [Iv(0, 1, "A:min"), Iv(1, 2, "C:maj"), Iv(2, 3, "A:min"), Iv(3, 4, "C:maj")];

        ChordScore score = ChordScoring.Score(reference, estimate);

        Assert.Equal(0.25, score.OverSegmentation, Tolerance);
        Assert.Equal(1.0, score.UnderSegmentation, Tolerance);
        Assert.Equal(0.25, score.Segmentation, Tolerance);
    }

    [Fact]
    public void SeveralChordsHeldAsOne_AreUnderSegmented_AndNotOver()
    {
        IReadOnlyList<LabeledInterval> reference = [Iv(0, 1, "A:min"), Iv(1, 2, "C:maj"), Iv(2, 3, "A:min"), Iv(3, 4, "C:maj")];

        ChordScore score = ChordScoring.Score(reference, [Iv(0, 4, "A:min")]);

        Assert.Equal(1.0, score.OverSegmentation, Tolerance);
        Assert.Equal(0.25, score.UnderSegmentation, Tolerance);
    }

    [Fact]
    public void SegmentationLooksAtChangesOfChord_NotAtTheLinesOfTheFile()
    {
        // The same chord written as two lines is one chord: no over-segmentation.
        ChordScore score = ChordScoring.Score([Iv(0, 4, "A:min")], [Iv(0, 2, "A:min"), Iv(2, 4, "A:min")]);

        Assert.Equal(1.0, score.OverSegmentation, Tolerance);
        Assert.Equal(1.0, score.MajMin, Tolerance);
    }

    [Fact]
    public void AnEstimateWrittenOutOfOrder_IsPutInOrder_AndScoresAsIfItHadBeenInOrder()
    {
        IReadOnlyList<LabeledInterval> reference = [Iv(0, 2, "A:min"), Iv(2, 4, "C:maj")];
        IReadOnlyList<LabeledInterval> inOrder = [Iv(0, 1, "A:min"), Iv(1, 3, "A:min"), Iv(3, 4, "C:maj")];
        IReadOnlyList<LabeledInterval> shuffled = [inOrder[2], inOrder[0], inOrder[1]];

        Assert.Equal(ChordScoring.Score(reference, inOrder), ChordScoring.Score(reference, shuffled));
    }

    [Fact]
    public void AReferenceThatLastsNoTime_OrIsOutOfOrder_IsRefused_AndNeverScoresNaN()
    {
        Assert.Throws<ArgumentException>(() => ChordScoring.Score([Iv(0, 0, "N")], [Iv(0, 1, "C")]));
        Assert.Throws<ArgumentException>(() => ChordScoring.Score([Iv(5, 6, "C"), Iv(0, 1, "G")], [Iv(0, 6, "C")]));
    }

    [Fact]
    public void NothingToCompare_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => ChordScoring.Score([], [Iv(0, 1, "C")]));
        // a reference that overlaps itself
        Assert.Throws<ArgumentException>(() => ChordScoring.Score([Iv(0, 2, "C"), Iv(1, 3, "G")], [Iv(0, 3, "C")]));
        Assert.Throws<FormatException>(() => ChordScoring.Score([Iv(0, 1, "H:maj")], [Iv(0, 1, "C")]));
    }

    [Fact]
    public void TheScoresOfSeveralTracks_PoolByTheirDuration_AsWellAsByTrack()
    {
        ChordScore a = ChordScoring.Score([Iv(0, 10, "A:min")], [Iv(0, 10, "A:min")]);
        ChordScore b = ChordScoring.Score([Iv(0, 30, "A:min")], [Iv(0, 30, "C:maj")]);

        ChordPool pool = ChordPool.Of([a, b]);

        Assert.Equal(2, pool.Tracks);
        Assert.Equal(0.5, pool.MeanMajMin, Tolerance);                  // each track counts once
        Assert.Equal(10.0 / 40.0, pool.WeightedMajMin, Tolerance);      // each second counts once
        Assert.Equal(0.5, pool.MeanRoot, Tolerance);
    }
}
