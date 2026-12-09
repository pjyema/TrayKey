// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// The pulse, the energy and the peaks for the tile: read from the buffer by sample number, run through a beat follower and a loudness
/// follower, and put on the capture's own clock. A fake follower that knows the beats stands for the real one.
/// </summary>
public class LivePulseTests
{
    private const int Rate = 22050;
    private const long TicksPerSecond = 10_000_000;

    /// <summary>Appends <paramref name="audio"/> in blocks of 10 ms, each stamped with its QPC time from <paramref name="startTicks"/>, as
    /// capture does.</summary>
    private static long Feed(ListeningBuffer buffer, float[] audio, long startMilliseconds, long startTicks)
    {
        long now = startMilliseconds;
        int block = Rate / 100;
        for (int i = 0; i < audio.Length; i += block)
        {
            now += 10;
            buffer.Append(audio.AsSpan(i, Math.Min(block, audio.Length - i)), now, startTicks + ((long)i * TicksPerSecond / Rate));
        }

        return now;
    }

    private static float[] Noise(double amplitude, double seconds, int seed = 1)
    {
        var random = new Random(seed);
        return [.. Enumerable.Range(0, (int)(seconds * Rate)).Select(_ => (float)(amplitude * ((random.NextDouble() * 2) - 1)))];
    }

