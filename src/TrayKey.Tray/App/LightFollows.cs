// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>What the key tile's light follows while the panel is open and music plays.</summary>
internal enum LightFollows
{
    /// <summary>The beat, with the energy: a soft glow swells on each beat, and the light is stronger in louder passages (the default).</summary>
    Beat,

    /// <summary>The peaks, with the energy: the glow jumps at the loud hits as they come, instead of on the beat.</summary>
    Peaks,

    /// <summary>Nothing: the light only turns.</summary>
    Off,
}
