// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Styling;

/// <summary>
/// Fonts across a change of DPI. A font is made in points, and Windows turns points into pixels at the DPI the process started with, not the
/// window's: when a window moves to another scale (a resolution change, another monitor) WinForms scales the form's own font and every layout
/// value, but leaves a font set on a control as it was, so it keeps its old size in a window drawn at the new one. A control that owns such a
/// font makes a new one for the new DPI with <see cref="Scaled"/>.
/// </summary>
internal static class DpiFonts
{
    private static readonly Lazy<int> SystemDpi = new(() => (int)User32.GetDpiForSystem());

    /// <summary>By how much a font must grow when a window goes from <paramref name="oldDpi"/> to <paramref name="newDpi"/>.</summary>
    public static float Factor(int oldDpi, int newDpi) => (float)newDpi / oldDpi;

    /// <summary>The same face and style at <paramref name="factor"/> times the size. It keeps the family it has: the title and subtitle faces are
    /// picked by size (<see cref="Typeface.Of"/>), and half a title's size is not a title.</summary>
    public static Font Scaled(Font font, float factor) => new(font.FontFamily, font.SizeInPoints * factor, font.Style, GraphicsUnit.Point);

    /// <summary>The height of an em, in pixels, of what a control writes with <paramref name="font"/>: the points at the DPI Windows draws
    /// them at, whatever the DPI of the window they are in.</summary>
    public static float EmPixels(Font font) => EmPixels(font, SystemDpi.Value);

    public static float EmPixels(Font font, int systemDpi) => font.SizeInPoints * systemDpi / 72f;
}
