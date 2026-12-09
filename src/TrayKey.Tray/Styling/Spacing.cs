// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>The gaps between things, in logical pixels (96 DPI; a window scales them once, by its own DPI). Windows 11's own spacing scale:
/// nothing else is used between controls, in a card or around a section.</summary>
internal static class Spacing
{
    public const int Xs = 4;
    public const int S = 8;
    public const int M = 12;
    public const int L = 16;
    public const int Xl = 24;
    public const int Xxl = 32;
}
