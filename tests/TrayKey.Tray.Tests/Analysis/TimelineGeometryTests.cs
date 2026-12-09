// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Where a time is on the timeline, which block a click is on, and how zooming keeps the time under the pointer still.</summary>
public class TimelineGeometryTests
{
    private static readonly ChordSegment[] Segments =
    [
        new(0, 4, new Chord(9, ChordQuality.Minor)),
        new(4, 8, null),
        new(8, 12, new Chord(5, ChordQuality.Major)),
    ];

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void AClickIsOnTheBlockAtThatTimeAtAnyDpi(int dpi)
    {
        var geometry = new TimelineGeometry(40, 2, 600, dpi);
        int x = geometry.XOf(9.0);
        Assert.Equal(2, TimelineGeometry.SegmentAt(Segments, geometry.TimeAt(x)));
        Assert.Equal(1, TimelineGeometry.SegmentAt(Segments, geometry.TimeAt(geometry.XOf(5.0))));
    }

    [Fact]
    public void ATimeOutsideEverySegmentHitsNone()
    {
        Assert.Equal(-1, TimelineGeometry.SegmentAt(Segments, -1));
        Assert.Equal(-1, TimelineGeometry.SegmentAt(Segments, 12.5));
        Assert.Equal(-1, TimelineGeometry.SegmentAt([], 1));
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(0.5)]
    public void ZoomingKeepsTheTimeUnderThePointerFixed(double factor)
    {
        var before = new TimelineGeometry(40, 30, 800, 96);
        const int pointer = 300;
        double under = before.TimeAt(pointer);
        TimelineGeometry after = before.Zoomed(factor, pointer, 600);
        Assert.InRange(after.TimeAt(pointer), under - 0.05, under + 0.05);
    }

    [Fact]
    public void ZoomStaysBetweenFourAndTwoHundredLogicalPixelsASecond()
    {
        var geometry = new TimelineGeometry(40, 0, 800, 96);
        Assert.Equal(TimelineGeometry.MaximumPixelsPerSecond, geometry.Zoomed(100, 0, 600).PixelsPerSecond);
        Assert.Equal(TimelineGeometry.MinimumPixelsPerSecond, geometry.Zoomed(0.001, 0, 600).PixelsPerSecond);
    }

    [Fact]
    public void TheOffsetNeverLeavesTheSong()
    {
        var geometry = new TimelineGeometry(40, 0, 800, 96);
        Assert.Equal(0, geometry.ScrolledTo(-5, 600).OffsetSeconds);
        Assert.Equal(600 - (800 / 40.0), geometry.ScrolledTo(9999, 600).OffsetSeconds, 6);
        Assert.Equal(0, geometry.ScrolledTo(5, 10).OffsetSeconds);   // a song shorter than the view stays at the start
    }

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void FittedShowsAShortSongWhole_FromItsStart_AtAnyDpi(int dpi)
    {
        var zoomedIn = new TimelineGeometry(120, 12, 800 * dpi / 96, dpi);
        TimelineGeometry fitted = zoomedIn.Fitted(30);

        Assert.Equal(0, fitted.OffsetSeconds);
        Assert.Equal(30, fitted.ViewSeconds, 6);
        Assert.Equal(800 / 30.0, fitted.PixelsPerSecond, 6);
    }

    [Fact]
    public void Fitted_KeepsToTheLimits_ForALongSongAndForAVeryShortOne()
    {
        var geometry = new TimelineGeometry(40, 30, 800, 96);

        TimelineGeometry hour = geometry.Fitted(3600);       // 800 px for 3600 s is under the least zoom: the most the view can show is 200 s
        Assert.Equal(TimelineGeometry.MinimumPixelsPerSecond, hour.PixelsPerSecond);
        Assert.Equal(0, hour.OffsetSeconds);
        Assert.Equal(200, hour.ViewSeconds, 6);

        TimelineGeometry brief = geometry.Fitted(2);         // 400 px a second is over the greatest zoom: the view is longer than the song
        Assert.Equal(TimelineGeometry.MaximumPixelsPerSecond, brief.PixelsPerSecond);
        Assert.True(brief.ViewSeconds >= 2);
        Assert.Equal(0, brief.OffsetSeconds);
    }

    [Fact]
    public void Fitted_NeedsASong_AndChangesNothingWithoutOne()
    {
        var geometry = new TimelineGeometry(40, 30, 800, 96);
        Assert.Equal(geometry, geometry.Fitted(0));
        Assert.Equal(geometry, geometry.Fitted(-1));
    }

    [Fact]
    public void OnlyTheSegmentsThatMeetTheViewArePainted()
    {
        var long30 = Enumerable.Range(0, 450).Select(i => new ChordSegment(i * 4, (i + 1) * 4, new Chord(i % 12, ChordQuality.Major))).ToArray();
        var geometry = new TimelineGeometry(200, 1790, 800, 96);   // at the end of a 30-minute song at 200 px/s
        (int first, int last) = geometry.VisibleRange(long30);
        Assert.InRange(last - first + 1, 1, 3);
        Assert.True(geometry.XOf(long30[first].EndSeconds) > 0);
        Assert.True(geometry.XOf(long30[last].StartSeconds) < 800);
    }
}
