// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Globalization;

namespace TrayKey.Tray.Tools;

/// <summary>A stopwatch for the pieces of a frame, worn by <c>--motion</c> while it measures: what the clock's tick, each view's step and each
/// paint cost, and the time between ticks. Nothing is timed unless one is attached, so the app never pays for it. UI thread only; a slot
/// keeps every sample (a 20 s measurement at 120 frames a second is a few thousand numbers), so the percentiles are exact.</summary>
internal sealed class FrameTimings
{
    private readonly Dictionary<string, List<double>> samples = [];

    internal readonly record struct Slot(string What, int Count, double P50, double P95, double Max)
    {
        /// <summary>The slot on one line, in the words <c>tools/measure-perf.ps1</c> reads: <c>Tick: n 2402, p50 0.400 ms, p95 1.250 ms, max
        /// 3.500 ms</c>.</summary>
        public string Describe() =>
            string.Create(CultureInfo.InvariantCulture, $"{What}: n {Count}, p50 {P50:0.000} ms, p95 {P95:0.000} ms, max {Max:0.000} ms");
    }

    /// <summary>Records the time from <paramref name="startTimestamp"/> (a <see cref="Stopwatch.GetTimestamp"/>) to now under
    /// <paramref name="what"/>.</summary>
    public void Add(string what, long startTimestamp) => Record(what, Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);

    internal void Record(string what, double milliseconds)
    {
        if (!samples.TryGetValue(what, out List<double>? slot))
        {
            slot = new List<double>(4096);
            samples.Add(what, slot);
        }

        slot.Add(milliseconds);
    }

    /// <summary>Forgets every sample so the next measurement starts fresh; the slots keep their room, so a measurement after a warm-up
    /// with the stopwatch attached allocates nothing for the stopwatch itself.</summary>
    public void Clear()
    {
        foreach (List<double> slot in samples.Values)
        {
            slot.Clear();
        }
    }

    public IReadOnlyList<Slot> Summary()
    {
        var slots = new List<Slot>(samples.Count);
        foreach ((string what, List<double> values) in samples.Where(pair => pair.Value.Count > 0).OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            double[] sorted = [.. values.Order()];
            slots.Add(new Slot(what, sorted.Length, Statistics.Percentile(sorted, 0.50), Statistics.Percentile(sorted, 0.95), sorted[^1]));
        }

        return slots;
    }
}
