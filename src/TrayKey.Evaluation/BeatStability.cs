// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>How often a beat the light is told of is right, by how sure the pulse was when it said so: bins of 0.1 of stability, the beats in each
/// and how many fell within 70 ms of an annotated one, the first 5 s left out as <see cref="BeatScoring"/> leaves them. The pulse fades
/// under the stability below which beats are more often wrong than right.</summary>
public sealed class BeatStability
{
    /// <summary>Bins of stability: 0.0-0.1 up to 0.9-1.0, and 1.0 itself.</summary>
    public const int Bins = 11;

    /// <summary>The fewest beats a bin needs for its share to be believed.</summary>
    public const int MinimumBeats = 30;

    private readonly int[] beats = new int[Bins];
    private readonly int[] right = new int[Bins];

    /// <summary>The beats in each bin.</summary>
    public IReadOnlyList<int> Beats => beats;

    /// <summary>How many of them were within 70 ms of an annotated beat.</summary>
    public IReadOnlyList<int> Right => right;

    /// <summary>Counts <paramref name="told"/> (a beat's time and the stability it was told with) against <paramref name="reference"/>,
    /// the annotated beats, in any order.</summary>
    public void Add(IEnumerable<(double Seconds, double Stability)> told, IReadOnlyList<double> reference)
    {
        ArgumentNullException.ThrowIfNull(told);
        ArgumentNullException.ThrowIfNull(reference);
        double[] sorted = [.. reference.Order()];                       // an annotation is as it was written
        foreach ((double seconds, double stability) in told)
        {
            if (seconds < BeatScoring.TrimSeconds)
            {
                continue;
            }

            int bin = Math.Clamp((int)(stability * 10), 0, Bins - 1);
            beats[bin]++;
            if (NearestDistance(sorted, seconds) <= BeatScoring.FMeasureWindowSeconds)
            {
                right[bin]++;
            }
        }
    }

    /// <summary>The top of the highest bin of at least <see cref="MinimumBeats"/> beats in which fewer than half were right, which the
    /// pulse fades under; 0 if none.</summary>
    public double FadeBelow()
    {
        for (int bin = Bins - 1; bin >= 0; bin--)
        {
            if (beats[bin] >= MinimumBeats && right[bin] * 2 < beats[bin])
            {
                return Math.Min(1.0, (bin + 1) / 10.0);
            }
        }

        return 0;
    }

    private static double NearestDistance(double[] sorted, double seconds)
    {
        int low = 0;
        int high = sorted.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (sorted[middle] < seconds)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        double nearest = double.PositiveInfinity;
        if (low < sorted.Length)
        {
            nearest = sorted[low] - seconds;
        }

        if (low > 0)
        {
            nearest = Math.Min(nearest, seconds - sorted[low - 1]);
        }

        return nearest;
    }
}
