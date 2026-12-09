// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>Picks which labelled tracks to splice together.</summary>
public static class TransitionPairing
{
    /// <summary>Chooses up to <paramref name="count"/> pairs of tracks with different keys, deterministically, so two runs on the same corpus
    /// splice the same pairs and their numbers can be compared. Returns indices into <paramref name="tracks"/> (sorted by name): the first
    /// plays, then the second.</summary>
    public static IReadOnlyList<(int First, int Second)> Choose(IReadOnlyList<(string Name, MusicalKey Key)> tracks, int count)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        int[] order = [.. Enumerable.Range(0, tracks.Count).OrderBy(i => tracks[i].Name, StringComparer.Ordinal)];
        int m = order.Length;
        var pairs = new List<(int, int)>();
        if (m < 2 || count == 0)
        {
            return pairs;
        }

        // The first track of each pair is spread evenly through the sorted list; its partner starts
        // half a list away, so neighbours in name order (often the same album, often the same key)
        // are rarely paired, and moves on until the key differs.
        for (int k = 0; k < count && k < m; k++)
        {
            int start = (int)((long)k * m / Math.Min(count, m));
            for (int step = 0; step < m; step++)
            {
                int other = (start + (m / 2) + step) % m;
                if (other != start && tracks[order[other]].Key != tracks[order[start]].Key)
                {
                    pairs.Add((order[start], order[other]));
                    break;
                }
            }
        }

        return pairs;
    }
}
