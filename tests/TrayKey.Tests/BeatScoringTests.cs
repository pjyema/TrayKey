// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>
/// The beat scorer: F-measure within 70 ms, the four continuity scores at 17.5 %, the median signed error and the most beats in a second, after
/// <c>mir_eval</c>'s trim of the first 5 s. Fixtures made by <c>tools/research/beats/mireval_fixtures.py</c> pin it to
/// mir_eval to 1e-9.
/// </summary>
public class BeatScoringTests
{
    private const double Tolerance = 1e-9;

    private static readonly Lazy<JsonElement> Fixtures = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "beat-scoring.json"))).RootElement);

    /// <summary>A beat every half second from 5 s on, as a steady 120 BPM annotation: the first 5 s are not scored.</summary>
    private static double[] Steady(double from = 5, double to = 25, double step = 0.5) =>
        [.. Enumerable.Range(0, (int)Math.Round((to - from) / step) + 1).Select(i => from + (i * step))];

    private static double[] Numbers(JsonElement list) => [.. list.EnumerateArray().Select(item => item.GetDouble())];

    [Fact]
    public void EveryCase_ScoresAsMirEvalDoes_ForFMeasureAndTheFourContinuityScores()
    {
        int checkedCases = 0;
        foreach (JsonElement fixture in Fixtures.Value.GetProperty("cases").EnumerateArray())
        {
            BeatScore score = BeatScoring.Score(Numbers(fixture.GetProperty("reference")), Numbers(fixture.GetProperty("estimate")));

            Assert.Equal(fixture.GetProperty("fmeasure").GetDouble(), score.FMeasure, Tolerance);
            Assert.Equal(fixture.GetProperty("cmlc").GetDouble(), score.Cmlc, Tolerance);
            Assert.Equal(fixture.GetProperty("cmlt").GetDouble(), score.Cmlt, Tolerance);
            Assert.Equal(fixture.GetProperty("amlc").GetDouble(), score.Amlc, Tolerance);
            Assert.Equal(fixture.GetProperty("amlt").GetDouble(), score.Amlt, Tolerance);
            checkedCases++;
        }

        Assert.True(checkedCases >= 160, "the fixture has gone missing or small");
    }

    [Fact]
    public void ABeatTrackerThatIsRightEverywhere_ScoresOneOnEverything()
    {
        BeatScore score = BeatScoring.Score(Steady(), Steady());

        Assert.Equal(1.0, score.FMeasure, Tolerance);
        Assert.Equal(1.0, score.Cmlc, Tolerance);
        Assert.Equal(1.0, score.Cmlt, Tolerance);
        Assert.Equal(1.0, score.Amlc, Tolerance);
        Assert.Equal(1.0, score.Amlt, Tolerance);
        Assert.Equal(0.0, score.MedianSignedErrorSeconds!.Value, Tolerance);
    }

    [Fact]
    public void FiftyMillisecondsLate_IsStillRight_AndTheErrorIsSignedLate()
    {
        double[] late = [.. Steady().Select(beat => beat + 0.05)];

        BeatScore score = BeatScoring.Score(Steady(), late);

        Assert.Equal(1.0, score.FMeasure, Tolerance);
        Assert.Equal(1.0, score.Cmlt, Tolerance);
        Assert.Equal(0.05, score.MedianSignedErrorSeconds!.Value, Tolerance);
    }

    [Fact]
    public void FiftyMillisecondsEarly_IsSignedEarly()
    {
        double[] early = [.. Steady().Select(beat => beat - 0.05)];

        Assert.Equal(-0.05, BeatScoring.Score(Steady(), early).MedianSignedErrorSeconds!.Value, Tolerance);
    }

    [Fact]
    public void AHundredMillisecondsLate_IsOutsideTheWindow_AndOutsideTheContinuityPhase()
    {
        double[] late = [.. Steady().Select(beat => beat + 0.1)];

        BeatScore score = BeatScoring.Score(Steady(), late);

        Assert.Equal(0.0, score.FMeasure, Tolerance);      // more than 70 ms
        Assert.Equal(0.0, score.Cmlt, Tolerance);          // 0.1 s of a 0.5 s beat is 20 %, more than 17.5 %
        Assert.Null(score.MedianSignedErrorSeconds);       // nothing matched, so nothing to take the median of
    }

    [Fact]
    public void BeatsAtDoubleTime_ScoreHalfOnPrecision_AndNothingAtTheCorrectMetricLevel_ButEverythingAtAny()
    {
        double[] doubled = Steady(step: 0.25);

        BeatScore score = BeatScoring.Score(Steady(), doubled);

        Assert.Equal(2.0 / 3.0, score.FMeasure, 0.01);
        Assert.Equal(0.0, score.Cmlt, Tolerance);
        Assert.Equal(1.0, score.Amlt, Tolerance);
    }

    [Fact]
    public void BeatsOnTheOffBeat_AreRightNowhere_ButAtAnotherMetricLevelTheyAre()
    {
        double[] offbeat = [.. Steady().Select(beat => beat + 0.25)];

        BeatScore score = BeatScoring.Score(Steady(), offbeat);

        Assert.Equal(0.0, score.FMeasure, Tolerance);
        Assert.Equal(0.0, score.Cmlt, Tolerance);
        // the 40 off-beats of a 41-beat reference match 40 of the 41 beats: the last has no off-beat after it
        Assert.Equal(40.0 / 41.0, score.Amlt, Tolerance);
    }

    [Fact]
    public void WhatHappensBeforeFiveSeconds_IsNotScored()
    {
        double[] reference = [.. Steady(from: 0, to: 25)];
        double[] wrongAtTheStart = [.. Steady(from: 5, to: 25).Prepend(1.234).Prepend(0.1)];

        BeatScore trimmed = BeatScoring.Score(reference, wrongAtTheStart);

        Assert.Equal(1.0, trimmed.FMeasure, Tolerance);
        Assert.Equal(1.0, trimmed.Cmlt, Tolerance);
    }

    [Fact]
    public void NoBeatsOnEitherSide_ScoresZero_NotAnError()
    {
        BeatScore noEstimate = BeatScoring.Score(Steady(), []);
        BeatScore noReference = BeatScoring.Score([], Steady());

        Assert.Equal(0.0, noEstimate.FMeasure);
        Assert.Equal(0.0, noEstimate.Amlt);
        Assert.Equal(0.0, noReference.FMeasure);
        Assert.Null(noEstimate.MedianSignedErrorSeconds);
    }

    [Fact]
    public void BeatsGivenOutOfOrder_AreScoredAsIfInOrder() =>
        Assert.Equal(BeatScoring.Score(Steady(), Steady()), BeatScoring.Score(Steady().Reverse().ToArray(), Steady().Reverse().ToArray()));

    [Fact]
    public void TheMostBeatsInAnySecond_IsWhatAFlashSafetyLimitLooksAt()
    {
        double[] eightAHundred = [.. Enumerable.Range(0, 17).Select(i => i * 0.125)];       // 8 Hz for 2 s
        double[] steadyHouse = [0, 0.469, 0.938, 1.406, 1.875, 2.344];                   // about 128 BPM

        Assert.Equal(8, BeatScoring.Score(Steady(), eightAHundred).MostBeatsInASecond);
        Assert.Equal(3, BeatScoring.Score(Steady(), steadyHouse).MostBeatsInASecond);
        Assert.Equal(0, BeatScoring.Score(Steady(), []).MostBeatsInASecond);
        Assert.Equal(1, BeatScoring.Score(Steady(), [3.0]).MostBeatsInASecond);
    }

    [Fact]
    public void ABeatExactlyOneSecondLater_IsNotInTheSameSecond() =>
        Assert.Equal(2, BeatScoring.Score(Steady(), [0.0, 0.5, 1.0, 1.5, 2.0]).MostBeatsInASecond);

    [Fact]
    public void TheBeatsCounted_AreTheOnesLeftAfterTheTrim()
    {
        BeatScore score = BeatScoring.Score(Steady(from: 0, to: 25), Steady(from: 0, to: 12));

        Assert.Equal(Steady(from: 5, to: 25).Length, score.ReferenceBeats);
        Assert.Equal(Steady(from: 5, to: 12).Length, score.EstimatedBeats);
    }

    [Fact]
    public void SeveralTracks_PoolEachOnce_AndTheWorstSecondIsTheWorstOfAll()
    {
        BeatScore right = BeatScoring.Score(Steady(), Steady());
        BeatScore late = BeatScoring.Score(Steady(), [.. Steady().Select(beat => beat + 0.05)]);
        BeatScore nothing = BeatScoring.Score(Steady(), []);

        BeatPool pool = BeatPool.Of([right, late, nothing]);

        Assert.Equal(3, pool.Tracks);
        Assert.Equal(2.0 / 3.0, pool.MeanFMeasure, Tolerance);
        Assert.Equal(0.025, pool.MedianSignedErrorSeconds!.Value, Tolerance);       // the tracks that matched: 0 and +0.05
        Assert.Equal(2, pool.MostBeatsInASecond);
        Assert.Null(BeatPool.Of([nothing]).MedianSignedErrorSeconds);
        Assert.Equal(0, BeatPool.Of([]).Tracks);
    }
}
