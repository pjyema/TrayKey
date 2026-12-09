// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Hotkeys;

/// <summary>What a global hotkey does. The values are the ids passed to <c>RegisterHotKey</c>.</summary>
internal enum HotkeyAction
{
    TogglePanel = 1,

    CopyKeyAndBpm = 2,
}
