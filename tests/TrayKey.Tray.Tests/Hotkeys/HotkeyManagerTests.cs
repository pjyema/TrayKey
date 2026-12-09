// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The hotkey registration, against Windows itself. The combination used is one no person would bind (Win+Ctrl+Alt+Shift
/// with F23), and every test releases what it registers. If this session cannot register hotkeys at all (no desktop, as
/// on some build agents), the tests skip rather than fail: that is the machine, not the code.
/// </summary>
public sealed partial class HotkeyManagerTests
{
    private const uint AllFour = 1 | 2 | 4 | 8;   // Alt, Ctrl, Shift, Win: MOD_* values, since the enum is internal

    private static Hotkey Improbable => new((HotkeyModifiers)AllFour, Keys.F23);

    private static Hotkey AlsoImprobable => new((HotkeyModifiers)AllFour, Keys.F22);

    /// <summary>Skips when this session cannot register a hotkey at all.</summary>
    private static void SkipUnlessHotkeysWork(HotkeyManager manager)
    {
        string? outcome = manager.Set(HotkeyAction.TogglePanel, Improbable);
        if (outcome is not null && !outcome.Contains("already used", StringComparison.Ordinal))
        {
            Assert.Skip("this session cannot register global hotkeys: " + outcome);
        }

        manager.Set(HotkeyAction.TogglePanel, null);
    }

    [Fact]
    public void ACombinationThatIsFree_IsRegistered_AndFoundAgain()
    {
        using var manager = new HotkeyManager();
        SkipUnlessHotkeysWork(manager);

        Assert.Null(manager.Set(HotkeyAction.TogglePanel, Improbable));

        Assert.Equal(Improbable, manager.Of(HotkeyAction.TogglePanel));
    }

    [Fact]
    public void ACombinationAnotherProgramHolds_IsRefusedWithAReason_AndTheOldBindingStays()
    {
        using var holder = new HotkeyManager();
        using var manager = new HotkeyManager();
        SkipUnlessHotkeysWork(holder);
        Assert.Null(holder.Set(HotkeyAction.TogglePanel, Improbable));       // stands in for the other program
        Assert.Null(manager.Set(HotkeyAction.CopyKeyAndBpm, AlsoImprobable));

        string? reason = manager.Set(HotkeyAction.CopyKeyAndBpm, Improbable);

        Assert.NotNull(reason);
        Assert.Contains("already used by another program", reason);
        Assert.Contains(Improbable.ToString(), reason);
        Assert.Equal(AlsoImprobable, manager.Of(HotkeyAction.CopyKeyAndBpm));   // still what it was
    }

    [Fact]
    public void ARefusedChange_LeavesTheOldCombinationHeldWithWindows_NotJustInTheList()
    {
        using var holder = new HotkeyManager();
        using var manager = new HotkeyManager();
        using var bystander = new HotkeyManager();
        SkipUnlessHotkeysWork(holder);
        Assert.Null(holder.Set(HotkeyAction.TogglePanel, Improbable));       // stands in for the other program
        Assert.Null(manager.Set(HotkeyAction.CopyKeyAndBpm, AlsoImprobable));

        Assert.NotNull(manager.Set(HotkeyAction.CopyKeyAndBpm, Improbable));

        // If the old binding had been let go on the way, the bystander could take it now.
        string? taken = bystander.Set(HotkeyAction.CopyKeyAndBpm, AlsoImprobable);
        Assert.NotNull(taken);
        Assert.Contains("already used by another program", taken);
    }

    [Fact]
    public void AChange_LetsGoOfTheOldCombination_ForAnotherProgram()
    {
        using var manager = new HotkeyManager();
        using var bystander = new HotkeyManager();
        SkipUnlessHotkeysWork(manager);
        Assert.Null(manager.Set(HotkeyAction.TogglePanel, Improbable));

        Assert.Null(manager.Set(HotkeyAction.TogglePanel, AlsoImprobable));

        Assert.Null(bystander.Set(HotkeyAction.CopyKeyAndBpm, Improbable));   // free once the change was made
    }

