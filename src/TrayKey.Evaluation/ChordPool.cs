// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// The scores of a set of tracks, counted two ways: each track once, and each second once. The major-minor and root means leave out a track that
/// had nothing to score (all its chords unscorable), since for it 0 would mean "wrong" and not "nothing to compare"; the segmentation means and
/// <see cref="Tracks"/> count every track, since segmentation does not depend on which chords can be scored.
/// </summary>
/// <param name="Tracks">How many tracks.</param>
/// <param name="MeanMajMin">The tracks' major-minor scores averaged, over the tracks that had something to score.</param>
/// <param name="MeanRoot">The same for the root.</param>
/// <param name="MeanOverSegmentation">The tracks' over-segmentation scores averaged.</param>
/// <param name="MeanUnderSegmentation">The tracks' under-segmentation scores averaged.</param>
/// <param name="WeightedMajMin">The seconds right over the seconds scorable, over all the tracks: long tracks count for more.</param>
/// <param name="WeightedRoot">The same for the root.</param>
public sealed record ChordPool(
    int Tracks,
    double MeanMajMin,
    double MeanRoot,
    double MeanOverSegmentation,
    double MeanUnderSegmentation,
    double WeightedMajMin,
    double WeightedRoot)
{
    /// <summary>The worse of the two mean segmentation scores.</summary>
    public double MeanSegmentation => Math.Min(MeanOverSegmentation, MeanUnderSegmentation);

    /// <summary>Pools the scores of a set of tracks.</summary>
    public static ChordPool Of(IReadOnlyCollection<ChordScore> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ChordScore[] all = [.. scores];
        ChordScore[] scorable = [.. all.Where(score => score.ScoredSeconds > 0)];
        double scored = all.Sum(score => score.ScoredSeconds);
        double rootScored = all.Sum(score => score.RootScoredSeconds);
        return new ChordPool(
            all.Length,
            Mean(scorable, score => score.MajMin),
            Mean(scorable, score => score.Root),
            Mean(all, score => score.OverSegmentation),
            Mean(all, score => score.UnderSegmentation),
            scored > 0 ? all.Sum(score => score.MajMinSeconds) / scored : 0,
            rootScored > 0 ? all.Sum(score => score.RootSeconds) / rootScored : 0);
    }

    private static double Mean(ChordScore[] scores, Func<ChordScore, double> of) => scores.Length == 0 ? 0 : scores.Average(of);
}
