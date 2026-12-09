// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>What the line under the two hotkey boxes says at each moment: the words, and that a refusal is red.</summary>
[Collection(WindowsCollection.Name)]
public class SettingsHotkeyLineTests
{
    private static readonly Hotkey CtrlAltK = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.K);

    private static KeyEventArgs Down(Keys key, Keys modifiers = Keys.None) => new(key | modifiers);

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private sealed class Window(Func<HotkeyAction, Hotkey?, string?>? tryHotkey = null, string? openingProblem = null) : IDisposable
    {
        public SettingsWindow Form { get; } = new(new TraySettings(), startWithWindows: false, tryHotkey ?? ((_, _) => null), openingProblem);

        public HotkeyBox Panel => Box("Hotkey: Show or hide the panel");

        public HotkeyBox Copy => Box("Hotkey: Copy key and BPM");

        private HotkeyBox Box(string name) => Descendants(Form).OfType<HotkeyBox>().Single(box => box.AccessibleName == name);

        /// <summary>The line under the boxes: the one label that is an alert.</summary>
        public Label Line => Descendants(Form).OfType<Label>().Single(label => label.AccessibleRole == AccessibleRole.Alert);

        public void Dispose() => Form.Dispose();
    }

    [Fact]
    public void AtRest_TheLineSaysHowToStart()
    {
        using var window = new Window();

        Assert.Equal("Click a box, then press the shortcut you want to use.", window.Line.Text);
    }

    [Fact]
    public void WhileABoxWaits_TheLineSaysWhatToPress_AndWhenFocusLeavesItGoesBack()
    {
        using var window = new Window();
        Color rest = window.Line.ForeColor;

        window.Panel.StartRecording();

        Assert.StartsWith("Press your shortcut now: Ctrl, Alt or the Windows key with a letter, a digit or a function key, such as Win+Shift+K.",
            window.Line.Text);
        Assert.EndsWith("Backspace removes it.", window.Line.Text);
        Assert.NotEqual(rest, window.Line.ForeColor);           // it is an instruction, not a muted hint

        window.Panel.StopRecording();

        Assert.Equal("Click a box, then press the shortcut you want to use.", window.Line.Text);
        Assert.Equal(rest, window.Line.ForeColor);
    }

    [Fact]
    public void AnAcceptedShortcut_IsConfirmedWithItsNameAndWhatItDoes()
    {
        using var window = new Window();

        window.Panel.Press(Down(Keys.K, Keys.Control | Keys.Alt));
        Assert.Equal("Saved. Ctrl+Alt+K now shows or hides the panel from any app.", window.Line.Text);

        window.Copy.Press(Down(Keys.C, Keys.Control | Keys.Alt));
        Assert.Equal("Saved. Ctrl+Alt+C now copies the key and BPM from any app.", window.Line.Text);
    }

    [Fact]
    public void ARemovedShortcut_SaysWhatThereIsNoShortcutForNow()
    {
        using var window = new Window();
        window.Panel.Value = CtrlAltK;

        window.Panel.Press(Down(Keys.Back));
        Assert.Equal("Removed. There is no shortcut to show or hide the panel now.", window.Line.Text);

        window.Copy.Press(Down(Keys.Delete));
        Assert.Equal("Removed. There is no shortcut to copy the key and BPM now.", window.Line.Text);
    }

    [Fact]
    public void AShortcutWindowsRefuses_IsRedWithTheReason_AndItSurvivesLosingFocusUntilTheNextAction()
    {
        using var window = new Window((_, hotkey) => hotkey is null ? null : $"{hotkey} is already used by another program.");
        window.Panel.StartRecording();
        Color instruction = window.Line.ForeColor;

        window.Panel.Press(Down(Keys.K, Keys.Control | Keys.Alt));

        Assert.Equal("Ctrl+Alt+K is already used by another program.", window.Line.Text);
        Assert.Equal(TraySettings.DefaultPanelHotkey, window.Panel.Value);      // the box goes back to what it had: the default
        Assert.Equal("Win+Shift+K", window.Panel.Text);
        Assert.True(window.Line.ForeColor.R > window.Line.ForeColor.G + 50, "a refusal is red");
        Assert.NotEqual(instruction, window.Line.ForeColor);

        window.Panel.StopRecording();
        Assert.Equal("Ctrl+Alt+K is already used by another program.", window.Line.Text);      // it stays

        window.Copy.StartRecording();                                                       // the next action replaces it
        Assert.StartsWith("Press your shortcut now", window.Line.Text);
    }

    [Fact]
    public void ACombinationTheBoxRefuses_IsRedWithItsReason()
    {
        using var window = new Window();
        window.Panel.StartRecording();

        window.Panel.Press(Down(Keys.J, Keys.Shift));

        Assert.Contains("Add Ctrl, Alt or the Windows key", window.Line.Text);
        Assert.True(window.Line.ForeColor.R > window.Line.ForeColor.G + 50, "a refusal is red");
    }

    [Fact]
    public void AProblemWithThePanelsDefaultHotkey_IsOnTheLineAsTheWindowOpens_AndRed()
    {
        const string Why = "Win+Shift+K is already used by another program. Choose another shortcut.";
        using var window = new Window(openingProblem: Why);

        Assert.Equal(Why, window.Line.Text);
        Assert.True(window.Line.ForeColor.R > window.Line.ForeColor.G + 50, "a refusal is red");
        Assert.Equal(TraySettings.DefaultPanelHotkey, window.Panel.Value);      // the setting stays: it is Windows that would not give it
    }

    [Fact]
    public void ThatProblem_GivesWayToWhatThePersonDoesNext()
    {
        using var window = new Window(openingProblem: "Win+Shift+K is already used by another program. Choose another shortcut.");

        window.Panel.StartRecording();

        Assert.StartsWith("Press your shortcut now", window.Line.Text);
    }

    [Fact]
    public void WithNoProblemAtStart_TheLineSaysHowToBegin()
    {
        using var window = new Window(openingProblem: null);

        Assert.Equal(SettingsHotkeyText.Rest, window.Line.Text);
    }

    [Fact]
    public void TheBoxes_AreDescribedWithWhatToPress()
    {
        using var window = new Window();

        Assert.All(new[] { window.Panel, window.Copy }, box => Assert.StartsWith("Press your shortcut now", box.AccessibleDescription));
    }
}
