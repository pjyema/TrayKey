// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;

namespace TrayKey.Core.Song;

/// <summary>Joins a chord the network split in two modes (an A major of a second and an A minor of a little less, side by side) into the mode the
/// song plays more.</summary>
/// <remarks>The network hears the third of a chord late, or not at all, so one minor chord comes out as its major for a while and then itself (or the
/// other way round): on Puta Quimera an A minor bar of 1.8 s was an A major of 1.1 s and an A minor of 0.7 s; on Macy's Day Parade a G♯ minor was
/// a G♯
/// minor of 1.1 s and a G♯ major of 3.1 s. A song hardly ever plays one root in both modes in turn within a few seconds, and when it plays one mode
/// at least twice as much as the other, that is the mode the pair most likely was. On GuitarSet's 180 excerpts, for pairs of at most 4.5 s with one
/// side under 1.5 s and a mode at least twice as common in the file, the major-minor score rose from 0.776 to 0.780 (+0.0042, 95 % interval +0.0017
/// to +0.0071; seven tracks up by 5 points, none down), by +0.0050 and +0.0033 on the two halves of the excerpts and +0.0025 against the played
/// chords;
/// from a dominance of 1 to 2 it is flat (+0.0043, +0.0045, +0.0042) and at 3 it falls to +0.0015, so a pair joins only when the song is clear
/// about it. On six whole songs with a chord chart the time on chords outside the chart fell with it.</remarks>
public static class ChordModePairs
{
    /// <summary>The longest the two stretches together may be: a bar or two at a pop tempo, not two chords of a song.</summary>
    public const double DefaultSpanSeconds = 4.5;

    /// <summary>How much more of the song one mode must have than the other for a pair to join into it.</summary>
    public const double DefaultDominance = 2;

    /// <summary>Whether two chords have the same root and differ in mode (a major and a minor, nothing else).</summary>
    public static bool AreParallel(Chord first, Chord second) =>
        first.Root == second.Root && first.Index >= 0 && second.Index >= 0 && first.Quality != second.Quality;

    /// <summary>The same stretches with each pair of neighbours that are one root in two modes, together at most <paramref name="spanSeconds"/>
    /// long and with one under <paramref name="shortestSeconds"/>, made one stretch of the mode that has at least <paramref name="dominance"/>
    /// times the other's time in the whole file (as the stretches are given), from the start of the first to the end of the second. The pair
    /// that comes first goes first, and a stretch that then has the same chord beside it is one with it, their confidences averaged over
    /// their lengths; the stretch that wins keeps its own confidence. With a <paramref name="dominance"/> of 0 or fewer than two stretches,
    /// nothing changes.</summary>
    public static IReadOnlyList<ChordSegment> Apply(
        IReadOnlyList<ChordSegment> segments,
        double dominance = DefaultDominance,
        double shortestSeconds = ChordRareFold.DefaultSeconds,
        double spanSeconds = DefaultSpanSeconds)
    {
        ArgumentNullException.ThrowIfNull(segments);
        if (dominance <= 0 || segments.Count < 2)
        {
            return segments;
        }

        var totals = new double[Chord.Count];
        foreach (ChordSegment segment in segments)
        {
            if (segment.Chord is { Index: >= 0 } chord)
            {
                totals[chord.Index] += segment.EndSeconds - segment.StartSeconds;
            }
        }

        List<ChordSegment> list = [.. segments];
        bool changed = false;
        for (int i = 0; i + 1 < list.Count;)
        {
            if (!TryJoin(list, i, totals, dominance, shortestSeconds, spanSeconds))
            {
                i++;
                continue;
            }

            changed = true;
            ChordRareFold.JoinEqual(list);
            i = 0;
        }

        return changed ? list : segments;
    }

    private static bool TryJoin(List<ChordSegment> list, int i, double[] totals, double dominance, double shortestSeconds, double spanSeconds)
    {
        ChordSegment first = list[i];
        ChordSegment second = list[i + 1];
        if (first.Chord is not { } a || second.Chord is not { } b || !AreParallel(a, b))
        {
            return false;
        }

        double firstLength = first.EndSeconds - first.StartSeconds;
        double secondLength = second.EndSeconds - second.StartSeconds;
        if (firstLength + secondLength > spanSeconds || Math.Min(firstLength, secondLength) >= shortestSeconds)
        {
            return false;
        }

        bool firstWins = totals[a.Index] >= totals[b.Index];
        double more = firstWins ? totals[a.Index] : totals[b.Index];
        double less = firstWins ? totals[b.Index] : totals[a.Index];
        if (more < dominance * less)
        {
            return false;
        }

        list[i] = (firstWins ? first : second) with { StartSeconds = first.StartSeconds, EndSeconds = second.EndSeconds };
        list.RemoveAt(i + 1);
        return true;
    }
}
