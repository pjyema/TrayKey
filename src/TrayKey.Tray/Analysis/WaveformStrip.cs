// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Song;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <summary>The outline of the whole song across the window's width, with the key sections as a coloured band under it and a playhead (unused
/// until playback exists). A press or a drag on it asks to seek to that time (<see cref="SeekRequested"/>). A box round the part of the song
/// the chord timeline is showing (<see cref="SetView"/>), with a light tint under the outline, makes the two one picture. The outline is
/// reduced to one lowest and highest value for each pixel column when the width or the song changes, never in a paint. Painted from its
/// palette.</summary>
internal sealed class WaveformStrip : Control
{
    private const int LogicalWaveHeight = 56;
    private const int LogicalBandHeight = 8;
    private const int LogicalGap = 2;
    private const int LogicalStroke = 2;
    private const int LogicalKeyline = 1;
    private const int LogicalMinimumFrame = 8;         // the narrowest the box is drawn: a sliver of a long song is still a box, not a hair
    private const double TintShare = 0.14;             // of the accent in the surface under the outline, so the outline keeps its contrast

    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private Waveform? waveform;
    private IReadOnlyList<KeySection> sections = [];
    private double duration;
    private (float[] Min, float[] Max) columns = ([], []);
    private double playhead = -1;
    private double viewStart;
    private double viewEnd;

