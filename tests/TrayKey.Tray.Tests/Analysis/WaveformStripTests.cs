// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The strip's arithmetic: columns from buckets, a click to a time, and the tempo line's points.</summary>
public class WaveformStripTests
{
    [Fact]
    public void EveryColumnHoldsTheExtremesOfItsBuckets()
    {
        var outline = new Waveform([-0.1f, -0.9f, -0.2f, -0.3f], [0.1f, 0.2f, 0.8f, 0.3f]);
        (float[] min, float[] max) = WaveformStrip.Reduce(outline, 2);
        Assert.Equal([-0.9f, -0.3f], min);
        Assert.Equal([0.2f, 0.8f], max);
    }

    [Fact]
    public void MoreColumnsThanBucketsStillFillsEveryColumn()
    {
        var outline = new Waveform([-0.5f], [0.5f]);
        (float[] min, float[] max) = WaveformStrip.Reduce(outline, 4);
        Assert.All(min, v => Assert.Equal(-0.5f, v));
        Assert.All(max, v => Assert.Equal(0.5f, v));
    }

    [Fact]
    public void ATimeIsKeptInsideTheSong()
    {
        Assert.Equal(0, WaveformStrip.TimeAt(-10, 400, 200));
        Assert.Equal(100, WaveformStrip.TimeAt(200, 400, 200));
        Assert.Equal(200, WaveformStrip.TimeAt(9999, 400, 200));
    }

    [Theory]
    [InlineData(0, 22.5, 274, 0, 33)]
    [InlineData(137, 159.5, 274, 200, 33)]
    [InlineData(251.5, 274, 274, 367, 33)]
    public void TheFrameIsAsWideAsThePartOfTheSongInView_AtThatPlaceInTheStrip(double start, double end, double duration, int left, int width)
    {
        Rectangle? frame = WaveformStrip.FrameOf(start, end, duration, 400, 66);

        Assert.Equal(new Rectangle(left, 0, width, 66), frame);
    }

    [Theory]
    [InlineData(0, 30, 30)]
    [InlineData(0, 37.5, 30)]       // the view runs past the end of a short song
    public void TheWholeSongInView_IsAFrameAsWideAsTheStrip(double start, double end, double duration) =>
        Assert.Equal(new Rectangle(0, 0, 400, 66), WaveformStrip.FrameOf(start, end, duration, 400, 66));

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(0, 10, -1)]
    [InlineData(5, 5, 100)]
    [InlineData(8, 5, 100)]
    public void NoFrame_WithNoSongOrNoView(double start, double end, double duration) =>
        Assert.Null(WaveformStrip.FrameOf(start, end, duration, 400, 66));

    [Fact]
    public void NoFrame_InAStripWithNoRoom()
    {
        Assert.Null(WaveformStrip.FrameOf(0, 10, 100, 0, 66));
        Assert.Null(WaveformStrip.FrameOf(0, 10, 100, 400, 0));
    }

    [Fact]
    public void AViewTooNarrowToSee_GetsAFrameWideEnoughToSee_InsideTheStrip()
    {
        // Four seconds of a 30-minute song across 800 pixels is two pixels: a frame that thin would be a line with nothing in it.
        Assert.Equal(new Rectangle(44, 0, 3, 66), WaveformStrip.FrameOf(100, 104, 1800, 800, 66));
        Assert.Equal(new Rectangle(797, 0, 3, 66), WaveformStrip.FrameOf(1796, 1800, 1800, 800, 66));
        Assert.Equal(new Rectangle(0, 0, 3, 66), WaveformStrip.FrameOf(0, 4, 1800, 800, 66));
        Assert.Equal(new Rectangle(43, 0, 5, 66), WaveformStrip.FrameOf(100, 104, 1800, 800, 66, minimumWidth: 5));
    }

    [Fact]
    public void AMoveOfTheBox_ChangesItsEdgesAndTheColumnsOfTintOnlyOneCovers_NeverTheMiddleOfBoth()
    {
        var bounds = new Rectangle(0, 0, 400, 66);
        IReadOnlyList<Rectangle> areas = WaveformStrip.Changed(new Rectangle(100, 0, 100, 66), new Rectangle(120, 0, 100, 66), 3, bounds);

        Assert.Contains(new Rectangle(100, 0, 20, 66), areas);
        Assert.Contains(new Rectangle(200, 0, 20, 66), areas);
        Assert.DoesNotContain(areas, area => area.Contains(150, 30));
        Assert.All(areas, area => Assert.True(bounds.Contains(area)));

        // Boxes that share nothing repaint both whole; none to none repaints nothing; a first box is repainted whole.
        Assert.Contains(new Rectangle(0, 0, 20, 66), WaveformStrip.Changed(new Rectangle(0, 0, 20, 66), new Rectangle(300, 0, 20, 66), 3, bounds));
        Assert.Empty(WaveformStrip.Changed(null, null, 3, bounds));
        Assert.Contains(new Rectangle(0, 0, 20, 66), WaveformStrip.Changed(null, new Rectangle(0, 0, 20, 66), 3, bounds));
    }

    [Fact]
    public void ASliverOfALongSong_IsAWideEnoughBox_WithAMiddleOfTintInsideItsStrokes()
    {
        using var wave = new WaveformStrip { Width = 800 };
        wave.Palette = WindowsTheme.Of(dark: false);
        wave.Set(null, [], 1800);
        wave.SetView(100, 100.5);

        int stroke = Math.Max(1, wave.LogicalToDeviceUnits(2)), keyline = Math.Max(1, wave.LogicalToDeviceUnits(1));
        Assert.True(wave.Frame!.Value.Width > 2 * (stroke + keyline) + 1, "a middle of tint is left inside both strokes and keylines");
        Assert.True(wave.Frame.Value.Width >= wave.LogicalToDeviceUnits(8));
    }

    [Fact]
    public void TheFramesEdges_AreFourStripsInsideIt_ThatNeverOverlap()
    {
        Rectangle[] edges = WaveformStrip.Edges(new Rectangle(10, 0, 20, 66), 2);

        Assert.Equal(
            [new Rectangle(10, 0, 20, 2), new Rectangle(10, 64, 20, 2), new Rectangle(10, 2, 2, 62), new Rectangle(28, 2, 2, 62)], edges);
        Assert.Equal((20 * 66) - (16 * 62), edges.Sum(edge => edge.Width * edge.Height));
    }
}
