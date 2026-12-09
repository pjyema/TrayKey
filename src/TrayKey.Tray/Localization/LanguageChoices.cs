// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Localization;

/// <summary>The language box's entries, written once so Settings and the welcome offer the same ones in the same words: following Windows,
/// then each language the app has, in its own name and in no other.</summary>
internal static class LanguageChoices
{
    /// <summary>Read at each use, so the first entry is in the language the app speaks now. <paramref name="windowsLanguage"/> is the language
    /// Windows' display language gives, which the first entry names.</summary>
    public static IReadOnlyList<LanguageChoice> All(UiLanguage windowsLanguage) =>
    [
        new(null, Words.Format(Strings.Settings_LanguageWindowsDefault, windowsLanguage.Name)),
        .. UiLanguage.Supported.Select(supported => new LanguageChoice(supported.Tag, supported.Name)),
    ];
}
