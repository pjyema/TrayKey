// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// The follower of a copy without the beat model: no beats, ever, but the onsets the peaks are picked from, so that the light can follow
/// the energy and the loud hits without a pulse.
/// </summary>
public class OnsetFollowerTests
{
    private const int Rate = 22050;

    [Fact]
    public void ItNeverSaysThereIsAPulse_ButGivesEveryOnsetFrameItHears()
    {
        var follower = new OnsetFollower(Rate);
        float[] audio = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 128, Rate, 8);
        var frames = new List<(long Index, double Onset)>();

        follower.Add(audio, (index, onset) => frames.Add((index, onset)));

        Assert.Equal(((audio.Length - 1024) / 256) + 1, frames.Count);
        Assert.Equal(Enumerable.Range(0, frames.Count).Select(i => (long)i), frames.Select(frame => frame.Index));
        Assert.Contains(frames, frame => frame.Onset > 0);
        Assert.Same(BeatPrediction.None, follower.Prediction);
        Assert.Equal((Rate, 256, 1024), (follower.SampleRate, follower.OnsetHop, follower.OnsetWindow));
    }

    [Fact]
    public void AfterAReset_TheFramesAreNumberedFromZeroAgain_AndARangeIsIgnored()
    {
        var follower = new OnsetFollower(Rate);
        float[] audio = DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 3);
        follower.Add(audio, (_, _) => { });

        follower.SetRange(100, 140);
        follower.Reset();
        var indices = new List<long>();
        follower.Add(audio, (index, _) => indices.Add(index));

        Assert.Equal(0, indices[0]);
        Assert.Same(BeatPrediction.None, follower.Prediction);
    }
}
