// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using TrayKey.Tray.Animation;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Flyout;

/// <summary>Twelve bars, one for each note, as tall as the note was heard, with the notes of the detected key's scale in colour and the rest in
/// grey. The bars glide to a new height instead of jumping.</summary>
/// <remarks>
/// It is here so a person can check the key against the notes themselves: a loud grey bar is a note the key does not contain that the
/// music keeps playing. The tonic's label is bold and underlined, so the highlight is never the only cue. It is a
/// <see cref="BufferedSurface"/>: <b>the still layer</b> (the rails, the labels and the tonic's underline) is drawn once into a bitmap and
/// again only when the size, the palette, the spelling or the colours change; <b>a frame</b> moves only the bars whose height in pixels
/// changed, each restored from the still layer, its body filled as a plain rectangle and its rounded ends copied from a cached cap, so
/// nothing on a frame lays anything out or allocates a path. Motion is on only when the panel says so (<see cref="Animate"/>); off, a bar
/// jumps to its height. <b>Live notes.</b> The bars are the 15 s profile the key rests on (<see cref="Set"/>) until the live notes arrive
/// (<see cref="SetLive"/>: the last three seconds, five times a second), and then follow those; a live profile older than a second, or
/// none, and they are the 15 s profile again. A bar is one clean shape, as tall as its note and nothing else.
/// </remarks>
internal sealed class NotesView : BufferedSurface, IAnimated, IOwnsDpiFonts
{
    private Font labelFont = Typeface.Of(Typeface.Caption);
    private Font tonicFont = Typeface.Of(Typeface.Caption, FontStyle.Bold);
    private readonly FrameClock clock;

    private static readonly TimeSpan LiveFreshFor = TimeSpan.FromSeconds(1);

    private readonly float[] shown = new float[PitchProfile.Count];

    private readonly float[] velocity = new float[PitchProfile.Count];

    private readonly float[] target = new float[PitchProfile.Count];

    private readonly float[] longStrength = new float[PitchProfile.Count];

    private readonly float[] liveStrength = new float[PitchProfile.Count];
    private bool hasLive;
    private TimeSpan liveAt;

    private IReadOnlyList<NoteBar> bars = NotesModel.Bars(null, null);
    private Color? highlight;          // the key's wheel colour once there is one; until then the person's accent
    private bool dimmed;
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private bool animate;
    private bool moving;
    private TimeSpan? lastStep;

    private bool stillDirty = true;
    private Size builtSize;
    private int builtDpi;
    private Geometry layout;
    private Bitmap? still;
    private Bitmap? scaleCap;
    private Bitmap? greyCap;
    private SolidBrush? scaleBrush;
    private SolidBrush? greyBrush;

    public NotesView(FrameClock frameClock)
    {
        clock = frameClock;
        TabStop = false;
        AccessibleRole = AccessibleRole.Chart;
        ApplyText();
    }

    public void ApplyText() => AccessibleName = Strings.Notes_ViewName;