    [Fact]
    public void TheFirstCall_RunsTheLastSixSecondsThroughTheFollower_AtOnce()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, Noise(0.2, 12.0), 0, 0);
        var follower = new FakeBeatFollower(Rate, 120);
        var pulse = new LivePulse(buffer, follower);

        _ = pulse.Advance();

        Assert.Equal(6 * Rate, follower.TotalFed);
        Assert.Equal(6 * Rate, follower.CallSizes.Sum());
        Assert.Equal(1, follower.Resets);                 // the stream starts as a new one at the first sample it is given
    }

    [Fact]
    public void WithALimitPerCall_TheWarmUpIsSpreadOverCalls_AndNothingIsLostOrReadTwice()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, Noise(0.2, 12.0), 0, 0);
        var follower = new FakeBeatFollower(Rate, 120);
        var pulse = new LivePulse(buffer, follower, new LivePulseOptions { MaxSecondsPerAdvance = 1.0 });

        _ = pulse.Advance();
        Assert.Equal(Rate, follower.TotalFed);                    // one second of the six, not all at once

        for (int i = 0; i < 10; i++)
        {
            _ = pulse.Advance();
        }

        Assert.Equal(6 * Rate, follower.TotalFed);                // all six, and then nothing more, for nothing more has arrived
        Assert.Equal(1, follower.Resets);
    }

    [Fact]
    public void AfterThat_ItIsGivenOnlyWhatArrived_EverySampleOnce()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long start = 100 * TicksPerSecond;
        Feed(buffer, Noise(0.2, 8.0), 0, start);
        var follower = new FakeBeatFollower(Rate, 120);
        var pulse = new LivePulse(buffer, follower);
        _ = pulse.Advance();
        long afterWarmUp = follower.TotalFed;

        Feed(buffer, Noise(0.2, 0.7, 2), 8000, start + (8 * TicksPerSecond));          // 0.7 s more, about twenty frames' worth
        _ = pulse.Advance();
        _ = pulse.Advance();                                                            // and nothing new

        Assert.Equal(afterWarmUp + (long)(0.7 * Rate), follower.TotalFed);
        Assert.Equal(1, follower.Resets);
    }

    [Fact]
    public void TheBeats_AreOnTheCapturesClock_FromTheirSampleNumbers()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long start = 50 * TicksPerSecond;
        Feed(buffer, Noise(0.2, 10.0), 0, start);
        // The fake's stream starts at the warm-up's first sample, 4 s in; its beats fall 0.25 s into it and then every half second (120 BPM).
        var follower = new FakeBeatFollower(Rate, 120, firstBeatSample: 0.25 * Rate);
        var pulse = new LivePulse(buffer, follower);

        PulseState state = pulse.Advance();

        Assert.True(state.HasPulse);
        Assert.Equal(0.5, state.PeriodSeconds, precision: 9);
        Assert.Equal(0.9, state.Stability);
        Assert.Equal(2, state.Found);                    // 5.25 and 5.75 are behind the newest sample (6.0), 6.25 and on are expected
        long streamStartTicks = start + (4 * TicksPerSecond);
        // 6 s of stream have been heard: the beats fall at 0.25 + 0.5 k seconds from its start: 5.75 is the last one behind the newest
        // sample (6.0), then 6.25 and on.
        const long Sample = TicksPerSecond / Rate;                     // a beat is placed on the nearest sample: 45 microseconds
        Assert.InRange(state.BeatTicks[0], streamStartTicks + (long)(5.25 * TicksPerSecond) - Sample, streamStartTicks
            + (long)(5.25 * TicksPerSecond) + Sample);
        Assert.InRange(state.BeatTicks[1], streamStartTicks + (long)(5.75 * TicksPerSecond) - Sample, streamStartTicks
            + (long)(5.75 * TicksPerSecond) + Sample);
        Assert.InRange(state.BeatTicks[2], streamStartTicks + (long)(6.25 * TicksPerSecond) - Sample, streamStartTicks
            + (long)(6.25 * TicksPerSecond) + Sample);
        Assert.All(state.BeatTicks.Zip(state.BeatTicks.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, (TicksPerSecond / 2)
            - (2 * Sample), (TicksPerSecond / 2) + (2 * Sample)));
    }

    [Fact]
    public void WithoutQpcTimes_ThereIsNoPulse_ForTheTileHasNoClockToDrawItOn()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(Noise(0.2, 8.0), 0);                      // a file or a test: no QPC time
        var pulse = new LivePulse(buffer, new FakeBeatFollower(Rate, 120));

        PulseState state = pulse.Advance();

        Assert.False(state.HasPulse);
        Assert.Empty(state.BeatTicks);
        Assert.Equal(0, state.PeriodSeconds);
    }

    [Fact]
    public void ANewSegment_StartsEverythingOver()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, Noise(0.2, 8.0), 0, 0);
        var follower = new FakeBeatFollower(Rate, 120);
        var pulse = new LivePulse(buffer, follower);
        PulseState before = pulse.Advance();
        long fedBefore = follower.TotalFed;

        buffer.StartNewSegment();
        Feed(buffer, Noise(0.2, 1.0, 2), 9000, 20 * TicksPerSecond);
        PulseState after = pulse.Advance();

        Assert.Equal(2, follower.Resets);
        Assert.NotEqual(before.Segment, after.Segment);
        Assert.Null(after.PeakTicks);
        Assert.Equal(Rate, follower.TotalFed - fedBefore);     // it was given the new segment's one second, and not the old audio again
    }

    [Fact]
    public void ALoudClick_IsAPeak_OnTheCapturesClock_AtTheFrameThatHoldsIt()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long start = 10 * TicksPerSecond;
        // audible: quieter than about -60 dBFS the buffer calls it silence, and the click after it would start a segment
        float[] audio = Noise(0.02, 12.0);
        int clickAt = (int)(9.0 * Rate);
        for (int i = 0; i < 20; i++)
        {
            audio[clickAt + i] = 0.9f;
        }

        Feed(buffer, audio, 0, start);
        var pulse = new LivePulse(buffer, new FakeBeatFollower(Rate, 120));

        PulseState state = pulse.Advance();

        Assert.NotNull(state.PeakTicks);
        double seconds = (state.PeakTicks!.Value - start) / (double)TicksPerSecond;
        Assert.InRange(seconds, 9.0 - (1024.0 / Rate), 9.0 + (1024.0 / Rate));       // the click is inside the peak frame's window
        Assert.InRange(state.PeakHeight, 0.5, 1.0);
    }

    [Fact]
    public void TheEnergy_FollowsTheLoudness_AndSilenceTakesItToNothing()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var pulse = new LivePulse(buffer, new FakeBeatFollower(Rate, 120));
        long now = Feed(buffer, [.. Noise(0.2, 6.0), .. Noise(0.2, 2.0, 2)], 0, 0);

        PulseState loud = pulse.Advance();
        Assert.True(loud.Energy > 0.8, $"{loud.Energy}");

        Feed(buffer, new float[Rate * 3], now, 8 * TicksPerSecond);                       // three seconds of nothing, still arriving
        PulseState quiet = pulse.Advance();

        Assert.True(quiet.Energy < 0.05, $"{quiet.Energy}");
    }

    [Fact]
    public void TheRangeIsTheFollowers_AndAFollowerAtAnotherRateIsRefused()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var follower = new FakeBeatFollower(Rate, 120);
        var pulse = new LivePulse(buffer, follower);

        pulse.SetRange(100, 140);

        Assert.Equal((100, 140), (follower.LowBpm, follower.HighBpm));
        Assert.Throws<ArgumentException>(() => new LivePulse(buffer, new FakeBeatFollower(44100, 120)));
    }

    [Fact]
    public void WhenSamplesWereLostBetweenTwoCalls_ItStartsOver_NotOnAStreamWithAHole()
    {
        var buffer = new ListeningBuffer(Rate, 2);              // holds two seconds
        long start = 5 * TicksPerSecond;
        Feed(buffer, Noise(0.2, 1.0), 0, start);
        var follower = new FakeBeatFollower(Rate, 120);
        var pulse = new LivePulse(buffer, follower);
        _ = pulse.Advance();

        // five seconds in one go: the ring wrapped past what the pulse had read
        Feed(buffer, Noise(0.2, 5.0, 2), 1000, start + TicksPerSecond);
        _ = pulse.Advance();

        Assert.Equal(2, follower.Resets);
    }
}
