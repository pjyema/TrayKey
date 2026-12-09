// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Preferences;

/// <summary>What the settings window says about a hotkey, in one place: the words of every moment, so the box, the line under it and
/// Narrator agree.</summary>
internal static class SettingsHotkeyText
{
    public static string Rest => Strings.Settings_HotkeyRest;

    public static string Recording => Strings.Settings_HotkeyRecording;

    public static string Saved(Hotkey hotkey, HotkeyAction action) => Words.Format(Strings.Settings_HotkeySaved, HotkeyText.Display(hotkey),
        Does(action));

    public static string Removed(HotkeyAction action) => Words.Format(Strings.Settings_HotkeyRemoved, Undoes(action));

    private static string Does(HotkeyAction action) =>
        action == HotkeyAction.TogglePanel ? Strings.Settings_HotkeyDoesTogglePanel : Strings.Settings_HotkeyDoesCopy;

    private static string Undoes(HotkeyAction action) =>
        action == HotkeyAction.TogglePanel ? Strings.Settings_HotkeyUndoesTogglePanel : Strings.Settings_HotkeyUndoesCopy;
}
