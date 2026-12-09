// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A row of a <see cref="Card"/>: a control the card stacks full width, gives the card's palette and a divider unless it is the
/// last.</summary>
internal interface ICardRow
{
    ThemePalette Palette { get; set; }

    bool ShowDivider { get; set; }
}
