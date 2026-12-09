// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.Win32.SafeHandles;

namespace TrayKey.Tray.Animation;

/// <summary>Something that blocks until the display's next frame, on the frame clock's own thread.</summary>
internal interface IFrameWaiter
{
    string Name { get; }

    /// <summary>Blocks until the next frame, the stop event, or <paramref name="milliseconds"/>. The caller checks the stop event itself.</summary>
    FrameWait Wait(SafeWaitHandle stop, uint milliseconds);

    /// <summary>Whether <see cref="Boost"/> can ask the display for anything.</summary>
    bool CanBoost { get; }

    /// <summary>Asks for the display's high refresh rate while frames are wanted (and withdraws the ask).</summary>
    void Boost(bool on);
}
