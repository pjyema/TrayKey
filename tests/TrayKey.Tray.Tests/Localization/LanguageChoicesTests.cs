// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The language box's entries, written once so Settings and the welcome offer the same ones in the same words.</summary>
public class LanguageChoicesTests
{
    [Fact]
    public void TheFirstEntryFollowsWindows_NamingThatLanguageInItsOwnName_AndEachLanguageIsOfferedInItsOwnName()
    {
        using (LanguageScope.Use(UiLanguage.English))
        {
            IReadOnlyList<LanguageChoice> choices = LanguageChoices.All(UiLanguage.English);

            Assert.Equal([null, "en", "es"], choices.Select(choice => choice.Tag));
            Assert.Equal(["Windows default (English)", "English", "Español"], choices.Select(choice => choice.ToString()));
        }
    }

    [Fact]
    public void InSpanish_OnlyTheWindowsDefaultChangesItsWords_TheLanguagesKeepTheirOwnNames()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            IReadOnlyList<LanguageChoice> choices = LanguageChoices.All(UiLanguage.Spanish);

            Assert.Equal(["Predeterminado de Windows (Español)", "English", "Español"], choices.Select(choice => choice.ToString()));
        }
    }

    [Fact]
    public void TheWindowsDefaultNamesTheLanguageWindowsGives_NotTheOneTheAppSpeaks()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Predeterminado de Windows (English)", LanguageChoices.All(UiLanguage.English)[0].Text);
        }
    }
}
