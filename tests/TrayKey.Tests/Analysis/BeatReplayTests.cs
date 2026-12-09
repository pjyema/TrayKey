// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// The replay of the beat light: audio through the buffer, the pulse and the tempo the panel shows on a simulated clock, with the beats
/// the light was told of, in the audio's own time, and the range it gave the follower. A fake follower that knows the beats stands for the real one.
/// </summary>
public class BeatReplayTests
{
    private const int Rate = 22050;

    private static float[] Noise(double seconds, double amplitude = 0.2, int seed = 1)
    {
        var random = new Random(seed);
        return [.. Enumerable.Range(0, (int)(seconds * Rate)).Select(_ => (float)(amplitude * ((random.NextDouble() * 2) - 1)))];
    }

    [Fact]
    public void TheLightIsToldOfEveryBeatTheFollowerFinds_InTheAudiosOwnTime_AtOrAfterTheBeat()
    {
        var follower = new FakeBeatFollower(Rate, 120, firstBeatSample: 0.25 * Rate);

        BeatReplayResult result = BeatReplay.Run(
            Noise(20), Rate, follower, tempoDetector: null, cancellationToken: TestContext.Current.CancellationToken);

        // one every half second from 0.25 s, the first few before the follower has heard enough to say
        Assert.InRange(result.Beats.Count, 36, 40);
        double[] times = [.. result.Beats.Select(beat => beat.Seconds)];
        Assert.Equal(times.Order(), times);
        Assert.All(times.Skip(2), time => Assert.True(Math.Abs(((time - 0.25) / 0.5) - Math.Round((time - 0.25) / 0.5)) < 0.002,
            $"{time} s is off the grid"));
        Assert.All(result.Beats, beat => Assert.InRange(beat.AtSeconds - beat.Seconds, 0.0, 0.05));          // told within a block and a frame
        Assert.All(result.Beats.Skip(2), beat => Assert.Equal(beat.Seconds + 0.5, beat.ExpectedNextSeconds!.Value, precision: 3));
        Assert.Equal(20.0, result.AudioSeconds, precision: 6);
        Assert.Null(result.ShownTempo);                                                    // no tempo detector, no tempo shown
    }

    [Fact]
    public void WithoutAPulse_ThereAreNoBeats_AndSilenceHasNone()
    {
        var follower = new FakeBeatFollower(Rate, 120, stability: 0);

        BeatReplayResult result = BeatReplay.Run(
            new float[20 * Rate], Rate, follower, tempoDetector: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(result.Beats);
    }

    [Fact]
    public void TheFramesComeAtTheFrameClocksPace_AndAreWhatTheDumpSees()
    {
        var follower = new FakeBeatFollower(Rate, 120);
        int frames = 0;
        double last = -1;

        _ = BeatReplay.Run(Noise(10), Rate, follower, null, cancellationToken: TestContext.Current.CancellationToken, onFrame: (at, state, tempo) =>
        {
            frames++;
            Assert.True(at > last);
            last = at;
            Assert.Null(tempo);
        });

        Assert.InRange(frames, 595, 601);                                                  // 60 a second for ten seconds
    }

    [Fact]
    public void ThePulsesWorkIsTimed_ApartFromTheTempoAndTheFilesReading()
    {
        BeatReplayResult result = BeatReplay.Run(
            Noise(10), Rate, new FakeBeatFollower(Rate, 120), tempoDetector: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.InRange(result.WorkSeconds, 0, 5);
    }

    [Fact]
    public void TheFollowerKeepsItsFullRange_WhateverTempoIsShown_AndAMedianOfTheDetectorsTemposIsReported()
    {
        var follower = new FakeBeatFollower(Rate, 120);
        float[] audio = DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 30);

        BeatReplayResult result = BeatReplay.Run(
            audio, Rate, follower, new SpectralFluxTempoDetector(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.ShownTempo);
        Assert.InRange(result.ShownTempo!.Value, 115, 125);
        Assert.Null(follower.LowBpm);
        Assert.Null(follower.HighBpm);
    }
}

/// <summary>How often a beat the light is told of is right, by how sure the pulse was: what the fade is read from.</summary>
public class BeatStabilityTests
{
    [Fact]
    public void ABeatIsRightWithin70Ms_OfAnAnnotatedBeat_AfterTheTrim_AndIsCountedInItsBin()
    {
        double[] reference = [.. Enumerable.Range(0, 40).Select(i => i * 0.5)];
        var table = new BeatStability();

        // 3.0 s is inside the trim: not counted
        table.Add([(6.0, 0.95), (6.5, 0.95), (7.04, 0.95), (7.5, 0.35), (8.2, 0.35), (3.0, 0.95)], reference);

        Assert.Equal(3, table.Beats[9]);
        Assert.Equal(3, table.Right[9]);                                                   // 6.0, 6.5 and 7.04 (40 ms off) are right
        Assert.Equal(2, table.Beats[3]);
        Assert.Equal(1, table.Right[3]);                                                   // 7.5 is, 8.2 (200 ms off) is not
    }

    [Fact]
    public void AnAnnotationInAnyOrder_IsCountedAsItWouldBeInOrder()
    {
        double[] ascending = [.. Enumerable.Range(0, 40).Select(i => i * 0.5)];
        double[] shuffled = [.. ascending.OrderBy(time => (time * 7919) % 13)];
        (double, double)[] told = [(6.0, 0.95), (6.5, 0.95), (7.04, 0.95), (8.2, 0.95), (12.3, 0.15)];
        var inOrder = new BeatStability();
        var anyOrder = new BeatStability();

        inOrder.Add(told, ascending);
        anyOrder.Add(told, shuffled);

        Assert.Equal(inOrder.Beats, anyOrder.Beats);
        Assert.Equal(inOrder.Right, anyOrder.Right);
        Assert.Equal(3, anyOrder.Right[9]);                                                // 8.2 s is 200 ms from a beat
    }

    [Fact]
    public void TheFade_IsTheTopOfTheHighestBin_UnderWhichFewerThanHalfWereRight_AndBinsOfFewBeatsAreNotBelieved()
    {
        double[] reference = [.. Enumerable.Range(0, 400).Select(i => i * 0.5)];
        var table = new BeatStability();
        // Stability 0.05: 100 beats, 20 right. 0.15: 100 beats, 60 right. 0.25: 100, 30 right. 0.95: 100, 95 right. 0.45: two beats, none
        // right (too few to count).
        void Fill(double stability, int total, int right, double start)
        {
            var beats = new List<(double, double)>();
            for (int i = 0; i < total; i++)
            {
                beats.Add((start + (i * 0.5) + (i < right ? 0 : 0.2), stability));
            }

            table.Add(beats, reference);
        }

        Fill(0.05, 100, 20, 6);
        Fill(0.15, 100, 60, 6);
        Fill(0.25, 100, 30, 6);
        Fill(0.95, 100, 95, 6);
        table.Add([(100.2, 0.45), (101.2, 0.45)], reference);

        Assert.Equal(0.3, table.FadeBelow(), precision: 9);                                // the 0.2-0.3 bin is the highest with under half right
    }

    [Fact]
    public void WhenNoBinIsMostlyWrong_ThereIsNoFade()
    {
        double[] reference = [.. Enumerable.Range(0, 200).Select(i => i * 0.5)];
        var table = new BeatStability();
        table.Add([.. Enumerable.Range(0, 60).Select(i => (6.0 + (i * 0.5), 0.5))], reference);

        Assert.Equal(0, table.FadeBelow());
    }
}
