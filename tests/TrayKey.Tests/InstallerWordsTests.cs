// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tests;

/// <summary>The installer's words, read from the script as text: each in English and in Spanish, with the same placeholders, in the app's voice
/// (tú, not usted), and with the analyser's name matching what the app tells a person to tick.</summary>
public partial class InstallerWordsTests
{
    private static string Root()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }

    private static string Script() => File.ReadAllText(Path.Combine(Root(), "installer", "TrayKey.iss")).ReplaceLineEndings("\n");

    /// <summary>Every <c>english.X=</c> and <c>spanish.X=</c> line of [Messages] and [CustomMessages], by language and name.</summary>
    private static Dictionary<(string Language, string Name), string> Words()
    {
        Dictionary<(string, string), string> words = [];
        bool inside = false;
        foreach (string raw in Script().Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('['))
            {
                inside = line is "[Messages]" or "[CustomMessages]";
                continue;
            }

            Match match = inside ? Message().Match(line) : Match.Empty;
            if (match.Success)
            {
                Assert.True(words.TryAdd((match.Groups[1].Value, match.Groups[2].Value), match.Groups[3].Value), $"{line} is given twice");
            }
        }

        return words;
    }

    [GeneratedRegex(@"^(english|spanish)\.(\w+)=(.*)$")]
    private static partial Regex Message();

    [GeneratedRegex(@"\{cm:(\w+)")]
    private static partial Regex CustomMessageUse();

    [GeneratedRegex(@"\[name(/ver)?\]|%\d|%n")]
    private static partial Regex Placeholder();

    [Fact]
    public void EveryEnglishMessageHasASpanishOne_AndTheOtherWayRound()
    {
        var words = Words();
        Assert.NotEmpty(words);
        string[] english = [.. words.Keys.Where(key => key.Language == "english").Select(key => key.Name).Order()];
        string[] spanish = [.. words.Keys.Where(key => key.Language == "spanish").Select(key => key.Name).Order()];
        Assert.Equal(english, spanish);
    }

    [Fact]
    public void EveryMessageUsedByNameIsDefinedForBothLanguages()
    {
        var words = Words();
        string[] used = [.. CustomMessageUse().Matches(Script()).Select(match => match.Groups[1].Value).Distinct()];
        Assert.NotEmpty(used);
        Assert.All(used, name =>
        {
            Assert.True(words.ContainsKey(("english", name)), $"{{cm:{name}}} has no English text");
            Assert.True(words.ContainsKey(("spanish", name)), $"{{cm:{name}}} has no Spanish text");
        });
    }

    [Fact]
    public void ASpanishMessageKeepsTheEnglishOnesPlaceholders()
    {
        var words = Words();
        foreach ((string language, string name) in words.Keys.Where(key => key.Language == "english"))
        {
            string[] english = [.. Placeholder().Matches(words[("english", name)]).Select(match => match.Value).Order()];
            string[] spanish = [.. Placeholder().Matches(words[("spanish", name)]).Select(match => match.Value).Order()];
            Assert.True(english.SequenceEqual(spanish), $"{name}: the placeholders differ between the languages");
        }
    }

    [Fact]
    public void NoSpanishMessageSpeaksToUsted()
    {
        string[] formal = [.. Words().Where(pair => pair.Key.Language == "spanish")
            .Where(pair => UstedWord().IsMatch(pair.Value)).Select(pair => pair.Key.Name)];
        Assert.Empty(formal);
    }

    [GeneratedRegex(@"(?<!\w)(haga|desea|su sistema|seleccione|¿está seguro)(?!\w)", RegexOptions.IgnoreCase)]
    private static partial Regex UstedWord();

    [Fact]
    public void TheSpanishAnalyserLabelNamesTheFeatureTheAppTellsAPersonToTick()
    {
        var words = Words();
        string resources = Path.Combine(Root(), "src", "TrayKey.Tray", "Resources");
        Assert.Contains("«Analizador de canciones»", File.ReadAllText(Path.Combine(resources, "Strings.es.resx")), StringComparison.Ordinal);
        Assert.StartsWith("Analizador de canciones", words[("spanish", "TaskAnalyser")], StringComparison.Ordinal);
        Assert.StartsWith("Song analyser", words[("english", "TaskAnalyser")], StringComparison.Ordinal);
        Assert.Contains("\"Song analyser\"", File.ReadAllText(Path.Combine(resources, "Strings.resx")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWordsThatSaidTheWrongThingAreGone()
    {
        var words = Words();
        Assert.All(words.Where(pair => pair.Key.Language == "english"), pair =>
        {
            Assert.DoesNotContain("launched by selecting", pair.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("close all other", pair.Value, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Contains("nothing leaves this PC", words[("english", "WelcomeLabel2")], StringComparison.Ordinal);
        Assert.Contains("nada sale de este equipo", words[("spanish", "WelcomeLabel2")], StringComparison.Ordinal);
    }

    [Fact]
    public void ThereIsNoReadyPage_SoTheOptionsPageIsWhereInstallIsPressed()
    {
        Assert.Contains("DisableReadyPage=yes", Script(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWindowTitleCarriesTheVersion_BecauseTheWelcomePageLeavesItOutOfSetupsOwn()
    {
        var words = Words();
        Assert.Contains("{#AppVersion}", words[("english", "SetupWindowTitle")], StringComparison.Ordinal);
        Assert.Contains("{#AppVersion}", words[("spanish", "SetupWindowTitle")], StringComparison.Ordinal);
    }
}
