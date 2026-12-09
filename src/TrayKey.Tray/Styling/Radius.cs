// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>How round a corner is, in logical pixels: buttons and boxes the smaller, cards and notice boxes the larger. A window's own corners
/// are the window manager's.</summary>
internal static class Radius
{
    public const int Control = 4;
    public const int Card = 8;
}
