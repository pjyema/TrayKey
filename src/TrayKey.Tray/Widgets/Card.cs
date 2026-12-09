// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A card of Windows 11's Settings: a rounded rectangle (radius 8) in the card colour with a one pixel outline, on the window's base,
/// holding <see cref="SettingRow"/>s one under another, full width, each as tall as it needs. It never takes focus. It lays its rows out itself
/// rather than with a table: a row's text wraps to the width it is given, and a table asks a wrapping label its height before it has told it its
/// width, so a row's height is worked out here, from the width, in one place. Its rows are transparent, so the corners are the card's own.</summary>
internal sealed class Card : Panel
{
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public Card()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        BackColor = palette.Card;
        AccessibleRole = AccessibleRole.Grouping;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            BackColor = value.Card;
            foreach (ICardRow row in Rows())
            {
                row.Palette = value;
            }

            Invalidate();
        }
    }

    /// <summary>The width of the outline at <paramref name="dpi"/>: one logical pixel, never less than one device pixel.</summary>
    internal static int StrokeAt(int dpi) => Math.Max(1, LogicalUnits.ToDevice(1, dpi));

    /// <summary>What a card holding rows of the given heights measures: the rows one under another, inside the outline.</summary>
    internal static int HeightOf(IEnumerable<int> rowHeights, int dpi) => rowHeights.Sum() + (2 * StrokeAt(dpi));

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 0 ? proposedSize.Width : Width;
        int inner = Math.Max(0, width - (2 * StrokeAt(DeviceDpi)));
        return new Size(width, HeightOf(Rows().Select(row => ((Control)row).GetPreferredSize(new Size(inner, 0)).Height), DeviceDpi));
    }

    private IEnumerable<ICardRow> Rows() => Controls.OfType<ICardRow>();

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is ICardRow row)
        {
            row.Palette = palette;
        }

        UpdateDividers();
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        base.OnControlRemoved(e);
        UpdateDividers();
    }

    /// <summary>A line between rows, none under the last.</summary>
    private void UpdateDividers()
    {
        ICardRow[] rows = [.. Rows()];
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].ShowDivider = i < rows.Length - 1;
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int stroke = StrokeAt(DeviceDpi);
        int inner = Math.Max(0, ClientSize.Width - (2 * stroke));
        int y = stroke;
        foreach (ICardRow row in Rows())
        {
            var control = (Control)row;
            int height = control.GetPreferredSize(new Size(inner, 0)).Height;
            control.SetBounds(stroke, y, inner, height);
            y += height;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // painted whole in OnPaint, in one go, so the corners are never a different colour for a moment
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;        // a pixel covers a whole pixel, so the outline is one crisp line, not two grey ones
        graphics.Clear(Ground());

        float stroke = StrokeAt(DeviceDpi);
        var bounds = new RectangleF(stroke / 2, stroke / 2, Width - stroke, Height - stroke);
        using GraphicsPath path = Shapes.RoundedRectangle(bounds, LogicalUnits.ToDevice((float)Radius.Card, DeviceDpi));
        using var brush = new SolidBrush(palette.Card);
        using var pen = new Pen(palette.CardStroke, stroke);
        graphics.FillPath(brush, path);
        graphics.DrawPath(pen, path);
    }

    /// <summary>The colour of what the card sits on: the nearest ancestor that paints an opaque colour, else the base.</summary>
    private Color Ground()
    {
        for (Control? ancestor = Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ancestor.BackColor.A == 255)
            {
                return ancestor.BackColor;
            }
        }

        return palette.Base;
    }
}
