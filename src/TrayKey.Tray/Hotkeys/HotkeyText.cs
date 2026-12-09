// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Hotkeys;

/// <summary>
/// A hotkey as a person reads it ("Win+Mayús+K"), where <see cref="Hotkey.ToString"/> is the file's and the log's ("Win+Shift+K"): the
/// settings file keeps its English names whatever language the app speaks, so a file travels between machines and a bug report reads the same.
/// </summary>
internal static class HotkeyText
{
    public static string Display(Hotkey hotkey) => Prefix(hotkey.Modifiers) + Key(hotkey.Key);

    /// <summary>The modifiers alone, in the fixed order, each with its joining plus ("Win+Ctrl+"): for a combination half pressed.</summary>
    public static string Prefix(HotkeyModifiers modifiers)
    {
        string prefix = string.Empty;
        if (modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            prefix += Strings.Hotkey_Win + "+";
        }

        if (modifiers.HasFlag(HotkeyModifiers.Control))
        {
            prefix += Strings.Hotkey_Ctrl + "+";
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            prefix += Strings.Hotkey_Alt + "+";
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            prefix += Strings.Hotkey_Shift + "+";
        }

        return prefix;
    }

    /// <summary>One key: a letter, a digit or a function key as it is, a named key (Space, Home ...) in the language's word for it.</summary>
    public static string Key(Keys key) => key switch
    {
        Keys.Space => Strings.Hotkey_Key_Space,
        Keys.Insert => Strings.Hotkey_Key_Insert,
        Keys.Delete => Strings.Hotkey_Key_Delete,
        Keys.Home => Strings.Hotkey_Key_Home,
        Keys.End => Strings.Hotkey_Key_End,
        Keys.PageUp => Strings.Hotkey_Key_PageUp,
        Keys.PageDown => Strings.Hotkey_Key_PageDown,
        Keys.Up => Strings.Hotkey_Key_Up,
        Keys.Down => Strings.Hotkey_Key_Down,
        Keys.Left => Strings.Hotkey_Key_Left,
        Keys.Right => Strings.Hotkey_Key_Right,
        _ => Hotkey.KeyName(key) ?? key.ToString(),
    };
}
