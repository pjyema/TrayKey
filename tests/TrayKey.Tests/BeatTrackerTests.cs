// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>What a light is told from the beats a tracker declares: the last two, the next two expected, how sure, and nothing when there
/// is nothing to say.</summary>
public class BeatTrackerTests
{
    private const int Rate = 22050;
    private const double Half = Rate / 2.0;

    private static BeatTracker Tell(params double[] samples)
    {
        var tracker = new BeatTracker(Rate);
        foreach (double sample in samples)
        {
            tracker.Add(sample);
        }

        return tracker;
    }

    [Fact]
    public void SteadyBeats_ArePredictedAPeriodApart_AtThePeriodsTempo_AndAreStable()
    {
        BeatTracker tracker = Tell(0, Half, 2 * Half, 3 * Half, 4 * Half);

        BeatPrediction prediction = tracker.PredictionAt(4 * Half + 100);

        Assert.Equal([3 * Half, 4 * Half, 5 * Half, 6 * Half], prediction.BeatSamples);
        Assert.Equal(2, prediction.Found);                                   // the last two are beats it was told of, the next two are expected
        Assert.Equal(120, prediction.TempoBpm, precision: 9);
        Assert.Equal(1.0, prediction.Stability, precision: 9);
    }

    [Fact]
    public void WithFewerThanThreeBeats_ThereIsNothingToSay()
    {
        Assert.Same(BeatPrediction.None, Tell().PredictionAt(0));
        Assert.Same(BeatPrediction.None, Tell(0, Half).PredictionAt(Half));
        Assert.NotSame(BeatPrediction.None, Tell(0, Half, 2 * Half).PredictionAt(2 * Half));
    }

    [Fact]
    public void AMissedBeat_DoesNotMoveThePeriod_ButIsLessStable()
    {
        BeatTracker tracker = Tell(0, Half, 2 * Half, 4 * Half, 5 * Half);               // intervals 0.5, 0.5, 1.0, 0.5

        BeatPrediction prediction = tracker.PredictionAt(5 * Half);

        Assert.Equal(120, prediction.TempoBpm, precision: 9);
        Assert.InRange(prediction.Stability, 0, 0.5);
    }

    [Fact]
    public void Irregular_BeatsGiveNoStability_AndJitterGivesLess()
    {
        double[] jittered = [0, 0.5 * Rate, 1.04 * Rate, 1.5 * Rate, 2.02 * Rate];
        BeatPrediction light = Tell(jittered).PredictionAt(2.02 * Rate);
        BeatPrediction wild = Tell(0, 0.2 * Rate, 1.0 * Rate, 1.1 * Rate, 2.4 * Rate).PredictionAt(2.4 * Rate);

        Assert.InRange(light.Stability, 0.3, 0.95);
        Assert.Equal(0, wild.Stability);
    }

    [Fact]
    public void WhenTheBeatsStop_ThePredictionLastsTwoAndAHalfPeriodsAndNoLonger()
    {
        BeatTracker tracker = Tell(0, Half, 2 * Half, 3 * Half);

        Assert.NotSame(BeatPrediction.None, tracker.PredictionAt(3 * Half + (2.4 * Half)));
        Assert.Same(BeatPrediction.None, tracker.PredictionAt(3 * Half + (2.6 * Half)));
    }

    [Fact]
    public void AfterAReset_ItKnowsNothing()
    {
        BeatTracker tracker = Tell(0, Half, 2 * Half, 3 * Half);

        tracker.Reset();

        Assert.Same(BeatPrediction.None, tracker.PredictionAt(3 * Half));
    }

    [Fact]
    public void OnlyTheLastFiveBeatsCount_SoATempoChangeIsFollowedWithinAFewBeats()
    {
        BeatTracker tracker = Tell(0, Half, 2 * Half, 3 * Half, 4 * Half);                // 120
        double t = 4 * Half;
        for (int i = 0; i < 4; i++)
        {
            t += Half * 0.8;                                                                // 150
            tracker.Add(t);
        }

        BeatPrediction prediction = tracker.PredictionAt(t);

        Assert.Equal(150, prediction.TempoBpm, precision: 6);
    }
}
