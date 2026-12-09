// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A line of words in a <see cref="Card"/> that belongs to the rows above it, not to one of them: how to set a shortcut, or why one was
/// refused. It holds a label the window words and colours, wraps it in the width the card gives it, and keeps room for two lines whatever it says,
/// so the window does not jump when a long message comes and goes. Padding 16 by 12, like a row's.</summary>
internal sealed class CardMessage : Control, ICardRow
{
    private readonly Label label;
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private bool showDivider;

    public CardMessage(Label label)
    {
        this.label = label;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        TabStop = false;
        label.AutoSize = true;
        label.UseMnemonic = false;
        label.BackColor = Color.Transparent;
        Controls.Add(label);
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

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool ShowDivider
    {
        get => showDivider;
        set
        {
            if (showDivider != value)
            {
                showDivider = value;
                Invalidate();
            }
        }
    }

    /// <summary>How tall the message is at <paramref name="dpi"/> given the height of its wrapped text and of one line: never under two
    /// lines, and the vertical padding.</summary>
    internal static int HeightAt(int textHeight, int lineHeight, int dpi) =>
        Math.Max(textHeight, 2 * lineHeight) + (2 * LogicalUnits.ToDevice(Spacing.M, dpi));

    private Size TextSize(int width)
    {
        int textWidth = Math.Max(1, width - (2 * LogicalUnits.ToDevice(Spacing.L, DeviceDpi)));
        SuspendLayout();
        label.MaximumSize = new Size(textWidth, 0);
        ResumeLayout(performLayout: false);
        return label.GetPreferredSize(new Size(textWidth, 0));
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 0 ? proposedSize.Width : Width;
        return new Size(width, HeightAt(TextSize(width).Height, label.Font.Height, DeviceDpi));
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Size text = TextSize(Width);
        label.SetBounds(LogicalUnits.ToDevice(Spacing.L, DeviceDpi), LogicalUnits.ToDevice(Spacing.M, DeviceDpi), text.Width, text.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (showDivider)
        {
            int stroke = Card.StrokeAt(DeviceDpi);
            using var brush = new SolidBrush(palette.CardStroke);
            e.Graphics.FillRectangle(brush, 0, Height - stroke, Width, stroke);
        }
    }
}
