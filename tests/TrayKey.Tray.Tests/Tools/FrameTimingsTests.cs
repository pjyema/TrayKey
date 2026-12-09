// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The stopwatch the motion tool wears while it measures: what each piece of a frame cost, as a median, a 95th percentile and a worst case.
/// </summary>
public class FrameTimingsTests
{
    [Fact]
    public void ASlot_IsSummarisedByItsCount_ItsMedian_ItsNinetyFifthPercentile_AndItsWorst()
    {
        var timings = new FrameTimings();
        for (int milliseconds = 1; milliseconds <= 100; milliseconds++)
        {
            timings.Record("Tick", milliseconds);
        }

        FrameTimings.Slot slot = Assert.Single(timings.Summary());

        Assert.Equal("Tick", slot.What);
        Assert.Equal(100, slot.Count);
        Assert.Equal(50.5, slot.P50, 6);
        Assert.Equal(95.05, slot.P95, 6);
        Assert.Equal(100, slot.Max, 6);
    }

    [Fact]
    public void OneSample_IsItsOwnMedian_NinetyFifthPercentile_AndWorst()
    {
        var timings = new FrameTimings();
        timings.Record("Tick", 2.5);

        FrameTimings.Slot slot = Assert.Single(timings.Summary());

        Assert.Equal(1, slot.Count);
        Assert.Equal(2.5, slot.P50, 6);
        Assert.Equal(2.5, slot.P95, 6);
        Assert.Equal(2.5, slot.Max, 6);
    }

    [Fact]
    public void TheOrderTheSamplesArriveIn_DoesNotMatter()
    {
        var timings = new FrameTimings();
        foreach (double milliseconds in new[] { 9.0, 1.0, 5.0, 3.0, 7.0 })
        {
            timings.Record("Tick", milliseconds);
        }

        FrameTimings.Slot slot = Assert.Single(timings.Summary());

        Assert.Equal(5.0, slot.P50, 6);
        Assert.Equal(9.0, slot.Max, 6);
    }

    [Fact]
    public void Slots_AreKeptApart_AndListedByName()
    {
        var timings = new FrameTimings();
        timings.Record("NotesView.Step", 1);
        timings.Record("KeyTile.Step", 2);
        timings.Record("NotesView.Step", 3);

        IReadOnlyList<FrameTimings.Slot> slots = timings.Summary();

        Assert.Equal(["KeyTile.Step", "NotesView.Step"], slots.Select(slot => slot.What));
        Assert.Equal([1, 2], slots.Select(slot => slot.Count));
    }

    [Fact]
    public void Nothing_RecordedMeansNothingSummarised()
    {
        Assert.Empty(new FrameTimings().Summary());
    }

    [Fact]
    public void Clear_ForgetsEverything_SoTheNextMeasurementStartsFresh()
    {
        var timings = new FrameTimings();
        timings.Record("Tick", 4);

        timings.Clear();

        Assert.Empty(timings.Summary());
        timings.Record("Tick", 6);
        Assert.Equal(6, Assert.Single(timings.Summary()).Max, 6);
    }

    [Fact]
    public void Add_RecordsTheTimeSinceItsStartTimestamp_InMilliseconds()
    {
        var timings = new FrameTimings();
        long tenMillisecondsAgo = Stopwatch.GetTimestamp() - (Stopwatch.Frequency / 100);

        timings.Add("Tick", tenMillisecondsAgo);

        FrameTimings.Slot slot = Assert.Single(timings.Summary());
        Assert.InRange(slot.Max, 10, 5000);        // an upper bound only so that a loaded machine cannot fail it
    }

    [Fact]
    public void ASlot_IsDescribedOnOneLine_WithTheUnitsTheMeasuringScriptReads()
    {
        var slot = new FrameTimings.Slot("KeyTile.Step", 2402, 0.1234, 0.35, 1.8);

        Assert.Equal("KeyTile.Step: n 2402, p50 0.123 ms, p95 0.350 ms, max 1.800 ms", slot.Describe());
    }
}
