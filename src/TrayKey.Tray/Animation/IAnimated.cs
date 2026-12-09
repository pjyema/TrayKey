// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>Something that moves a frame at a time.</summary>
internal interface IAnimated
{
    /// <summary>
    /// Advances to <paramref name="now"/> (time since the clock began; a view works out its own step from the last one it took) and draws
    /// what moved. Returns whether it is still moving:
    /// <c>false</c> lets the clock stop, and a view that is still asks it to <see cref="FrameClock.Wake"/> again when it has something to do.
    /// </summary>
    bool Step(TimeSpan now);
}
