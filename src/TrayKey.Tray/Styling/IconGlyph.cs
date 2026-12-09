// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Styling;

/// <summary>
/// How a glyph button from the icon font is drawn, in Windows 11's <i>subtle</i> style: no fill and no border until the pointer is over
/// it, then a soft rounded fill. The gear (<see cref="IconButton"/>) and the toggles (<see cref="ToggleIconButton"/>) share it, so they look like
/// one family.
/// </summary>
internal static class IconGlyph
{
    /// <summary>
    /// Paints the whole button into <paramref name="client"/>: the surface, the hover fill, the glyph layers and the focus ring. The
    /// caller decides every layer's colour (the gear takes the hover text under the pointer; a pin that is on stays in the accent), and
    /// <paramref name="focusCue"/> says whether to draw the keyboard focus ring. A <paramref name="fill"/> is drawn behind the glyph in
    /// the place of the pointer's own.
    /// </summary>
    internal static void Paint(
        Graphics graphics, Rectangle client, int deviceDpi, ReadOnlySpan<IconLayer> layers, Font font, ThemePalette palette,
        bool hovered, bool pressed, bool focusCue, Color? fill = null)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(palette.Surface);

        float scale = deviceDpi / 96f;
        var bounds = new RectangleF(0.5f, 0.5f, client.Width - 1.5f, client.Height - 1.5f);

        if (fill is { } own)
        {
            using GraphicsPath path = Shapes.RoundedRectangle(bounds, Radius.Control * scale);
            using var brush = new SolidBrush(own);
            graphics.FillPath(brush, path);
        }
        else if (hovered || pressed)
        {
            using GraphicsPath path = Shapes.RoundedRectangle(bounds, Radius.Control * scale);
            using var brush = new SolidBrush(pressed ? palette.FillPressed : palette.FillHover);
            graphics.FillPath(brush, path);
        }

        foreach (IconLayer layer in layers)
        {
            TextRenderer.DrawText(
                graphics, layer.Glyph, font, client, layer.Colour,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPadding);
        }

        if (focusCue)
        {
            // The accent, inset from the edge: it has 3:1 against the surface by construction, so it reads on either theme.
            using GraphicsPath ring = Shapes.RoundedRectangle(RectangleF.Inflate(bounds, -2 * scale, -2 * scale), 3 * scale);
            using var pen = new Pen(palette.Accent, Math.Max(2f, 2 * scale));
            graphics.DrawPath(pen, ring);
        }
    }
}
