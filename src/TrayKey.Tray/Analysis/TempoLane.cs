// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using System.Globalization;
using TrayKey.Core.Song;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <summary>The tempo through the song as a lane: each <see cref="TempoStep"/> a flat line at its own height on an axis that is fixed round the
/// song's headline tempo (so a few BPM of wobble is a hair's breadth, not the lane's whole height), the steps joined by a thin connector where one
/// follows another, a stretch the beats disagree with drawn dashed and muted, a step wide enough carrying its number, and a gutter at the right with
/// the axis's values. It is a chart for a screen reader (the summary, then each step). A press or a drag on the plot asks to seek to that time
/// (<see cref="SeekRequested"/>), as on the outline. The playhead is a thin line that redraws only the strips it
/// leaves and enters. Painted from the palette it is given; nothing runs on a timer.</summary>
internal sealed class TempoLane : Control
{
    private const int LogicalHeight = 56;
    private const int LogicalGutter = 40;
    private const int LogicalTop = 16;            // room above the highest line for a step's number
    private const int LogicalBottom = 4;
    private const int LogicalLine = 3;
    private const int LogicalUnsureLine = 2;
    private const int LogicalDash = 4;
    private const int LogicalNumberStep = 48;     // a step this wide carries its number
    private const double LowShare = 0.88;
    private const double HighShare = 1.12;
    private const double Spare = 0.04;
    private const double LabelSpacing = 1.25;       // centre to centre, in text heights

    private static readonly string DigitForHeight = "0";       // a number's height, for the room the labels need

    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private IReadOnlyList<TempoStep> steps = [];
    private double headline;
    private double duration;
    private double playhead = -1;
    private bool seeking;       // a press began on the plot: a drag goes on seeking, even past the plot's ends

