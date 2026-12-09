// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <summary>The chords of a song as blocks along a time axis. It keeps a scroll offset in seconds and a zoom (<see cref="TimelineGeometry"/>) and
/// paints only the blocks that meet its width, so a 30-minute song at the greatest zoom needs no bitmap wider than the control. The wheel scrolls
/// it, Ctrl and the wheel zoom about the pointer, Ctrl with plus, minus or zero zooms from the keyboard (<see cref="ZoomKey"/>), the arrow keys move
/// the selected block and Enter asks to seek to it (<see cref="SeekRequested"/>). A change of what part of the song it shows is told by
/// <see cref="ViewChanged"/>, so that the outline can frame it.
/// A press on a block asks to seek to its start (<see cref="SeekRequested"/>) and Shift and Enter to play from it (<see cref="PlayFromRequested"/>).
/// A thin scroll bar under the blocks is the same offset. Above the blocks a ruler marks where each bar starts (<see cref="SetBars"/>), numbered,
/// with a line through the blocks; it paints only the bars in view. Painted from the palette it is given; nothing runs on a timer. To a screen reader
/// it is a list with a child for each chord (<c>ChordTimeline.Accessibility.cs</c>).</summary>
internal sealed partial class ChordTimeline : Control, IOwnsDpiFonts
{
    /// <summary>The band above the blocks that holds the bar ticks and numbers.</summary>
    internal const int LogicalRulerHeight = 16;
    private const int LogicalBlockHeight = 44;
    private const int LogicalTickHeight = 6;
    private const int LogicalNumberGap = 3;
    private const int LogicalNumberedBarWidth = 24;
    private const int NumberEvery = 4;
    private const int LogicalStartZoom = 40;
    private const double ZoomStep = 1.25;
    private const int LogicalSoundingHeight = 3;

    private readonly ThinScrollBar scrollBar = new() { Dock = DockStyle.Bottom };
    private IReadOnlyList<ChordSegment> segments = [];
    private double duration;
    private MusicalKey? key;
    private IReadOnlyList<KeySection> sections = [];
    private Accidentals accidentals;
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private TimelineGeometry geometry;
    private int selected = -1;
    private double playhead = -1;
    private int sounding = -1;           // the block that holds the playhead
    private int hovered = -1;            // the block under the pointer
    private bool following = true;       // whether the view goes after the playhead when it leaves: a person's own scroll holds it back
    private IReadOnlyList<double> downbeats = [];
    private double barSeconds;           // the bars' mean length, to decide whether every bar can carry its number
    private Font? nameFont;              // the chord names' bold face and the ruler's numbers: made once for a DPI, not in a paint
    private Font? rulerFont;
    private float fontFactor = 1;
    private int[] nameWidths = [];       // each name's width in the face above, -1 until it is measured; a name that does not fit is left out
    private int fontsMade;
    private int rulerLinesDrawn;
    private (double Offset, double Seconds) told = (double.NaN, double.NaN);       // the view ViewChanged last spoke of

