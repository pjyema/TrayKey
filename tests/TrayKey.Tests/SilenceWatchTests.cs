// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>A microphone that delivers only exact zeros is muted or blocked: three seconds of them say so, and any other sample takes it
/// back.</summary>
public class SilenceWatchTests
{
    private const int Rate = 1000;

    [Fact]
    public void TwoPointNineSecondsOfZeros_SayNothing_AndThreeSecondsSaySilent()
    {
        var watch = new SilenceWatch(Rate);

        Assert.False(watch.Add(new float[2900]));
        Assert.False(watch.IsSilent);
        Assert.True(watch.Add(new float[100]));
        Assert.True(watch.IsSilent);
    }

    [Fact]
    public void OneNonZeroSample_ClearsIt_AndTheCountStartsOver()
    {
        var watch = new SilenceWatch(Rate);
        watch.Add(new float[3000]);

        bool changed = watch.Add([0f, 0f, 1e-9f]);

        Assert.True(changed);
        Assert.False(watch.IsSilent);
        watch.Add(new float[2999]);
        Assert.False(watch.IsSilent);       // three seconds of zeros are needed again, counted from the last sample that was not one
        watch.Add(new float[1]);
        Assert.True(watch.IsSilent);
    }

    [Fact]
    public void ThePacketsAreCounted_WhateverTheirSize_AndAChangeIsReportedOnce()
    {
        var watch = new SilenceWatch(Rate);
        int changes = 0;

        for (int i = 0; i < 400; i++)
        {
            changes += watch.Add(new float[10]) ? 1 : 0;
        }

        Assert.Equal(1, changes);
        Assert.True(watch.IsSilent);
    }

    [Fact]
    public void APacketFlaggedSilent_CountsAsZeros_WhateverItHolds()
    {
        var watch = new SilenceWatch(Rate);

        Assert.False(watch.AddSilent(2999));
        Assert.True(watch.AddSilent(1));
        Assert.True(watch.IsSilent);
        Assert.True(watch.Add([0.5f]));
        Assert.False(watch.IsSilent);
    }

    [Fact]
    public void TheTimeCanBeChosen()
    {
        var watch = new SilenceWatch(Rate, TimeSpan.FromSeconds(1));

        watch.Add(new float[1000]);

        Assert.True(watch.IsSilent);
        Assert.Equal(TimeSpan.FromSeconds(1), watch.After);
    }
}
