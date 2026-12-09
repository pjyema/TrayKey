// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Onboarding;

/// <summary>The welcome's picture of the taskbar's corner on page 2, drawn by the app's own code from the palette it is given (never shipped as
/// an image), so it follows the theme, the scale and high contrast by construction. Page 1's key tile is the panel's own, not a picture.</summary>
internal static class WelcomeArt
{
    internal static readonly Size SketchLogicalSize = new(200, 44);

    private const int IconLogicalSize = 24;
    private const int RingLogicalMargin = 5;
    private const int IconLogicalLeft = 104;

    /// <summary>The tile's colour for a key: the key's own colour on the wheel, the idle grey for no key, and the person's highlight in
    /// high contrast, where the wheel's colours are not used.</summary>
    public static Color TileColour(MusicalKey? key, ThemePalette palette) =>
        key is not { } known ? CamelotBadge.IdleColour
        : palette.HighContrast ? palette.Accent
        : CamelotBadge.ColourOf(known);

    /// <summary>The tray's icon at <paramref name="size"/> device pixels, in the person's notation; <c>null</c> for the idle icon: the panel's
    /// badge with its code at the largest size that fits.</summary>
    public static Bitmap TrayIcon(KeyEstimate? estimate, KeyNotationStyle notation, ThemePalette palette, int size,
        Accidentals accidentals = Accidentals.Automatic)
    {
        string code = estimate is { } heard ? KeyNames.Code(heard.Key, notation, accidentals: accidentals) : KeyGlyphs.Idle;
        return CamelotBadge.Render(code, TileColour(estimate?.Key, palette), size, faded: estimate is { IsSettled: false });
    }

    public static Rectangle IconBounds(float scale) =>
        new(Round(IconLogicalLeft * scale), Round((SketchLogicalSize.Height - IconLogicalSize) / 2f * scale), Round(IconLogicalSize * scale),
            Round(IconLogicalSize * scale));

    /// <summary>The corner of the taskbar as a person finds it: the overflow's arrow, two other apps' icons, then the app's own
    /// (<paramref name="appIcon"/>, as the tray shows it now), outlined so the eye looks for it, then the clock's two lines. The other
    /// apps' icons are hollow squares and the clock is two bars, so nothing in it is mistaken for something real.</summary>
    public static Bitmap TaskbarSketch(ThemePalette palette, Image appIcon, float scale)
    {
        var bitmap = new Bitmap(Round(SketchLogicalSize.Width * scale), Round(SketchLogicalSize.Height * scale), PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Color.Transparent);

        float stroke = Math.Max(1f, 1.25f * scale);
        var bar = new RectangleF(0.5f, 0.5f, bitmap.Width - 1.5f, bitmap.Height - 1.5f);
        using (GraphicsPath path = Shapes.RoundedRectangle(bar, 8 * scale))
        using (var fill = new SolidBrush(palette.Fill))
        using (var edge = new Pen(palette.HighContrast ? palette.Text : palette.Border, stroke))
        {
            graphics.FillPath(fill, path);
            graphics.DrawPath(edge, path);
        }

        float middle = bitmap.Height / 2f;

        using (var arrow = new Pen(palette.MutedText, 1.5f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            graphics.DrawLines(arrow, [new PointF(15 * scale, middle + (3 * scale)), new PointF(21 * scale, middle - (3 * scale)),
                new PointF(27 * scale, middle + (3 * scale))]);
        }

        using (var hollow = new Pen(palette.MutedText, stroke))
        {
            foreach (float left in new[] { 46f, 72f })
            {
                using GraphicsPath square = Shapes.RoundedRectangle(new RectangleF(left * scale, middle - (8 * scale), 16 * scale, 16 * scale),
                    4 * scale);
                graphics.DrawPath(hollow, square);
            }
        }

        // The app's own icon, outlined in the highlight: the person looks for this one.
        Rectangle icon = IconBounds(scale);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(appIcon, icon);
        using (GraphicsPath ring = Shapes.RoundedRectangle(RectangleF.Inflate(icon, RingLogicalMargin * scale, RingLogicalMargin * scale), 7 * scale))
        using (var outline = new Pen(palette.Accent, Math.Max(2f, 2f * scale)))
        {
            graphics.DrawPath(outline, ring);
        }

        using (var clock = new SolidBrush(palette.MutedText))
        {
            graphics.FillRectangle(clock, new RectangleF(152 * scale, middle - (7 * scale), 30 * scale, 4 * scale));
            graphics.FillRectangle(clock, new RectangleF(158 * scale, middle + (3 * scale), 24 * scale, 4 * scale));
        }

        return bitmap;
    }

    private static int Round(float value) => (int)MathF.Round(value);
}
