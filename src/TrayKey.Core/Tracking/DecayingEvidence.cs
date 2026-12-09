// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Tracking;

/// <summary>An exponentially decayed, time-weighted sum of distributions - the accumulation step shared by
/// <see cref="KeyTracker"/> and <see cref="TempoTracker"/>.</summary>
/// <remarks>
/// Each added distribution is normalised to sum to one and weighted by how much <i>new</i> audio its
/// window covers (successive windows overlap, so a reading only adds the seconds since the previous
/// one) and by how long its window was (a reading from a short window is worth less). Decay is by
/// elapsed time, not by reading count, so behaviour does not depend on the analysis interval.
/// </remarks>
internal sealed class DecayingEvidence
{
    private readonly double[] values;
    private readonly double memorySeconds;
    private readonly double fullWindowSeconds;
    private double? lastUpdateSeconds;

    public DecayingEvidence(int size, double memorySeconds, double fullWindowSeconds)
    {
        values = new double[size];
        this.memorySeconds = memorySeconds;
        this.fullWindowSeconds = fullWindowSeconds;
    }

    /// <summary>Total weight held, in seconds of full-window audio after decay.</summary>
    public double Total { get; private set; }

    public ReadOnlySpan<double> Values => values;

    public double Share(int index) => Total > 0 ? values[index] / Total : 0;

    /// <summary>Folds in one reading. Negative entries are treated as zero.</summary>
    public void Add(ReadOnlySpan<double> distribution, double nowSeconds, double windowSeconds)
    {
        // One non-finite entry would turn every stored value into NaN for good; such a reading carries no information.
        double total = 0;
        foreach (double value in distribution)
        {
            total += value;
        }

        if (!double.IsFinite(total))
        {
            return;
        }

        double elapsed = lastUpdateSeconds is { } last ? Math.Max(0, nowSeconds - last) : windowSeconds;
        double newSeconds = Math.Min(elapsed, windowSeconds);
        double reliability = Math.Min(1.0, windowSeconds / fullWindowSeconds);
        double weight = newSeconds * reliability;
        double decay = lastUpdateSeconds is null ? 1.0 : Math.Exp(-elapsed / memorySeconds);
        lastUpdateSeconds = nowSeconds;

        double sum = 0;
        foreach (double value in distribution)
        {
            sum += Math.Max(0, value);
        }

        // A detector is not obliged to return a normalised distribution; make it one so every
        // reading carries the same total weight. An all-zero reading carries no information.
        double scale = sum > 0 ? weight / sum : 0;
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = (values[i] * decay) + (Math.Max(0, distribution[i]) * scale);
        }

        Total = (Total * decay) + (scale > 0 ? weight : 0);
    }

    public void Clear()
    {
        Array.Clear(values);
        Total = 0;
        lastUpdateSeconds = null;
    }
}
