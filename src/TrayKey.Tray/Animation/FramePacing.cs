// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>
/// Which of the compositor's ticks become frames. On Windows' energy saver, sixty a second at the most: a token bucket that lets a tick through
/// when it is due, and moves the next due time on by exactly a sixtieth, so that a 120 or 144 Hz display averages sixty (a fixed gap of a
/// sixtieth rounded up to whole ticks would give 48 on a 144 Hz one); a tick may come half a tick early to keep the average, and what a stall
/// leaves behind is caught up by at most a frame. Otherwise every tick is a frame, with a floor of four milliseconds so that a display faster than
/// anyone needs is not chased. Pure: time is what the caller says it is.
/// </summary>
internal sealed class FramePacing
{
    private const double SavedPeriod = 1.0 / 60;
    private const double Floor = 0.004;

    private double? lastTick;
    private double tickPeriod;
    private double nextDue;
    private double lastFrame = double.NegativeInfinity;
    private bool pacing;

    /// <summary>Whether Windows' energy saver is on: the caller reads it and sets it, and it may change while the clock runs.</summary>
    public bool EnergySaver { get; set; }

    /// <summary>Whether the tick at <paramref name="now"/> (a time on any steady clock) is to become a frame.</summary>
    public bool Due(TimeSpan now)
    {
        double t = now.TotalSeconds;
        if (lastTick is { } previous && t > previous && t - previous < 0.5)
        {
            double gap = t - previous;
            tickPeriod = tickPeriod <= 0 ? gap : tickPeriod + (0.25 * (gap - tickPeriod));
        }

        lastTick = t;
        if (EnergySaver)
        {
            if (!pacing)
            {
                pacing = true;
                nextDue = t;
            }

            if (t < nextDue - (tickPeriod / 2))
            {
                return false;
            }

            nextDue = Math.Max(nextDue + SavedPeriod, t - SavedPeriod);
            lastFrame = t;
            return true;
        }

        pacing = false;
        if (t - lastFrame < Floor - 1e-9)
        {
            return false;
        }

        lastFrame = t;
        return true;
    }
}
