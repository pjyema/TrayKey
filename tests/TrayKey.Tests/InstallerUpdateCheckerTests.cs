// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tests;

/// <summary>The update checker in the installer and the release staging, read as text: a box that is not ticked by default, a file that is installed
/// only with it, words in both languages that say it contacts GitHub, an upgrade that removes an earlier copy, and a portable ZIP that never has
/// it.</summary>
public partial class InstallerUpdateCheckerTests
{
    private const string DllName = "TrayKey.Updates.dll";

    private static string Root()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }

    private static string Text(params string[] path) => File.ReadAllText(Path.Combine([Root(), .. path])).ReplaceLineEndings("\n");

    private static string[] Section(string script, string name)
    {
        int start = script.IndexOf($"[{name}]", StringComparison.Ordinal) + name.Length + 2;
        int end = script.IndexOf("\n[", start, StringComparison.Ordinal);
        string body = script[start..(end < 0 ? script.Length : end)];
        return [.. body.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != ';')];
    }

    [GeneratedRegex(@"^(english|spanish)\.TaskUpdates=(.*)$", RegexOptions.Multiline)]
    private static partial Regex TaskWords();

    [Fact]
    public void TheUpdateCheckerIsATickBox_NotTickedByDefault_AndNotAComponent()
    {
        string script = Text("installer", "TrayKey.iss");
        string task = Assert.Single(Section(script, "Tasks"), line => line.StartsWith("Name: \"updates\"", StringComparison.Ordinal));

        Assert.Contains("Flags: unchecked", task, StringComparison.Ordinal);
        Assert.DoesNotContain("[Components]", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDll_IsInstalledOnlyWithItsBox_FromOutsideTheAppFolder()
    {
        string script = Text("installer", "TrayKey.iss");
        string[] files = Section(script, "Files");

        string line = Assert.Single(files, entry => entry.Contains("{#UpdatesDll}", StringComparison.Ordinal));
        Assert.EndsWith("Tasks: updates", line, StringComparison.Ordinal);
        Assert.Contains("#error Pass /DUpdatesDll=", script, StringComparison.Ordinal);
        // Nothing else of the install mentions the task: the core is installed whatever is ticked.
        Assert.Single(files, entry => entry.Contains("Tasks: updates", StringComparison.Ordinal));
    }

    [Fact]
    public void TheWords_SayItContactsGitHub_InBothLanguages()
    {
        MatchCollection words = TaskWords().Matches(Text("installer", "TrayKey.iss"));

        Assert.Equal(2, words.Count);
        Assert.All(words, match => Assert.Contains("GitHub", match.Groups[2].Value, StringComparison.Ordinal));
        Assert.StartsWith("Update checker", words.Single(match => match.Groups[1].Value == "english").Groups[2].Value, StringComparison.Ordinal);
        string spanish = words.Single(match => match.Groups[1].Value == "spanish").Groups[2].Value;
        Assert.StartsWith("Buscador de actualizaciones", spanish, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWelcomeAndFinishPages_NoLongerPromiseThatNothingLeavesThePcWithoutSayingWhen()
    {
        string script = Text("installer", "TrayKey.iss");

        Assert.Contains("nothing leaves this PC unless you add the update checker", script, StringComparison.Ordinal);
        Assert.Contains("nothing leaves this PC unless you added the update checker", script, StringComparison.Ordinal);
        Assert.Contains("nada sale de este equipo salvo que añadas el buscador de actualizaciones", script, StringComparison.Ordinal);
        Assert.Contains("nada sale de este equipo salvo que hayas añadido el buscador de actualizaciones", script, StringComparison.Ordinal);
    }

    [Fact]
    public void ASilentUpdateThatNamesNoTasks_KeepsAnEarlierInstallsChoice()
    {
        string script = Text("installer", "TrayKey.iss");
        int start = script.IndexOf("function PrepareToInstall", StringComparison.Ordinal);
        string routine = script[start..script.IndexOf("procedure CurStepChanged", start, StringComparison.Ordinal)];

        Assert.Contains("WizardSilent and not CommandLineNamesTasks and PreviousInstallHadTheUpdateChecker", routine, StringComparison.Ordinal);
        Assert.Contains("WizardSelectTasks('updates')", routine, StringComparison.Ordinal);
        Assert.Contains("'Inno Setup: Selected Tasks'", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseScript_StagesTheDllApartFromTheApp_ListsItForUpgrades_AndRefusesItInTheZip()
    {
        string build = Text("tools", "release", "build-release.ps1");

        Assert.Contains(@"$optional = Join-Path $staging 'optional'", build, StringComparison.Ordinal);
        Assert.Contains($"if (Test-Path (Join-Path $app '{DllName}')) {{ throw", build, StringComparison.Ordinal);
        Assert.Contains($"'TrayKey.files', '{DllName}'", build, StringComparison.Ordinal);
        Assert.Contains("\"/DUpdatesDll=$updatesDll\"", build, StringComparison.Ordinal);
        // The ZIP is made from the app folder alone, which at that point holds none.
        Assert.Contains("Compress-Archive -Path $app", build, StringComparison.Ordinal);
        Assert.Contains($"Remove-Item $withUpdates", build, StringComparison.Ordinal);
        int removed = build.IndexOf("Remove-Item $withUpdates", StringComparison.Ordinal);
        Assert.True(removed < build.IndexOf("Compress-Archive -Path $app", StringComparison.Ordinal));
    }

    [Fact]
    public void TheInstallerCompileScript_ListsAndPassesTheSameDll()
    {
        string compile = Text("tools", "installer", "compile-installer.ps1");

        Assert.Contains($"'TrayKey.files', '{DllName}'", compile, StringComparison.Ordinal);
        Assert.Contains("\"/DUpdatesDll=$updatesDll\"", compile, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTrayProject_NamesNoUpdateAssembly_SoThePublishNeverCopiesIt()
    {
        string project = Text("src", "TrayKey.Tray", "TrayKey.Tray.csproj");

        Assert.DoesNotContain("Updates", project, StringComparison.Ordinal);
    }
}
