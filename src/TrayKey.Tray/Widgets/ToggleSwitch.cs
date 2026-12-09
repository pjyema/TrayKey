// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>An on and off switch, the way Windows 11's Settings has them: a pill-shaped track 40 by 20 logical pixels with a round knob that sits at
/// the left when it is off and at the right when it is on, in the accent colour when on. Off, the track is outlined in the border colour and the
/// knob is the muted text colour; the knob grows from 12 to 14 under the pointer. Still a <see cref="CheckBox"/> underneath, so Space and a click
/// toggle it and Narrator says "check button" with its state; it has no text of its own, and its row gives it its name. It paints from the palette
/// it is handed, in the colour of whatever it sits on.</summary>
internal sealed class ToggleSwitch : CheckBox
{
    internal const int LogicalTrackWidth = 40;
    internal const int LogicalTrackHeight = 20;
    internal const int LogicalKnob = 12;
    internal const int LogicalKnobHovered = 14;

    /// <summary>Room round the track for the keyboard's focus ring.</summary>
    internal const int LogicalMargin = 2;

    private readonly PointerState pointer;
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public ToggleSwitch()
    {
        pointer = new PointerState(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        AutoSize = true;       // a row asks for its preferred size, which is the track and the room for the focus ring
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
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

    /// <summary>The track at <paramref name="dpi"/>.</summary>
    internal static Size TrackAt(int dpi) => new(LogicalUnits.ToDevice(LogicalTrackWidth, dpi), LogicalUnits.ToDevice(LogicalTrackHeight, dpi));

    /// <summary>The knob's diameter at <paramref name="dpi"/>, bigger under the pointer.</summary>
    internal static int KnobAt(bool hovered, int dpi) => LogicalUnits.ToDevice(hovered ? LogicalKnobHovered : LogicalKnob, dpi);

    /// <summary>The control: the track and the room for the focus ring round it.</summary>
    internal static Size PreferredAt(int dpi)
    {
        int margin = 2 * LogicalUnits.ToDevice(LogicalMargin, dpi);
        Size track = TrackAt(dpi);
        return new Size(track.Width + margin, track.Height + margin);
    }

    public override Size GetPreferredSize(Size proposedSize) => PreferredAt(DeviceDpi);

    protected override void OnEnabledChanged(EventArgs e)
    {
        pointer.Reset();
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        base.OnEnabledChanged(e);
    }

    /// <summary>Shows the switch as if the pointer were on it: for the snapshot tool and tests.</summary>
    internal void ShowAsPointedAt(bool hovered) => pointer.ShowAsPointedAt(hovered, pressed: false);

    private Color Ground()
    {
        for (Control? ancestor = Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ancestor.BackColor.A == 255)
            {
                return ancestor.BackColor;
            }
        }

        return palette.Card;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        Color ground = Ground();
        graphics.Clear(ground);

        float scale = DeviceDpi / 96f;
        Size trackSize = TrackAt(DeviceDpi);
        var track = new RectangleF((Width - trackSize.Width) / 2f, (Height - trackSize.Height) / 2f, trackSize.Width, trackSize.Height);
        float knob = KnobAt(Enabled && pointer.Hovered, DeviceDpi);
        float inset = (trackSize.Height - knob) / 2f;      // the knob is as far from the end as from the top
        float knobLeft = Checked ? track.Right - inset - knob : track.Left + inset;
        var knobBounds = new RectangleF(knobLeft, track.Top + inset, knob, knob);

        Color outline = palette.HighContrast ? palette.Text : palette.Border;
        Color trackFill = Checked ? palette.Accent : Color.Transparent;
        Color knobColour = Checked ? palette.AccentText : palette.MutedText;
        if (!Enabled)
        {
            trackFill = Checked ? ColourMath.Mix(palette.Accent, ground, 0.55) : Color.Transparent;
            outline = ColourMath.Mix(outline, ground, 0.5);
            knobColour = ColourMath.Mix(knobColour, ground, 0.55);
        }

        using (GraphicsPath pill = Shapes.RoundedRectangle(track, trackSize.Height / 2f))
        {
            if (trackFill != Color.Transparent)
            {
                using var fill = new SolidBrush(trackFill);
                graphics.FillPath(fill, pill);
            }

            if (!Checked || palette.HighContrast)
            {
                // the outline lies inside the track's edge, so it is the same size on or off: a pen is centred on its path, so the path is
                // drawn half the pen's width in (an inset pen is not honoured by GDI+ for a path)
                float width = Math.Max(1f, scale);
                RectangleF edge = RectangleF.Inflate(track, -width / 2, -width / 2);
                using GraphicsPath inside = Shapes.RoundedRectangle(edge, (trackSize.Height - width) / 2f);
                using var pen = new Pen(outline, width);
                graphics.DrawPath(pen, inside);
            }
        }

        using (var brush = new SolidBrush(knobColour))
        {
            graphics.FillEllipse(brush, knobBounds);
        }

        if (Focused && ShowFocusCues)
        {
            float ringWidth = Math.Max(1f, scale);
            RectangleF ring = RectangleF.Inflate(track, scale * 1.5f - (ringWidth / 2), scale * 1.5f - (ringWidth / 2));
            using GraphicsPath ringPath = Shapes.RoundedRectangle(ring, ring.Height / 2f);
            using var ringPen = new Pen(palette.Text, ringWidth);
            graphics.DrawPath(ringPen, ringPath);
        }
    }
}
