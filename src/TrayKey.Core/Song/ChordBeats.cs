// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>The moments a chord is put on once the beats are known: the beats and the half beats between them (the tatums), and the move of a
/// time onto one.</summary>
public static class ChordBeats
{
    /// <summary>Fewer beats than this are not a pulse to trust: a handful found in a song that has none would pull chords onto them.</summary>
    public const int MinimumBeats = 8;

    /// <summary>The farthest a change moves to reach a tatum when it is snapped: a little over a frame of the network, so a change is not
    /// dragged across a beat's worth of music.</summary>
    public const double SnapWithinSeconds = 0.12;

    /// <summary><paramref name="beats"/> (in time order) and the midpoint of every two neighbours: the moments a chord may be put on.</summary>
    public static IReadOnlyList<double> Tatums(IReadOnlyList<double> beats)
    {
        ArgumentNullException.ThrowIfNull(beats);
        if (beats.Count < 2)
        {
            return [.. beats];
        }

        var tatums = new List<double>((2 * beats.Count) - 1);
        for (int i = 0; i < beats.Count; i++)
        {
            if (i > 0)
            {
                tatums.Add((beats[i - 1] + beats[i]) / 2);
            }

            tatums.Add(beats[i]);
        }

        return tatums;
    }

    /// <summary>The tatum nearest <paramref name="seconds"/> when it is within <paramref name="within"/> of it, and otherwise
    /// <paramref name="seconds"/> as it was. <paramref name="tatums"/> are in time order.</summary>
    public static double Snap(double seconds, IReadOnlyList<double> tatums, double within)
    {
        ArgumentNullException.ThrowIfNull(tatums);
        double nearest = seconds;
        double distance = double.PositiveInfinity;
        int after = BinarySearch(tatums, seconds);
        for (int i = Math.Max(after - 1, 0); i <= Math.Min(after, tatums.Count - 1); i++)
        {
            double gap = Math.Abs(tatums[i] - seconds);
            if (gap < distance)
            {
                distance = gap;
                nearest = tatums[i];
            }
        }

        return distance <= within ? nearest : seconds;
    }

    /// <summary>The index of the first tatum not before <paramref name="seconds"/>, or the count when none is.</summary>
    private static int BinarySearch(IReadOnlyList<double> tatums, double seconds)
    {
        int low = 0, high = tatums.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (tatums[middle] < seconds)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
