// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The pulse of a song that plays in the analysis window: where the beats round the playhead fall on the tile's clock, and how
/// loud it is.</summary>
public class SongPulseTests
{
    private static readonly double[] HalfSecondBeats = [.. Enumerable.Range(0, 400).Select(i => i * 0.5)];

    private static Waveform Outline(double seconds, Func<double, float> amplitude)
    {
        int buckets = (int)(seconds * Waveform.BucketsPerSecond);
        float[] top = [.. Enumerable.Range(0, buckets).Select(i => amplitude(i / (double)Waveform.BucketsPerSecond))];
        return new Waveform([.. top.Select(v => -v)], top);
    }

    [Fact]
    public void AtAKnownBeat_TheLastAndNextBeatsAreTimedOnTheGivenClock()
    {
        var pulse = new SongPulse(HalfSecondBeats, Outline(200, _ => 0.5f));
        const long now = 1_000_000_000;

        PulseState state = pulse.At(10.2, now, segment: 7)!;

        // The last two beats at or before 10.2 s (9.5 and 10.0) and the next two (10.5 and 11.0), as times on the clock that reads `now` at 10.2 s.
        Assert.Equal([now - 7_000_000, now - 2_000_000, now + 3_000_000, now + 8_000_000], state.BeatTicks);
        Assert.Equal(2, state.Found);
        Assert.Equal(0.5, state.PeriodSeconds, 6);
        Assert.Equal(1, state.Stability);
        Assert.Null(state.PeakTicks);
        Assert.Equal(7, state.Segment);
        Assert.True(state.HasPulse);
    }

    [Fact]
    public void WithFewerThanTwoBeats_ThereIsNoPulse()
    {
        Assert.Null(new SongPulse([], Outline(10, _ => 0.5f)).At(5, 0, 0));
        Assert.Null(new SongPulse([1.0], Outline(10, _ => 0.5f)).At(5, 0, 0));
    }

    [Fact]
    public void NearTheEdges_OnlyTheBeatsThatExistAreGiven()
    {
        var pulse = new SongPulse([0.5, 1.0, 1.5], Outline(3, _ => 0.5f));

        PulseState start = pulse.At(0.2, 0, 0)!;
        PulseState end = pulse.At(2.9, 0, 0)!;

        Assert.Equal(2, start.BeatTicks.Count);      // none before the first, and the first two after
        Assert.Equal(0, start.Found);
        Assert.Equal(2, end.BeatTicks.Count);        // the last two, with nothing after them
        Assert.Equal(2, end.Found);
        Assert.Equal(0.5, start.PeriodSeconds, 6);
    }

    [Fact]
    public void ADoubledBeat_DoesNotMoveThePeriod()
    {
        double[] beats = [0, 0.5, 1.0, 1.25, 1.5, 2.0, 2.5, 3.0, 3.5];
        var pulse = new SongPulse(beats, Outline(5, _ => 0.5f));

        Assert.Equal(0.5, pulse.At(1.6, 0, 0)!.PeriodSeconds, 6);
    }

    [Fact]
    public void Energy_IsTheOutlineNearThePlayhead_AgainstTheSongsLoudPart()
    {
        // Quiet for 100 s, then loud for 100 s: the loud part is what a hit is measured against.
        var pulse = new SongPulse(HalfSecondBeats, Outline(200, t => t < 100 ? 0.1f : 0.8f));

        double loud = pulse.At(150, 0, 0)!.Energy;
        double quiet = pulse.At(50, 0, 0)!.Energy;

        Assert.Equal(1, loud, 6);
        Assert.InRange(quiet, 0.10, 0.15);
    }

    [Fact]
    public void Energy_StaysBetweenZeroAndOne_AndIsZeroInSilence()
    {
        var silent = new SongPulse(HalfSecondBeats, Outline(20, _ => 0f));
        var steady = new SongPulse(HalfSecondBeats, Outline(20, _ => 0.4f));

        Assert.Equal(0, silent.At(10, 0, 0)!.Energy);
        Assert.InRange(steady.At(10, 0, 0)!.Energy, 0.99, 1);
        Assert.InRange(steady.At(5000, 0, 0)!.Energy, 0, 1);     // a position past the end is still a number
    }
}
