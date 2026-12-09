// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// What a person using Narrator or the keyboard alone depends on, checked on the real forms (built, not shown: no window
/// handle is created, so these run with no desktop). Whether Narrator reads it well is a manual spot-check; this is the
/// part a machine can check.
/// </summary>
[Collection(WindowsCollection.Name)]
public class AccessibilityTests
{
    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>What a screen reader says for a control: its accessible name, or failing that its text.</summary>
    private static string Spoken(Control control) => !string.IsNullOrWhiteSpace(control.AccessibleName) ? control.AccessibleName : control.Text;

    [Fact]
    public void EveryControlOfThePanelThatTakesFocus_HasANameToSpeak()
    {
        using var panel = new InfoPanel();

        Control[] focusable = [.. Descendants(panel).Where(control => control.TabStop)];

        Assert.NotEmpty(focusable);     // the pin, the microphone, the gear and the track list at least
        Assert.All(focusable, control => Assert.False(string.IsNullOrWhiteSpace(Spoken(control)), $"{control.GetType().Name} has no name"));
    }

    [Fact]
    public void ThePanelItself_IsNamed_AndIsADialog()
    {
        using var panel = new InfoPanel();

        Assert.Equal("TrayKey", panel.AccessibleName);
        Assert.Equal(AccessibleRole.Dialog, panel.AccessibleRole);
    }

    [Fact]
    public void ThePanelsPictures_AreDescribedInWords()
    {
        using var panel = new InfoPanel();
        var reading = new ListeningReading(
            ListeningState.Listening,
            new KeyEstimate(KeyNotation.Parse("A minor"), 0.9, 0.95, true, 15),
            null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero);
        Assert.True(PitchProfile.TryCreate([0.5, 0, 0.5, 0, 0.9, 0.4, 0, 0.5, 0.2, 1, 0, 0.4], out PitchProfile? profile));

        panel.ShowState(new PanelState { Reading = reading, Pitch = profile, Notation = KeyNotationStyle.Camelot });
        panel.LayOutPending();      // hidden, it only lays a state out when it opens

        // The badge, the mixing keys and the notes are drawn, not text; each says what it shows.
        string[] names = [.. Descendants(panel).Select(control => control.AccessibleName).OfType<string>().Where(name => name.Length > 0)];
        Assert.Contains("Key code 8A", names);
        Assert.Contains("Mixes with 9A  7A  8B", names);
        Assert.Contains("Notes heard", names);
        string? description = Descendants(panel).First(control => control.AccessibleName == "Notes heard").AccessibleDescription;
        Assert.StartsWith("Notes heard: A, E", description);
    }

    [Fact]
    public void ThePanelsPictures_SpeakMusicalNamesByDefault()
    {
        using var panel = new InfoPanel();
        var reading = new ListeningReading(
            ListeningState.Listening,
            new KeyEstimate(KeyNotation.Parse("B♭ minor"), 0.9, 0.95, true, 15),
            null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero);

        panel.ShowState(new PanelState { Reading = reading });
        panel.LayOutPending();

        string[] names = [.. Descendants(panel).Select(control => control.AccessibleName).OfType<string>().Where(name => name.Length > 0)];
        Assert.Contains("Key code B♭m", names);
        Assert.Contains("Mixes with Fm  E♭m  D♭", names);
    }

    [Fact]
    public void EveryControlOfTheSettingsWindow_ThatTakesFocus_HasANameToSpeak()
    {
        using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);

        Control[] focusable = [.. Descendants(window).Where(control => control.TabStop)];

