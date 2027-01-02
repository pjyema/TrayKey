// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>What the installer writes so that Explorer's "Open with" lists the app for a song, read from the script as text. The uninstall flags
/// matter more than the keys: a key of an extension, or its <c>OpenWithProgids</c>, belongs to Windows and the person's other programs, so the
/// uninstaller may remove only the one value that is ours, and the app is never made the default.</summary>
public partial class InstallerRegistryTests
{
    private static string Script()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
        {
            folder = folder.Parent;
        }

        return File.ReadAllText(Path.Combine(folder!.FullName, "installer", "TrayKey.iss"));
    }

    private static string[] RegistryLines() =>
    [
        .. Script().Split('\n').Select(line => line.Trim()).SkipWhile(line => line != "[Registry]").Skip(1)
            .TakeWhile(line => !line.StartsWith('[')).Where(line => line.StartsWith("Root:", StringComparison.Ordinal)),
    ];

    [GeneratedRegex(@"Software\\Classes\\(\.[a-z0-9]+)\\OpenWithProgids", RegexOptions.IgnoreCase)]
    private static partial Regex OpenWithKey();

    [Fact]
    public void EveryExtensionTheAppDecodesIsOfferedUnderOpenWith_AndNoOtherIs()
    {
        var offered = RegistryLines().Select(line => OpenWithKey().Match(line)).Where(match => match.Success).Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(AudioFileMonoSource.SupportedExtensions.OrderBy(e => e), offered.OrderBy(e => e), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnExtensionsOwnKeysAreNeverDeletedByTheUninstaller_OnlyOurValueIs()
    {
        string[] lines = [.. RegistryLines().Where(line => OpenWithKey().IsMatch(line))];
        Assert.NotEmpty(lines);
        Assert.All(lines, line =>
        {
            Assert.Contains("uninsdeletevalue", line, StringComparison.Ordinal);
            Assert.DoesNotContain("uninsdeletekey", line, StringComparison.Ordinal);
            Assert.Contains("ValueType: string", line, StringComparison.Ordinal);       // "none" would create the key and no value at all
            Assert.Contains("ValueName: \"TrayKey.AudioFile\"", line, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void NothingIsWrittenUnderHklm_AndNoExtensionGetsADefaultValue()
    {
        string[] lines = RegistryLines();
        Assert.All(lines, line => Assert.StartsWith("Root: HKCU;", line, StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => Regex.IsMatch(line, @"Software\\Classes\\\.[a-z0-9]+""")
            && !line.Contains("OpenWithProgids", StringComparison.Ordinal));
    }

    [Fact]
    public void TheAppsOwnKeysAreRemovedWithTheApp()
    {
        string[] lines = RegistryLines();
        Assert.Contains(lines, line => line.Contains(@"Software\Classes\TrayKey.AudioFile""", StringComparison.Ordinal)
            && line.Contains("uninsdeletekey", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(@"Software\Classes\Applications\TrayKey.exe""", StringComparison.Ordinal)
            && line.Contains("uninsdeletekey", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(@"TrayKey.AudioFile\shell\open\command", StringComparison.Ordinal)
            && line.Contains("ValueData: \"\"\"{app}\\{#AppExe}\"\" \"\"%1\"\"\"", StringComparison.Ordinal));
    }

    private static string[] Section(string name) =>
    [
        .. Script().Split('\n').Select(line => line.Trim()).SkipWhile(line => line != $"[{name}]").Skip(1)
            .TakeWhile(line => !line.StartsWith('[')).Where(line => line.Length > 0 && !line.StartsWith(';')),
    ];

    [Fact]
    public void EveryOpenWithEntryBelongsToTheSongAnalyserTask_AndTheStartupLinesCarryTheirOwnTask()
    {
        string[] lines = RegistryLines();
        string[] classes = [.. lines.Where(line => line.Contains(@"Software\Classes\", StringComparison.Ordinal))];
        Assert.NotEmpty(classes);
        Assert.All(classes, line => Assert.EndsWith("Tasks: analyser", line, StringComparison.Ordinal));
        string[] startup = [.. lines.Except(classes)];
        Assert.NotEmpty(startup);
        Assert.All(startup, line => Assert.EndsWith("Tasks: startup", line, StringComparison.Ordinal));
    }

    [Fact]
    public void TheAnalyserIsATickBox_NotAComponent_AndComesFirstAndTicked()
    {
        string script = Script();
        Assert.DoesNotContain("[Types]", script, StringComparison.Ordinal);
        Assert.DoesNotContain("[Components]", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Components:", script, StringComparison.Ordinal);
        string[] tasks = Section("Tasks");
        Assert.StartsWith("Name: \"analyser\"", tasks[0], StringComparison.Ordinal);
        Assert.DoesNotContain("unchecked", tasks[0], StringComparison.Ordinal);
        Assert.All(tasks, line => Assert.DoesNotContain("GroupDescription", line, StringComparison.Ordinal));    // four boxes, no heading
    }

    [Fact]
    public void EveryBoxIsTickedButTheUpdateChecker_WhichComesLast()
    {
        string[] tasks = Section("Tasks");
        string[] names = [.. tasks.Select(line => line.Split('"')[1])];
        Assert.Equal(["analyser", "startup", "trayicon", "desktopicon", "updates"], names);
        Assert.All(tasks.Take(4), line => Assert.DoesNotContain("unchecked", line, StringComparison.Ordinal));
        Assert.Contains("unchecked", tasks[4], StringComparison.Ordinal);
    }

    [Fact]
    public void TheChordModelIsTheAnalysersAndNoOtherFileIs()
    {
        string[] files = Section("Files");
        string core = Assert.Single(files, line => line.Contains(@"{#SourceDir}\*", StringComparison.Ordinal));
        Assert.Contains(@"Excludes: ""models\traykey-chords*""", core, StringComparison.Ordinal);
        Assert.DoesNotContain("Tasks:", core, StringComparison.Ordinal);                              // the core is installed whatever is ticked
        string analyser = Assert.Single(files, line => line.Contains("Tasks: analyser", StringComparison.Ordinal));
        Assert.Contains(@"{#SourceDir}\models\traykey-chords*", analyser, StringComparison.Ordinal);
        // The one other optional file is the update checker's DLL (InstallerUpdateCheckerTests).
        Assert.All(files.Where(line => !line.Contains("traykey-chords*\"; DestDir", StringComparison.Ordinal)
                && !line.Contains("{#UpdatesDll}", StringComparison.Ordinal)),
            line => Assert.DoesNotContain("Tasks:", line, StringComparison.Ordinal));
    }

    [Fact]
    public void AnInstallWithoutTheAnalyserRemovesTheOpenWithEntriesAnEarlierOneLeft_ForEveryExtension()
    {
        string script = Script();
        Assert.Contains("WizardIsTaskSelected('analyser')", script, StringComparison.Ordinal);
        string removal = script[script.IndexOf("procedure RemoveOpenWithEntries", StringComparison.Ordinal)..];
        removal = removal[..removal.IndexOf("procedure CurStepChanged", StringComparison.Ordinal)];
        Assert.Contains(@"Software\Classes\TrayKey.AudioFile", removal, StringComparison.Ordinal);
        Assert.Contains(@"Software\Classes\Applications\TrayKey.exe", removal, StringComparison.Ordinal);
        Assert.All(
            AudioFileMonoSource.SupportedExtensions, extension => Assert.Contains($"'{extension}'", removal, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AnUpdateOfAnInstallMadeWithComponents_KeepsAnAnalyserThatWasLeftOut()
    {
        string script = Script();
        Assert.Contains("'Inno Setup: Selected Components'", script, StringComparison.Ordinal);
        Assert.Contains("WizardSelectTasks('!analyser')", script, StringComparison.Ordinal);
    }
}
