// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Animation;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>What shows while a song is dragged over a window that would open it: a ring in the accent colour round the whole client area and a
/// pill in the middle that says to let go. The control covers the client area but its <see cref="Control.Region"/> is only the ring and the pill,
/// so the content shows through everywhere else and nothing is painted with alpha. It is made once, hidden, and shown and hidden by its owner
/// from the drag's events; it lays nothing out (its parent's layout is held while it moves), and when motion is allowed it fades in on the
/// owner's frame clock, which then stops by itself. It paints from the palette it is handed.</summary>
internal sealed class DropCue : Control, IAnimated
{
    /// <summary>The ring's distance from the edge of the client area, in logical pixels.</summary>
    internal const int RingInset = 4;
    internal const int RingWidth = 2;
    internal const int RingRadius = 8;

    /// <summary>The pill's padding round its words, and its outline.</summary>
    internal const int PillPaddingX = 20;
    internal const int PillPaddingY = 10;
    internal const int PillStroke = 2;

    /// <summary>The time the cue takes to come in when motion is allowed.</summary>
    internal const double FadeSeconds = 0.12;

    private readonly FrameClock clock;
    private readonly Font font = Typeface.Of(Typeface.Body);
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private Rectangle pill;
    private string words = string.Empty;
    private TimeSpan? startedAt;
    private bool cued;     // not Visible: that reads false whenever the parent is hidden, which is when it must still be put away

    public DropCue(FrameClock clock)
    {
        this.clock = clock;
        Name = "DropCue";
        TabStop = false;
        Visible = false;
        Font = font;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    /// <summary>The palette of the ground the cue sits over; whoever shows it hands it again whenever the theme changes.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ThemePalette Palette
    {
        set
        {
            palette = value;
            Invalidate();
        }
    }

    /// <summary>How much of the cue's colour shows: 0 is the ground, 1 is the full cue. 1 at once when motion is off.</summary>
    internal double Fade { get; private set; }

    /// <summary>Where the pill is, in the control's own pixels.</summary>
    internal Rectangle PillBounds => pill;

    /// <summary>Whether the cue covers the point (in the control's own pixels): on the ring or the pill, never in the open middle.</summary>
    internal bool CoversPoint(Point point) => Region?.IsVisible(point) == true;

    /// <summary>Shows the cue over the whole client area of its parent, or hides it. With <paramref name="animate"/> it comes in over
    /// <see cref="FadeSeconds"/> on the clock; without, it is there at once and nothing runs.</summary>
    internal void Cue(bool on, bool animate)
    {
        if (Parent is not { } owner || on == cued)
        {
            return;
        }

        // The parent's layout is held while this moves: showing a cue is not a layout, and both its parents count theirs.
        owner.SuspendLayout();
        try
        {
            cued = on;
            if (on)
            {
                words = Strings.Analysis_DropCue;
                SetBounds(0, 0, owner.ClientSize.Width, owner.ClientSize.Height);
                Fade = animate ? 0 : 1;
                startedAt = null;
                BuildRegion();
                Visible = true;
                BringToFront();
            }
            else
            {
                Visible = false;
            }
        }
        finally
        {
            owner.ResumeLayout(performLayout: false);
        }

        if (on && animate)
        {
            clock.Wake();
        }
    }

    public bool Step(TimeSpan now)
    {
        if (!cued || Fade >= 1)
        {
            return false;
        }

        startedAt ??= now;
        Fade = Math.Min(1, (now - startedAt.Value).TotalSeconds / FadeSeconds);
        Invalidate();
        return Fade < 1;
    }

    /// <summary>The ring and the pill as the shape of the control, made when the cue is shown (the size, the DPI and the words may have changed
    /// since the last time).</summary>
    private void BuildRegion()
    {
        int dpi = DeviceDpi;
        int inset = LogicalUnits.ToDevice(RingInset, dpi);
        int width = LogicalUnits.ToDevice(RingWidth, dpi);
        int radius = LogicalUnits.ToDevice(RingRadius, dpi);
        var outer = new Rectangle(inset, inset, ClientSize.Width - (2 * inset), ClientSize.Height - (2 * inset));

        Size text = TextRenderer.MeasureText(words, Font, Size.Empty, MeasureFlags);
        int room = ClientSize.Width - (2 * (inset + width + radius));
        int pillWidth = Math.Min(text.Width + (2 * LogicalUnits.ToDevice(PillPaddingX, dpi)), Math.Max(0, room));
        int pillHeight = text.Height + (2 * LogicalUnits.ToDevice(PillPaddingY, dpi));
        pill = new Rectangle((ClientSize.Width - pillWidth) / 2, (ClientSize.Height - pillHeight) / 2, pillWidth, pillHeight);

        using GraphicsPath ring = Ring(outer, width, radius);
        var region = new Region(ring);
        using var pillRegion = new Region(Shapes.RoundedRectangle(pill, pill.Height / 2));
        region.Union(pillRegion);
        Region?.Dispose();
        Region = region;
    }

    /// <summary>The band between the outer rounded rectangle and the one <paramref name="width"/> inside it.</summary>
    private static GraphicsPath Ring(Rectangle outer, int width, int radius)
    {
        var ring = new GraphicsPath(FillMode.Alternate);
        using GraphicsPath outside = Shapes.RoundedRectangle(outer, radius);
        using GraphicsPath inside = Shapes.RoundedRectangle(Rectangle.Inflate(outer, -width, -width), Math.Max(0, radius - width));
        ring.AddPath(outside, connect: false);
        ring.AddPath(inside, connect: false);
        return ring;
    }

    private const TextFormatFlags MeasureFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    private const TextFormatFlags Flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    protected override void OnPaint(PaintEventArgs e)
    {
        Color ground = palette.Surface;
        Color ring = ColourMath.Mix(ground, palette.Accent, Fade);
        Color fill = ColourMath.Mix(ground, palette.Card, Fade);
        Color text = ColourMath.Mix(ground, palette.Text, Fade);
        Graphics g = e.Graphics;
        g.Clear(ring);          // the region is the ring and the pill's rim: all of it is the accent, and the pill's face is drawn over it

        if (pill.Width <= 0)
        {
            return;
        }

        int stroke = LogicalUnits.ToDevice(PillStroke, DeviceDpi);
        Rectangle face = Rectangle.Inflate(pill, -stroke, -stroke);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath facePath = Shapes.RoundedRectangle(face, face.Height / 2);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, facePath);
        TextRenderer.DrawText(g, words, Font, face, text, fill, Flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Region?.Dispose();
            font.Dispose();
        }

        base.Dispose(disposing);
    }
}
