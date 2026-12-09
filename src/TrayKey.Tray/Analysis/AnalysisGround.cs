// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <summary>The ground a view of the analysis window stands on. The tile, the notes and the song's views paint
/// <see cref="ThemePalette.Surface"/> behind themselves (they were made for the panel, which stands on it). The window stands on
/// <see cref="ThemePalette.Base"/> and its modules on <see cref="ThemePalette.Card"/>, so each view is handed the palette with its own
/// ground as its surface, and no box of another grey shows.</summary>
internal static class AnalysisGround
{
    /// <summary>The palette for a view that stands on <paramref name="ground"/>.</summary>
    public static ThemePalette On(ThemePalette palette, Color ground) => palette with { Surface = ground };
}
