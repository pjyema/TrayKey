// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Analysis;

/// <summary>How the playhead is moved: by the frame clock while motion is allowed, by a 200 ms timer when it is not, and not at all while nothing
/// plays or nothing can be seen.</summary>
internal enum PlaybackFollow
{
    None,
    Clock,
    Timer,
}
