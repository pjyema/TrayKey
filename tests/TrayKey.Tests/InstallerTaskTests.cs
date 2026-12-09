// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tests;

/// <summary>What the installer does about its tick boxes, read from the script as text. Inno Setup never undoes a task, so an update that leaves
/// <i>Start when I sign in</i> or the desktop shortcut unticked has to remove them itself, and only when they are this copy's: the app's own switch
/// writes the same Run entry, and another copy keeps its own.</summary>
public partial class InstallerTaskTests
{
    private static string ScriptPath()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder!.FullName, "installer", "TrayKey.iss");
    }

    private static string Script() => File.ReadAllText(ScriptPath()).ReplaceLineEndings("\n");

    /// <summary>The body of one routine of the [Code] section, from its header to the next routine's.</summary>
    private static string Routine(string header)
    {
        string script = Script();
        int start = script.IndexOf(header, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{header} is missing from the script");
        Match next = NextRoutine().Match(script, start + header.Length);
        return script[start..(next.Success ? next.Index : script.Length)];
    }

    [GeneratedRegex(@"^(procedure|function) ", RegexOptions.Multiline)]
    private static partial Regex NextRoutine();

    [Fact]
    public void AnUntickedStartupBoxRemovesTheRunEntryAfterTheInstall_ButOnlyWhenItIsThisCopys()
    {
        string step = Routine("procedure CurStepChanged");
        Assert.Contains("CurStep = ssPostInstall", step, StringComparison.Ordinal);
        Assert.Matches(@"not WizardIsTaskSelected\('startup'\) and RunEntryIsOurs", step);
        Assert.Contains("RegDeleteValue(HKCU, RunKey,", step, StringComparison.Ordinal);
        Assert.Contains("RegDeleteValue(HKCU, ApprovedKey,", step, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTestForThisCopysRunEntryIsOneFunction_SharedWithTheUninstall()
    {
        string ours = Routine("function RunEntryIsOurs");
        Assert.Contains("RegQueryStringValue(HKCU, RunKey,", ours, StringComparison.Ordinal);
        Assert.Contains(@"ExpandConstant('{app}\{#AppExe}')", ours, StringComparison.Ordinal);
        Assert.Contains("RunEntryIsOurs", Routine("procedure CurUninstallStepChanged"), StringComparison.Ordinal);

        // Nowhere else is a Run value deleted without that test in front of it.
        string script = Script();
        string[] deletions = [.. script.Split('\n').Where(line => line.Contains("RegDeleteValue(HKCU, RunKey", StringComparison.Ordinal))];
        Assert.Equal(2, deletions.Length);
    }

    [Fact]
    public void AnUntickedDesktopBoxRemovesTheShortcutAfterTheInstall_ButOnlyWhenItLinksToThisCopy()
    {
        string step = Routine("procedure CurStepChanged");
        Assert.Matches(@"not WizardIsTaskSelected\('desktopicon'\) and DesktopLinkIsOurs", step);
        Assert.Contains(@"DeleteFile(ExpandConstant('{autodesktop}\{#AppName}.lnk'))", step, StringComparison.Ordinal);

        string ours = Routine("function DesktopLinkIsOurs");
        Assert.Contains("CreateOleObject('WScript.Shell')", ours, StringComparison.Ordinal);
        Assert.Contains("TargetPath", ours, StringComparison.Ordinal);
        Assert.Contains(@"ExpandConstant('{app}\{#AppExe}')", ours, StringComparison.Ordinal);
    }

    [Fact]
    public void ASilentRunThatNamesNoTasksRemovesNothing()
    {
        // A winget upgrade is silent and names no tasks: the boxes it would leave unticked are nobody's choice.
        string step = Routine("procedure CurStepChanged");
        Assert.Contains("(not WizardSilent or CommandLineNamesTasks)", step, StringComparison.Ordinal);
        string named = Routine("function CommandLineNamesTasks");
        Assert.Contains("'/TASKS='", named, StringComparison.Ordinal);
        Assert.Contains("'/MERGETASKS='", named, StringComparison.Ordinal);

        // The two boxes are ticked by default, so a silent update takes them from the earlier install instead of re-creating them.
        string prepare = Routine("function PrepareToInstall");
        Assert.Contains("WizardSilent and not CommandLineNamesTasks and IsUpgrade", prepare, StringComparison.Ordinal);
        Assert.Contains("WizardSelectTasks('!startup')", prepare, StringComparison.Ordinal);
        Assert.Contains("WizardSelectTasks('!desktopicon')", prepare, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTasksPageOpensShowingWhatIsSet_OnceAndNeverAgainstTheCommandLine()
    {
        string page = Routine("procedure CurPageChanged");
        Assert.Contains("wpSelectTasks", page, StringComparison.Ordinal);
        Assert.Contains("not TasksPageShown", page, StringComparison.Ordinal);
        Assert.Contains("TasksPageShown := True", page, StringComparison.Ordinal);
        Assert.Contains("not WizardSilent and not CommandLineNamesTasks", page, StringComparison.Ordinal);
        Assert.Contains("RunEntryIsOurs", page, StringComparison.Ordinal);
        Assert.Contains("DesktopLinkIsOurs", page, StringComparison.Ordinal);
        Assert.Contains("if IsUpgrade then", page, StringComparison.Ordinal);                // a first install keeps the ticked defaults
        Assert.Contains("WizardSelectTasks('startup')", page, StringComparison.Ordinal);
        Assert.Contains("WizardSelectTasks('!desktopicon')", page, StringComparison.Ordinal);
    }

    [Fact]
    public void ASwitchOffInTaskManagerIsNotTurnedBackOnByTheBox()
    {
        // Ticking the box would clear the switch ([Registry] deletes the StartupApproved value for the startup task).
        Assert.Contains("RunEntryIsOurs and not RunEntryIsSwitchedOff", Routine("procedure CurPageChanged"), StringComparison.Ordinal);
        Assert.Contains("mod 2) = 1", Routine("function RunEntryIsSwitchedOff"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheFileVersionIsTheNumericPartOfTheVersion_SoAPrereleaseCompiles()
    {
        string script = Script();
        Assert.DoesNotContain("VersionInfoVersion={#AppVersion}", script, StringComparison.Ordinal);
        Assert.Contains("VersionInfoVersion={#NumericVersion}", script, StringComparison.Ordinal);
        Assert.Contains(@"Copy(AppVersion, 1, DashAt - 1)", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheInstallerStillWritesOnlyUnderHkcu_IncludingWhatTheCodeDeletes()
    {
        string code = Script()[Script().IndexOf("[Code]", StringComparison.Ordinal)..];
        Assert.DoesNotContain("HKLM", code, StringComparison.Ordinal);
        Assert.DoesNotContain("HKEY_LOCAL_MACHINE", code, StringComparison.Ordinal);
        Assert.DoesNotContain("HKCR", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheUninstallAsksAboutTheSettingsOnlyAfterTheFilesAreGone_AndNeverInASilentOne()
    {
        string step = Routine("procedure CurUninstallStepChanged");
        int silent = step.IndexOf("(CurUninstallStep = usPostUninstall) and not UninstallSilent", StringComparison.Ordinal);
        Assert.True(silent >= 0, "the question must be guarded by usPostUninstall and not UninstallSilent");
        Assert.True(step.IndexOf("TaskDialogMsgBox", StringComparison.Ordinal) > silent);
        Assert.True(step.IndexOf("DelTree", StringComparison.Ordinal) > silent);
        Assert.Equal(1, step.Split("TaskDialogMsgBox").Length - 1);
    }

    [Fact]
    public void KeepIsTheFirstButton_SoTheDefault_AndOnlyDeleteDeletes()
    {
        string step = Routine("procedure CurUninstallStepChanged");
        Assert.Contains("[CustomMessage('KeepSettingsKeep'), CustomMessage('KeepSettingsDelete')]", step, StringComparison.Ordinal);
        Assert.Matches(@"mbConfirmation, MB_YESNO, Buttons, 0\) = IDNO", step);
    }

    [Fact]
    public void WhatIsDeletedIsExactlyTheSettingsFolder_AndNothingElse()
    {
        string step = Routine("procedure CurUninstallStepChanged");
        Assert.Contains(@"ExpandConstant('{localappdata}\{#AppName}')", step, StringComparison.Ordinal);
        Assert.Equal(1, step.Split("DelTree(").Length - 1);
        Assert.Contains("DelTree(Settings, True, True, True)", step, StringComparison.Ordinal);
        Assert.Contains("CompareText(ExtractFileName(RemoveBackslash(Settings)), '{#AppName}') = 0", step, StringComparison.Ordinal);
    }
}