    public TempoLane()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw
            | ControlStyles.Opaque, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.Chart;
        Font = Typeface.Of(Typeface.Caption);
    }

    /// <summary>The person pressed or dragged on the plot: the time, in seconds, they pointed at.</summary>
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

    /// <summary>Which steps are wide enough, at the lane's width now, to carry their number: for a test.</summary>
    internal IReadOnlyList<bool> ValueShownForTest => [.. Enumerable.Range(0, steps.Count).Select(ShowsValue)];

    /// <summary>Gives the lane what the analysis found: the steps, the headline tempo the axis is fixed round, the song's length and the sentence
    /// that sums the tempo up (a screen reader hears it before the steps).</summary>
    public void Set(TempoMap map, double headlineBpm, double durationSeconds, string summary = "")
    {
        steps = map.Steps;
        headline = headlineBpm;
        duration = durationSeconds;
        AccessibleName = Strings.Analysis_ModuleTempo;
        AccessibleDescription = string.Join(
            " ", new[] { summary }.Where(text => text.Length > 0).Concat(map.Steps.Select(step => Words.Format(
                Strings.Analysis_TempoStepSpoken, DisplayText.Bpm(step.Bpm), AnalysisWindow.TimeText(step.StartSeconds),
                AnalysisWindow.TimeText(step.EndSeconds)) + ".")));
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(proposedSize.Width, 0), LogicalToDeviceUnits(LogicalHeight));

    /// <summary>The range of tempos the lane shows: 88 % to 112 % of the headline, widened to take every step with 4 % to spare. Fixed round the
    /// headline and not round the steps, so a steady song is a straight line through the middle.</summary>
    internal static (double Low, double High) AxisFor(double headlineBpm, IReadOnlyList<TempoStep> steps)
    {
        double low = headlineBpm * LowShare, high = headlineBpm * HighShare;
        foreach (TempoStep step in steps)
        {
            low = Math.Min(low, step.Bpm * (1 - Spare));
            high = Math.Max(high, step.Bpm * (1 + Spare));
        }

        return (low, high);
    }

    private int PlotWidth => Math.Max(1, Width - LogicalToDeviceUnits(LogicalGutter));

    private int X(double seconds) => duration > 0 ? (int)Math.Round(Math.Clamp(seconds / duration, 0, 1) * (PlotWidth - 1)) : 0;

    /// <summary>The time at column <paramref name="x"/> of a plot <paramref name="plotWidth"/> wide, kept inside the song: the inverse of the lane's
    /// own column for a time, whose first and last pixel are the song's start and end.</summary>
    internal static double TimeAt(int x, int plotWidth, double durationSeconds) =>
        plotWidth <= 1 ? 0 : Math.Clamp((double)x / (plotWidth - 1), 0, 1) * durationSeconds;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        MouseDownAt(e.Button, e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        MouseMoveAt(e.Button, e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        seeking = false;
    }

    /// <summary>A press at column <paramref name="x"/>: a left press on the plot asks to seek to that time. A press in the gutter, among the numbers,
    /// points at no time.</summary>
    internal void MouseDownAt(MouseButtons button, int x)
    {
        seeking = button == MouseButtons.Left && x < PlotWidth;
        Seek(button, x);
    }

    /// <summary>The pointer at column <paramref name="x"/> with <paramref name="button"/> held: a drag that began on the plot goes on
    /// seeking.</summary>
    internal void MouseMoveAt(MouseButtons button, int x) => Seek(button, x);

    private void Seek(MouseButtons button, int x)
    {
        if (seeking && button == MouseButtons.Left && duration > 0)
        {
            SeekRequested?.Invoke(this, TimeAt(x, PlotWidth, duration));
        }
    }

    private int PlayheadX(double seconds) => seconds >= 0 && duration > 0 ? X(seconds) : -10_000;

    private int Y(double bpm, (double Low, double High) axis)
    {
        int top = LogicalToDeviceUnits(LogicalTop), bottom = Height - LogicalToDeviceUnits(LogicalBottom);
        double share = axis.High > axis.Low ? (axis.High - bpm) / (axis.High - axis.Low) : 0.5;
        return top + (int)Math.Round(share * (bottom - top));
    }

    /// <summary>A step carries its number when it is 48 logical pixels wide or more, and when it is not just the same number carrying on after an
    /// unsure stretch.</summary>
    private bool ShowsValue(int index)
    {
        TempoStep step = steps[index];
        bool wide = X(step.EndSeconds) - X(step.StartSeconds) >= LogicalToDeviceUnits(LogicalNumberStep);
        bool carriesOn = index > 0 && Math.Round(steps[index - 1].Bpm) == Math.Round(step.Bpm)
            && steps[index - 1].EndSeconds >= step.StartSeconds - 0.01;
        return wide && !carriesOn;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(palette.Surface);
        if (steps.Count == 0 || headline <= 0)
        {
            return;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        (double Low, double High) axis = AxisFor(headline, steps);
        DrawGrid(g, axis);
        DrawSteps(g, axis);
        if (playhead >= 0 && duration > 0)
        {
            using var line = new Pen(palette.Text, Math.Max(1, LogicalToDeviceUnits(2)));
            int x = X(playhead);
            g.DrawLine(line, x, 0, x, Height);
        }

        DrawNumbers(g, axis);
    }

    /// <summary>The numbers written in the gutter, each with its dotted line: the multiples of the smallest round step (5, 10, 20, 25, 50 or 100 BPM)
    /// that keeps neighbouring numbers 1.25 line heights apart, centre to centre, on a plot this tall. The count of numbers is no guide to how much
    /// room they have: the plot is short and the axis a few tens of BPM, so a fast song's tens fall a few pixels apart. If no step fits, the one
    /// number nearest the axis's middle.</summary>
    internal static IReadOnlyList<int> AxisLabels((double Low, double High) axis, double plotHeightPixels, double textHeightPixels)
    {
        int[] steps = [5, 10, 20, 25, 50, 100];
        double pixelsPerBpm = axis.High > axis.Low ? plotHeightPixels / (axis.High - axis.Low) : 0;
        foreach (int every in steps)
        {
            if (every * pixelsPerBpm >= LabelSpacing * textHeightPixels && Multiples(axis, every).ToArray() is { Length: > 0 } values)
            {
                return values;
            }
        }

        int middle = (int)Math.Round((axis.Low + axis.High) / 2);
        int rounded = (int)Math.Round(middle / 5.0) * 5;
        return [rounded >= axis.Low && rounded <= axis.High ? rounded : middle];
    }

    private void DrawGrid(Graphics g, (double Low, double High) axis)
    {
        int top = LogicalToDeviceUnits(LogicalTop), bottom = Height - LogicalToDeviceUnits(LogicalBottom);
        int textHeight = TextRenderer.MeasureText(DigitForHeight, Font, Size.Empty, TextFormatFlags.NoPadding).Height;
        using var pen = new Pen(palette.Border, 1) { DashStyle = DashStyle.Dot };
        int gutterX = PlotWidth + LogicalToDeviceUnits(6);
        foreach (int value in AxisLabels(axis, bottom - top, textHeight))
        {
            int y = Y(value, axis);
            string number = value.ToString(CultureInfo.InvariantCulture);
            g.DrawLine(pen, 0, y, PlotWidth, y);
            TextRenderer.DrawText(
                g, number, Font, new Point(gutterX, y - (textHeight / 2)), palette.MutedText, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    private static IEnumerable<int> Multiples((double Low, double High) axis, int every)
    {
        for (int value = (int)Math.Ceiling(axis.Low / every) * every; value <= axis.High; value += every)
        {
            yield return value;
        }
    }

    private void DrawSteps(Graphics g, (double Low, double High) axis)
    {
        using var connector = new Pen(palette.MutedText, 1);
        for (int i = 0; i < steps.Count; i++)
        {
            TempoStep step = steps[i];
            int x0 = X(step.StartSeconds), x1 = Math.Max(x0, X(step.EndSeconds)), y = Y(step.Bpm, axis);
            if (i > 0 && steps[i - 1].EndSeconds >= step.StartSeconds - 0.01)
            {
                int before = Y(steps[i - 1].Bpm, axis);
                if (before != y)
                {
                    g.DrawLine(connector, x0, before, x0, y);
                }
            }

            if (step.Unsure)
            {
                float width = Math.Max(1, LogicalToDeviceUnits(LogicalUnsureLine));
                float dash = LogicalToDeviceUnits(LogicalDash) / width;
                using var dashed = new Pen(palette.MutedText, width) { DashStyle = DashStyle.Custom, DashPattern = [dash, dash] };
                g.DrawLine(dashed, x0, y, x1, y);
            }
            else
            {
                float thickness = Math.Max(1, LogicalToDeviceUnits(LogicalLine));
                using var line = new Pen(palette.Accent, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(line, x0, y, x1, y);
            }
        }
    }

    /// <summary>The steps' numbers, last, so that the playhead never writes over one: where the line crosses a number it is cut by a patch of the
    /// surface colour behind the digits.</summary>
    private void DrawNumbers(Graphics g, (double Low, double High) axis)
    {
        using var numberFont = new Font(Typeface.TextSemibold, Font.SizeInPoints, FontStyle.Regular, GraphicsUnit.Point);
        using var patch = new SolidBrush(palette.Surface);
        for (int i = 0; i < steps.Count; i++)
        {
            if (!ShowsValue(i))
            {
                continue;
            }

            TempoStep step = steps[i];
            string number = Math.Round(step.Bpm).ToString(CultureInfo.InvariantCulture);
            Size size = TextRenderer.MeasureText(number, numberFont, Size.Empty, TextFormatFlags.NoPadding);
            var spot = new Point(X(step.StartSeconds), Y(step.Bpm, axis) - LogicalToDeviceUnits(LogicalLine) - size.Height);
            if (playhead >= 0 && duration > 0 && X(playhead) >= spot.X - 1 && X(playhead) <= spot.X + size.Width)
            {
                g.FillRectangle(patch, new Rectangle(spot, size));
            }

            TextRenderer.DrawText(g, number, numberFont, spot, palette.Text, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Font.Dispose();
        }

        base.Dispose(disposing);
    }
}
