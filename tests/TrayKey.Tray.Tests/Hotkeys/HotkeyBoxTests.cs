// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The box a hotkey is pressed into: which keys it takes as its answer and which it leaves to the window.</summary>
public class HotkeyBoxTests
{
    [Fact]
    public void AHotkeyBox_LeavesTabAndEscToTheWindow_AndTakesEveryOtherKey()
    {
        Assert.False(HotkeyBox.Captures(Keys.Tab));
        Assert.False(HotkeyBox.Captures(Keys.Tab | Keys.Shift));
        Assert.False(HotkeyBox.Captures(Keys.Escape));      // Esc closes the window; it must not clear a hotkey on the way

        Assert.True(HotkeyBox.Captures(Keys.Back));         // Backspace and Delete are how a box is cleared
        Assert.True(HotkeyBox.Captures(Keys.Delete));
        Assert.True(HotkeyBox.Captures(Keys.K | Keys.Control | Keys.Alt));
        Assert.True(HotkeyBox.Captures(Keys.Escape | Keys.Control));
    }

    private static readonly Hotkey CtrlAltK = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.K);

    private static KeyEventArgs Down(Keys key, Keys modifiers = Keys.None) => new(key | modifiers);

    [Fact]
    public void AnEmptyBox_SaysNotSet_NotNone()
    {
        using var box = new HotkeyBox();

        Assert.Equal("Not set", box.Text);
        Assert.False(box.Recording);
    }

    [Fact]
    public void WhileTheBoxHasFocus_ItAsksForTheKeys_AndWhenFocusLeavesItShowsWhatItHolds()
    {
        using var box = new HotkeyBox { Value = CtrlAltK };
        var changes = new List<bool>();
        box.RecordingChanged += (_, _) => changes.Add(box.Recording);

        box.StartRecording();
        Assert.Equal("Press the keys now…", box.Text);      // not the shortcut it holds: the box is waiting for a new one

        box.StopRecording();
        Assert.Equal("Ctrl+Alt+K", box.Text);
        Assert.Equal([true, false], changes);

        using var empty = new HotkeyBox();
        empty.StartRecording();
        empty.StopRecording();
        Assert.Equal("Not set", empty.Text);
    }

    [Fact]
    public void WithOnlyTheModifiersHeld_TheBoxShowsThemAndThatAKeyIsToCome()
    {
        using var box = new HotkeyBox();
        box.StartRecording();

        box.Press(Down(Keys.ControlKey, Keys.Control | Keys.Alt));

        Assert.Equal("Ctrl+Alt+…", box.Text);

        box.Press(Down(Keys.ControlKey));       // let go of everything but the last key event
        Assert.Equal("Press the keys now…", box.Text);
    }

    [Fact]
    public void AUsableCombination_IsKept_AndShown_AndTheBoxKeepsListeningForAnother()
    {
        using var box = new HotkeyBox();
        int changed = 0;
        box.ValueChanged += (_, _) => changed++;
        box.StartRecording();

        box.Press(Down(Keys.K, Keys.Control | Keys.Alt));

        Assert.Equal(CtrlAltK, box.Value);
        Assert.Equal("Ctrl+Alt+K", box.Text);
        Assert.Equal(1, changed);
        Assert.True(box.Recording);

        box.Press(Down(Keys.J, Keys.Control | Keys.Alt));       // another press replaces it
        Assert.Equal("Ctrl+Alt+J", box.Text);
        Assert.Equal(2, changed);
    }

    [Theory]
    [InlineData(Keys.Back)]
    [InlineData(Keys.Delete)]
    public void BackspaceOrDelete_RemovesTheShortcut_AndTheBoxSaysNotSet(Keys key)
    {
        using var box = new HotkeyBox { Value = CtrlAltK };
        int changed = 0;
        box.ValueChanged += (_, _) => changed++;

        box.Press(Down(key));

        Assert.Null(box.Value);
        Assert.Equal("Not set", box.Text);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void ACombinationThatCannotBeUsed_IsRefusedWithAReason_AndTheBoxKeepsWhatItHad()
    {
        using var box = new HotkeyBox { Value = CtrlAltK };
        var reasons = new List<string>();
        box.Rejected += (_, reason) => reasons.Add(reason);
        box.StartRecording();

        box.Press(Down(Keys.J, Keys.Shift));       // Shift alone would take that letter from every other program

        Assert.Equal(CtrlAltK, box.Value);
        Assert.Equal("Ctrl+Alt+K", box.Text);
        Assert.Contains("Add Ctrl, Alt or the Windows key", Assert.Single(reasons));
    }
}
