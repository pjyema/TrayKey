// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;

namespace TrayKey.Tests;

/// <summary>The capture's clock is the performance counter in units of 100 ns; one conversion serves everything that reads it.</summary>
public class TimestampsTests
{
    [Fact]
    public void OneSecondOfStopwatchTicks_IsTenMillionTicks()
    {
        Assert.Equal(TimeSpan.TicksPerSecond, Timestamps.ToTicks(Stopwatch.Frequency));
    }

    [Fact]
    public void ZeroIsZero_AndTheClockOnlyMovesForward()
    {
        long before = Timestamps.ToTicks(Stopwatch.GetTimestamp());
        long after = Timestamps.ToTicks(Stopwatch.GetTimestamp());

        Assert.Equal(0, Timestamps.ToTicks(0));
        Assert.True(after >= before);
    }
}
