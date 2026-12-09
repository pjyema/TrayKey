// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Styling;

/// <summary>The few Desktop Window Manager settings that make a borderless window look like part of Windows 11: rounded corners, the system's drop
/// shadow and a frame that follows light and dark. Every call is best effort (older Windows ignores an attribute it does not know, and a
/// square panel still works), so a failure is never surfaced.</summary>
internal static class DwmWindow
{
    private const int TransitionsForceDisabled = 3;
    private const int UseImmersiveDarkMode = 20;
    private const int WindowCornerPreference = 33;
    private const int BorderColor = 34;
    private const int RoundCorners = 2;

    public static void Apply(nint window, ThemePalette palette, bool dark)
    {
        Set(window, WindowCornerPreference, RoundCorners);
        Set(window, UseImmersiveDarkMode, dark ? 1 : 0);

        // COLORREF is 0x00BBGGRR.
        Set(window, BorderColor, palette.Border.R | (palette.Border.G << 8) | (palette.Border.B << 16));

        // A one-pixel frame is what gives a borderless window the system's drop shadow.
        var margins = new Dwmapi.Margins { Left = 1, Right = 1, Top = 1, Bottom = 1 };
        _ = Dwmapi.DwmExtendFrameIntoClientArea(window, ref margins);
    }

    /// <summary>Stops Windows playing its own transition as the window appears and disappears, for a window whose opening is its own: the panel
    /// rises into place, or just appears, and Windows' fade is not laid over that.</summary>
    public static void DisableTransitions(nint window) => Set(window, TransitionsForceDisabled, 1);

    /// <summary>Makes an ordinary window's title bar dark or light: the panel is borderless and gets all of <see cref="Apply"/>, a window
    /// with a title bar of its own needs only this.</summary>
    public static void UseDarkTitleBar(nint window, bool dark) => Set(window, UseImmersiveDarkMode, dark ? 1 : 0);

    private static void Set(nint window, int attribute, int value)
    {
        int copy = value;
        _ = Dwmapi.DwmSetWindowAttribute(window, attribute, ref copy, sizeof(int));
    }
}
