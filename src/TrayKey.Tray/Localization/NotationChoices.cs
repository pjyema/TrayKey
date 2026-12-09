// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Localization;

/// <summary>The three notations and their labels, written once so Settings and the welcome offer them in the same words.</summary>
internal static class NotationChoices
{
    /// <summary>Read at each use, so the words are in the language the app speaks now.</summary>
    public static IReadOnlyList<NotationChoice> All =>
    [
        new(KeyNotationStyle.Musical, Strings.Notation_Musical),
        new(KeyNotationStyle.Camelot, Strings.Notation_Camelot),
        new(KeyNotationStyle.OpenKey, Strings.Notation_OpenKey),
    ];
}
