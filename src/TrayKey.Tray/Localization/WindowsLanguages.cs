// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Localization;

/// <summary>Windows' display languages, in the order the person ranked them: the one native call the language needs.</summary>
internal static class WindowsLanguages
{
    private const uint LanguageNames = 0x8;      // MUI_LANGUAGE_NAME: "en-US", not a numeric id

    /// <summary>The user's display languages as BCP-47 tags ("en-US", "es-ES"), most preferred first, or an empty list if Windows would not say.
    /// Desktop apps follow these: Windows 11's per-app language choice is for Store apps.</summary>
    public static IReadOnlyList<string> Read()
    {
        uint length = 0;
        if (!Kernel32.GetUserPreferredUILanguages(LanguageNames, out _, ref Unsafe.NullRef<ushort>(), ref length) || length == 0)
        {
            return [];
        }

        var buffer = new ushort[length];
        if (!Kernel32.GetUserPreferredUILanguages(LanguageNames, out _, ref buffer[0], ref length))
        {
            return [];
        }

        // A list of names, each ended by a null, and the list by one more.
        return new string(MemoryMarshal.Cast<ushort, char>(buffer)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
