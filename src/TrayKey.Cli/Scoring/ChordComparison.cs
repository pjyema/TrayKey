// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli.Reports;
using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>Reading a chord run against a baseline: the change in the time-weighted major-minor score and in the segmentation score, each with
/// the paired 95 % interval over the tracks both runs scored.</summary>
internal static class ChordComparison
{
    /// <summary>A track whose score moved this much is counted as having moved.</summary>
    private const double ListedMove = 0.05;

    /// <summary>The change in major-minor score under which the whole interval is a regression and not noise.</summary>
    private const double RegressionFloor = -0.005;

    /// <summary>Prints the comparison and returns the exit code: 4 when the whole interval of the major-minor change lies below -0.005,
    /// else 0.</summary>
    internal static int Compare(ChordReport baseline, ChordReport current)
    {
        Console.WriteLine();
        Console.WriteLine(Invariant.Format($"Comparing against baseline from {baseline.GeneratedAt:u}:"));
        if (baseline.Settings != current.Settings)
        {
            Console.WriteLine($"  WARNING: the baseline ran with \"{baseline.Settings}\"; this run with \"{current.Settings}\".");
        }

        if (baseline.Machine is { } then && current.Machine is { } here && then != here)
        {
            Console.WriteLine($"  Note: the baseline was made on {then}, this run on {here}.");
        }

        Dictionary<string, ChordTrackReport> before = baseline.Tracks.Where(track => track.Score is not null).ToDictionary(track => track.Name);
        List<(ChordScore Before, ChordScore After)> pairs =
        [
            .. current.Tracks
                .Where(track => track.Score is not null && before.ContainsKey(track.Name))
                .Select(track => (before[track.Name].Score!, track.Score!)),
        ];
        if (pairs.Count == 0)
        {
            Console.WriteLine("No track with a reference in this run and the baseline both; nothing to compare.");
            return 0;
        }

        double[] majMin = [.. pairs.Select(pair => pair.After.MajMin - pair.Before.MajMin)];
        double[] weights = [.. pairs.Select(pair => pair.Before.ScoredSeconds)];
        double[] segmentation = [.. pairs.Select(pair => pair.After.Segmentation - pair.Before.Segmentation)];
        BootstrapInterval majMinInterval = PairedBootstrap.WeightedMeanDifference(majMin, weights);
        BootstrapInterval segmentationInterval = PairedBootstrap.MeanDifference(segmentation);

        double scored = weights.Sum();
        double beforeWeighted = scored > 0 ? pairs.Sum(pair => pair.Before.MajMinSeconds) / scored : 0;
        double afterWeighted = scored > 0 ? pairs.Sum(pair => pair.After.MajMinSeconds) / scored : 0;
        Console.WriteLine(Invariant.Format($"Over the {pairs.Count} tracks both scored:"));
        Console.WriteLine(Invariant.Format($"  majmin, weighted by time {beforeWeighted:F3} -> {afterWeighted:F3}, ") + Describe(majMinInterval));
        Console.WriteLine(Invariant.Format(
            $"  segmentation, mean {pairs.Average(pair => pair.Before.Segmentation):F3} -> {pairs.Average(pair => pair.After.Segmentation):F3}, ")
            + Describe(segmentationInterval));
        int up = majMin.Count(d => d >= ListedMove);
        int down = majMin.Count(d => d <= -ListedMove);
        Console.WriteLine(Invariant.Format($"  tracks that moved {ListedMove * 100:F0} points or more in majmin: {up} up, {down} down"));

        if (majMinInterval.High < RegressionFloor)
        {
            Console.WriteLine("FAIL: the whole interval of the change in majmin lies below -0.005: a regression, not noise.");
            return 4;
        }

        return 0;
    }

    private static string Describe(BootstrapInterval interval) =>
        Invariant.Format($"{interval.Delta:+0.0000;-0.0000;+0.0000} (95% interval {interval.Low:+0.0000;-0.0000;+0.0000} ") +
        Invariant.Format($"to {interval.High:+0.0000;-0.0000;+0.0000})");
}
