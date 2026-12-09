// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Hotkeys;

/// <summary>The modifier keys of a <see cref="Hotkey"/>. The values are the ones <c>RegisterHotKey</c> takes (MOD_*).</summary>
[Flags]
internal enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}
