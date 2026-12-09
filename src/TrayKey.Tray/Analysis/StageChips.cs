// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Core.Song;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <summary>
/// One chip for each stage of the analysis (reading the file, the key and BPM, the beats, the chords, the notes), each saying whether the stage is
/// waiting, working or done: an outline for a stage that has not started, the accent's outline for one at work, a filled chip with a check for one
/// that has ended. It says nothing of how long a stage has left, because nobody knows. The row wraps to another line when the column is narrow, and
/// where every chip goes is worked out when the size, the words or a stage change, never in a paint. Nothing in it moves. It paints its own ground
/// (the palette's surface, which the window hands it as the window's base), and a screen reader reads it as a list with one item for each chip.
/// </summary>
internal sealed class StageChips : Control, IOwnsDpiFonts
{
    private const int LogicalHeight = 28;
    private const int LogicalSidePadding = 12;
    private const int LogicalGap = 8;
    private const int LogicalIconGap = 4;
    private const float IconPoints = 8f;

    private static readonly SongStage[] Order =
        [SongStage.Reading, SongStage.KeyAndTempo, SongStage.Beats, SongStage.Chords, SongStage.Notes];

    // U+E73E, the check mark of Segoe Fluent Icons; a name that is not a word, so it is a field and not a constant.
    private static readonly string CheckGlyph = "";

    private readonly ChipState[] states = new ChipState[Order.Length];
    private readonly bool[] leftOut = new bool[Order.Length];
    private readonly string[] names = new string[Order.Length];
    private readonly Rectangle[] bounds = new Rectangle[Order.Length];
    private Font iconFont = Typeface.IconOf(IconPoints);
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private readonly int[] textWidths = new int[Order.Length];
    private int iconWidth;
    private int laidOutWidth = -1;
    private int laidOutDpi;

    public StageChips()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        TabStop = false;
        ApplyText();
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

    /// <summary>How many chips are in the row: five, less those left out because their stage is not run in this copy.</summary>
    internal int ChipCount => leftOut.Count(left => !left);

    internal ChipState StateOf(SongStage stage) => states[IndexOf(stage)];

    internal Rectangle ChipBoundsForTest(SongStage stage) => bounds[IndexOf(stage)];

