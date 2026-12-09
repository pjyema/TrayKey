// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The tempo lane: a fixed axis round the headline, and each step a flat line at its own height, never stretched to fill the lane.</summary>
[Collection(WindowsCollection.Name)]
public sealed class TempoLaneTests
{
    [Fact]
    public void TheAxis_IsFixedAroundTheHeadline()
    {
        (double low, double high) = TempoLane.AxisFor(128, [new TempoStep(0, 100, 128, false)]);

        Assert.Equal(112.64, low, 6);
        Assert.Equal(143.36, high, 6);

        // A step outside that widens it, with 4 % to spare.
        (double lowAgain, double highWider) = TempoLane.AxisFor(128, [new TempoStep(0, 50, 128, false), new TempoStep(50, 100, 160, false)]);
        Assert.Equal(112.64, lowAgain, 6);
        Assert.Equal(166.4, highWider, 6);
        Assert.Equal(96, TempoLane.AxisFor(128, [new TempoStep(0, 50, 100, false)]).Low, 6);
    }

    /// <summary>The plot is 36 logical pixels tall (the lane's 56 less 16 above and 4 below) and a line of the caption font 16 (measured).</summary>
    private const double PlotLogical = 36, TextLogical = 16;

    private static IReadOnlyList<int> LabelsFor(double headline, double scale) =>
        TempoLane.AxisLabels(
            TempoLane.AxisFor(headline, [new TempoStep(0, 100, headline, false)]), PlotLogical * scale, TextLogical * scale);

    [Theory]
    [InlineData(40, 1)]
    [InlineData(60, 1.5)]
    [InlineData(92, 2)]
    [InlineData(128, 1)]
    [InlineData(183, 1)]
    [InlineData(183, 1.5)]
    [InlineData(183, 2)]
    [InlineData(240, 1)]
    [InlineData(300, 2)]
    public void TheAxisLabels_NeverTouch(double headline, double scale)
    {
        (double low, double high) = TempoLane.AxisFor(headline, [new TempoStep(0, 100, headline, false)]);
        double pixelsPerBpm = PlotLogical * scale / (high - low);

        int[] labels = [.. LabelsFor(headline, scale)];

        for (int i = 1; i < labels.Length; i++)
        {
            double gap = ((labels[i] - labels[i - 1]) * pixelsPerBpm) - (TextLogical * scale);
            Assert.True(gap >= TextLogical * scale / 4, $"{labels[i - 1]} and {labels[i]} at {headline} BPM, scale {scale}: {gap:0.0} px apart");
        }
    }

    [Fact]
    public void TheAxisKeepsAtLeastOneLabel_InsideTheAxis_AtEveryTempo()
    {
        foreach (double scale in new[] { 1, 1.5, 2 })
        {
            for (int headline = 30; headline <= 400; headline++)
            {
                (double low, double high) = TempoLane.AxisFor(headline, [new TempoStep(0, 100, headline, false)]);
                IReadOnlyList<int> labels = LabelsFor(headline, scale);

                Assert.NotEmpty(labels);
                Assert.All(labels, value => Assert.InRange(value, low, high));
            }
        }
    }

    [Fact]
    public void TheSpacingOfTheLabels_IsANiceNumber_AndTheSmallestThatFits()
    {
        int[] nice = [5, 10, 20, 25, 50, 100];
        foreach (double headline in new double[] { 60, 92, 128, 140, 183, 220, 300 })
        {
            int[] labels = [.. LabelsFor(headline, 1)];
            for (int i = 1; i < labels.Length; i++)
            {
                Assert.Contains(labels[i] - labels[i - 1], nice);
                Assert.Equal(labels[1] - labels[0], labels[i] - labels[i - 1]);
            }
        }

        Assert.Equal([120, 140], LabelsFor(128, 1));
        Assert.Equal([175, 200], LabelsFor(183, 1));
        Assert.Equal([60], LabelsFor(60, 1));
    }

