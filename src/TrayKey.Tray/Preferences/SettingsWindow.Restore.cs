// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.App;
using TrayKey.Tray.Hotkeys;

namespace TrayKey.Tray.Preferences;

/// <summary>The Restore defaults button's work, kept apart so the window's file stays within the style limit.</summary>
internal sealed partial class SettingsWindow
{
    /// <summary>Asks whether to restore the defaults; a test says what the person answers.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, bool> ConfirmRestore { get; set; } = RestoreDefaultsPrompt.Ask;

    /// <summary>Puts every setting this window shows back to what <see cref="TraySettings"/> declares, after asking. It reports one change like
    /// any other, so the tray saves and applies it as it does a manual one; what the window does not show (the pinned panel, the volume, the
    /// devices, the first-run flag) is left as it is. A shortcut another program holds keeps the one it had, and the line says why.</summary>
    private void RestoreDefaults()
    {
        if (!ConfirmRestore(this))
        {
            return;
        }

        var defaults = new TraySettings();
        Hotkey? panelKept = KeepOrRestore(HotkeyAction.TogglePanel, panelHotkey, defaults.PanelHotkey);
        Hotkey? copyKept = KeepOrRestore(HotkeyAction.CopyKeyAndBpm, copyHotkey, defaults.CopyHotkey);
        panelHotkey = panelKept;
        copyHotkey = copyKept;
        Raise(settings => settings with
        {
            Language = defaults.Language,
            Notation = defaults.Notation,
            Accidentals = defaults.Accidentals,
            BpmRange = defaults.BpmRange,
            ShowCertainty = defaults.ShowCertainty,
            ShowNotes = defaults.ShowNotes,
            AnimatePanel = defaults.AnimatePanel,
            LightFollows = defaults.LightFollows,
            AutomaticLightDelay = defaults.AutomaticLightDelay,
            LightDelayMilliseconds = defaults.LightDelayMilliseconds,
            ShowPanelOnStart = defaults.ShowPanelOnStart,
            CheckForUpdates = offersUpdates ? defaults.CheckForUpdates : settings.CheckForUpdates,
            PanelHotkey = panelKept,
            CopyHotkey = copyKept,
        });
        StartWithWindowsChanged?.Invoke(this, false);      // not a TraySettings field: Windows' own entry, off until a person turns it on
    }

    /// <summary>Tries a default shortcut against Windows, as a press would; the shortcut in force stays if it is refused.</summary>
    private Hotkey? KeepOrRestore(HotkeyAction action, Hotkey? current, Hotkey? wanted)
    {
        if (Equals(current, wanted))
        {
            return current;
        }

        string? problem = tryHotkey(action, wanted);
        if (problem is not null)
        {
            ShowHotkeyLine(HotkeyLine.Problem, problem);
            return current;
        }

        return wanted;
    }
}
