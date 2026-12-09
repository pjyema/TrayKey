// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>Whether the song analysis lets the beats it found decide where a chord changes.</summary>
public enum ChordBeatUse
{
    /// <summary>The beats are not looked at: a chord changes wherever the decoded path does.</summary>
    None,

    /// <summary>The path is decoded freely and each change is then moved to the nearest beat or half beat, when one is near enough.</summary>
    Snap,
}
