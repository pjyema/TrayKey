// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>Where the bars of a song start, from the beats the analysis found. A bar is a number of beats and the first bar starts at the
/// first beat, so the ruler on the timeline marks each bar's start by one rule.</summary>
public static class BarGrid
{
    /// <summary>The fewest beats in a bar.</summary>
    public const int FewestBeatsPerBar = 2;

    /// <summary>The most beats in a bar.</summary>
    public const int MostBeatsPerBar = 12;

    /// <summary>The time of every beat that starts a bar: the first beat, then every <paramref name="beatsPerBar"/> beats after it. A
    /// beats-per-bar outside 2 to 12 is held to the range. With fewer than two beats there is no grid to build on, so there are no bars.</summary>
    public static IReadOnlyList<double> Downbeats(IReadOnlyList<double> beats, int beatsPerBar)
    {
        ArgumentNullException.ThrowIfNull(beats);
        if (beats.Count < 2)
        {
            return [];
        }

        int perBar = Math.Clamp(beatsPerBar, FewestBeatsPerBar, MostBeatsPerBar);
        var downbeats = new List<double>((beats.Count / perBar) + 1);
        for (int index = 0; index < beats.Count; index += perBar)
        {
            downbeats.Add(beats[index]);
        }

        return downbeats;
    }
}
