// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Widgets;

/// <summary>Something the mouse wheel scrolls when the pointer is over it or anything on it: the wheel router walks up from the control under the
/// pointer to the first of these.</summary>
internal interface IWheelScrollable
{
    /// <summary>Whether there is more than shows: a wheel over something that cannot scroll is left to whatever is behind it.</summary>
    bool CanScroll { get; }

    /// <summary>How far one line of the wheel moves it, in device pixels.</summary>
    int LineHeight { get; }

    /// <summary>How far a page moves it, in device pixels: a wheel set to scroll by pages moves this much per notch.</summary>
    int PageHeight { get; }

    /// <summary>Moves it by <paramref name="pixels"/> (down is positive), keeping what is less than a pixel for the next call.</summary>
    void ScrollBy(double pixels);
}
