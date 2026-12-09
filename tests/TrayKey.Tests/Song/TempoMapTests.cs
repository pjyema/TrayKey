// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The tempo through a song as steps: octave jumps folded away, short wobbles held, a change that lasts a new step, and where the beats
/// disagree marked unsure.</summary>
public class TempoMapTests
{
    /// <summary>Readings of <paramref name="bpm"/> from <paramref name="from"/> to <paramref name="to"/>, as the live path gave them: every 2.5
    /// s.</summary>
    private static IEnumerable<TempoPoint> Run(double from, double to, double bpm)
    {
        for (double at = from; at <= to + 1e-9; at += 2.5)
        {
            yield return new TempoPoint(at, bpm);
        }
    }

    /// <summary>Beats of a steady <paramref name="bpm"/> over the whole song, with stretches at another tempo.</summary>
    private static double[] Beats(double seconds, double bpm, params (double From, double To, double Bpm)[] other)
    {
        var beats = new List<double>();
        double at = 0;
        while (at < seconds)
        {
            beats.Add(at);
            double tempo = other.Where(run => at >= run.From && at < run.To).Select(run => run.Bpm).DefaultIfEmpty(bpm).First();
            at += 60 / tempo;
        }

        return [.. beats];
    }

    private static TempoMap Map(IEnumerable<TempoPoint> points, double headline = 128, double[]? beats = null, double duration = 300) =>
        TempoMap.From([.. points], headline, beats ?? [], duration);

    [Fact]
    public void OctaveJumps_FoldIntoTheHeadlinesOctave()
    {
        TempoMap map = Map([new(6, 128), new(11, 64), new(16, 128), new(21, 256)]);

        TempoStep step = Assert.Single(map.Steps);
        Assert.Equal(128, step.Bpm, 3);
        Assert.Equal(6, step.StartSeconds);
    }

    [Fact]
    public void AShortWobble_IsHeld()
    {
        // 140 for 7 s inside 128: gone before it has lasted ten seconds.
        TempoMap map = Map([.. Run(6, 27.5, 128), .. Run(30, 35, 140), .. Run(37.5, 60, 128)]);

        Assert.Equal(128, Assert.Single(map.Steps).Bpm, 3);
    }

    [Fact]
    public void AChangeThatLasts_StartsAStep()
    {
        TempoMap map = Map([.. Run(6, 57.5, 128), .. Run(60, 90, 140)]);

        Assert.Equal(2, map.Steps.Count);
        Assert.Equal(128, map.Steps[0].Bpm, 3);
        Assert.Equal(140, map.Steps[1].Bpm, 3);
        Assert.Equal(60, map.Steps[1].StartSeconds);      // where 140 began, not ten seconds later
        Assert.Equal(60, map.Steps[0].EndSeconds);
    }

    [Fact]
    public void NearbySteps_Merge()
    {
        TempoMap map = Map([.. Run(6, 57.5, 128), .. Run(60, 90, 130)]);

        Assert.Single(map.Steps);
    }

    [Fact]
    public void BeatsThatDisagree_MarkAStretchUnsure()
    {
        // The tempo says 128 all through; the beats, for 25 s from 40 s, are 100 BPM's.
        TempoMap map = Map(Run(6, 120, 128), beats: Beats(130, 128, (40, 65, 100)), duration: 130);

        Assert.Equal(3, map.Steps.Count);
        Assert.Equal([false, true, false], map.Steps.Select(step => step.Unsure));
        Assert.All(map.Steps, step => Assert.Equal(128, step.Bpm, 3));
        Assert.InRange(map.Steps[1].StartSeconds, 38, 48);
        Assert.InRange(map.Steps[1].EndSeconds, 60, 70);
        Assert.True(map.Steady, "an unsure stretch is part of the step it is in");
    }

    [Fact]
    public void ABriefDisagreement_IsNotMarked()
    {
        // Eight seconds of 100 BPM's beats, or a few percent off for a whole minute, is the beat tracker's flicker and not a stretch to doubt.
        TempoMap brief = Map(Run(6, 120, 128), beats: Beats(130, 128, (40, 48, 100)), duration: 130);
        TempoMap close = Map(Run(6, 120, 128), beats: Beats(130, 128, (30, 90, 122)), duration: 130);

        Assert.False(Assert.Single(brief.Steps).Unsure);
        Assert.False(Assert.Single(close.Steps).Unsure);
    }

    [Fact]
    public void BeatsThatAgree_MarkNothing()
    {
        TempoMap map = Map(Run(6, 120, 128), beats: Beats(130, 128), duration: 130);

        Assert.False(Assert.Single(map.Steps).Unsure);
    }

    [Fact]
    public void BeforeTheFirstPoint_ThereIsNoStep()
    {
        TempoMap map = Map(Run(6, 60, 128));

        Assert.Equal(6, map.Steps[0].StartSeconds);
        Assert.Empty(Map([]).Steps);
        Assert.Empty(Map(Run(6, 60, 128), headline: 0).Steps);
    }

    [Fact]
    public void AGapOverTenSeconds_IsBlank()
    {
        TempoMap map = Map([.. Run(6, 30, 128), .. Run(50, 80, 128)]);

        Assert.Equal(2, map.Steps.Count);
        Assert.InRange(map.Steps[0].EndSeconds, 30, 35);
        Assert.Equal(50, map.Steps[1].StartSeconds);
        Assert.DoesNotContain(map.Steps, step => step.StartSeconds < 40 && step.EndSeconds > 40);
    }

    [Fact]
    public void Steady_WhenOneStepCoversNinetyPercent()
    {
        // 200 s at 128 and then 12 s at 140: two steps, but one covers 94 % of the time there is a reading.
        TempoMap mostly = Map([.. Run(6, 205, 128), .. Run(207.5, 220, 140)], duration: 225);
        TempoMap half = Map([.. Run(6, 57.5, 128), .. Run(60, 110, 140)], duration: 120);

        Assert.Equal(2, mostly.Steps.Count);
        Assert.True(mostly.Steady);
        Assert.False(half.Steady);
        Assert.False(Map([]).Steady);
    }
}
