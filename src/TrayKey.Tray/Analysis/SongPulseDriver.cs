// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Animation;
using TrayKey.Tray.Flyout;

namespace TrayKey.Tray.Analysis;

/// <summary>Feeds the analysis window's key tile the pulse of the song that plays: registered on the window's <see cref="FrameClock"/> before the
/// tile, it asks for the pulse at the player's position on each frame and hands the tile that and the clock it was timed on, as
/// <see cref="PulseDriver"/> does for the panel from the live listening. It has no timer, loop or thread and never keeps the clock running
/// (<c>false</c> from every step): the tile's own motion decides, so a paused or hidden window does no work here.</summary>
internal sealed class SongPulseDriver(KeyTile tile, Func<long, PulseState?> pulseAt, Func<long> ticks) : IAnimated
{
    /// <summary>One frame: the pulse at this moment, or none (nothing plays) so that the tile is plain.</summary>
    public bool Step(TimeSpan now)
    {
        long at = ticks();
        tile.SetPulse(pulseAt(at), at);
        return false;
    }
}
