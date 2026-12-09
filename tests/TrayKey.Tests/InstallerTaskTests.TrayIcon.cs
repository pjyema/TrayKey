// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The box that keeps the tray icon by the clock. Windows' choice is Explorer's own value, one entry per program path, so setup writes
/// only IsPromoted on this copy's entries, leaves the app a request when there is no entry yet, and never creates or deletes an entry of
/// Explorer's.</summary>
public partial class InstallerTaskTests
{
    [Fact]
    public void TheIconBox_IsOfferedOnWindows11Only_AndTicked()
    {
        string task = Script().Split('\n').Single(line => line.StartsWith("Name: \"trayicon\"", StringComparison.Ordinal));
        Assert.Contains("MinVersion: 10.0.22000", task, StringComparison.Ordinal);
        Assert.DoesNotContain("unchecked", task, StringComparison.Ordinal);
        Assert.Contains("Build >= 22000", Routine("function IsWindows11"), StringComparison.Ordinal);
    }

    [Fact]
    public void ThisCopysEntriesAreFoundByThePath_NeverByExplorersName()
    {
        string entries = Routine("function OurIconEntries");
        Assert.Contains("RegGetSubkeyNames(HKCU, IconKey, Names)", entries, StringComparison.Ordinal);
        Assert.Contains("'ExecutablePath'", entries, StringComparison.Ordinal);
        Assert.Contains(@"ExpandConstant('{app}\{#AppExe}')", entries, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyIsPromotedIsWritten_AndHiddenOnlyWhereItWasShown()
    {
        string set = Routine("procedure SetOurIconShown");
        Assert.Contains("RegWriteDWordValue(HKCU, Entries[I], 'IsPromoted', 1)", set, StringComparison.Ordinal);
        Assert.Matches(
            @"RegQueryDWordValue\(HKCU, Entries\[I\], 'IsPromoted', Promoted\) and \(Promoted = 1\) then\s+"
            + @"RegWriteDWordValue\(HKCU, Entries\[I\], 'IsPromoted', 0\)",
            set);

        // Explorer's entries are Windows': nothing in the script removes one or a value from one.
        string code = Script()[Script().IndexOf("[Code]", StringComparison.Ordinal)..];
        Assert.DoesNotContain("RegDeleteKeyIncludingSubkeys(HKCU, IconKey", code, StringComparison.Ordinal);
        Assert.DoesNotContain("RegDeleteValue(HKCU, Entries", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ATickedBox_SetsTheEntryAndLeavesTheAppARequestNamingThisCopy()
    {
        string ask = Routine("procedure AskForTheIconByTheClock");
        Assert.Contains("SetOurIconShown(True)", ask, StringComparison.Ordinal);
        Assert.Contains("SaveStringsToUTF8File(ExpandConstant(IconRequest)", ask, StringComparison.Ordinal);
        Assert.Contains(@"ExpandConstant('{app}\{#AppExe}')", ask, StringComparison.Ordinal);
        Assert.Contains(@"IconRequest = '{localappdata}\{#AppName}\show-tray-icon.request'", Script(), StringComparison.Ordinal);
    }

    [Fact]
    public void ASilentUpdateThatNamesNoTasks_LeavesTheIconWhereThePersonPutIt()
    {
        string step = Routine("procedure CurStepChanged");
        Assert.Contains("InstallIsUpgrade := IsUpgrade", step, StringComparison.Ordinal);
        Assert.Contains("(not WizardSilent or CommandLineNamesTasks or not InstallIsUpgrade)", step, StringComparison.Ordinal);

        // The unticked box is undone only inside the block a silent run that names no tasks never enters.
        int block = step.IndexOf("(not WizardSilent or CommandLineNamesTasks)", StringComparison.Ordinal);
        int undo = step.IndexOf("SetOurIconShown(False)", StringComparison.Ordinal);
        Assert.InRange(block, 0, undo);
    }

    [Fact]
    public void TheTasksPageShowsWhereTheIconIs_WhenWindowsKnowsIt()
    {
        string page = Routine("procedure CurPageChanged");
        Assert.Contains("GetArrayLength(OurIconEntries) > 0", page, StringComparison.Ordinal);
        Assert.Contains("WizardSelectTasks('!trayicon')", page, StringComparison.Ordinal);
        Assert.Contains("CustomMessage('FinishedTrayIcon')", page, StringComparison.Ordinal);
    }

    [Fact]
    public void TheUninstall_DeletesAnUnmetRequest_AndLeavesExplorersEntry()
    {
        string step = Routine("procedure CurUninstallStepChanged");
        Assert.Contains("DeleteFile(ExpandConstant(IconRequest))", step, StringComparison.Ordinal);
        Assert.DoesNotContain("IconKey", step, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRequestFileHasTheNameTheAppLooksFor()
    {
        string promotion = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(ScriptPath()))!,
            "src", "TrayKey.Tray", "App", "TrayIconPromotion.cs"));
        Assert.Contains("RequestFileName = \"show-tray-icon.request\"", promotion, StringComparison.Ordinal);
    }
}