    public ChordTimeline()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable | ControlStyles.Opaque, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        geometry = new TimelineGeometry(LogicalStartZoom, 0, 1, 96);
        scrollBar.ValueChanged += (_, _) =>
        {
            ScrollTo(scrollBar.Value / 1000.0);
            HoldViewIfPlayheadAway();
        };
        Controls.Add(scrollBar);
    }

    /// <summary>The selected block moved (by a key or a click).</summary>
    public event EventHandler? SelectedChanged;

    /// <summary>A press on a block: where, in seconds, that chord starts, so that the song can be heard from there.</summary>
    public event EventHandler<double>? SeekRequested;

    /// <summary>Shift and Enter on the selected block: where, in seconds, that chord starts. The song plays from there, started if need be.</summary>
    public event EventHandler<double>? PlayFromRequested;

    /// <summary>The block that holds the playhead is another one now (or none).</summary>
    public event EventHandler? SoundingChanged;

    /// <summary>The pointer is over another block now, or over none: the window gives the new block its tooltip.</summary>
    public event EventHandler? HoveredChanged;

    /// <summary>The part of the song in view is another one: the offset or the seconds shown changed, by a scroll, a zoom, a resize or a new
    /// song. Never raised for a repaint, or for a move that leaves the view where it was.</summary>
    public event EventHandler? ViewChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            scrollBar.Palette = value;
            BackColor = value.Surface;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => selected;
        set
        {
            int next = value >= 0 && value < segments.Count ? value : -1;
            if (next == selected)
            {
                return;
            }

            selected = next;
            if (selected >= 0)
            {
                KeepInView(segments[selected]);
                HoldViewIfPlayheadAway();
            }

            Invalidate();
            SelectedChanged?.Invoke(this, EventArgs.Empty);
            AnnounceSelection();
        }
    }

    internal TimelineGeometry Geometry => geometry;

    /// <summary>The index of the block that holds the playhead, or -1.</summary>
    internal int SoundingIndex => sounding;

    /// <summary>The index of the block under the pointer, or -1.</summary>
    internal int HoveredIndex => hovered;

    /// <summary>The key a chord is spelled by: that of the key section it starts in, or the song's when no section is given.</summary>
    internal MusicalKey? SpellingKey(int index) => KeySections.KeyAt(sections, segments[index].StartSeconds) ?? key;

    /// <summary>Chord <paramref name="index"/> as a chart writes it, spelled by the key it starts in; "—" for no chord.</summary>
    internal string ChartName(int index) => ChordNames.Name(segments[index].Chord, SpellingKey(index), ascii: false, accidentals);

    /// <summary>What a block's tooltip says: its name and where it starts and ends, to a tenth of a second.</summary>
    internal string TipFor(int index) => Words.Format(
        IsUnsure(index) ? Strings.Analysis_ChordTipUnsure : Strings.Analysis_ChordTip, ChartName(index),
        AnalysisWindow.TimeText(segments[index].StartSeconds, tenths: true), AnalysisWindow.TimeText(segments[index].EndSeconds, tenths: true));

    /// <summary>Where the song's bars start; empty for a song with no beats.</summary>
    internal IReadOnlyList<double> DownbeatsForTest => downbeats;

    /// <summary>How many bar lines the last paint drew.</summary>
    internal int RulerLinesDrawnForTest => rulerLinesDrawn;

    /// <summary>How many fonts this control has made since it was built.</summary>
    internal int FontsMadeForTest => fontsMade;

    private int RulerHeight => LogicalToDeviceUnits(LogicalRulerHeight);

    private int BlockHeight => LogicalToDeviceUnits(LogicalBlockHeight);

    /// <summary>The start of every bar, in seconds, from <see cref="BarGrid"/>. It stores them and repaints, nothing else: a change of beats per
    /// bar shows at once, with no clock and no layout.</summary>
    /// <param name="bars">Where each bar starts.</param>
    public void SetBars(IReadOnlyList<double> bars)
    {
        downbeats = bars;
        barSeconds = bars.Count > 1 ? (bars[^1] - bars[0]) / (bars.Count - 1) : 0;
        Invalidate();
    }

    /// <summary>Draws the focus ring as if the control had the focus, for a test that cannot give it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool FocusCueForTest { get; set; }

    /// <summary>Where the song is playing, in seconds; negative for nowhere. A line marks it and the block that holds it has a bar along its foot.
    /// The view follows it when it leaves, unless a person scrolled it away (<see cref="RevealPlayhead"/> makes it follow again). Nothing is
    /// repainted while the line stays on the pixel it was on.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public double PlayheadSeconds
    {
        get => playhead;
        set
        {
            int before = geometry.XOf(playhead);
            playhead = value;
            UpdateSounding();       // a block's edge can fall within a pixel of the line, so this does not wait for the line to move
            if (value < 0 || !OutsideView(value))
            {
                following = true;
            }
            else if (following)
            {
                ScrollToPlayhead();       // repaints the whole view
                return;
            }

            int after = geometry.XOf(value);
            if (after == before)
            {
                return;
            }

            int margin = LogicalToDeviceUnits(3);
            foreach (int x in new[] { before, after })
            {
                Invalidate(new Rectangle(x - margin, 0, 2 * margin, RulerHeight + BlockHeight));
            }
        }
    }

    /// <summary>A seek: the person wants to see where the song went, so the view follows the playhead again, and goes to it if out of view.</summary>
    internal void RevealPlayhead()
    {
        following = true;
        if (playhead >= 0 && OutsideView(playhead))
        {
            ScrollToPlayhead();
        }
    }

    private bool OutsideView(double seconds) => seconds < geometry.OffsetSeconds || seconds > geometry.OffsetSeconds + geometry.ViewSeconds;

    private void ScrollToPlayhead() => ScrollTo(Math.Max(0, playhead - (geometry.ViewSeconds * 0.1)));

    /// <summary>A person moved the view (the wheel, the scroll bar, a zoom, a key): a playhead left outside it is not followed, so that the view
    /// does not snap back at the next step; one left inside it is.</summary>
    private void HoldViewIfPlayheadAway()
    {
        if (playhead >= 0)
        {
            following = !OutsideView(playhead);
        }
    }

    /// <summary>Finds the block that holds the playhead; when it is another one, repaints the two and says so.</summary>
    private void UpdateSounding()
    {
        int now = playhead >= 0 ? TimelineGeometry.SegmentAt(segments, playhead) : -1;
        if (now == sounding)
        {
            return;
        }

        int before = sounding;
        sounding = now;
        foreach (int index in new[] { before, now })
        {
            if (index >= 0 && index < segments.Count)
            {
                Invalidate(BlockBounds(index));
            }
        }

        SoundingChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Gives the timeline the chords. A chord is spelled by the key section it starts in (<paramref name="sections"/>); with none given the
    /// song's key spells them all.</summary>
    public void Set(
        IReadOnlyList<ChordSegment> chords, double durationSeconds, MusicalKey? songKey, Accidentals spelling,
        bool keepView = false, IReadOnlyList<KeySection>? sections = null)
    {
        segments = chords;
        this.sections = sections ?? [];
        SetHovered(-1);
        nameWidths = new int[chords.Count];
        Array.Fill(nameWidths, -1);
        CountUnsure();
        ChordsChangedForScreenReader();
        duration = durationSeconds;
        key = songKey;
        accidentals = spelling;
        if (!keepView)
        {
            selected = -1;
        }

        geometry = geometry.ScrolledTo(keepView ? geometry.OffsetSeconds : 0, duration);
        Relayout();
        UpdateSounding();
        AccessibleName = Strings.Analysis_ChordsCaption;
    }

    public override Size GetPreferredSize(Size proposedSize) =>
        new(Math.Max(proposedSize.Width, 0), RulerHeight + BlockHeight + LogicalToDeviceUnits(ThinScrollBar.LogicalGutter));

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Relayout();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        DropFonts();
        Relayout();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        DropFonts();
    }

    /// <summary>The window changed DPI: the ruler's face is the caption size times everything it has grown by, and the names' face follows the
    /// control's own font, which WinForms has scaled. Both are made again, once, when next painted.</summary>
    public void ScaleFonts(float factor)
    {
        fontFactor *= factor;
        DropFonts();
        Invalidate();
    }

    private Font NameFont => nameFont ??= Made(new Font(Font.FontFamily, Font.Size, FontStyle.Bold));

    private Font RulerFont => rulerFont ??= Made(DpiFonts.Scaled(Typeface.Of(Typeface.Caption), fontFactor));

    private Font Made(Font font)
    {
        fontsMade++;
        return font;
    }

    private void DropFonts()
    {
        nameFont?.Dispose();
        nameFont = null;
        rulerFont?.Dispose();
        rulerFont = null;
        Array.Fill(nameWidths, -1);
    }

    /// <summary>The geometry from the control's width, DPI and zoom, and the scroll bar to match. Only on resize, zoom or a new song.</summary>
    private void Relayout()
    {
        geometry = new TimelineGeometry(geometry.PixelsPerSecond, geometry.OffsetSeconds, Math.Max(1, ClientSize.Width), DeviceDpi)
            .ScrolledTo(geometry.OffsetSeconds, duration);
        scrollBar.Maximum = (int)(duration * 1000);
        scrollBar.LargeChange = (int)Math.Min(geometry.ViewSeconds * 1000, scrollBar.Maximum);
        scrollBar.Value = (int)(geometry.OffsetSeconds * 1000);
        Invalidate();
        TellView();
    }

    private void ScrollTo(double seconds)
    {
        geometry = geometry.ScrolledTo(seconds, duration);
        scrollBar.Value = (int)(geometry.OffsetSeconds * 1000);
        Invalidate();
        TellView();
    }

    /// <summary>Raises <see cref="ViewChanged"/> if the view is not the one it last spoke of.</summary>
    private void TellView()
    {
        var now = (geometry.OffsetSeconds, geometry.ViewSeconds);
        if (now == told)
        {
            return;
        }

        told = now;
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void KeepInView(ChordSegment segment)
    {
        if (ClientSize.Width < 2)
        {
            return;       // not laid out yet (a window not shown): there is no view to keep a block in
        }

        if (segment.StartSeconds < geometry.OffsetSeconds)
        {
            ScrollTo(segment.StartSeconds);
        }
        else if (segment.EndSeconds > geometry.OffsetSeconds + geometry.ViewSeconds)
        {
            ScrollTo(segment.EndSeconds - geometry.ViewSeconds);
        }
    }

    /// <summary>Zooms by <paramref name="factor"/> (above 1 shows less of the song) about the time at <paramref name="anchorX"/>.</summary>
    internal void ZoomBy(double factor, int anchorX)
    {
        geometry = geometry.Zoomed(factor, anchorX, duration);
        Relayout();
        HoldViewIfPlayheadAway();
    }

    /// <summary>Ctrl with plus, minus or zero, on the main row or the numeric pad (plus with Shift too, where the layout makes it so): a step in or
    /// out, or the whole song (<see cref="TimelineGeometry.Fitted"/>). The anchor is the playhead if it is in view, else the middle of the view.
    /// True if the key was one of those.</summary>
    internal bool ZoomKey(Keys keyData)
    {
        Keys modifiers = keyData & Keys.Modifiers;
        bool shift = (modifiers & Keys.Shift) != 0;
        if ((modifiers & Keys.Control) == 0 || (modifiers & Keys.Alt) != 0)
        {
            return false;
        }

        switch (keyData & Keys.KeyCode)
        {
            case Keys.Oemplus or Keys.Add:
                ZoomBy(ZoomStep, ZoomAnchorX());
                return true;
            case Keys.OemMinus or Keys.Subtract:
                ZoomBy(1 / ZoomStep, ZoomAnchorX());
                return true;
            case Keys.D0 or Keys.NumPad0 when !shift:
                geometry = geometry.Fitted(duration);
                Relayout();
                HoldViewIfPlayheadAway();
                return true;
            default:
                return false;
        }
    }

    private int ZoomAnchorX() =>
        playhead >= 0 && !OutsideView(playhead) ? Math.Clamp(geometry.XOf(playhead), 0, geometry.ViewWidth - 1) : geometry.ViewWidth / 2;

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Wheel(e.Delta, (ModifierKeys & Keys.Control) != 0, e.X);
        base.OnMouseWheel(e);
    }

    /// <summary>The wheel turned by <paramref name="delta"/> (120 a notch, positive away from the person): it scrolls, or with
    /// <paramref name="zoom"/> zooms about <paramref name="anchorX"/>.</summary>
    internal void Wheel(int delta, bool zoom, int anchorX)
    {
        if (zoom)
        {
            ZoomBy(delta > 0 ? ZoomStep : 1 / ZoomStep, anchorX);
        }
        else
        {
            ScrollTo(geometry.OffsetSeconds - (delta / 120.0 * geometry.ViewSeconds / 8));
            HoldViewIfPlayheadAway();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        MouseMoveAt(e.Location);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHovered(-1);
    }

    /// <summary>The pointer is at <paramref name="location"/>: only a change of block is told, so a tooltip is set once for each block.</summary>
    internal void MouseMoveAt(Point location) =>
        SetHovered(location.Y < RulerHeight ? -1 : TimelineGeometry.SegmentAt(segments, geometry.TimeAt(location.X)));

    private void SetHovered(int index)
    {
        if (index == hovered)
        {
            return;
        }

        hovered = index;
        HoveredChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        MouseDownAt(e.Button, e.Location);
    }

    /// <summary>A press at <paramref name="location"/>: a left press on a block selects it and asks to seek to where that chord starts (the start,
    /// not the point pressed: the use is to hear the chord from where it begins).</summary>
    internal void MouseDownAt(MouseButtons button, Point location)
    {
        if (button != MouseButtons.Left || location.Y < RulerHeight)
        {
            return;
        }

        int index = TimelineGeometry.SegmentAt(segments, geometry.TimeAt(location.X));
        SelectedIndex = index;
        if (index >= 0)
        {
            SeekRequested?.Invoke(this, segments[index].StartSeconds);
        }
    }

    protected override bool IsInputKey(Keys keyData) => IsTimelineKey(keyData) || base.IsInputKey(keyData);

    /// <summary>The keys the timeline takes for itself and not for the form: Enter with Shift is among them, which the form would otherwise treat
    /// as a press of its default button.</summary>
    internal static bool IsTimelineKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Enter or (Keys.Enter | Keys.Shift);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = Press(e.KeyCode, e.Shift) || ZoomKey(e.KeyData);
    }

    /// <summary>What a key does: the arrow keys, Home and End move the selection, Enter seeks to it and Shift and Enter plays from it. True
    /// if the key was one of those.</summary>
    internal bool Press(Keys keyCode, bool shift = false)
    {
        if (keyCode is not (Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Enter))
        {
            return false;
        }

        if (keyCode is Keys.Enter)
        {
            if (selected >= 0)
            {
                if (shift)
                {
                    PlayFromRequested?.Invoke(this, segments[selected].StartSeconds);
                }
                else
                {
                    SeekRequested?.Invoke(this, segments[selected].StartSeconds);
                }
            }

            return true;
        }

        SelectedIndex = segments.Count == 0 ? -1 : keyCode switch
        {
            Keys.Right => Math.Min(segments.Count - 1, selected + 1),
            Keys.Left => Math.Max(0, selected - 1),
            Keys.Home => 0,
            _ => segments.Count - 1,
        };
        return true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(palette.Surface);
        int top = RulerHeight;
        int height = BlockHeight;
        (int firstBar, int lastBar) = VisibleBars();
        PaintRuler(g, top, firstBar, lastBar);
        (int first, int last) = geometry.VisibleRange(segments);
        using var outlinePen = new Pen(ChordColours.OutlineOn(palette), 1);
        Font font = NameFont;
        for (int index = first; index <= last; index++)
        {
            ChordSegment segment = segments[index];
            int left = geometry.XOf(segment.StartSeconds);
            int right = geometry.XOf(segment.EndSeconds);
            var block = new Rectangle(left, top, Math.Max(1, right - left - 1), height);
            Color fill = ChordColours.FillOf(segment.Chord, palette);
            using (var brush = new SolidBrush(segment.Chord is null ? ColourMath.WithAlpha(fill, 60) : fill))
            {
                g.FillRectangle(brush, block);
            }

            g.DrawRectangle(outlinePen, block.X, block.Y, block.Width - 1, block.Height - 1);
            if (IsUnsure(index))
            {
                PaintUnsureFrame(g, block, fill);
            }

            if (segment.Chord is not null)
            {
                // A name that does not fit is left out, not cut to "A...": a screen reader has every name whole.
                string name = ChartName(index);
                const TextFormatFlags Flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
                if (NameWidth(index, name, font) + LogicalToDeviceUnits(6) <= block.Width)
                {
                    TextRenderer.DrawText(g, name, font, block, ChordColours.NameOn(fill), Flags);
                }
            }

            if (index == selected)
            {
                PaintSelection(g, block);
            }

            if (index == sounding)
            {
                // In the colour the block's name has on its fill, so it keeps its contrast in every theme; inside the selection's border, which it
                // never covers.
                int bar = LogicalToDeviceUnits(LogicalSoundingHeight);
                int clear = LogicalToDeviceUnits(LogicalSelectionClearance);
                using var mark = new SolidBrush(ChordColours.NameOn(fill));
                g.FillRectangle(mark, block.X + clear, block.Bottom - clear - bar, Math.Max(1, block.Width - (2 * clear)), bar);
            }
        }

        for (int bar = firstBar; bar <= lastBar; bar++)
        {
            int x = geometry.XOf(downbeats[bar]);
            g.DrawLine(outlinePen, x, top, x, top + height);
        }

        if (playhead >= 0)
        {
            using var line = new Pen(palette.Text, Math.Max(1, LogicalToDeviceUnits(2)));
            int x = geometry.XOf(playhead);
            g.DrawLine(line, x, 0, x, top + height);
        }

        if ((Focused || FocusCueForTest) && selected < 0)
        {
            // The ring the app's buttons draw, in the accent: 2 logical pixels wide, inset 2 from the block area, with a corner of 4.
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int inset = LogicalToDeviceUnits(2);
            var area = new RectangleF(inset, top + inset, Math.Max(1, Width - (2 * inset)), Math.Max(1, height - (2 * inset)));
            using GraphicsPath ring = Shapes.RoundedRectangle(area, LogicalUnits.ToDevice((float)Radius.Control, DeviceDpi));
            using var ringPen = new Pen(palette.Accent, inset);
            g.DrawPath(ringPen, ring);
        }
    }

    /// <summary>The first and last bar that start in the view; (0, -1) when none does. Found by search, so a long song costs nothing.</summary>
    private (int First, int Last) VisibleBars()
    {
        double start = geometry.OffsetSeconds;
        double end = start + geometry.ViewSeconds;
        int low = 0;
        int high = downbeats.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (downbeats[middle] < start)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        int last = low - 1;
        while (last + 1 < downbeats.Count && downbeats[last + 1] <= end)
        {
            last++;
        }

        return (low, last);
    }

    /// <summary>The ruler: a tick at the foot of its band for each bar in view and, where there is room, the bar's number to the right of it: every
    /// bar when the bars are 24 logical pixels apart or more, every fourth otherwise.</summary>
    private void PaintRuler(Graphics g, int top, int firstBar, int lastBar)
    {
        rulerLinesDrawn = Math.Max(0, lastBar - firstBar + 1);
        if (rulerLinesDrawn == 0)
        {
            return;
        }

        bool everyBar = barSeconds * geometry.DevicePixelsPerSecond >= LogicalToDeviceUnits(LogicalNumberedBarWidth);
        int tick = LogicalToDeviceUnits(LogicalTickHeight);
        int gap = LogicalToDeviceUnits(LogicalNumberGap);
        const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        using var tickPen = new Pen(palette.Border, Math.Max(1, LogicalToDeviceUnits(1)));
        Font font = RulerFont;
        int free = int.MinValue;       // where the last number ended: one that would run into it is left out
        for (int bar = firstBar; bar <= lastBar; bar++)
        {
            int x = geometry.XOf(downbeats[bar]);
            g.DrawLine(tickPen, x, top - tick, x, top);
            if (!everyBar && bar % NumberEvery != 0)
            {
                continue;
            }

            string number = (bar + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
            int width = TextRenderer.MeasureText(g, number, font, Size.Empty, Flags).Width;
            if (x + gap >= free && x + gap + width <= ClientSize.Width)       // one that would be cut at the view's edge is left out
            {
                TextRenderer.DrawText(g, number, font, new Rectangle(x + gap, 0, width, top), palette.MutedText, Flags);
                free = x + gap + width + gap;
            }
        }
    }

    /// <summary>The width of chord <paramref name="index"/>'s name in <paramref name="font"/>, measured the first time it is asked for.</summary>
    private int NameWidth(int index, string name, Font font)
    {
        if (nameWidths[index] < 0)
        {
            nameWidths[index] = TextRenderer.MeasureText(name, font, Size.Empty, TextFormatFlags.NoPrefix).Width;
        }

        return nameWidths[index];
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            nameFont?.Dispose();
            rulerFont?.Dispose();
            scrollBar.Dispose();
        }

        base.Dispose(disposing);
    }
}
