// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;

namespace TrayKey.Core.Song;

/// <summary>Takes a short chord that the song hardly ever plays back into the chord beside it that it is the relative or the parallel of: the tail of
/// a chord heard as its relative major (a C minor that fades into an E♭), or a major heard for a minor of the same root.</summary>
/// <remarks>The network's commonest slips are exactly these (a chord's relative and its parallel are 35 % of the wrong time on GuitarSet), and a
/// chord that has just been struck loses its root first, which leaves the notes the two share. A short chord next to its relative or parallel is
/// sometimes real, though (a C then an A minor for a beat), and nothing the network says about one frame tells the two apart: its confidence, the
/// margin by which it beat the neighbour and the side it is on were all tried and none did better than chance. What does is the song's own
/// vocabulary: a pop song plays a handful of chords again and again, so a chord that is a small part of the song beside one that is a large part is
/// far likelier to be a slip than a chord the song plays as much as its neighbour. Two things keep it from taking a chord the song really plays
/// next to its relative: the stretch is a tail (at most two fifths of its neighbour's own, where a bar of a vi after a I is about half) and the
/// chord is a third or less of its neighbour's in the file. It runs after <see cref="ChordModePairs"/>, which takes the chords the network split in
/// two modes, since a chord that was split looks rare and is not (a G♯ minor of 1.1 s beside a G♯ major of 3.1 s). On GuitarSet's 180 excerpts,
/// after the pairs, it added +0.001 (together +0.0052, 95 % interval +0.0024 to +0.0083; eight tracks up by 5 points, none down); on Creep it
/// takes the E♭ at the end of each C minor back (3.4 s to 0.6 s). Only the chord is changed: the times of every other boundary stay.</remarks>
public static class ChordRareFold
{
    /// <summary>The longest stretch that is taken back: a stretch under about a beat and a half at 120 beats a minute, on the plateau (1.5 to
    /// 2 s) where the score is highest.</summary>
    public const double DefaultSeconds = 1.5;

    /// <summary>How small a part of the song the short chord must be next to the chord it joins, as a share of that chord's: a third.</summary>
    public const double DefaultShare = 0.35;

    /// <summary>How long the short chord may be next to the chord it joins, as a share of that chord's own stretch: two fifths. A chord's tail is a
    /// fraction of the chord; a bar of a chord that really follows another (a G♯ minor after a B, the vi after the I) is about half of it.</summary>
    public const double DefaultLength = 0.4;

    /// <summary>Whether two chords are the relative of each other (a major and the minor three semitones below it) or the parallel (the same
    /// root, major and minor). Only major and minor chords are related to anything.</summary>
    public static bool AreRelatedOrParallel(Chord first, Chord second)
    {
        if (first.Quality == second.Quality || first.Index < 0 || second.Index < 0)
        {
            return false;
        }

        (Chord major, Chord minor) = first.Quality == ChordQuality.Major ? (first, second) : (second, first);
        return major.Root == minor.Root || major.Root == (minor.Root + 3) % 12;
    }

    /// <summary>The same stretches with each short, rare chord joined to the longer chord beside it that it is the relative or the parallel of. A
    /// chord counts when it lasts under <paramref name="longestSeconds"/>, no more than <paramref name="lengthShare"/> of that neighbour's
    /// stretch, and its total time in the song is at most <paramref name="share"/> of that neighbour's; of two neighbours the longer is taken. The
    /// shortest goes first, and the totals are those of the stretches as given. With a <paramref name="longestSeconds"/> of 0 or fewer than three
    /// stretches, nothing changes. The neighbour keeps its own confidence, and two stretches of a chord that meet are one, their confidences
    /// averaged over their lengths.</summary>
    public static IReadOnlyList<ChordSegment> Apply(
        IReadOnlyList<ChordSegment> segments, double longestSeconds = DefaultSeconds, double share = DefaultShare, double lengthShare = DefaultLength)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentOutOfRangeException.ThrowIfNegative(share);
        ArgumentOutOfRangeException.ThrowIfNegative(lengthShare);
        if (longestSeconds <= 0 || segments.Count < 3)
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
        while (true)
        {
            (int blip, int into) = Next(list, totals, longestSeconds, share, lengthShare);
            if (blip < 0)
            {
                return changed ? list : segments;
            }

            changed = true;
            ChordSegment taken = list[blip];
            list[into] = into < blip ? list[into] with { EndSeconds = taken.EndSeconds } : list[into] with { StartSeconds = taken.StartSeconds };
            list.RemoveAt(blip);
            JoinEqual(list);
        }
    }

    /// <summary>The shortest stretch to take back and the stretch to give it to, or -1 when none is.</summary>
    private static (int Blip, int Into) Next(
        List<ChordSegment> list, double[] totals, double longestSeconds, double share, double lengthShare)
    {
        int blip = -1;
        int into = -1;
        for (int i = 0; i < list.Count; i++)
        {
            ChordSegment segment = list[i];
            double length = segment.EndSeconds - segment.StartSeconds;
            if (segment.Chord is not { Index: >= 0 } chord || length >= longestSeconds)
            {
                continue;
            }

            int best = -1;
            foreach (int neighbour in new[] { i - 1, i + 1 })
            {
                if (neighbour < 0 || neighbour >= list.Count || list[neighbour].Chord is not { Index: >= 0 } other)
                {
                    continue;
                }

                double otherLength = list[neighbour].EndSeconds - list[neighbour].StartSeconds;
                if (otherLength > length && length <= lengthShare * otherLength && AreRelatedOrParallel(chord, other)
                    && totals[chord.Index] <= share * totals[other.Index]
                    && (best < 0 || otherLength > list[best].EndSeconds - list[best].StartSeconds))
                {
                    best = neighbour;
                }
            }

            if (best >= 0 && (blip < 0 || length < list[blip].EndSeconds - list[blip].StartSeconds))
            {
                blip = i;
                into = best;
            }
        }

        return (blip, into);
    }

    /// <summary>Makes one stretch of every run of neighbours with the same chord, their confidences averaged over their lengths.</summary>
    internal static void JoinEqual(List<ChordSegment> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            ChordSegment before = list[i - 1];
            ChordSegment after = list[i];
            if (before.Chord == after.Chord)
            {
                double first = before.EndSeconds - before.StartSeconds;
                double second = after.EndSeconds - after.StartSeconds;
                double total = first + second;
                double confidence = total > 0 ? ((before.Confidence * first) + (after.Confidence * second)) / total : before.Confidence;
                list[i - 1] = before with { EndSeconds = after.EndSeconds, Confidence = confidence };
                list.RemoveAt(i);
            }
        }
    }
}
