// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The words of the app: the English file is the neutral one, every other language file has exactly its keys and
/// its placeholders, and the pseudo-locale is what its script makes now. They read the files in the source tree, so a translation
/// that drifts from the English fails here and not on a person's screen.
/// </summary>
public sealed partial class ResourcesTests
{
    private static string Folder => Path.Combine(RepositoryRoot(), "src", "TrayKey.Tray", "Resources");

    internal static string RepositoryRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (TrayKey.slnx) is above the test's folder.");
    }

    private static Dictionary<string, string> Entries(string fileName) =>
        XDocument.Load(Path.Combine(Folder, fileName)).Root!.Elements("data")
            .ToDictionary(entry => (string)entry.Attribute("name")!, entry => (string)entry.Element("value")!);

    public static TheoryData<string> LanguageFiles() =>
        [.. Directory.GetFiles(Folder, "Strings.*.resx").Select(file => Path.GetFileName(file))];

    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex Placeholder();

    private static string[] PlaceholdersOf(string text) =>
        [.. Placeholder().Matches(text).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal)];

    [Fact]
    public void TheNeutralFile_HasEntries_EachNamedForWhereItShows_AndExplainedByItsComment()
    {
        XElement[] entries = [.. XDocument.Load(Path.Combine(Folder, "Strings.resx")).Root!.Elements("data")];

        Assert.NotEmpty(entries);
        foreach (XElement entry in entries)
        {
            string name = (string)entry.Attribute("name")!;
            Assert.Matches(@"^[A-Z][A-Za-z0-9]*(_[A-Z][A-Za-z0-9]*)+$", name);
            Assert.False(string.IsNullOrWhiteSpace((string?)entry.Element("comment")), $"{name} has no comment saying where it shows");
            Assert.False(string.IsNullOrWhiteSpace((string?)entry.Element("value")), $"{name} is empty");
        }

        Assert.Equal(entries.Length, entries.Select(entry => (string)entry.Attribute("name")!).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(LanguageFiles))]
    public void ALanguageFile_HasExactlyTheNeutralFilesKeys(string file)
    {
        string[] neutral = [.. Entries("Strings.resx").Keys.Order(StringComparer.Ordinal)];
        string[] other = [.. Entries(file).Keys.Order(StringComparer.Ordinal)];

        Assert.Equal(neutral, other);
    }

    [Theory]
    [MemberData(nameof(LanguageFiles))]
    public void ALanguageFile_HasNoEmptyValue_AndKeepsEveryPlaceholder_AndTheSpacesAtEachEnd(string file)
    {
        Dictionary<string, string> neutral = Entries("Strings.resx");

        bool pseudo = file.Contains(UiLanguage.Pseudo.Tag, StringComparison.Ordinal);
        foreach ((string name, string value) in Entries(file))
        {
            Assert.False(string.IsNullOrWhiteSpace(value), $"{file}: {name} is empty");
            Assert.True(neutral.TryGetValue(name, out string? english), $"{file}: {name} is not in the neutral file");
            Assert.Equal(PlaceholdersOf(english!), PlaceholdersOf(value));

            // "Now playing: " runs into the track's name unless the space survives the translation. The pseudo-locale is
            // bracketed and padded, so its ends are different on purpose.
            if (!pseudo)
            {
                Assert.True(SameEdgeSpaces(english!, value),
                    $"{file}: {name} has a leading or trailing space the English does not, or lacks one it has");
            }
        }

        // The welcome links one word to Settings, found in each line by its text: a translation that words the sentence without it loses the link.
        if (!pseudo)
        {
            Dictionary<string, string> entries = Entries(file);
            foreach (string line in new[] { "Welcome_ChooseAShortcut", "Welcome_RowCopyNotSetWhat" })
            {
                Assert.Contains(entries["Welcome_SettingsLink"], entries[line], StringComparison.Ordinal);
            }
        }
    }

    private static bool SameEdgeSpaces(string english, string value) =>
        english.StartsWith(' ') == value.StartsWith(' ') && english.EndsWith(' ') == value.EndsWith(' ');

    [Theory]
    [InlineData("Now playing: ", "Reproduciendo: ", true)]
    [InlineData("Now playing: ", "Reproduciendo:", false)]
    [InlineData(" km", "km", false)]
    [InlineData("A", " A", false)]
    [InlineData("Close", "Cerrar", true)]
    public void TheEdgeSpaceCheck_SeesALostOrAnAddedSpace(string english, string value, bool same)
    {
        Assert.Equal(same, SameEdgeSpaces(english, value));
    }

    [Fact]
    public async Task ThePseudoLocale_IsWhatItsScriptMakesFromTheNeutralFile()
    {
        string script = Path.Combine(RepositoryRoot(), "tools", "l10n", "make-pseudo.ps1");
        var start = new ProcessStartInfo("pwsh", ["-NoProfile", "-File", script, "-Check"])
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Win32Exception)
        {
            Assert.Skip("PowerShell 7 (pwsh) is not installed here, so the pseudo-locale could not be regenerated to compare.");
            return;
        }

        using (process)
        {
            Assert.NotNull(process);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            limit.CancelAfter(TimeSpan.FromMinutes(2));
            Task<string> errors = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            Assert.True(process.ExitCode == 0, $"Strings.qps-ploc.resx is stale: run tools/l10n/make-pseudo.ps1. {await errors}");
        }
    }

    private static string MusicalText() => NotationChoices.All[0].Text;

    private static string CamelotText() => NotationChoices.All[1].Text;

    [Fact]
    public void TheTypedClass_ReadsEnglish_AndAnyLanguageWithNoFile_FallsBackToIt()
    {
        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal("Musical names (A minor is Am)", MusicalText());
        }

        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("fr");
            Assert.Equal("Musical names (A minor is Am)", MusicalText());
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void TheEnglishNotationChoices_AreTheWordsTheAppHasAlwaysShown()
    {
        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal(
                ["Musical names (A minor is Am)", "Camelot wheel (A minor is 8A)", "Open Key (A minor is 1m)"],
                NotationChoices.All.Select(choice => choice.Text));
        }
    }

    [Fact]
    public void ThePseudoSatellite_IsFoundByItsNeutralName_AndIsLongerThanTheEnglish()
    {
        string english;
        string pseudo;
        using (LanguageScope.Use(UiLanguage.English))
        {
            english = CamelotText();
        }

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            pseudo = CamelotText();
        }

        Assert.StartsWith("[", pseudo, StringComparison.Ordinal);
        Assert.EndsWith("]", pseudo, StringComparison.Ordinal);
        Assert.True(pseudo.Length >= english.Length * 1.3, $"'{pseudo}' is not a third longer than '{english}'");
    }

    [Fact]
    public void TheNotationChoices_FollowTheLanguage_WhenItIsAskedForAgain_AndTheirStylesDoNot()
    {
        NotationChoice[] english;
        NotationChoice[] pseudo;
        using (LanguageScope.Use(UiLanguage.English))
        {
            english = [.. NotationChoices.All];
        }

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            pseudo = [.. NotationChoices.All];
        }

        Assert.Equal(english.Select(choice => choice.Style), pseudo.Select(choice => choice.Style));
        Assert.Equal([KeyNotationStyle.Musical, KeyNotationStyle.Camelot, KeyNotationStyle.OpenKey], english.Select(choice => choice.Style));
        Assert.All(english.Zip(pseudo), pair => Assert.NotEqual(pair.First.Text, pair.Second.Text));
    }
}
