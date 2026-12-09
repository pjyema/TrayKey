// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>The medians and percentiles the program's tools quote. Each takes the values already sorted, so a caller that has sorted them for
/// another reason does not sort twice, and throws for none: what an empty set should say (NaN, null, nothing) is the caller's to decide.</summary>
public static class Statistics
{
    /// <summary>The middle value, or the mean of the two middle ones when there is an even number of them.</summary>
    public static double Median(ReadOnlySpan<double> sorted)
    {
        RequireSome(sorted);
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    /// <summary>The middle value, or the upper of the two middle ones when there is an even number of them.</summary>
    public static double UpperMedian(ReadOnlySpan<double> sorted)
    {
        RequireSome(sorted);
        return sorted[sorted.Length / 2];
    }

    /// <summary>The value a <paramref name="fraction"/> (0 to 1) of the way up, by linear interpolation between the two nearest ranks.</summary>
    public static double Percentile(ReadOnlySpan<double> sorted, double fraction)
    {
        RequireSome(sorted);
        double rank = fraction * (sorted.Length - 1);
        int below = (int)Math.Floor(rank);
        int above = Math.Min(below + 1, sorted.Length - 1);
        return sorted[below] + ((rank - below) * (sorted[above] - sorted[below]));
    }

    private static void RequireSome(ReadOnlySpan<double> sorted)
    {
        if (sorted.IsEmpty)
        {
            throw new ArgumentException("There are no values to take a median or a percentile of.", nameof(sorted));
        }
    }
}
