// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The Restore defaults button in Settings: after a yes, every setting the window shows goes back to what <see cref="TraySettings"/>
/// declares, through the same change a manual one makes; what the window does not show is left alone.</summary>
[Collection(WindowsCollection.Name)]
public sealed class SettingsRestoreDefaultsTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-restore-");

    private static readonly AudioDevice Speakers = new("{out}", "Speakers");

    private static readonly TraySettings Changed = new()
    {
        Language = "es",
        Notation = KeyNotationStyle.Camelot,
        Accidentals = Accidentals.Flats,
        BpmRange = BpmRange.From90To180,
        ShowCertainty = false,
        ShowNotes = false,
        AnimatePanel = false,
        LightFollows = LightFollows.Off,
        AutomaticLightDelay = false,
        LightDelayMilliseconds = 150,
        ShowPanelOnStart = true,
        PanelHotkey = null,
        CopyHotkey = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.F22),
        PanelPinned = true,
        PinnedPlace = new Point(40, 50),
        PlaybackVolume = 35,
        FirstRunDone = true,
        OutputDevice = Speakers,
        InputDevice = new AudioDevice("{in}", "Microphone"),
    };

    public void Dispose() => directory.Delete(recursive: true);

    private static SettingsWindow Make(TraySettings settings, bool confirm = true, Func<HotkeyAction, Hotkey?, string?>? tryHotkey = null)
    {
        var window = new SettingsWindow(settings, startWithWindows: true, tryHotkey ?? ((_, _) => null))
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
            ConfirmRestore = _ => confirm,
        };
        window.Show();
        return window;
    }

    private static FluentButton RestoreButton(Control window) =>
        TextWalk.Descendants(window).OfType<FluentButton>().Single(button => button.Text is "Restore defaults" or "Restaurar");

    [Fact]
    public void Confirmed_EverySettingShownGoesBackToItsDefault_AndTheRestIsLeftAlone_AndTheFileIsSaved()
    {
        using SettingsWindow window = Make(Changed);
        var store = new SettingsStore(Path.Combine(directory.FullName, "settings.json"));
        TraySettings current = Changed;
        bool? startup = null;
        // what the tray does with a change: apply it to the latest settings, save, and hand the result back to the window
        window.Changed += (_, change) =>
        {
            current = change(current);
            store.Save(current);
            window.SyncFrom(current, startWithWindows: startup ?? true);
        };
        window.StartWithWindowsChanged += (_, on) =>
        {
            startup = on;
            window.SyncFrom(current, on);      // the tray syncs again after Windows' own answer
        };

        RestoreButton(window).PerformClick();

        var defaults = new TraySettings();
        Assert.Equal(defaults.Language, current.Language);
        Assert.Equal(defaults.Notation, current.Notation);
        Assert.Equal(defaults.Accidentals, current.Accidentals);
        Assert.Equal(defaults.BpmRange, current.BpmRange);
        Assert.Equal(defaults.ShowCertainty, current.ShowCertainty);
        Assert.Equal(defaults.ShowNotes, current.ShowNotes);
        Assert.Equal(defaults.AnimatePanel, current.AnimatePanel);
        Assert.Equal(defaults.LightFollows, current.LightFollows);
        Assert.Equal(defaults.AutomaticLightDelay, current.AutomaticLightDelay);
        Assert.Equal(defaults.LightDelayMilliseconds, current.LightDelayMilliseconds);
        Assert.Equal(defaults.ShowPanelOnStart, current.ShowPanelOnStart);
        Assert.Equal(defaults.PanelHotkey, current.PanelHotkey);
        Assert.Equal(defaults.CopyHotkey, current.CopyHotkey);
        Assert.False(startup);

        Assert.Equal(Changed.PanelPinned, current.PanelPinned);
        Assert.Equal(Changed.PinnedPlace, current.PinnedPlace);
        Assert.Equal(Changed.PlaybackVolume, current.PlaybackVolume);
        Assert.Equal(Changed.FirstRunDone, current.FirstRunDone);
        Assert.Equal(Changed.OutputDevice, current.OutputDevice);
        Assert.Equal(Changed.InputDevice, current.InputDevice);

        Assert.Equal(current, store.Load());
        // the window's own controls show what was saved
        ToggleSwitch[] toggles = [.. TextWalk.Descendants(window).OfType<ToggleSwitch>()];
        Assert.True(toggles.First(toggle => toggle.AccessibleName == "Show how sure the key is").Checked);
        Assert.False(toggles.First(toggle => toggle.AccessibleName == "Start with Windows").Checked);
    }

    [Fact]
    public void NotConfirmed_NothingChanges()
    {
        using SettingsWindow window = Make(Changed, confirm: false);
        int raised = 0;
        window.Changed += (_, _) => raised++;
        window.StartWithWindowsChanged += (_, _) => raised++;

        RestoreButton(window).PerformClick();

        Assert.Equal(0, raised);
    }

    [Fact]
    public void AShortcutWindowsRefuses_KeepsTheOneItHad()
    {
        Hotkey mine = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.F23);
        TraySettings before = new() { PanelHotkey = mine };
        using SettingsWindow window = Make(before, tryHotkey: (action, _) => action == HotkeyAction.TogglePanel ? "Taken" : null);
        var changes = new List<Func<TraySettings, TraySettings>>();
        window.Changed += (_, change) => changes.Add(change);

        RestoreButton(window).PerformClick();

        Assert.Equal(mine, changes.Single()(before).PanelHotkey);
    }

    [Fact]
    public void TheButton_FollowsTheLanguage()
    {
        using SettingsWindow window = Make(new TraySettings());
        Assert.Equal("Restore defaults", RestoreButton(window).Text);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();
            Assert.Equal("Restaurar", RestoreButton(window).Text);
        }
    }
}
