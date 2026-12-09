// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Flyout;

/// <summary>What the key tile is doing, decided by the panel from the reading.</summary>
internal enum TileMotion
{
    Still,

    Searching,

    Playing,

    /// <summary>A rest inside a track the session plays: the light slows to a stop over 1.5 s and stays where it is, and starts again with
    /// the music.</summary>
    Resting,
}
