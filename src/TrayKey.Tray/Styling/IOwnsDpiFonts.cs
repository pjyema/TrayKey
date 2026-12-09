// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>A control that paints with fonts it keeps in fields of its own, not as its <see cref="Control.Font"/>, and so has to follow the window
/// to a new DPI itself: WinForms scales the font set on a control but cannot reach these (<see cref="DpiFonts"/>). The window that changed DPI
/// walks its controls and hands each one the factor.</summary>
internal interface IOwnsDpiFonts
{
    /// <summary>Replaces each font this control keeps with one <paramref name="factor"/> times the size, and disposes the old ones.</summary>
    void ScaleFonts(float factor);
}
