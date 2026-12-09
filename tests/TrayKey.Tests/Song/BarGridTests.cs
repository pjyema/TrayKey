// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>Where the bars of a song start, from its beats: the first beat, then every Nth beat, the rule the ruler is built on.</summary>
public class BarGridTests
{
    private static double[] HalfSecondBeats(double seconds) => [.. Enumerable.Range(0, (int)(seconds * 2) + 1).Select(i => i * 0.5)];

    [Fact]
    public void Downbeats_EveryNthBeat_FromTheFirst()
    {
        double[] beats = HalfSecondBeats(9);

        Assert.Equal([0, 2, 4, 6, 8], BarGrid.Downbeats(beats, 4));
        Assert.Equal([0, 3, 6], BarGrid.Downbeats(beats, 6).Take(3));
    }

    [Fact]
    public void WithFewerThanTwoBeats_ThereAreNoBars()
    {
        Assert.Empty(BarGrid.Downbeats([], 4));
        Assert.Empty(BarGrid.Downbeats([1.0], 4));
    }

    [Fact]
    public void ABarOutsideTheRange_IsHeldToIt()
    {
        double[] beats = HalfSecondBeats(40);

        // 2 to 12 beats a bar.
        Assert.Equal(BarGrid.Downbeats(beats, 2), BarGrid.Downbeats(beats, 1));
        Assert.Equal(BarGrid.Downbeats(beats, 12), BarGrid.Downbeats(beats, 40));
    }
}
