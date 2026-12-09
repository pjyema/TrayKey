// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A button the way Windows 11 draws one: a softly filled rounded rectangle (radius 4) that lightens under the pointer, in the accent
/// colour for the <see cref="FluentButtonKind.Accent"/> kind, with a focus ring for the keyboard. Always 32 logical pixels high and as
/// wide as its text and padding, at least <see cref="MinimumLogicalWidth"/>. Still a real <see cref="Button"/>, so Narrator, Tab, Space
/// and Enter work; the colours come from the palette it is handed, so nothing here reads the registry while painting, and its corners are
/// painted in the colour of whatever it sits on.</summary>
internal sealed class FluentButton : Button
{
    internal const int LogicalHeight = 32;
    internal const int LogicalPadding = 12;

    private readonly PointerState pointer;
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private FluentButtonKind kind;
    private int minimumLogicalWidth;

    public FluentButton()
    {
        pointer = new PointerState(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        FlatStyle = FlatStyle.Flat;
        AutoSize = true;     // so a layout asks GetPreferredSize instead of taking the size it happens to have
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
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
    public FluentButtonKind Kind
    {
        get => kind;
        set
        {
            kind = value;
            Invalidate();
        }
    }

    /// <summary>The least width, in logical pixels: 96 for a dialog's buttons, the panel's own small ones less.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int MinimumLogicalWidth
    {
        get => minimumLogicalWidth;
        set
        {
            minimumLogicalWidth = value;
            Parent?.PerformLayout(this, nameof(MinimumLogicalWidth));
            Invalidate();
        }
    }

    /// <summary>What a button measures at <paramref name="dpi"/>, given the width of its text in device pixels: the padding either side of
    /// the text, but not under <paramref name="minimumLogicalWidth"/>, and 32 logical high.</summary>
    internal static Size PreferredAt(int textWidth, int minimumLogicalWidth, int dpi) => new(
        Math.Max(LogicalUnits.ToDevice(minimumLogicalWidth, dpi), textWidth + (2 * LogicalUnits.ToDevice(LogicalPadding, dpi))),
        LogicalUnits.ToDevice(LogicalHeight, dpi));

    public override Size GetPreferredSize(Size proposedSize)
    {
        // the padding is the button's, not the text renderer's
        const TextFormatFlags Tight = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        int textWidth = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text, Font, Size.Empty, Tight).Width;
        return PreferredAt(textWidth, minimumLogicalWidth, DeviceDpi);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        pointer.Reset();
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        base.OnEnabledChanged(e);
    }

    /// <summary>Shows the button as if the pointer were on it (and pressing it): for the snapshot tool and tests.</summary>
    internal void ShowAsPointedAt(bool hovered, bool pressed) => pointer.ShowAsPointedAt(hovered, pressed);

    /// <summary>The colour of what the button sits on, which its rounded corners are painted in: the nearest ancestor that paints an opaque
    /// colour, else the palette's surface.</summary>
    private Color Ground()
    {
        for (Control? ancestor = Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ancestor.BackColor.A == 255)
            {
                return ancestor.BackColor;
            }
        }

        return palette.Surface;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color ground = Ground();
        graphics.Clear(ground);

        float scale = DeviceDpi / 96f;
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

        bool accent = kind == FluentButtonKind.Accent;
        (Color fill, Color text) = accent ? AccentColours(ground) : StandardColours(ground);

        using (GraphicsPath path = Shapes.RoundedRectangle(bounds, LogicalUnits.ToDevice((float)Radius.Control, DeviceDpi)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(palette.HighContrast ? palette.Text : palette.Border, Math.Max(1f, scale)))
        {
            graphics.FillPath(brush, path);
            if (Enabled && (!accent || palette.HighContrast))
            {
                graphics.DrawPath(pen, path);
            }
        }

        TextRenderer.DrawText(
            graphics, Text, Font, ClientRectangle, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

        if (Focused && ShowFocusCues)
        {
            // Inset from the edge. The plain button's ring is the accent, which has 3:1 against the surface by construction; the accent
            // button's is the text colour its fill reads with, which has 4.5:1 against that fill.
            using GraphicsPath ring = Shapes.RoundedRectangle(RectangleF.Inflate(bounds, -2 * scale, -2 * scale), 3 * scale);
            using var pen = new Pen(accent && Enabled ? palette.AccentText : palette.Accent, Math.Max(2f, 2 * scale));
            graphics.DrawPath(pen, ring);
        }
    }

    private (Color Fill, Color Text) StandardColours(Color ground) => (
        !Enabled ? ground : pointer.Pressed ? palette.FillPressed : pointer.Hovered ? palette.FillHover : palette.Fill,
        !Enabled ? ColourMath.Mix(palette.MutedText, ground, 0.45) : pointer.Lit ? palette.HoverText : palette.Text);

    /// <summary>The accent kind: the person's accent, a tenth less under the pointer and a fifth less pressed (Windows 11's own steps), with
    /// the text that reads on it (high contrast's own, in high contrast). Disabled, it is a faint grey, since a button with no fill at all
    /// would not look like one.</summary>
    private (Color Fill, Color Text) AccentColours(Color ground)
    {
        if (!Enabled)
        {
            return (ColourMath.Mix(ground, palette.MutedText, 0.15), ColourMath.Mix(palette.MutedText, ground, 0.45));
        }

        Color fill = pointer.Pressed ? ColourMath.Mix(palette.Accent, ground, 0.2)
            : pointer.Hovered ? ColourMath.Mix(palette.Accent, ground, 0.1)
            : palette.Accent;
        return (fill, fill == palette.Accent || palette.HighContrast ? palette.AccentText : ColourMath.ReadableOn(fill));
    }
}