    public WaveformStrip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw
            | ControlStyles.Opaque, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
    }

    /// <summary>The person pressed or dragged on the strip: the time, in seconds, they pointed at.</summary>
    public event EventHandler<double>? SeekRequested;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            BackColor = value.Surface;
            Invalidate();
        }
    }

    /// <summary>Where the song is playing, in seconds; negative for nowhere (nothing draws it).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public double PlayheadSeconds
    {
        get => playhead;
        set
        {
            int before = PlayheadX(playhead);
            playhead = value;
            int after = PlayheadX(value);
            if (before != after)
            {
                int margin = LogicalToDeviceUnits(3);
                foreach (int x in new[] { before, after })
                {
                    Invalidate(new Rectangle(x - margin, 0, 2 * margin, Height));
                }
            }
        }
    }

    private int PlayheadX(double seconds) => seconds >= 0 && duration > 0 ? (int)Math.Round(seconds / duration * Width) : -10_000;

    /// <summary>The frame as it is drawn now, in the strip's pixels; none when there is no song or the timeline has no view of it.</summary>
    internal Rectangle? Frame => FrameOf(viewStart, viewEnd, duration, Width, FrameHeight, MinimumFrameWidth);

    private int Stroke => Math.Max(1, LogicalToDeviceUnits(LogicalStroke));

    private int Keyline => Math.Max(1, LogicalToDeviceUnits(LogicalKeyline));

    private int FrameHeight => LogicalToDeviceUnits(LogicalWaveHeight + LogicalGap + LogicalBandHeight);

    private int MinimumFrameWidth => Math.Max((2 * (Stroke + Keyline)) + 1, LogicalToDeviceUnits(LogicalMinimumFrame));

    /// <summary>The part of the song the timeline shows, in seconds. The box moves to it, and only what changed is repainted: the edges of the old
    /// and the new box, and the columns of tint one has and the other has not; a view that leaves the box where it was repaints nothing.</summary>
    public void SetView(double startSeconds, double endSeconds)
    {
        Rectangle? before = Frame;
        viewStart = startSeconds;
        viewEnd = endSeconds;
        Rectangle? after = Frame;
        if (before == after)
        {
            return;
        }

        foreach (Rectangle area in Changed(before, after, Stroke + Keyline, new Rectangle(0, 0, Width, Height)))
        {
            Invalidate(area);
        }
    }

    /// <summary>What a move of the box from <paramref name="before"/> to <paramref name="after"/> changes, each clipped to <paramref name="bounds"/>:
    /// the edges of both (with the keyline outside them, <paramref name="reach"/> pixels thick in all) and the columns of tint only one of them
    /// covers.
    /// Never the middle of both.</summary>
    internal static IReadOnlyList<Rectangle> Changed(Rectangle? before, Rectangle? after, int reach, Rectangle bounds)
    {
        var areas = new List<Rectangle>();
        foreach (Rectangle? frame in new[] { before, after })
        {
            if (frame is { } box)
            {
                areas.AddRange(Edges(Rectangle.Inflate(box, reach, reach), 2 * reach));
            }
        }

        if (before is { } old && after is { } now)
        {
            int left = Math.Min(old.Left, now.Left), right = Math.Max(old.Right, now.Right);
            int innerLeft = Math.Max(old.Left, now.Left), innerRight = Math.Min(old.Right, now.Right);
            if (innerLeft >= innerRight)
            {
                areas.Add(old);
                areas.Add(now);
            }
            else
            {
                areas.Add(new Rectangle(left, old.Y, innerLeft - left, old.Height));
                areas.Add(new Rectangle(innerRight, old.Y, right - innerRight, old.Height));
            }
        }
        else if ((before ?? after) is { } only)
        {
            areas.Add(only);
        }

        return [.. areas.Select(area => Rectangle.Intersect(area, bounds)).Where(area => !area.IsEmpty)];
    }

    /// <summary>The key sections the band under the outline shows.</summary>
    internal IReadOnlyList<KeySection> Sections => sections;

    public void Set(Waveform? outline, IReadOnlyList<KeySection> keySections, double durationSeconds)
    {
        waveform = outline;
        sections = keySections;
        duration = durationSeconds;
        viewStart = viewEnd = 0;       // the timeline says which part of this song it shows
        Reduce();
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize) =>
        new(Math.Max(proposedSize.Width, 0), LogicalToDeviceUnits(LogicalWaveHeight + LogicalGap + LogicalBandHeight));

    /// <summary>One lowest and highest sample for each of <paramref name="width"/> columns, from the buckets that fall in each (never empty:
    /// a column between two buckets takes the nearer one).</summary>
    internal static (float[] Min, float[] Max) Reduce(Waveform outline, int width)
    {
        var min = new float[Math.Max(0, width)];
        var max = new float[Math.Max(0, width)];
        int count = outline.Min.Length;
        if (count == 0 || width <= 0)
        {
            return (min, max);
        }

        for (int x = 0; x < width; x++)
        {
            int start = Math.Min(count - 1, (int)((long)x * count / width));
            int end = Math.Max(start + 1, (int)((long)(x + 1) * count / width));
            float low = float.MaxValue;
            float high = float.MinValue;
            for (int bucket = start; bucket < Math.Min(end, count); bucket++)
            {
                low = Math.Min(low, outline.Min[bucket]);
                high = Math.Max(high, outline.Max[bucket]);
            }

            min[x] = low;
            max[x] = high;
        }

        return (min, max);
    }

    /// <summary>Where the box is for the part of the song from <paramref name="startSeconds"/> to <paramref name="endSeconds"/>: as wide as that
    /// part is of the strip, the whole strip when it is the whole song, and never under <paramref name="minimumWidth"/>, so a sliver of a long song
    /// can still be seen (widened about its middle, and kept inside the strip), and as tall as the strip's content. None when there is no song, no
    /// view or no room.</summary>
    internal static Rectangle? FrameOf(
        double startSeconds, double endSeconds, double durationSeconds, int width, int height, int minimumWidth = 3)
    {
        if (durationSeconds <= 0 || width <= 0 || height <= 0 || endSeconds <= startSeconds)
        {
            return null;
        }

        int left = (int)Math.Round(Math.Clamp(startSeconds / durationSeconds, 0, 1) * width);
        int right = (int)Math.Round(Math.Clamp(endSeconds / durationSeconds, 0, 1) * width);
        int span = Math.Min(width, Math.Max(minimumWidth, right - left));
        return new Rectangle(Math.Clamp(((left + right) / 2) - (span / 2), 0, width - span), 0, span, height);
    }

    /// <summary>The four strips that make a frame <paramref name="thickness"/> thick inside <paramref name="frame"/>, none over another: the top
    /// and the foot across, the sides between them.</summary>
    internal static Rectangle[] Edges(Rectangle frame, int thickness)
    {
        int side = Math.Max(0, frame.Height - (2 * thickness));
        return
        [
            new Rectangle(frame.X, frame.Y, frame.Width, thickness),
            new Rectangle(frame.X, frame.Bottom - thickness, frame.Width, thickness),
            new Rectangle(frame.X, frame.Y + thickness, thickness, side),
            new Rectangle(frame.Right - thickness, frame.Y + thickness, thickness, side),
        ];
    }

    /// <summary>The time at column <paramref name="x"/> of a strip <paramref name="width"/> wide, kept inside the song.</summary>
    internal static double TimeAt(int x, int width, double durationSeconds) =>
        width <= 0 ? 0 : Math.Clamp((double)x / width, 0, 1) * durationSeconds;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Reduce();
    }

    private void Reduce() => columns = waveform is null ? ([], []) : Reduce(waveform, Math.Max(1, ClientSize.Width));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Seek(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Seek(e);
    }

    private void Seek(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && duration > 0)
        {
            SeekRequested?.Invoke(this, TimeAt(e.X, Width, duration));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(palette.Surface);
        if (Frame is { } box && !palette.HighContrast)
        {
            using var tint = new SolidBrush(ColourMath.Mix(palette.Surface, palette.Accent, TintShare));
            g.FillRectangle(tint, box);
        }

        int wave = LogicalToDeviceUnits(LogicalWaveHeight);
        int middle = wave / 2;
        float scale = middle - 1;
        using (var pen = new Pen(palette.MutedText))
        {
            for (int x = 0; x < columns.Min.Length && x < Width; x++)
            {
                float top = Math.Clamp(columns.Max[x], -1f, 1f);
                float bottom = Math.Clamp(columns.Min[x], -1f, 1f);
                g.DrawLine(pen, x, middle - (top * scale) - 0.5f, x, middle - (bottom * scale) + 0.5f);
            }
        }

        int bandTop = wave + LogicalToDeviceUnits(LogicalGap);
        int bandHeight = LogicalToDeviceUnits(LogicalBandHeight);
        foreach (KeySection section in sections)
        {
            int left = (int)Math.Round(section.StartSeconds / Math.Max(duration, 1e-9) * Width);
            int right = (int)Math.Round(section.EndSeconds / Math.Max(duration, 1e-9) * Width);
            using var brush = new SolidBrush(palette.HighContrast ? palette.Accent : CamelotBadge.ColourOf(section.Key));
            g.FillRectangle(brush, left, bandTop, Math.Max(1, right - left), bandHeight);
        }

        if (Frame is { } frame)
        {
            // Opaque and in whole pixels, so that the edges are exact whatever the DPI: the text colour, with a hair of the surface colour each
            // side of it so that it parts from the outline's lines, under the playhead.
            using var keyline = new SolidBrush(palette.Surface);
            g.FillRectangles(keyline, Edges(Rectangle.Inflate(frame, Keyline, Keyline), Keyline));
            g.FillRectangles(keyline, Edges(Rectangle.Inflate(frame, -Stroke, -Stroke), Keyline));
            using var brush = new SolidBrush(palette.Text);
            g.FillRectangles(brush, Edges(frame, Stroke));
        }

        if (playhead >= 0 && duration > 0)
        {
            // The text colour, as the timeline's and the tempo lane's lines: the accent can vanish on a block of its own hue.
            using var line = new Pen(palette.Text, Math.Max(1, LogicalToDeviceUnits(2)));
            int x = (int)Math.Round(playhead / duration * Width);
            g.DrawLine(line, x, 0, x, bandTop + bandHeight);
        }
    }
}
