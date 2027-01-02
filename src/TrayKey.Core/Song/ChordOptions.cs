// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>How the song analysis turns the chord network's scores into chords. The network and its CRF are not touched by any of it. The scores
/// below are major-minor by time, with 95 % intervals, on 259 pieces that the network's recipe was tried on and had not taught it
/// (<c>docs/research/chords.md</c>); each value was varied alone.</summary>
/// <param name="BoundaryShiftSeconds">Added to every boundary between two chords, which is held between 0 and the song's length. The network's
/// frame <c>k</c> is centred on <c>k</c> hops, so a change the path makes at frame <c>k</c> lies half a hop earlier than the frame's start:
/// <c>-0.05</c> is that half hop, the value the geometry gives and not a fitted one. With none the score is the same
/// (0.0001 lower), and with twice as much 0.0075 lower.</param>
/// <param name="ShortestSeconds">The shortest stretch kept as a chord; a shorter one is given to its longer neighbour. At 0.5 s,
/// which suited madmom's network, the score is 0.0014 lower (0.0009 to 0.0019), all of it in real recordings; 0.2 s gives 0.0003 more, for
/// chords too short to read.</param>
/// <param name="Beats">Whether the beats the analysis found decide where a chord changes. Of snapping each change to the nearest beat or half
/// beat within 0.12 s, only allowing a change at one, and only allowing it at a beat, the first is used: without it the score is 0.0019 lower
/// (0.0014 to 0.0024), and with madmom's network the other two did no better than it on GuitarSet (half beats) or much worse (whole beats,
/// -0.0110).</param>
/// <param name="FoldRareSeconds">The longest stretch of a chord that is taken back into its neighbour when it is the relative or the parallel of
/// the neighbour and a small part of the song (<see cref="ChordRareFold"/>); 0 turns it off, and the joining of pairs with it. TrayKey's own
/// network seldom makes the slip it mends, and 1.5, which suits madmom's (+0.005 on GuitarSet), takes 0.0009 from it (0.0001 to
/// 0.0018).</param>
/// <param name="FoldRareShare">How small a part of the song that chord must be, as a share of its neighbour's: at most 0.35. Fitted to madmom's
/// network, as the two below: with no limit on the share the folds were wrong as often as right on GuitarSet (-0.0016); 0.5 raised the
/// major-minor score by 0.0033 (95 % interval +0.0012 to +0.0055) before pairs were joined, and after them 0.25 and 0.35 did as well with fewer
/// folds wrong.</param>
/// <param name="ModePairDominance">How many times more of the song one mode of a root must have than the other for a pair of stretches of it
/// (an A major of a second beside an A minor of less) to join into the commoner (<see cref="ChordModePairs"/>); 0 turns it off. At 2, on
/// GuitarSet, the major-minor score rose from 0.776 to 0.780 (+0.0042, 95 % interval +0.0017 to +0.0071); 1 and 1.5 gave the same, 3 less.</param>
/// <param name="FoldRareLength">How long the short chord may be next to the chord it joins, as a share of that chord's stretch: at most 0.4.</param>
public sealed record ChordOptions(
    double BoundaryShiftSeconds = -0.05,
    double ShortestSeconds = ChordSegments.ShortestSeconds,
    ChordBeatUse Beats = ChordBeatUse.Snap,
    double FoldRareSeconds = 0,
    double FoldRareShare = ChordRareFold.DefaultShare,
    double ModePairDominance = ChordModePairs.DefaultDominance,
    double FoldRareLength = ChordRareFold.DefaultLength)
{
    /// <summary>The options a song is analysed with when none are given.</summary>
    public static ChordOptions Default { get; } = new();
}
