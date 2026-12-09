// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>What a toggle button draws in one state: its glyph layers, and a fill behind them (a button that is on may wear one; the pointer's
/// own fill is the default when there is none).</summary>
internal readonly record struct ToggleLook(IconLayer[] Layers, Color? Fill = null);
