// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>How the song analysis turns the chord network's scores into chords. The network and its CRF are not touched by any of it.</summary>
/// <param name="BoundaryShiftSeconds">Added to every boundary between two chords, which is held between 0 and the song's length. The network's
/// frame <c>k</c> is centred on <c>k</c> hops, so a change the path makes at frame <c>k</c> lies half a hop earlier than the frame's start:
/// <c>-0.05</c> is that half hop, the value the geometry gives and not a fitted one. On GuitarSet's 180 excerpts it raised the time-weighted
/// major-minor score from 0.772 to 0.773 (+0.0014, 95 % interval +0.0004 to +0.0024) and the segmentation score from 0.868 to 0.869.</param>
/// <param name="ShortestSeconds">The shortest stretch kept as a chord; a shorter one is given to its longer neighbour. Of 0, 0.2, 0.3, 0.5 and
/// 0.8 s, 0.5 is the one nearest to 0.3 that raised the major-minor score with an interval that excludes zero (GuitarSet: 0.772 to 0.773,
/// +0.0013, +0.0007 to +0.0018, and segmentation 0.868 to 0.869); 0.8 did too, by a little more and with a wider interval. Both together
/// gave 0.775 and 0.870.</param>
/// <param name="Beats">Whether the beats the analysis found decide where a chord changes. Of snapping each change to the nearest beat or half
/// beat within 0.12 s, only allowing a change at one, and only allowing it at a beat, the first raised the major-minor score on GuitarSet
/// (0.775 to 0.776, +0.0014, 95 % interval +0.0006 to +0.0023) and the others did not do better where they were not lower (half beats +0.0005,
/// whole beats -0.0110), so the least constraining is the one used. On 28 full songs it raised the changes within 70 ms of a beat or half beat
/// from 66 % to 93 % and left the changes a minute at 31.</param>
/// <param name="FoldRareSeconds">The longest stretch of a chord that is taken back into its neighbour when it is the relative or the parallel of
/// the neighbour and a small part of the song (<see cref="ChordRareFold"/>); 0 turns it off. 1.5 is on the plateau of 1.5 to 2 s where GuitarSet's
/// major-minor score is highest.</param>
/// <param name="FoldRareShare">How small a part of the song that chord must be, as a share of its neighbour's: at most 0.35. With no limit on
/// the share the folds were wrong as often as right on GuitarSet (-0.0016); 0.5 raised the major-minor score by 0.0033 (95 % interval +0.0012 to
/// +0.0055) before pairs were joined, and after them 0.25 and 0.35 did as well with fewer folds wrong.</param>
/// <param name="ModePairDominance">How many times more of the song one mode of a root must have than the other for a pair of stretches of it
/// (an A major of a second beside an A minor of less) to join into the commoner (<see cref="ChordModePairs"/>); 0 turns it off. At 2, on
/// GuitarSet, the major-minor score rose from 0.776 to 0.780 (+0.0042, 95 % interval +0.0017 to +0.0071); 1 and 1.5 gave the same, 3 less.</param>
/// <param name="FoldRareLength">How long the short chord may be next to the chord it joins, as a share of that chord's stretch: at most 0.4.</param>
public sealed record ChordOptions(
    double BoundaryShiftSeconds = -0.05,
    double ShortestSeconds = ChordSegments.ShortestSeconds,
    ChordBeatUse Beats = ChordBeatUse.Snap,
    double FoldRareSeconds = ChordRareFold.DefaultSeconds,
    double FoldRareShare = ChordRareFold.DefaultShare,
    double ModePairDominance = ChordModePairs.DefaultDominance,
    double FoldRareLength = ChordRareFold.DefaultLength)
{
    /// <summary>The options a song is analysed with when none are given.</summary>
    public static ChordOptions Default { get; } = new();
}
