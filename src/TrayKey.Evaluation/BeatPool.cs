// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>The scores of a set of tracks, each counted once: the mean of each score, the median of the tracks' own median signed errors
/// (<c>null</c> when none matched a beat), and the most beats in any one second of any track, the worst case for a flash limit.</summary>
public sealed record BeatPool(
    int Tracks,
    double MeanFMeasure,
    double MeanCmlc,
    double MeanCmlt,
    double MeanAmlc,
    double MeanAmlt,
    double? MedianSignedErrorSeconds,
    int MostBeatsInASecond)
{
    public static BeatPool Of(IReadOnlyCollection<BeatScore> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        return new BeatPool(
            scores.Count,
            Mean(scores, score => score.FMeasure),
            Mean(scores, score => score.Cmlc),
            Mean(scores, score => score.Cmlt),
            Mean(scores, score => score.Amlc),
            Mean(scores, score => score.Amlt),
            BeatScoring.Median(
                scores.Where(score => score.MedianSignedErrorSeconds is not null).Select(score => score.MedianSignedErrorSeconds!.Value)),
            scores.Count == 0 ? 0 : scores.Max(score => score.MostBeatsInASecond));
    }

    private static double Mean(IReadOnlyCollection<BeatScore> scores, Func<BeatScore, double> of) => scores.Count == 0 ? 0 : scores.Average(of);
}
