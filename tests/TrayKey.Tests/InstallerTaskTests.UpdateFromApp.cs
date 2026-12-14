// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>An update the app starts: it runs setup with /UPDATEDBYAPP and quits, so setup waits for the app's mutex, starts the new version
/// once it is in, and starts the old copy again if the update did not finish. Without the switch (the wizard, a person's silent run, winget)
/// nothing of this runs. Read from the script as text; the switch itself is tried end to end only in Windows Sandbox, since the relaunch
/// would start the tray.</summary>
public partial class InstallerTaskTests
{
    private const string MutexCheck = "CheckForMutexes('{#AppMutexName}')";

    private static string[] RunEntries()
    {
        string script = Script();
        int start = script.IndexOf("\n[Run]\n", StringComparison.Ordinal) + "\n[Run]\n".Length;
        int end = script.IndexOf("\n[", start, StringComparison.Ordinal);
        return [.. script[start..end].Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != ';')];
    }

    /// <summary>The tray's <c>Program.cs</c>, which owns the mutex and the wait the script must agree with.</summary>
    private static string ProgramSource()
    {
        string root = Path.GetDirectoryName(Path.GetDirectoryName(ScriptPath()))!;
        return File.ReadAllText(Path.Combine(root, "src", "TrayKey.Tray", "Program.cs"));
    }

    [Fact]
    public void TheSwitchIsReadExactly_AndOnlyTheAppPassesIt()
    {
        string switchTest = Routine("function UpdatedByApp");
        Assert.Contains("for I := 1 to ParamCount do", switchTest, StringComparison.Ordinal);
        Assert.Contains("CompareText(ParamStr(I), '/UPDATEDBYAPP') = 0", switchTest, StringComparison.Ordinal);
    }

    [Fact]
    public void SetupWaitsForTheAppsOwnMutex_TheOneAppMutexNames()
    {
        string script = Script();
        Assert.Contains("#define AppMutexName \"Local\\TrayKey.SingleInstance\"", script, StringComparison.Ordinal);
        Assert.Contains("AppMutex={#AppMutexName}", script, StringComparison.Ordinal);

        string program = ProgramSource();
        Assert.Contains(@"SingleInstanceName = @""Local\TrayKey.SingleInstance""", program, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutTheSwitch_InitializeSetupLetsEveryRunThroughAsBefore()
    {
        string initialize = Routine("function InitializeSetup");
        int yes = initialize.IndexOf("Result := True;", StringComparison.Ordinal);
        int leave = initialize.IndexOf("if not UpdatedByApp then\n    Exit;", StringComparison.Ordinal);
        Assert.True(yes >= 0 && leave > yes, "InitializeSetup must say yes and leave at once when the app did not start it");
        Assert.True(leave < initialize.IndexOf(MutexCheck, StringComparison.Ordinal), "the wait must come after the switch is checked");
    }

    [Fact]
    public void WithTheSwitch_SetupWaitsInQuarterSecondsForAtMostTheAppsOwnRestartWait_ThenGivesUp()
    {
        string script = Script();
        Assert.Contains("UpdateWaitMs = 30000;", script, StringComparison.Ordinal);
        Assert.Contains("UpdateWaitStepMs = 250;", script, StringComparison.Ordinal);
        string program = ProgramSource();
        Assert.Contains("RestartWait = TimeSpan.FromSeconds(30)", program, StringComparison.Ordinal);

        string initialize = Routine("function InitializeSetup");
        Assert.Contains($"while {MutexCheck} and (Waited < UpdateWaitMs) do", initialize, StringComparison.Ordinal);
        Assert.Contains("Sleep(UpdateWaitStepMs);", initialize, StringComparison.Ordinal);
        Assert.Contains("Waited := Waited + UpdateWaitStepMs;", initialize, StringComparison.Ordinal);
        // Still held: Setup ends with nothing changed, and the old copy keeps running.
        Assert.Contains($"Result := not {MutexCheck};", initialize, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNewVersionStartsAfterAnUpdateTheAppStarted_AndOnlyThen()
    {
        string[] entries = RunEntries();
        Assert.Equal(2, entries.Length);

        string relaunch = Assert.Single(entries, entry => entry.Contains("Check: UpdatedByApp", StringComparison.Ordinal));
        Assert.Equal(@"Filename: ""{app}\{#AppExe}""; Flags: nowait; Check: UpdatedByApp", relaunch);

        // The wizard's own box is still the only other start, and a silent run that is not the app's skips it.
        string offered = Assert.Single(entries, entry => entry.Contains("postinstall", StringComparison.Ordinal));
        Assert.Contains("skipifsilent", offered, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUpdateThatDidNotFinish_StartsTheOldCopyAgain_OnlyIfItIsNotRunningAndStillThere()
    {
        string step = Routine("procedure CurStepChanged");
        Assert.Contains("if CurStep = ssPostInstall then\n    ReachedPostInstall := True;", step, StringComparison.Ordinal);

        string deinitialize = Routine("procedure DeinitializeSetup");
        Assert.Contains("if not UpdatedByApp or ReachedPostInstall then\n    Exit;", deinitialize, StringComparison.Ordinal);
        Assert.Contains($"if {MutexCheck} or not PreviousAppPath(Previous) then\n    Exit;", deinitialize, StringComparison.Ordinal);
        Assert.Contains("OldExe := AddBackslash(Previous) + '{#AppExe}';", deinitialize, StringComparison.Ordinal);
        Assert.Contains("if not FileExists(OldExe) then\n    Exit;", deinitialize, StringComparison.Ordinal);
        Assert.Contains("ExecAsOriginalUser(OldExe, '', Previous, SW_SHOWNORMAL, ewNoWait, ResultCode);", deinitialize, StringComparison.Ordinal);
        Assert.Equal(1, deinitialize.Split("ExecAsOriginalUser(").Length - 1);
    }

    [Fact]
    public void TheRestartManagerStaysOut_SinceTheAppHasQuitAndTheRunEntryRestartsIt()
    {
        string script = Script();
        Assert.Contains("CloseApplications=yes", script, StringComparison.Ordinal);
        Assert.Contains("RestartApplications=no", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheUpdateCheckersBoxSaysItCanAlsoInstallAnUpdateWhenAsked()
    {
        string[] lines = Script().Split('\n');
        string english = Assert.Single(lines, line => line.StartsWith("english.TaskUpdates=", StringComparison.Ordinal));
        string spanish = Assert.Single(lines, line => line.StartsWith("spanish.TaskUpdates=", StringComparison.Ordinal));
        Assert.EndsWith(", and installs one when you ask", english, StringComparison.Ordinal);
        Assert.EndsWith(" e instala una cuando se lo pides", spanish, StringComparison.Ordinal);
    }
}
