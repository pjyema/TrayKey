// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A progress bar for something with a known size, drawn the way Windows 11 draws one: a thin rounded track with the finished part
/// in the accent colour. It only ever shows a whole percent and repaints only when that changes. It has no indeterminate look on purpose, since
/// that would need a clock running for as long as it showed: the bar jumps from one report to the next, so there is nothing for the
/// <i>Animate</i> setting or Windows' animation setting to switch off. In high contrast the track is outlined in the text colour, since the
/// system's own fill and accent can be close. A screen reader hears it as a progress bar with its percentage.</summary>
internal sealed class ProgressLine : Control
{
    internal const int LogicalHeight = 6;

    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private int percent;

    public ProgressLine()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            Invalidate();
        }
    }

    /// <summary>How much is done, from 0 to 100. Setting the value it already has repaints nothing and tells nobody.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Percent
    {
        get => percent;
        set
        {
            int clamped = Math.Clamp(value, 0, 100);
            if (clamped == percent)
            {
                return;
            }

            percent = clamped;
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }

    /// <summary>The whole percent that <paramref name="received"/> of <paramref name="total"/> is: 0 while the total is not known.</summary>
    internal static int PercentOf(long received, long total) => total > 0 ? (int)Math.Clamp(received * 100 / total, 0, 100) : 0;

    /// <summary>The width of the finished part of a track <paramref name="width"/> wide at <paramref name="percent"/>.</summary>
    internal static int FilledWidth(int width, int percent) => (int)(Math.Max(0, width) * (long)Math.Clamp(percent, 0, 100) / 100);

    public override Size GetPreferredSize(Size proposedSize) =>
        new(proposedSize.Width > 0 ? proposedSize.Width : Width, LogicalUnits.ToDevice(LogicalHeight, DeviceDpi));

    protected override AccessibleObject CreateAccessibilityInstance() => new ProgressAccessibility(this);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;        // so the one-pixel outline in high contrast is one crisp line, not two grey ones
        graphics.Clear(Ground());

        float stroke = Math.Max(1f, DeviceDpi / 96f);
        var track = new RectangleF(0, 0, Width, Height);
        float radius = Height / 2f;
        using (GraphicsPath path = Shapes.RoundedRectangle(track, radius))
        using (var brush = new SolidBrush(palette.Fill))
        {
            graphics.FillPath(brush, path);
        }

        int filled = FilledWidth(Width, percent);
        if (filled > 0)
        {
            // The finished part is the track's own shape cut off, so its left end is round and its right end follows the track while it is
            // short; clipping keeps one rule for every length.
            using GraphicsPath whole = Shapes.RoundedRectangle(track, radius);
            using var accent = new SolidBrush(palette.Accent);
            graphics.SetClip(new RectangleF(0, 0, filled, Height));
            graphics.FillPath(accent, whole);
            graphics.ResetClip();
        }

        if (palette.HighContrast)
        {
            var outline = new RectangleF(stroke / 2, stroke / 2, Width - stroke, Height - stroke);
            using GraphicsPath path = Shapes.RoundedRectangle(outline, radius);
            using var pen = new Pen(palette.Text, stroke);
            graphics.DrawPath(pen, path);
        }
    }

    /// <summary>The colour of what the bar sits on: the nearest ancestor that paints an opaque colour, else the palette's base.</summary>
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

    private sealed class ProgressAccessibility(ProgressLine owner) : ControlAccessibleObject(owner)
    {
        public override string? Value
        {
            get => $"{owner.percent}%";
            set { }
        }
    }
}
