// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The two settings of the light that follows the music: what it follows and how long it is held back, as combo boxes under <i>Animate the
/// key and the notes</i>, with a note, both disabled while the animation is off by the person or by Windows. A change is a function of the
/// latest settings and changes only itself; <c>SyncFrom</c> moves them and raises nothing.
/// </summary>
[Collection(WindowsCollection.Name)]
public class SettingsLightTests
{
    private static SettingsWindow Window(TraySettings settings, bool windowsAnimates = true) =>
        new(settings, startWithWindows: false, (_, _) => null, windowsAnimation: () => windowsAnimates);

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control grandchild in Descendants(child))
            {
                yield return grandchild;
            }
        }
    }

    private static ComboBox Combo(SettingsWindow window,
        string name) => Descendants(window).OfType<ComboBox>().Single(box => box.AccessibleName == name);

    [Fact]
    public void TheLightAndItsDelay_AreTwoComboBoxes_WithTheWordsOfThePlan()
    {
        using SettingsWindow window = Window(new TraySettings());

        ComboBox follows = Combo(window, "Light follows the music");
        ComboBox delay = Combo(window, "Light delay");

        Assert.Equal(["The beat", "The peaks", "Off"], follows.Items.Cast<object>().Select(item => item.ToString()));
        Assert.Equal(["Automatic", "0 ms", "50 ms", "100 ms", "150 ms", "200 ms", "250 ms", "300 ms"],
            delay.Items.Cast<object>().Select(item => item.ToString()));
        Assert.Equal("The beat", follows.SelectedItem?.ToString());                  // L1's default
        Assert.Equal("Automatic", delay.SelectedItem?.ToString());
        Assert.Contains(Descendants(window).OfType<Label>(), label => label.Text == "Light follows the music");
        Assert.Contains(Descendants(window).OfType<Label>(), label => label.Text == "Light delay");
        Assert.Contains(Descendants(window).OfType<Label>(),
            label => label.Text.StartsWith("Automatic waits 200 ms for Bluetooth", StringComparison.Ordinal));
    }

    [Fact]
    public void TheWindow_ShowsWhatIsSet()
    {
        using SettingsWindow window = Window(new TraySettings
        {
            LightFollows = LightFollows.Peaks,
            AutomaticLightDelay = false,
            LightDelayMilliseconds = 150,
        });

        Assert.Equal("The peaks", Combo(window, "Light follows the music").SelectedItem?.ToString());
        Assert.Equal("150 ms", Combo(window, "Light delay").SelectedItem?.ToString());
    }

    [Fact]
    public void ChoosingWhatTheLightFollows_RaisesAChangeThatChangesOnlyThat()
    {
        using SettingsWindow window = Window(new TraySettings());
        var changes = new List<Func<TraySettings, TraySettings>>();
        window.Changed += (_, change) => changes.Add(change);
        ComboBox follows = Combo(window, "Light follows the music");

        follows.SelectedIndex = 2;                                                    // Off

        Func<TraySettings, TraySettings> only = Assert.Single(changes);
        var latest = new TraySettings
        {
            ShowNotes = false,
            BpmRange = BpmRange.From80To160,
            AutomaticLightDelay = false,
            LightDelayMilliseconds = 100,
        };
        // a function of the latest settings: nothing else is undone
        Assert.Equal(latest with { LightFollows = LightFollows.Off }, only(latest));
    }

    [Fact]
    public void ChoosingTheDelay_RaisesAChangeThatChangesOnlyThat()
    {
        using SettingsWindow window = Window(new TraySettings());
        var changes = new List<Func<TraySettings, TraySettings>>();
        window.Changed += (_, change) => changes.Add(change);

        Combo(window, "Light delay").SelectedIndex = 5;                               // 200 ms

        Func<TraySettings, TraySettings> only = Assert.Single(changes);
        var latest = new TraySettings { ShowNotes = false, LightFollows = LightFollows.Peaks };
        Assert.Equal(latest with { AutomaticLightDelay = false, LightDelayMilliseconds = 200 }, only(latest));
    }

    [Fact]
    public void ChoosingAutomatic_RaisesAChangeThatTurnsItOn_AndKeepsTheDelayThePersonChose()
    {
        using SettingsWindow window = Window(new TraySettings { AutomaticLightDelay = false, LightDelayMilliseconds = 150 });
        var changes = new List<Func<TraySettings, TraySettings>>();
        window.Changed += (_, change) => changes.Add(change);

        Combo(window, "Light delay").SelectedIndex = 0;                               // Automatic

        Func<TraySettings, TraySettings> only = Assert.Single(changes);
        var latest = new TraySettings { AutomaticLightDelay = false, LightDelayMilliseconds = 250, ShowNotes = false };
        Assert.Equal(latest with { AutomaticLightDelay = true }, only(latest));
    }

    [Fact]
    public void SyncFrom_MovesBothWithoutRaisingAnything()
    {
        using SettingsWindow window = Window(new TraySettings());
        int raised = 0;
        window.Changed += (_, _) => raised++;

        window.SyncFrom(new TraySettings { LightFollows = LightFollows.Off, AutomaticLightDelay = false, LightDelayMilliseconds = 300 },
            startWithWindows: false);

        Assert.Equal(0, raised);
        Assert.Equal("Off", Combo(window, "Light follows the music").SelectedItem?.ToString());
        Assert.Equal("300 ms", Combo(window, "Light delay").SelectedItem?.ToString());
    }

    [Fact]
    public void BothAreDisabled_WhileTheAnimationIsOff_ByThePerson_OrByWindows()
    {
        using SettingsWindow on = Window(new TraySettings { AnimatePanel = true });
        using SettingsWindow personOff = Window(new TraySettings { AnimatePanel = false });
        using SettingsWindow windowsOff = Window(new TraySettings { AnimatePanel = true }, windowsAnimates: false);

        Assert.True(Combo(on, "Light follows the music").Enabled && Combo(on, "Light delay").Enabled);
        Assert.False(Combo(personOff, "Light follows the music").Enabled || Combo(personOff, "Light delay").Enabled);
        Assert.False(Combo(windowsOff, "Light follows the music").Enabled || Combo(windowsOff, "Light delay").Enabled);
    }

    [Fact]
    public void TurningTheAnimationOffAndOn_DisablesAndEnablesThemAtOnce()
    {
        using SettingsWindow window = Window(new TraySettings());
        CheckBox animate = Descendants(window).OfType<ToggleSwitch>().Single(box => box.AccessibleName == "Animate the key and the notes");

        animate.Checked = false;
        Assert.False(Combo(window, "Light follows the music").Enabled);
        animate.Checked = true;
        Assert.True(Combo(window, "Light delay").Enabled);

        window.SyncFrom(new TraySettings { AnimatePanel = false }, startWithWindows: false);
        Assert.False(Combo(window, "Light follows the music").Enabled);
    }
}