    [Fact]
    public void AStepIsAFlatLine_NotStretchedToTheHeight()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false);
        using var lane = new TempoLane { Palette = palette };
        lane.Size = new Size(800, lane.LogicalToDeviceUnits(56));
        lane.Set(new TempoMap([new TempoStep(6, 200, 128, false)], Steady: true), 128, 210);
        using var picture = new Bitmap(lane.Width, lane.Height);

        lane.DrawToBitmap(picture, new Rectangle(0, 0, lane.Width, lane.Height));

        int x = (lane.Width - lane.LogicalToDeviceUnits(40)) / 2;
        int[] rows = [.. Enumerable.Range(0, lane.Height).Where(y => picture.GetPixel(x, y).ToArgb() == palette.Accent.ToArgb())];
        Assert.NotEmpty(rows);
        Assert.All(rows, y => Assert.InRange(y, lane.Height / 3, 2 * lane.Height / 3));
        Assert.True(rows.Length <= lane.LogicalToDeviceUnits(4), $"{rows.Length} rows of the accent: one line, not a block");
    }

    [Fact]
    public void ALongStepSaysItsValue_AndAnUnsureOneIsDashedInMutedText()
    {
        using var lane = new TempoLane { Palette = WindowsTheme.Of(dark: false) };
        lane.Size = new Size(800, lane.LogicalToDeviceUnits(56));
        var map = new TempoMap([new TempoStep(0, 100, 128, false), new TempoStep(100, 104, 128, true)], Steady: true);

        lane.Set(map, 128, 120);

        // The first step is wide enough for its number; the second, four seconds of 120, is not.
        Assert.Equal([true, false], lane.ValueShownForTest);
        AccessibleObject chart = lane.AccessibilityObject;
        Assert.Equal(AccessibleRole.Chart, chart.Role);
        Assert.Contains("128 BPM from 0:00 to 1:40", chart.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-30, 0)]
    [InlineData(399, 200)]
    [InlineData(5000, 200)]
    [InlineData(200, 100.2506)]
    public void AClickOnThePlot_IsTheTimeAtThatColumn_KeptInsideTheSong(int x, double expected) =>
        Assert.Equal(expected, TempoLane.TimeAt(x, 400, 200), 3);

    [Fact]
    public void ThePlotsFirstAndLastPixelAreTheSongsStartAndEnd_AtEveryPlotWidth()
    {
        foreach (int width in new[] { 2, 100, 361, 1204 })
        {
            Assert.Equal(0, TempoLane.TimeAt(0, width, 200));
            Assert.Equal(200, TempoLane.TimeAt(width - 1, width, 200));
        }

        Assert.Equal(0, TempoLane.TimeAt(10, 1, 200));       // no room: nowhere to point
    }

    [Fact]
    public void APressOnThePlot_AsksToSeek_AndADragGoesOn_EvenPastTheEnds_AndAPressInTheGutterDoesNot()
    {
        using var lane = new TempoLane { Palette = WindowsTheme.Of(dark: false) };
        lane.Size = new Size(840, lane.LogicalToDeviceUnits(56));
        lane.Set(new TempoMap([new TempoStep(0, 100, 128, false)], Steady: true), 128, 100);
        int plot = lane.Width - lane.LogicalToDeviceUnits(40);
        var times = new List<double>();
        lane.SeekRequested += (_, seconds) => times.Add(seconds);

        lane.MouseDownAt(MouseButtons.Right, 100);
        lane.MouseMoveAt(MouseButtons.Left, 100);
        Assert.Empty(times);       // the other button, and a move with no press, seek nothing

        lane.MouseDownAt(MouseButtons.Left, plot + 5);
        lane.MouseMoveAt(MouseButtons.Left, 100);
        Assert.Empty(times);       // a press among the numbers started nothing

        lane.MouseDownAt(MouseButtons.Left, 0);
        lane.MouseMoveAt(MouseButtons.Left, plot - 1);
        lane.MouseMoveAt(MouseButtons.Left, plot + 200);
        Assert.Equal([0, 100, 100], times);
    }

    [Fact]
    public void ALaneWithNoSong_SeeksNowhere()
    {
        using var lane = new TempoLane { Size = new Size(400, 56) };
        bool asked = false;
        lane.SeekRequested += (_, _) => asked = true;

        lane.MouseDownAt(MouseButtons.Left, 100);

        Assert.False(asked);
    }
}