    private readonly record struct Geometry(bool Usable, int Top, int Area, int BarWidth, int Radius, float Column, int LabelHeight, float Scale)
    {
        public int Bottom => Top + Area;

        public int BarX(int index) => (int)Math.Round((index * Column) + ((Column - BarWidth) / 2));
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            stillDirty = true;
            RedrawAll();
        }
    }

    /// <summary>Whether the bars move. Off, they jump to their height; turning it off mid-motion lets them land at once. The panel sets it
    /// from the person's setting and Windows' <i>Animation effects</i>.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Animate
    {
        get => animate;
        set
        {
            if (animate == value)
            {
                return;
            }

            animate = value;
            if (!value)
            {
                hasLive = false;
                Land();
            }
        }
    }

    internal IReadOnlyList<float> ShownForTest => shown;

    internal bool FollowsLiveNotesForTest => hasLive;

    internal Rectangle BarBoundsForTest(int index) => new(layout.BarX(index), layout.Top, layout.BarWidth, layout.Area);

    /// <summary>Sets what is drawn: <paramref name="highlightColour"/> is the key's wheel colour, <paramref name="dim"/> greys the lot
    /// while nothing is playing, <paramref name="description"/> is the view in words for a screen reader.</summary>
    public void Set(IReadOnlyList<NoteBar> newBars, Color highlightColour, bool dim, string description)
    {
        AccessibleDescription = description;
        bool sameLook = highlightColour == highlight && dim == dimmed && SameLook(newBars);
        bool sameHeights = SameHeights(newBars);
        if (sameLook && sameHeights)
        {
            return;
        }

        (bars, highlight, dimmed) = (newBars, highlightColour, dim);
        for (int i = 0; i < longStrength.Length; i++)
        {
            longStrength[i] = newBars[i].Strength;
        }

        RecomputeTargets();

        if (!sameLook)
        {
            stillDirty = true;      // a new spelling, tonic or colour: the still layer is drawn again
        }

        if (animate)
        {
            if (!sameLook)
            {
                RedrawAll();        // the bars keep the heights they are at, in their new colours
            }

            Begin();
        }
        else
        {
            Land();
        }
    }

    /// <summary>The notes of the last three seconds, five times a second, or none (<c>null</c>: nothing playing, or not yet enough music). While
    /// they keep coming the bars follow them; stop, and after a second the bars are the 15 s profile again. Ignored when motion is off.</summary>
    public void SetLive(PitchProfile? live)
    {
        if (!animate)
        {
            hasLive = false;
            return;
        }

        if (live is null)
        {
            if (!hasLive)
            {
                return;
            }

            hasLive = false;
        }
        else
        {
            for (int i = 0; i < liveStrength.Length; i++)
            {
                liveStrength[i] = live[i];
            }

            hasLive = true;
            liveAt = clock.Now;
        }

        RecomputeTargets();
        Begin();
    }

    internal long BarsDrawn { get; private set; }

    /// <summary>One frame: every bar closer to where it is going, and only those that moved a pixel drawn again. Returns whether any bar
    /// has yet to arrive.</summary>
    public bool Step(TimeSpan now)
    {
        if (!moving || !Visible || !EnsureBuffer())
        {
            moving = false;
            lastStep = null;
            return false;
        }

        double seconds = lastStep is { } last ? (now - last).TotalSeconds : 0;
        lastStep = now;
        if (hasLive && now - liveAt > LiveFreshFor)
        {
            hasLive = false;        // the live stream went quiet: the bars are the 15 s profile again
            RecomputeTargets();
        }

        bool arriving = false;
        for (int i = 0; i < shown.Length; i++)
        {
            int before = HeightOf(shown[i]);
            (shown[i], velocity[i]) = Easing.Spring(shown[i], velocity[i], target[i], seconds);
            shown[i] = Math.Clamp(shown[i], 0, 1);      // a spring can go a hair past its target when the target moves; never outside the rail
            arriving |= shown[i] != target[i] || velocity[i] != 0;
            int after = HeightOf(shown[i]);
            if (after != before)
            {
                DrawBarChange(i, before, after);
            }
        }

        // While live notes keep coming there is always a next frame to come: it is how a stream that stops is noticed.
        if (!arriving && !hasLive)
        {
            moving = false;
            lastStep = null;
        }

        return arriving || hasLive;
    }

    /// <summary>The panel was hidden: nothing is moving any more, and the live stream starts over when it opens. The panel says so itself because a
    /// form that is hidden does not reliably raise
    /// <see cref="OnVisibleChanged"/> for its children.</summary>
    internal void PanelHidden()
    {
        moving = false;
        lastStep = null;
        hasLive = false;
        Array.Clear(velocity);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        moving = false;
        lastStep = null;
        if (!Visible)
        {
            hasLive = false;        // the live stream is only followed while the panel is up: it starts over when it opens
            return;
        }

        // Shown (the panel opened, or the notes came back): the bars rise from nothing to what they are, when they may move.
        if (animate)
        {
            Array.Clear(shown);
            Array.Clear(velocity);
            if (HasBuffer)
            {
                RedrawAll();
            }

            Begin();
        }
        else
        {
            Land();
        }
    }

    public void ScaleFonts(float factor)
    {
        (Font oldLabel, Font oldTonic) = (labelFont, tonicFont);
        labelFont = DpiFonts.Scaled(oldLabel, factor);
        tonicFont = DpiFonts.Scaled(oldTonic, factor);
        oldLabel.Dispose();
        oldTonic.Dispose();
        stillDirty = true;      // the labels are in the still layer, and the row's height is measured from them
        RedrawAll();
    }

    protected override void Redraw()
    {
        if (stillDirty || still is null || builtSize != Size || builtDpi != DeviceDpi)
        {
            BuildStill();
        }

        Graphics canvas = Canvas;
        canvas.CompositingMode = CompositingMode.SourceCopy;
        if (still is null)
        {
            canvas.Clear(palette.Surface);      // too small to draw bars into: the surface, and nothing else
            return;
        }

        canvas.DrawImage(still, new Rectangle(0, 0, still.Width, still.Height), new Rectangle(0, 0, still.Width, still.Height), GraphicsUnit.Pixel);
        for (int i = 0; i < shown.Length; i++)
        {
            DrawFill(i);
        }
    }

    private void Begin()
    {
        if (shown.AsSpan().SequenceEqual(target) && !hasLive)
        {
            return;
        }

        if (!moving)
        {
            moving = true;
            lastStep = clock.Now;      // motion is worked out from the time that passes, from here
        }

        clock.Wake();
    }

    private void Land()
    {
        moving = false;
        lastStep = null;
        RecomputeTargets();
        Array.Copy(target, shown, shown.Length);
        Array.Clear(velocity);
        RedrawAll();
    }

    private void RecomputeTargets() => Array.Copy(hasLive && animate ? liveStrength : longStrength, target, target.Length);

    private bool SameHeights(IReadOnlyList<NoteBar> other)
    {
        for (int i = 0; i < target.Length; i++)
        {
            if (other[i].Strength != longStrength[i])
            {
                return false;
            }
        }

        return true;
    }

    private bool SameLook(IReadOnlyList<NoteBar> other)
    {
        for (int i = 0; i < bars.Count; i++)
        {
            if (other[i].Label != bars[i].Label || other[i].InScale != bars[i].InScale || other[i].IsTonic != bars[i].IsTonic)
            {
                return false;
            }
        }

        return true;
    }

    private int HeightOf(float strength) =>
        strength <= 0 || !layout.Usable ? 0 : (int)Math.Round(strength * layout.Area);

    // A label as wide as the widest the bars carry (a note with its sharp), to measure the row's height by.
    private static readonly string SampleLabel = "C♯";

    private Geometry Measure()
    {
        float scale = DeviceDpi / 96f;
        int labelHeight = TextRenderer.MeasureText(SampleLabel, labelFont).Height + (int)(4 * scale);
        int top = (int)Math.Round(1 * scale);
        int area = (int)(Height - labelHeight - (2 * scale));
        if (area < 8 * scale || Width < 12 * 8)
        {
            return default;
        }

        float column = Width / (float)bars.Count;
        int barWidth = (int)Math.Round(Math.Min(column * 0.56f, 22 * scale));
        int radius = (int)Math.Round(Math.Min(barWidth / 2f, 3 * scale));
        return new Geometry(true, top, area, barWidth, radius, column, labelHeight, scale);
    }

    private void BuildStill()
    {
        FreeStill();
        builtSize = Size;
        builtDpi = DeviceDpi;
        stillDirty = false;
        layout = Measure();
        if (!layout.Usable)
        {
            return;
        }

        float fade = dimmed ? 0.55f : 0f;
        Color trackColour = ColourMath.Mix(palette.Surface, palette.MutedText, 0.10);
        Color greyBar = ColourMath.Mix(palette.MutedText, palette.Surface, fade);
        // High contrast has no wheel colours: the notes of the scale are the system's highlight.
        Color scaleColour = palette.HighContrast ? palette.Accent : highlight ?? palette.Accent;
        Color scaleBar = ColourMath.Mix(ColourMath.EnsureContrast(scaleColour, palette.Surface, 3.0), palette.Surface, fade);
        scaleBrush = new SolidBrush(scaleBar);
        greyBrush = new SolidBrush(greyBar);

        still = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(still))
        {
            g.Clear(palette.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var track = new SolidBrush(trackColour);
            for (int i = 0; i < bars.Count; i++)
            {
                NoteBar bar = bars[i];
                using (GraphicsPath rail = Shapes.RoundedRectangle(new RectangleF(layout.BarX(i), layout.Top, layout.BarWidth, layout.Area),
                    layout.Radius))
                {
                    g.FillPath(track, rail);
                }

                var labelBox = new Rectangle((int)(i * layout.Column), (int)(layout.Area + (3 * layout.Scale)), (int)Math.Ceiling(layout.Column),
                    layout.LabelHeight);
                Color labelColour = ColourMath.Mix(bar.InScale ? palette.Text : palette.MutedText, palette.Surface, fade);
                TextRenderer.DrawText(
                    g, bar.Label, bar.IsTonic ? tonicFont : labelFont, labelBox, labelColour, palette.Surface,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
                        | TextFormatFlags.SingleLine);

                if (bar.IsTonic)
                {
                    float underlineWidth = Math.Min(layout.Column * 0.5f, 16 * layout.Scale);
                    using var pen = new Pen(scaleBar, Math.Max(2f, 2 * layout.Scale));
                    float y = Height - (1.5f * layout.Scale);
                    float centre = (i * layout.Column) + (layout.Column / 2);
                    g.DrawLine(pen, centre - (underlineWidth / 2), y, centre + (underlineWidth / 2), y);
                }
            }
        }

        MakeOpaque(still);
        scaleCap = MakeCap(scaleBar);
        greyCap = MakeCap(greyBar);
    }

    /// <summary>GDI text (<see cref="TextRenderer"/>) writes no alpha into a bitmap that has some, and a pixel with colour and no alpha is
    /// not valid premultiplied: the layer is opaque by design, so make it so before it is copied.</summary>
    private static void MakeOpaque(Bitmap bitmap)
    {
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int[] pixels = new int[data.Stride / 4 * data.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] |= unchecked((int)0xFF000000);
            }

            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private Bitmap MakeCap(Color colour)
    {
        var cap = new Bitmap(layout.BarWidth, Math.Max(1, layout.Radius * 2), PixelFormat.Format32bppPArgb);
        using Graphics g = Graphics.FromImage(cap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(colour);
        using GraphicsPath whole = Shapes.RoundedRectangle(new RectangleF(0, 0, cap.Width, cap.Height), layout.Radius);
        g.FillPath(brush, whole);
        return cap;
    }

    /// <summary>Draws the bar again after it moved from <paramref name="oldHeight"/> to <paramref name="newHeight"/> pixels. When both are
    /// tall enough to have a body, only the rows between the two tops (and the cap's depth below the lower one) can differ from what is
    /// drawn: those are restored from the still layer and the body and top cap drawn into them, as <see cref="DrawBar"/> would draw the
    /// whole bar; the rest of the bar is what it was. A stub shorter than its two rounded ends is redrawn whole.</summary>
    private void DrawBarChange(int index, int oldHeight, int newHeight)
    {
        int ends = layout.Radius * 2;
        if (oldHeight < ends || newHeight < ends || scaleBrush is null || greyBrush is null || scaleCap is null || greyCap is null)
        {
            DrawBar(index);
            return;
        }

        if (!layout.Usable || still is null)
        {
            return;
        }

        BarsDrawn++;
        int x = layout.BarX(index);
        int top = layout.Bottom - newHeight;
        int bandTop = Math.Min(top, layout.Bottom - oldHeight);
        int bandBottom = Math.Max(top, layout.Bottom - oldHeight) + layout.Radius;
        var band = Rectangle.Intersect(new Rectangle(x - 1, bandTop, layout.BarWidth + 2, bandBottom - bandTop), new Rectangle(0, 0, still.Width,
            still.Height));
        Graphics g = Canvas;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(still, band, band, GraphicsUnit.Pixel);
        bool inScale = bars[index].InScale;
        int bodyTop = Math.Max(top + layout.Radius, bandTop);
        int bodyBottom = Math.Min(layout.Bottom - layout.Radius, bandBottom);
        g.SmoothingMode = SmoothingMode.None;
        if (bodyBottom > bodyTop)
        {
            g.FillRectangle(inScale ? scaleBrush : greyBrush, x, bodyTop, layout.BarWidth, bodyBottom - bodyTop);
        }

        g.CompositingMode = CompositingMode.SourceOver;
        g.DrawImage(inScale ? scaleCap : greyCap, new Rectangle(x, top, layout.BarWidth, layout.Radius), new Rectangle(0, 0, layout.BarWidth,
            layout.Radius),
            GraphicsUnit.Pixel);
        Invalidate(band);
    }

    /// <summary>Draws every bar again from nothing, for a test that compares what the frames left on screen with a fresh draw.</summary>
    internal void RedrawForTest()
    {
        if (EnsureBuffer())
        {
            Redraw();
        }
    }

    private void DrawBar(int index)
    {
        if (!layout.Usable || still is null)
        {
            return;
        }

        BarsDrawn++;
        int x = layout.BarX(index);
        var strip = Rectangle.Intersect(new Rectangle(x - 1, layout.Top - 1, layout.BarWidth + 2, layout.Area + 2), new Rectangle(0, 0,
            still.Width, still.Height));
        Canvas.CompositingMode = CompositingMode.SourceCopy;
        Canvas.DrawImage(still, strip, strip, GraphicsUnit.Pixel);
        DrawFill(index);
        Invalidate(strip);
    }

    private void DrawFill(int index)
    {
        int height = HeightOf(shown[index]);
        if (scaleBrush is null || greyBrush is null || scaleCap is null || greyCap is null)
        {
            return;
        }

        Graphics g = Canvas;
        int x = layout.BarX(index);
        int y = layout.Bottom - height;
        bool inScale = bars[index].InScale;
        if (height > 0 && height < layout.Radius * 2)
        {
            // A stub shorter than its own rounded ends: drawn as the small rounded rectangle it is, which is rare and never moves far.
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            using GraphicsPath stub = Shapes.RoundedRectangle(new RectangleF(x, y, layout.BarWidth, height), layout.Radius);
            g.FillPath(inScale ? scaleBrush : greyBrush, stub);
        }
        else if (height > 0)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.FillRectangle(inScale ? scaleBrush : greyBrush, x, y + layout.Radius, layout.BarWidth, height - (2 * layout.Radius));
            g.CompositingMode = CompositingMode.SourceOver;
            Bitmap cap = inScale ? scaleCap : greyCap;
            g.DrawImage(cap, new Rectangle(x, y, layout.BarWidth, layout.Radius), new Rectangle(0, 0, layout.BarWidth, layout.Radius),
                GraphicsUnit.Pixel);
            g.DrawImage(cap, new Rectangle(x, layout.Bottom - layout.Radius, layout.BarWidth, layout.Radius), new Rectangle(0, layout.Radius,
                layout.BarWidth, layout.Radius), GraphicsUnit.Pixel);
        }
    }

    private void FreeStill()
    {
        still?.Dispose();
        scaleCap?.Dispose();
        greyCap?.Dispose();
        scaleBrush?.Dispose();
        greyBrush?.Dispose();
        (still, scaleCap, greyCap, scaleBrush, greyBrush) = (null, null, null, null, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FreeStill();
            labelFont.Dispose();
            tonicFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
