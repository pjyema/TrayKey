// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>One glyph of the icon font in one colour. The glyphs of Segoe Fluent Icons and Segoe MDL2 Assets share one origin and
/// size, so a fill glyph drawn first and an outline glyph drawn over it make one icon.</summary>
internal readonly record struct IconLayer(string Glyph, Color Colour);
