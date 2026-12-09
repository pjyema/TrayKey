// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Hotkeys;

/// <summary>A key combination that works from any app: modifiers plus one key, read from and written as text ("Ctrl+Alt+K"), so a person can read
/// and edit it in the settings file and reordering an enum never changes a file. Only a combination that cannot get in the way of typing
/// is usable: it needs Ctrl, Alt or the Windows key (Shift alone would take a capital letter from every other program), and its key is a
/// letter, a digit, a function key or one of a few named keys. Punctuation keys are left out on purpose: they are in different places on
/// different keyboard layouts.</summary>
internal readonly record struct Hotkey(HotkeyModifiers Modifiers, Keys Key)
{
    private static readonly (Keys Key, string Name)[] NamedKeys =
    [
        (Keys.Space, "Space"), (Keys.Insert, "Insert"), (Keys.Delete, "Delete"), (Keys.Home, "Home"), (Keys.End, "End"),
        (Keys.PageUp, "PageUp"), (Keys.PageDown, "PageDown"), (Keys.Up, "Up"), (Keys.Down, "Down"), (Keys.Left, "Left"), (Keys.Right, "Right"),
    ];

    public bool IsUsable =>
        (Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Windows)) != 0 && KeyName(Key) is not null;

    public static bool IsPermittedKey(Keys key) => KeyName(key) is not null;

    public override string ToString() => Prefix(Modifiers) + (KeyName(Key) ?? Key.ToString());

    /// <summary>"Win+Ctrl+": the modifiers alone, in the fixed order, with the joining plus, for showing a combination half pressed. The
    /// Windows key comes first, as in Windows' own lists ("Win+Shift+S"); <see cref="TryParse"/> takes any order.</summary>
    public static string Prefix(HotkeyModifiers modifiers)
    {
        string prefix = string.Empty;
        if (modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            prefix += "Win+";
        }

        if (modifiers.HasFlag(HotkeyModifiers.Control))
        {
            prefix += "Ctrl+";
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            prefix += "Alt+";
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            prefix += "Shift+";
        }

        return prefix;
    }

    /// <summary>Reads what <see cref="ToString"/> writes, ignoring case and spacing. Anything that is not a usable hotkey is refused.</summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        Keys? key = null;
        foreach (string part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            HotkeyModifiers? modifier = part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => HotkeyModifiers.Control,
                "alt" => HotkeyModifiers.Alt,
                "shift" => HotkeyModifiers.Shift,
                "win" or "windows" => HotkeyModifiers.Windows,
                _ => null,
            };

            if (modifier is { } found)
            {
                if (key is not null || modifiers.HasFlag(found))
                {
                    return false;   // a modifier after the key, or the same one twice
                }

                modifiers |= found;
            }
            else if (key is null && KeyOf(part) is { } parsed)
            {
                key = parsed;
            }
            else
            {
                return false;
            }
        }

        if (key is null)
        {
            return false;
        }

        var candidate = new Hotkey(modifiers, key.Value);
        if (!candidate.IsUsable)
        {
            return false;
        }

        hotkey = candidate;
        return true;
    }

    /// <summary>The file's text for a key this type supports ("Space", "K", "F9"), or <c>null</c>. What a person is shown is
    /// <see cref="HotkeyText.Key"/>.</summary>
    internal static string? KeyName(Keys key)
    {
        if (key is >= Keys.A and <= Keys.Z)
        {
            return key.ToString();
        }

        if (key is >= Keys.D0 and <= Keys.D9)
        {
            return ((char)('0' + (key - Keys.D0))).ToString();
        }

        if (key is >= Keys.F1 and <= Keys.F24)
        {
            return key.ToString();
        }

        foreach ((Keys named, string name) in NamedKeys)
        {
            if (named == key)
            {
                return name;
            }
        }

        return null;
    }

    private static Keys? KeyOf(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetter(name[0]))
        {
            return (Keys)char.ToUpperInvariant(name[0]);
        }

        if (name.Length == 1 && char.IsAsciiDigit(name[0]))
        {
            return Keys.D0 + (name[0] - '0');
        }

        if (name.Length is 2 or 3 && (name[0] is 'F' or 'f') && int.TryParse(name.AsSpan(1), out int number) && number is >= 1 and <= 24)
        {
            return Keys.F1 + (number - 1);
        }

        foreach ((Keys key, string named) in NamedKeys)
        {
            if (string.Equals(named, name, StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }

        return null;
    }
}
