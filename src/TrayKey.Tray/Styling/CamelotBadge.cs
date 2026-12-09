// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Styling;

/// <summary>Draws the Camelot code as a coloured badge, the tray icon and the panel's key tile. Each number gets its own hue, 30 degrees apart, so
/// keys that mix well (adjacent numbers) also look adjacent, and minor (A) is a lighter shade of the same hue as major (B).</summary>
internal static class CamelotBadge
{
    public static readonly Color IdleColour = Color.FromArgb(96, 96, 104);

    internal const float CornerShare = 0.22f;

    /// <summary>The badge's outline, a rounded square: the one definition, for the badge itself and for the key tile's light. The caller
    /// disposes it.</summary>
    internal static GraphicsPath TilePath(int size) => Shapes.RoundedRectangle(new RectangleF(0, 0, size - 1, size - 1), size * CornerShare);

    public static Color ColourOf(MusicalKey key)
    {
        double hue = (((key.CamelotNumber - 1) * 30) + 165) % 360;
        double lightness = key.Mode == KeyMode.Minor ? 0.60 : 0.42;
        return FromHsl(hue, 0.62, lightness);
    }

    /// <summary>Near-black or white, whichever has more contrast with <paramref name="background"/>, by the WCAG ratio and not a brightness cut-off
    /// (which puts white text on the mid-tone greens, where it has under 3:1 and black would have 8:1).</summary>
    public static Color TextColourOn(Color background) =>
        ColourMath.Contrast(Color.White, background) >= ColourMath.Contrast(DarkText, background) ? Color.White : DarkText;

    private static readonly Color DarkText = Color.FromArgb(20, 20, 24);

    /// <summary>
    /// Renders a square badge; <paramref name="faded"/> draws it translucent while an estimate is provisional.
    /// <paramref name="sharedWith"/> is the notation whose 24 codes this tile sits beside:
    /// they are all drawn at one size, so "F♯" is not larger than "B♭m"; <c>null</c> when the tile is alone, as the tray icon is, and its
    /// code takes the largest size that fits.
    /// </summary>
    public static Bitmap Render(string text, Color background, int size, bool faded, KeyNotationStyle? sharedWith = null)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Color.Transparent);

        Color fill = faded ? Color.FromArgb(140, background) : background;
        using (GraphicsPath path = TilePath(size))
        using (var brush = new SolidBrush(fill))
        {
            graphics.FillPath(brush, path);
        }

        using KeyGlyphRun glyphs = text == KeyGlyphs.Idle ? KeyGlyphs.PlaceIdle(size)
            : KeyGlyphs.Place(text, sharedWith is { } notation ? KeyGlyphs.SharedEm(notation, size) : KeyGlyphs.AloneEm(text, size), size);
        glyphs.Draw(graphics, TextColourOn(background));

        return bitmap;
    }

    /// <summary>Converts a rendered badge to an <see cref="Icon"/> that owns its own handle, so the GDI icon made from the bitmap can be destroyed
    /// at once: the tray icon is replaced every few seconds, and leaking one handle each time would exhaust the process's GDI quota.</summary>
    public static Icon ToIcon(Bitmap bitmap)
    {
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using Icon borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            User32.DestroyIcon(handle);
        }
    }

    private static Color FromHsl(double hue, double saturation, double lightness)
    {
        double chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        double segment = hue / 60.0;
        double x = chroma * (1 - Math.Abs((segment % 2) - 1));
        (double r, double g, double b) = segment switch
        {
            < 1 => (chroma, x, 0.0),
            < 2 => (x, chroma, 0.0),
            < 3 => (0.0, chroma, x),
            < 4 => (0.0, x, chroma),
            < 5 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };

        double m = lightness - (chroma / 2);
        return Color.FromArgb(
            (int)Math.Round((r + m) * 255),
            (int)Math.Round((g + m) * 255),
            (int)Math.Round((b + m) * 255));
    }
}
