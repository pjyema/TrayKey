// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Flyout;

namespace TrayKey.Tray.Animation;

/// <summary>Feeds the key tile the pulse: registered on the panel's <see cref="FrameClock"/> before the tile, it reads the samples that arrived
/// since the last frame (a <see cref="LivePulse"/>) and hands the tile what the pulse says and the capture's clock at that frame. It has
/// no timer, loop or thread of its own and never keeps the clock running, so a hidden, paused, still or silent panel does no work at all.</summary>
internal sealed class PulseDriver(KeyTile tile, Func<long> captureTicks) : IAnimated
{
    private LivePulse? pulse;

    /// <summary>The pulse to read, or <c>null</c> for none (the panel is hidden, or the person turned the light off, or Windows' <i>Animation
    /// effects</i> are off): the tile is then plain. It reads the buffer through <see cref="ListeningBuffer.CopySince"/>, which never
    /// answers a restart.</summary>
    public LivePulse? Pulse
    {
        get => pulse;
        set
        {
            pulse = value;
            if (value is null)
            {
                tile.SetPulse(null, 0);
            }
        }
    }

    /// <summary>One frame: reads what arrived and hands it over. Returns <c>false</c> always: the tile's own motion decides whether the
    /// clock runs.</summary>
    public bool Step(TimeSpan now)
    {
        if (pulse is not null)
        {
            tile.SetPulse(pulse.Advance(), captureTicks());
        }

        return false;
    }

    /// <summary>The capture's clock now, in 100 ns ticks (<see cref="ListeningBuffer.TimeOf"/>'s): QueryPerformanceCounter.</summary>
    internal static long QueryPerformanceTicks() => Timestamps.ToTicks(System.Diagnostics.Stopwatch.GetTimestamp());
}