    [Fact]
    public void ClearingAHotkey_FreesItForAnotherProgram()
    {
        using var first = new HotkeyManager();
        using var second = new HotkeyManager();
        SkipUnlessHotkeysWork(first);
        Assert.Null(first.Set(HotkeyAction.TogglePanel, Improbable));

        Assert.Null(first.Set(HotkeyAction.TogglePanel, null));

        Assert.Null(first.Of(HotkeyAction.TogglePanel));
        Assert.Null(second.Set(HotkeyAction.TogglePanel, Improbable));       // free again
    }

    [Fact]
    public void DisposingTheManager_FreesEveryCombination()
    {
        var first = new HotkeyManager();
        using var second = new HotkeyManager();
        SkipUnlessHotkeysWork(first);
        Assert.Null(first.Set(HotkeyAction.TogglePanel, Improbable));

        first.Dispose();

        Assert.Null(second.Set(HotkeyAction.TogglePanel, Improbable));
    }

    [Fact]
    public void ChangingACombination_DoesNotClashWithItself()
    {
        using var manager = new HotkeyManager();
        SkipUnlessHotkeysWork(manager);
        Assert.Null(manager.Set(HotkeyAction.TogglePanel, Improbable));

        Assert.Null(manager.Set(HotkeyAction.TogglePanel, AlsoImprobable));
        Assert.Null(manager.Set(HotkeyAction.TogglePanel, Improbable));       // and back, its own old one being free

        Assert.Equal(Improbable, manager.Of(HotkeyAction.TogglePanel));
    }

    [Fact]
    public void ACombinationThatCannotBeUsed_IsRefusedBeforeWindowsIsAsked()
    {
        using var manager = new HotkeyManager();
        var shiftOnly = new Hotkey(HotkeyModifiers.Shift, Keys.K);

        string? reason = manager.Set(HotkeyAction.TogglePanel, shiftOnly);

        Assert.NotNull(reason);
        Assert.Contains("get in the way of typing", reason);
        Assert.Null(manager.Of(HotkeyAction.TogglePanel));
    }

    [Fact]
    public void ARefusal_IsSaidInThePersonsLanguageAndLoggedInEnglish()
    {
        using var manager = new HotkeyManager();
        var shiftOnly = new Hotkey(HotkeyModifiers.Shift, Keys.K);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            string? reason = manager.Set(HotkeyAction.TogglePanel, shiftOnly);

            Assert.Equal("Mayús+K estorbaría al escribir: úsalo con Ctrl, Alt o la tecla Windows.", reason);
            Assert.Equal("Shift+K would get in the way of typing: use Ctrl, Alt or the Windows key with it.", manager.LastProblemInEnglish);
        }

        Assert.Null(manager.Set(HotkeyAction.TogglePanel, null));
        Assert.Null(manager.LastProblemInEnglish);
    }

    [Fact]
    public void APress_IsReportedWithItsAction()
    {
        using var manager = new HotkeyManager();
        var pressed = new List<HotkeyAction>();
        manager.Pressed += (_, action) => pressed.Add(action);

        SendMessage(manager.Handle, 0x0312, (IntPtr)(int)HotkeyAction.CopyKeyAndBpm, IntPtr.Zero);
        SendMessage(manager.Handle, 0x0312, (IntPtr)(int)HotkeyAction.TogglePanel, IntPtr.Zero);

        Assert.Equal([HotkeyAction.CopyKeyAndBpm, HotkeyAction.TogglePanel], pressed);
    }

    [Fact]
    public void APressUnderTheActionsOtherId_IsReportedWithTheSameAction()
    {
        using var manager = new HotkeyManager();
        var pressed = new List<HotkeyAction>();
        manager.Pressed += (_, action) => pressed.Add(action);

        // After a change the action holds its second id; Windows reports that id, and it is still the same action.
        SendMessage(manager.Handle, 0x0312, (IntPtr)(0x100 | (int)HotkeyAction.CopyKeyAndBpm), IntPtr.Zero);

        Assert.Equal([HotkeyAction.CopyKeyAndBpm], pressed);
    }

    [Fact]
    public void APressOfSomethingItNeverRegistered_IsIgnored()
    {
        using var manager = new HotkeyManager();
        var pressed = new List<HotkeyAction>();
        manager.Pressed += (_, action) => pressed.Add(action);

        SendMessage(manager.Handle, 0x0312, (IntPtr)99, IntPtr.Zero);

        Assert.Empty(pressed);
    }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
