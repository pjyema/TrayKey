// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The one native call the language needs. It asserts the shape of the answer and never which language it is, so it passes on any
/// machine: what the language resolves to is <see cref="UiLanguageTests"/>' job, with the list given as an argument.
/// </summary>
public static partial class WindowsLanguagesTests
{
    [GeneratedRegex(@"^[A-Za-z]{2,3}(-[A-Za-z0-9]{1,8})*$")]
    private static partial Regex BcpTag();

    [Fact]
    public static void Windows_GivesAtLeastOneDisplayLanguage_AsBcp47Tags()
    {
        IReadOnlyList<string> languages = WindowsLanguages.Read();

        Assert.NotEmpty(languages);
        Assert.All(languages, tag => Assert.Matches(BcpTag(), tag));
        Assert.Equal(languages.Count, languages.Distinct().Count());
    }

    [Fact]
    public static void WhateverWindowsSays_TheLanguageResolvedFromItIsOneTheAppHas()
    {
        UiLanguage language = UiLanguage.Resolve(chosen: null, WindowsLanguages.Read());

        Assert.Contains(language, UiLanguage.Supported);
    }
}