    /// <summary>Says where <paramref name="stage"/> is.</summary>
    internal void Set(SongStage stage, ChipState state)
    {
        int index = IndexOf(stage);
        if (states[index] == state)
        {
            return;
        }

        states[index] = state;
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.NameChange, index);
    }

    /// <summary>Takes the chip of a stage that will not run out of the row (a copy with no beat model has no beats to wait for).</summary>
    internal void LeaveOut(SongStage stage)
    {
        int index = IndexOf(stage);
        if (leftOut[index])
        {
            return;
        }

        leftOut[index] = true;
        laidOutWidth = -1;
        LayOut(Width);
        Invalidate();
    }

    /// <summary>Every stage waiting and in the row again: a new song.</summary>
    internal void Reset()
    {
        Array.Clear(states);
        Array.Clear(leftOut);
        laidOutWidth = -1;
        LayOut(Width);
        Invalidate();
    }

    /// <summary>The chips' names in the language the app speaks now.</summary>
    public void ApplyText()
    {
        names[0] = Strings.Analysis_ChipReading;
        names[1] = Strings.Analysis_ChipKeyAndTempo;
        names[2] = Strings.Analysis_ChipBeats;
        names[3] = Strings.Analysis_ChipChords;
        names[4] = Strings.Analysis_ChipNotes;
        RefreshMeasures();
        laidOutWidth = -1;
        LayOut(Width);
        Invalidate();
    }

    public void ScaleFonts(float factor)
    {
        Font old = iconFont;
        iconFont = DpiFonts.Scaled(old, factor);
        old.Dispose();
        RefreshMeasures();
        laidOutWidth = -1;
        LayOut(Width);
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize) => Measure(proposedSize.Width > 0 ? proposedSize.Width : int.MaxValue).Size;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayOut(Width);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        RefreshMeasures();
        laidOutWidth = -1;
        LayOut(Width);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        RefreshMeasures();
        laidOutWidth = -1;
        LayOut(Width);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ChipsAccessibility(this);

    private static int IndexOf(SongStage stage) => Array.IndexOf(Order, stage);

    private string SpokenName(int index) => Words.Format(Strings.Analysis_ChipSpoken, names[index], states[index] switch
    {
        ChipState.Working => Strings.Analysis_StageRunning,
        ChipState.Done => Strings.Analysis_StageDone,
        _ => Strings.Analysis_StageWaiting,
    });

    /// <summary>Measures the words and the check, which only change with the words, the fonts and the DPI: a paint reads them.</summary>
    private void RefreshMeasures()
    {
        for (int i = 0; i < names.Length; i++)
        {
            textWidths[i] = TextRenderer.MeasureText(names[i], Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        }

        iconWidth = TextRenderer.MeasureText(CheckGlyph, iconFont, Size.Empty, TextFormatFlags.NoPadding).Width;
    }

    private int ChipWidth(int index, int dpi)
    {
        // Room for the check is kept in every chip, so a chip does not grow when its stage ends.
        int padding = 2 * LogicalUnits.ToDevice(LogicalSidePadding, dpi);
        return padding + iconWidth + LogicalUnits.ToDevice(LogicalIconGap, dpi) + textWidths[index];
    }

    /// <summary>The chips for a row at most <paramref name="width"/> wide: each row is as wide as its chips and centred on the widest, and the
    /// next row starts when the next chip would not fit.</summary>
    private (Rectangle[] Rects, Size Size) Measure(int width)
    {
        int dpi = DeviceDpi;
        int height = LogicalUnits.ToDevice(LogicalHeight, dpi), gap = LogicalUnits.ToDevice(LogicalGap, dpi);
        var rects = new Rectangle[Order.Length];
        List<List<int>> rows = [[]];
        int rowWidth = 0;
        for (int i = 0; i < Order.Length; i++)
        {
            if (leftOut[i])
            {
                continue;
            }

            int chip = ChipWidth(i, dpi);
            if (rows[^1].Count > 0 && rowWidth + gap + chip > width)
            {
                rows.Add([]);
                rowWidth = 0;
            }

            rowWidth += (rows[^1].Count > 0 ? gap : 0) + chip;
            rows[^1].Add(i);
        }

        int[] widths = [.. rows.Select(row => row.Sum(i => ChipWidth(i, dpi)) + (Math.Max(0, row.Count - 1) * gap))];
        int widest = widths.Length == 0 ? 0 : widths.Max();
        for (int r = 0; r < rows.Count; r++)
        {
            int x = (widest - widths[r]) / 2;
            foreach (int i in rows[r])
            {
                int chip = ChipWidth(i, dpi);
                rects[i] = new Rectangle(x, r * (height + gap), chip, height);
                x += chip + gap;
            }
        }

        return (rects, new Size(widest, (rows.Count * height) + (Math.Max(0, rows.Count - 1) * gap)));
    }

    private void LayOut(int width)
    {
        if (width == laidOutWidth && DeviceDpi == laidOutDpi && width > 0)
        {
            return;
        }

        (Rectangle[] rects, Size size) = Measure(width > 0 ? width : int.MaxValue);
        int offset = Math.Max(0, (width - size.Width) / 2);
        for (int i = 0; i < rects.Length; i++)
        {
            bounds[i] = rects[i] == Rectangle.Empty ? Rectangle.Empty : rects[i] with { X = rects[i].X + offset };
        }

        laidOutWidth = width;
        laidOutDpi = DeviceDpi;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(palette.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float stroke = LogicalUnits.ToDevice(1f, DeviceDpi);
        float radius = LogicalUnits.ToDevice((float)Radius.Control, DeviceDpi);
        for (int i = 0; i < Order.Length; i++)
        {
            if (leftOut[i])
            {
                continue;
            }

            Rectangle box = bounds[i];
            ChipState state = states[i];
            Color outline = state == ChipState.Working ? palette.Accent : palette.Border;
            Color ground = state == ChipState.Done ? palette.Fill : palette.Surface;
            var path = new RectangleF(box.X + (stroke / 2), box.Y + (stroke / 2), box.Width - stroke, box.Height - stroke);
            using (GraphicsPath shape = Shapes.RoundedRectangle(path, radius))
            {
                if (state == ChipState.Done)
                {
                    using var fill = new SolidBrush(ground);
                    g.FillPath(fill, shape);
                }

                using var pen = new Pen(outline, stroke);
                g.DrawPath(pen, shape);
            }

            // What is in the chip is centred in it: the name alone while the stage waits or works, the check and the name when it is done.
            // The chip is as wide for the one as for the other, so it does not grow when its stage ends.
            int iconGap = LogicalUnits.ToDevice(LogicalIconGap, DeviceDpi);
            int textWidth = textWidths[i];
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                | TextFormatFlags.VerticalCenter;
            int left = box.X + ((box.Width - textWidth - (state == ChipState.Done ? iconWidth + iconGap : 0)) / 2);
            if (state == ChipState.Done)
            {
                TextRenderer.DrawText(g, CheckGlyph, iconFont, new Rectangle(left, box.Y, iconWidth, box.Height), palette.Accent, ground, flags);
                left += iconWidth + iconGap;
            }

            TextRenderer.DrawText(
                g, names[i], Font, new Rectangle(left, box.Y, textWidth, box.Height),
                state == ChipState.Waiting ? palette.MutedText : palette.Text, ground, flags);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            iconFont.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class ChipsAccessibility(StageChips owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.List;

        public override int GetChildCount() => owner.ChipCount;

        public override AccessibleObject? GetChild(int index)
        {
            int seen = -1;
            for (int i = 0; i < Order.Length; i++)
            {
                if (!owner.leftOut[i] && ++seen == index)
                {
                    return new ChipAccessibility(this, owner, i);
                }
            }

            return null;
        }
    }

    private sealed class ChipAccessibility(AccessibleObject parent, StageChips owner, int index) : AccessibleObject
    {
        public override string? Name
        {
            get => owner.SpokenName(index);
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.ListItem;

        public override AccessibleObject Parent => parent;

        public override Rectangle Bounds => owner.RectangleToScreen(owner.bounds[index]);
    }
}
