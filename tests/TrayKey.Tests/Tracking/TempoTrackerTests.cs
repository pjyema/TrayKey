// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

public class TempoTrackerTests
{
    /// <summary>A salience curve with Gaussian peaks at the given tempos.</summary>
    private static TempoScores Curve(params (double Bpm, double Height)[] peaks)
    {
        var values = new double[TempoScores.Count];
        for (int i = 0; i < values.Length; i++)
        {
            double bpm = TempoScores.BpmAt(i);
            foreach ((double centre, double height) in peaks)
            {
                double z = (bpm - centre) / (centre * 0.005);
                values[i] += height * Math.Exp(-0.5 * z * z);
            }

            values[i] += 0.05;   // the floor every real curve has
        }

        return new TempoScores(values, 0.7);
    }

    [Fact]
    public void Update_SettlesOnAConsistentTempo()
    {
        var tracker = new TempoTracker();
        TempoEstimate? estimate = null;
        for (int i = 1; i <= 8; i++)
        {
            estimate = tracker.Update(Curve((128, 1.0), (64, 0.5)), 5.0 * i, 15);
        }

        Assert.NotNull(estimate);
        Assert.True(estimate.IsSettled);
        Assert.InRange(estimate.Bpm, 127.9, 128.1);
        Assert.True(estimate.Confidence > 0.5);
    }

    [Fact]
    public void Update_IgnoresAReadingHoldingANonFiniteValue_AndKeepsTheEstimateFinite()
    {
        var tracker = new TempoTracker();
        double t = 0;
        for (int i = 0; i < 6; i++)
        {
            tracker.Update(Curve((128, 1.0)), t += 5, 15);
        }

        double[] poisoned = new double[TempoScores.Count];
        poisoned[10] = double.NaN;
        tracker.Update(new TempoScores(poisoned, 0.7), t += 5, 15);
        TempoEstimate after = tracker.Update(Curve((128, 1.0)), t += 5, 15)!;

        Assert.True(double.IsFinite(after.Bpm));
        Assert.True(double.IsFinite(after.Confidence));
        Assert.InRange(after.Bpm, 127.9, 128.1);
    }

    [Fact]
    public void Update_IgnoresTheOddWindowThatPrefersTheOtherOctave()
    {
        var tracker = new TempoTracker();
        double t = 0;
        for (int i = 0; i < 6; i++)
        {
            tracker.Update(Curve((87, 0.8), (174, 0.6)), t += 5, 15);
        }

        // A single window that tips the other way is exactly the flicker to suppress.
        TempoEstimate after = tracker.Update(Curve((87, 0.5), (174, 0.9)), t += 5, 15)!;

        Assert.InRange(after.Bpm, 86.5, 87.5);
    }

    [Fact]
    public void Update_FollowsSmallDriftWithoutHysteresis()
    {
        var tracker = new TempoTracker();
        double t = 0;
        for (int i = 0; i < 6; i++)
        {
            tracker.Update(Curve((127.5, 1.0)), t += 5, 15);
        }

        TempoEstimate? estimate = null;
        for (int i = 0; i < 6; i++)
        {
            estimate = tracker.Update(Curve((128.3, 1.0)), t += 5, 15);
        }

        // The same tempo measured a little differently is not a "different tempo" that has to
        // earn its place; the display just moves.
        Assert.InRange(estimate!.Bpm, 128.0, 128.4);
    }

    [Fact]
    public void Update_FollowsARealTempoChange()
    {
        var tracker = new TempoTracker();
        double t = 0;
        for (int i = 0; i < 8; i++)
        {
            tracker.Update(Curve((120, 1.0)), t += 5, 15);
        }

        double switchedAt = double.NaN;
        for (int i = 0; i < 12 && double.IsNaN(switchedAt); i++)
        {
            if (tracker.Update(Curve((140, 1.0)), t += 5, 15)!.Bpm > 139)
            {
                switchedAt = t;
            }
        }

        // Not on the first contrary reading, but within half a minute.
        Assert.InRange(switchedAt - 40, 10, 30);
    }

    [Fact]
    public void Reset_ForgetsTheOldTrack()
    {
        var tracker = new TempoTracker();
        tracker.Update(Curve((120, 1.0)), 5, 15);

        tracker.Reset();

        Assert.Null(tracker.Current);
        Assert.InRange(tracker.Update(Curve((95, 1.0)), 10, 15)!.Bpm, 94.9, 95.1);
    }

    [Fact]
    public void Replay_SettlesOnTheTempoOfARealisticGroove()
    {
        const int rate = 22050;
        float[] audio = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 126, rate, 60);
        var detector = new SpectralFluxTempoDetector(rate);

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            audio, rate, keyDetector: null, detector, windowSeconds: 15, cancellationToken: TestContext.Current.CancellationToken);

        TempoEstimate final = readings[^1].Reading.Tempo!;
        Assert.True(final.IsSettled);
        Assert.InRange(final.Bpm, 125.5, 126.5);
        Assert.InRange(ReplayStatistics.From(readings, 60).TypicalBpm!.Value, 125.5, 126.5);
    }
}

public class TempoTrackerDiagnosticsTests
{
    [Fact]
    public void Update_IgnoresNoPulseDiagnostics()
    {
        var tracker = new TempoTracker();

        Assert.Null(tracker.Update(TempoScores.NoPulse(0.05, 0.1), 5, 15));
    }
}