        Assert.NotEmpty(focusable);
        Assert.All(focusable, control => Assert.False(string.IsNullOrWhiteSpace(Spoken(control)), $"{control.GetType().Name} has no name"));
    }

    [Fact]
    public void EveryControlOfTheWelcome_ThatTakesFocus_HasANameToSpeak_OnEveryPage()
    {
        using var window = new WelcomeWindow(new WelcomeFacts(KeyModelPresent: false, PanelHotkey: null, CopyHotkey: null), new TraySettings(),
            startWithWindows: false);

        Control[] focusable = [.. Descendants(window).Where(control => control.TabStop)];

        Assert.NotEmpty(focusable);     // the back arrow, the two buttons, the choices and the links at least
        Assert.All(focusable, control => Assert.False(string.IsNullOrWhiteSpace(Spoken(control)), $"{control.GetType().Name} has no name"));
    }

    [Fact]
    public void TheSettingsHotkeyBoxes_AreNamedForWhatTheyControl_AndSayHowToUseThem()
    {
        using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);

        HotkeyBox[] boxes = [.. Descendants(window).OfType<HotkeyBox>()];

        Assert.Equal(2, boxes.Length);
        Assert.Contains(boxes, box => box.AccessibleName == "Hotkey: Show or hide the panel");
        Assert.Contains(boxes, box => box.AccessibleName == "Hotkey: Copy key and BPM");
        Assert.All(boxes, box => Assert.Contains("Press your shortcut now", box.AccessibleDescription));
    }

    [Fact]
    public void TheSettingsWindow_ClosesOnClose_AndSoOnEscAndEnter()
    {
        using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);

        // Esc and Enter reach the Close button through Form.ProcessDialogKey, which presses it.
        var close = Assert.IsType<FluentButton>(window.CancelButton);
        Assert.Same(close, window.AcceptButton);
        Assert.Equal("Close", close.Text);

        // Shown the way the tray shows it (modeless: Show, not ShowDialog), but invisible and off screen. A button's
        // DialogResult closes only a form shown with ShowDialog, so a Close that relies on it does nothing here, which a test
        // that only looked at CancelButton would not notice. PerformClick needs a shown form.
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(-32000, -32000);
        window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.Show();
        Assert.False(window.IsDisposed);

        close.PerformClick();

        // The tray disposes the window on FormClosed; a modeless form disposes itself when it closes, which is what
        // a person sees as "it went away".
        Assert.True(window.IsDisposed);
    }

    [Fact]
    public void TheSettingsWindow_ShowsWhatIsSet_WithoutAnnouncingItAsAChange()
    {
        var changes = new List<string>();
        var settings = new TraySettings
        {
            Notation = KeyNotationStyle.Musical,
            BpmRange = BpmRange.From80To160,
            ShowCertainty = false,
            ShowNotes = false,
            ShowPanelOnStart = true,
            PanelHotkey = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.K),
        };

        using var window = new SettingsWindow(settings, startWithWindows: true, (_, _) => null);
        window.Changed += (_, change) => changes.Add(change(new TraySettings()).ToString()!);
        window.StartWithWindowsChanged += (_, on) => changes.Add("startup " + on);

        Control[] all = [.. Descendants(window)];
        Assert.Equal("Ctrl+Alt+K", all.OfType<HotkeyBox>().First(box => box.AccessibleName!.Contains("panel", StringComparison.Ordinal)).Text);
        Assert.True(all.OfType<ToggleSwitch>().First(box => box.AccessibleName == "Start with Windows").Checked);
        Assert.False(all.OfType<ToggleSwitch>().First(box => box.AccessibleName == "Show how sure the key is").Checked);
        Assert.Empty(changes);
    }

    [Fact]
    public void TheMotionCheckBox_SaysWhatItAnimates_IsOnByDefault_AndChangesOnlyItsOwnSetting()
    {
        Func<TraySettings, TraySettings>? change = null;
        using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);
        window.Changed += (_, c) => change = c;
        ToggleSwitch box = Descendants(window).OfType<ToggleSwitch>().Single(check => check.AccessibleName == "Animate the key and the notes");

        Assert.True(box.Checked, "motion is on for everyone");
        Assert.True(box.TabStop);
        Assert.False(string.IsNullOrWhiteSpace(Spoken(box)));

        box.Checked = false;

        Assert.NotNull(change);
        TraySettings result = change(new TraySettings { ShowNotes = false, PanelPinned = true });
        Assert.False(result.AnimatePanel);
        Assert.False(result.ShowNotes);
        Assert.True(result.PanelPinned);
    }

    [Fact]
    public void ATickedBox_IsAChange_ThatTurnsTheLatestSettingsIntoTheNewOnes()
    {
        Func<TraySettings, TraySettings>? change = null;
        using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);
        window.Changed += (_, c) => change = c;

        Descendants(window).OfType<ToggleSwitch>().First(box => box.AccessibleName == "Show the notes heard").Checked = false;

        Assert.NotNull(change);
        // Applied to settings the window has never seen (the menu changed them meanwhile), it changes only its own field.
        TraySettings meanwhile = new() { BpmRange = BpmRange.From90To180, PanelPinned = true };
        TraySettings result = change(meanwhile);
        Assert.False(result.ShowNotes);
        Assert.Equal(BpmRange.From90To180, result.BpmRange);
        Assert.True(result.PanelPinned);
    }
}
