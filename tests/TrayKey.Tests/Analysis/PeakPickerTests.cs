// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// The peaks that flash the light: an onset that stands out, a local maximum of the onsets (confirmed one hop later) above their mean plus
/// twice their spread over the last 2 s and above a floor, at most one every 333 ms, so a click track at 8 Hz gives at most three a second
/// and a single loud hit gives one.
/// </summary>
public class PeakPickerTests
{
    private const double FramesPerSecond = 22050.0 / 256;

    /// <summary>Quiet onsets with small ripples, and a spike of <paramref name="height"/> at each of <paramref name="at"/> (frame numbers).</summary>
    private static double[] Onsets(int frames, double height, params int[] at)
    {
        var random = new Random(3);
        double[] onsets = [.. Enumerable.Range(0, frames).Select(_ => 0.05 + (0.03 * random.NextDouble()))];
        foreach (int frame in at)
        {
            onsets[frame] = height;
        }

        return onsets;
    }

    private static List<Peak> Run(PeakPicker picker, double[] onsets)
    {
        var peaks = new List<Peak>();
        foreach (double onset in onsets)
        {
            if (picker.Add(onset) is { } peak)
            {
                peaks.Add(peak);
            }
        }

        return peaks;
    }

    [Fact]
    public void ASingleLoudHit_GivesOnePeak_ConfirmedOneHopLater_AtTheFrameItHappened()
    {
        var picker = new PeakPicker(FramesPerSecond);
        double[] onsets = Onsets(400, 3.0, 300);
        var told = new List<(int Frame, Peak Peak)>();

        for (int i = 0; i < onsets.Length; i++)
        {
            if (picker.Add(onsets[i]) is { } peak)
            {
                told.Add((i, peak));
            }
        }

        Peak found = Assert.Single(told).Peak;
        Assert.Equal(300, found.Frame);
        Assert.Equal(301, told[0].Frame);                    // it is known a hop after
        Assert.InRange(found.Height, 0.5, 1.0);              // far above the rest
    }

    [Fact]
    public void WhatDoesNotStandOut_GivesNone_NoiseASteadyOnsetOrAWeakSpike()
    {
        var steady = new PeakPicker(FramesPerSecond);
        Assert.Empty(Run(steady, [.. Enumerable.Repeat(0.4, 600)]));

        var noise = new PeakPicker(FramesPerSecond);
        Assert.Empty(Run(noise, Onsets(600, 0.05)));

        var weak = new PeakPicker(FramesPerSecond);
        Assert.Empty(Run(weak, Onsets(600, 0.2, 300)));      // it stands out of the quiet, but under the floor
    }

    [Fact]
    public void AClickTrackAtEightHertz_GivesAtMostThreeAPeakSecond()
    {
        var picker = new PeakPicker(FramesPerSecond);
        // ten seconds of clicks, eight a second
        int[] clicks = [.. Enumerable.Range(0, 80).Select(i => 100 + (int)Math.Round(i * FramesPerSecond / 8))];
        double[] onsets = Onsets((int)(FramesPerSecond * 12), 3.0, clicks);

        List<Peak> peaks = Run(picker, onsets);

        Assert.NotEmpty(peaks);
        for (int i = 0; i < peaks.Count; i++)
        {
            int inASecond = peaks.Count(other => other.Frame >= peaks[i].Frame && other.Frame < peaks[i].Frame + FramesPerSecond);
            Assert.True(inASecond <= 3, $"{inASecond} peaks in the second from frame {peaks[i].Frame}");
        }

        Assert.All(peaks.Zip(peaks.Skip(1)), pair => Assert.True(pair.Second.Frame - pair.First.Frame >= 0.333 * FramesPerSecond - 1,
            "at least 333 ms apart"));
    }

    [Fact]
    public void TwoHitsHalfASecondApart_AreTwoPeaks()
    {
        var picker = new PeakPicker(FramesPerSecond);
        double[] onsets = Onsets(500, 3.0, 300, 300 + (int)(FramesPerSecond / 2));

        Assert.Equal(2, Run(picker, onsets).Count);
    }

    [Fact]
    public void TheMeanAndSpread_AreOfTheLastTwoSeconds_SoALoudPassageStopsMakingPeaksOfItsOwnHits()
    {
        var picker = new PeakPicker(FramesPerSecond);
        // Quiet, with two hits that stand out of it; then a dense, loud passage in which a hit of 3 comes every other frame between onsets
        // of 1: a hit of 3 stands out of the quiet, and does not stand out of that (its mean is 2 and its spread 1, so a peak must be over
        // 4). Once two seconds of the passage have gone by, none of its hits is a peak.
        double[] passage = [.. Enumerable.Range(0, 500).Select(i => i % 2 == 0 ? 3.0 : 1.0)];
        double[] onsets = [.. Onsets(300, 3.0, 100, 200), .. passage];

        List<Peak> peaks = Run(picker, onsets);

        Assert.Contains(peaks, peak => peak.Frame is 100 or 200);
        Assert.DoesNotContain(peaks, peak => peak.Frame >= 300 + (int)(2 * FramesPerSecond) + 6);
    }

    [Fact]
    public void AResetForgetsWhatWasHeard()
    {
        var picker = new PeakPicker(FramesPerSecond);
        Run(picker, Onsets(300, 3.0, 100));

        picker.Reset();

        // After a reset a spike needs the 2 s of history to stand out of, as at the start: the first frames cannot make a peak.
        Assert.Empty(Run(picker, [0.05, 3.0, 0.05, 0.05]));
    }
}
