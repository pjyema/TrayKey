// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Tray.Tests;

/// <summary>
/// Which language the app speaks: the person's choice, else Windows' display languages in their order, else
/// English. Nothing here asks Windows: the list it would give is an argument.
/// </summary>
public class UiLanguageTests
{
    private static string[] Windows(string tags) => tags.Length == 0 ? [] : tags.Split(',');

    [Theory]
    [InlineData(null, "en-US,es-ES", "en")]      // display language English, Spanish second
    [InlineData(null, "es-ES,en-US", "es")]
    [InlineData(null, "es-MX", "es")]            // a regional Spanish is Spanish: the invariant runtime would never fall back from es-MX to es
    [InlineData(null, "es-419", "es")]
    [InlineData(null, "ES-es", "es")]
    [InlineData(null, "es_ES", "es")]
    [InlineData(null, "es", "es")]
    [InlineData(null, "pt-BR,es-ES", "es")]      // the first language the app has, not the first language
    [InlineData(null, "ja-JP", "en")]
    [InlineData(null, "ja-JP,fr-FR", "en")]
    [InlineData(null, "", "en")]                 // Windows would not say
    [InlineData("es", "en-US", "es")]            // a choice beats Windows
    [InlineData("en", "es-ES", "en")]
    [InlineData("ES", "en-US", "es")]
    [InlineData("xx", "es-ES", "es")]            // a language the app does not have is no choice: Windows decides
    [InlineData("xx", "ja-JP", "en")]
    [InlineData("es-ES", "en-US", "en")]         // only neutral tags are stored, so a regional one is not a choice either
    [InlineData("qps-ploc", "en-US", "en")]      // the pseudo-locale is for tools, never offered
    [InlineData(null, "qps-ploc", "en")]
    public void TheLanguage_IsTheChoice_ThenWindowsInOrder_ThenEnglish(string? chosen, string windows, string expected)
    {
        Assert.Equal(expected, UiLanguage.Resolve(chosen, Windows(windows)).Tag);
    }

    [Fact]
    public void TheSupportedLanguages_AreEnglishFirst_EachInItsOwnName_WithNeutralTags()
    {
        Assert.Equal(["en", "es"], UiLanguage.Supported.Select(language => language.Tag));
        Assert.Equal(["English", "Español"], UiLanguage.Supported.Select(language => language.Name));
        Assert.Equal([KeyNameLanguage.English, KeyNameLanguage.Spanish], UiLanguage.Supported.Select(language => language.NameLanguage));
        Assert.All(UiLanguage.Supported, language => Assert.DoesNotContain('-', language.Tag));
    }

    [Theory]
    [InlineData("es", "es")]
    [InlineData("ES", "es")]
    [InlineData("en", "en")]
    [InlineData("qps-ploc", null)]
    [InlineData("xx", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ASettingsTag_IsASupportedLanguage_OrNothing(string? tag, string? expected)
    {
        Assert.Equal(expected, UiLanguage.FromTag(tag)?.Tag);
    }

    [Theory]
    [InlineData("qps-ploc", "qps-ploc")]
    [InlineData("es", "es")]
    [InlineData("xx", null)]
    public void TheToolsMayAlsoAskForThePseudoLocale(string tag, string? expected)
    {
        Assert.Equal(expected, UiLanguage.ForTools(tag)?.Tag);
    }

    [Fact]
    public void ThePseudoLocale_KeepsEnglishKeyNames_AndIsNotOfferedToAPerson()
    {
        Assert.Equal(KeyNameLanguage.English, UiLanguage.Pseudo.NameLanguage);
        Assert.DoesNotContain(UiLanguage.Pseudo, UiLanguage.Supported);
    }

    [Fact]
    public void TheCurrentLanguage_IsWhatTheThreadsUiCultureSays_AndEnglishWhenItIsNoneOfOurs()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal(UiLanguage.Spanish, UiLanguage.Current);
        }

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            Assert.Equal(UiLanguage.Pseudo, UiLanguage.Current);
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal(UiLanguage.English, UiLanguage.Current);
        }

        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            Assert.Equal(UiLanguage.English, UiLanguage.Current);
            CultureInfo.CurrentUICulture = new CultureInfo("fr");     // a culture the runtime can make but the app has no words for
            Assert.Equal(UiLanguage.English, UiLanguage.Current);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void AScope_RestoresTheCultureItFound()
    {
        var before = CultureInfo.CurrentUICulture;

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("es", CultureInfo.CurrentUICulture.Name);
        }

        Assert.Equal(before, CultureInfo.CurrentUICulture);
    }
}

/// <summary>
/// <see cref="UiLanguage.Apply"/> also sets the culture every new thread starts with, which no other test may see while it is set:
/// this class is in the collection that runs alone.
/// </summary>
[Collection(WindowsCollection.Name)]
public class UiLanguageApplyTests
{
    [Fact]
    public void Applying_SetsTheCallingThread_AndThoseMadeAfter_ToTheNeutralCulture()
    {
        var before = CultureInfo.CurrentUICulture;
        var beforeDefault = CultureInfo.DefaultThreadCurrentUICulture;
        try
        {
            UiLanguage.Apply(UiLanguage.Spanish);

            Assert.Equal("es", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("es", CultureInfo.DefaultThreadCurrentUICulture?.Name);
            Assert.Equal(UiLanguage.Spanish, UiLanguage.Current);

            string? later = null;
            var thread = new Thread(() => later = CultureInfo.CurrentUICulture.Name);
            thread.Start();
            thread.Join();
            Assert.Equal("es", later);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
            CultureInfo.DefaultThreadCurrentUICulture = beforeDefault;
        }
    }
}
