// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>How many of the compositor's ticks become frames: on Windows' energy saver at most sixty a second, however fast the display is,
/// and otherwise every one (with a floor of a few milliseconds so a display that is faster than anyone needs is not chased).</summary>
public class FramePacingTests
{
    /// <summary>The frames let through by one second of ticks at <paramref name="hertz"/>.</summary>
    private static int FramesInASecond(bool energySaver, double hertz)
    {
        var pacing = new FramePacing { EnergySaver = energySaver };
        int ticks = (int)Math.Round(hertz);
        int frames = 0;
        for (int i = 0; i < ticks; i++)
        {
            if (pacing.Due(TimeSpan.FromSeconds(i / hertz)))
            {
                frames++;
            }
        }

        return frames;
    }

    [Theory]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(165)]
    [InlineData(240)]
    public void OnEnergySaver_AtMostSixtyFramesASecond(double hertz)
    {
        Assert.InRange(FramesInASecond(energySaver: true, hertz), 59, 60);
    }

    [Fact]
    public void OnEnergySaver_ASixtyHertzDisplayGetsEveryTick()
    {
        Assert.Equal(60, FramesInASecond(energySaver: true, 60));
    }

    [Theory]
    [InlineData(60, 60)]
    [InlineData(120, 120)]
    [InlineData(144, 144)]
    public void WithoutIt_EveryTickIsAFrame(double hertz, int frames)
    {
        Assert.Equal(frames, FramesInASecond(energySaver: false, hertz));
    }

    [Fact]
    public void WithoutIt_ADisplayFasterThanTheFloorIsNotChased()
    {
        // 1 kHz ticks: a frame at least four milliseconds after the last, so no more than 250 a second
        Assert.InRange(FramesInASecond(energySaver: false, 1000), 240, 250);
    }

    [Fact]
    public void TheEnergySaverComingOnMidway_PacesFromThen()
    {
        var pacing = new FramePacing();
        int frames = 0;
        for (int i = 0; i < 240; i++)
        {
            pacing.EnergySaver = i >= 120;
            if (pacing.Due(TimeSpan.FromSeconds(i / 120.0)))
            {
                frames++;
            }
        }

        Assert.InRange(frames, 120 + 59, 120 + 61);      // the first second at 120, the second at 60
    }

    [Fact]
    public void AStall_DoesNotMakeItCatchUpWithABurst()
    {
        var pacing = new FramePacing { EnergySaver = true };
        Assert.True(pacing.Due(TimeSpan.Zero));

        // nothing for two seconds (the display was off), then ticks at 120 Hz again
        int burst = 0;
        for (int i = 0; i < 24; i++)
        {
            if (pacing.Due(TimeSpan.FromSeconds(2) + TimeSpan.FromSeconds(i / 120.0)))
            {
                burst++;
            }
        }

        Assert.InRange(burst, 11, 15);       // 24 ticks is 0.2 s: twelve frames and the one frame of credit, not the missed hundred
    }
}
