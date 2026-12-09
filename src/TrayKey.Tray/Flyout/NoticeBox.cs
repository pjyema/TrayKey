// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Drawing.Drawing2D;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <summary>A rounded box for a message: a soft fill and a hairline, drawn behind its labels.</summary>
internal sealed class NoticeBox : Panel
{
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public NoticeBox() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(palette.Surface);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        using GraphicsPath path = Shapes.RoundedRectangle(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius.Card * scale);
        using var fill = new SolidBrush(palette.Fill);
        using var pen = new Pen(palette.Border, Math.Max(1f, scale));
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}
