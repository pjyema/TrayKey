// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Song;

namespace TrayKey.Tray.Analysis;

/// <summary>Where times are on the chord timeline: a scroll offset in seconds, a zoom in logical pixels a second and the width of the view in
/// device pixels. The song is 360,000 logical pixels wide at the greatest zoom, so nothing is laid out or painted across it: a view works
/// from the offset and paints the segments that meet the width. All pure, so the hit-testing is tested without a window.</summary>
internal readonly record struct TimelineGeometry(double PixelsPerSecond, double OffsetSeconds, int ViewWidth, int Dpi)
{
    internal const double MinimumPixelsPerSecond = 4;
    internal const double MaximumPixelsPerSecond = 200;

    /// <summary>Device pixels for one second.</summary>
    public double DevicePixelsPerSecond => PixelsPerSecond * Dpi / 96.0;

    /// <summary>How many seconds the view shows.</summary>
    public double ViewSeconds => ViewWidth / DevicePixelsPerSecond;

    public int XOf(double seconds) => (int)Math.Round((seconds - OffsetSeconds) * DevicePixelsPerSecond);

    public double TimeAt(int x) => OffsetSeconds + (x / DevicePixelsPerSecond);

    /// <summary>The same view scrolled so it starts at <paramref name="seconds"/>, kept inside the song (a short song stays at its start).</summary>
    public TimelineGeometry ScrolledTo(double seconds, double durationSeconds) =>
        this with { OffsetSeconds = Math.Clamp(seconds, 0, Math.Max(0, durationSeconds - ViewSeconds)) };

    /// <summary>Zoomed by <paramref name="factor"/>, within the limits, so the time at <paramref name="anchorX"/> stays where it is.</summary>
    public TimelineGeometry Zoomed(double factor, int anchorX, double durationSeconds)
    {
        double anchor = TimeAt(anchorX);
        double zoom = Math.Clamp(PixelsPerSecond * factor, MinimumPixelsPerSecond, MaximumPixelsPerSecond);
        var zoomed = this with { PixelsPerSecond = zoom };
        return zoomed.ScrolledTo(anchor - (anchorX / zoomed.DevicePixelsPerSecond), durationSeconds);
    }

    /// <summary>The zoom at which <paramref name="durationSeconds"/> fills the view, from the song's start, held to the limits: a song too long to
    /// fit gets the least zoom, and one so short that the greatest zoom is still wider than it gets that. With no song nothing changes.</summary>
    public TimelineGeometry Fitted(double durationSeconds)
    {
        if (durationSeconds <= 0)
        {
            return this;
        }

        double zoom = Math.Clamp(ViewWidth * 96.0 / (Dpi * durationSeconds), MinimumPixelsPerSecond, MaximumPixelsPerSecond);
        return (this with { PixelsPerSecond = zoom }).ScrolledTo(0, durationSeconds);
    }

    /// <summary>The index of the segment that holds <paramref name="seconds"/> (segments are in order and do not overlap), or -1.</summary>
    public static int SegmentAt(IReadOnlyList<ChordSegment> segments, double seconds)
    {
        int low = 0;
        int high = segments.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            ChordSegment segment = segments[middle];
            if (seconds < segment.StartSeconds)
            {
                high = middle - 1;
            }
            else if (seconds >= segment.EndSeconds)
            {
                low = middle + 1;
            }
            else
            {
                return middle;
            }
        }

        return -1;
    }

    /// <summary>The first and last segment that meet the view; (0, -1) when none does.</summary>
    public (int First, int Last) VisibleRange(IReadOnlyList<ChordSegment> segments)
    {
        double start = OffsetSeconds;
        double end = OffsetSeconds + ViewSeconds;
        int first = segments.Count;
        int low = 0;
        int high = segments.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (segments[middle].EndSeconds > start)
            {
                first = middle;
                high = middle - 1;
            }
            else
            {
                low = middle + 1;
            }
        }

        int last = first - 1;
        while (last + 1 < segments.Count && segments[last + 1].StartSeconds < end)
        {
            last++;
        }

        return first >= segments.Count ? (0, -1) : (first, last);
    }
}
