// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>Peak-picking helpers shared by tempo scores and the tempo tracker.</summary>
internal static class TempoCurve
{
    public static int ArgMax(ReadOnlySpan<double> values)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] > values[best])
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>Fits a parabola through a peak and its neighbours: the grid is 0.25 BPM, and the display
    /// wants better than that.</summary>
    public static double RefinedPeak(ReadOnlySpan<double> values, int index)
    {
        if (index <= 0 || index >= values.Length - 1)
        {
            return index;
        }

        double left = values[index - 1];
        double centre = values[index];
        double right = values[index + 1];
        double curvature = left - (2 * centre) + right;
        if (curvature >= 0)
        {
            return index;
        }

        double offset = 0.5 * (left - right) / curvature;
        return index + Math.Clamp(offset, -0.5, 0.5);
    }

    public static IEnumerable<int> LocalMaxima(double[] values)
    {
        for (int i = 1; i < values.Length - 1; i++)
        {
            if (values[i] > 0 && values[i] >= values[i - 1] && values[i] > values[i + 1])
            {
                yield return i;
            }
        }
    }
}
