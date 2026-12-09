// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>What one wait for the next frame ended in.</summary>
internal enum FrameWait
{
    /// <summary>The display's next frame is being composed: time for a frame of ours.</summary>
    Tick,

    /// <summary>Nothing happened in the time given.</summary>
    Timeout,

    /// <summary>No frames are being composed (the display is off or covered): hold off for a moment.</summary>
    Backoff,
}
