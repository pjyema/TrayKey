// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli.Reports;
using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>Reading beat reports against each other: <c>--compare</c> (a replay against a committed baseline, with the tracks that moved)
/// and <c>--pool</c> (several corpora at once). Nothing here runs a corpus; that is <see cref="BeatEvaluation"/>. The score is CMLt, each
/// track once.</summary>
internal static class BeatComparison
{
    /// <summary>A track whose CMLt moved this much is listed; smaller moves are only counted.</summary>
    private const double ListedMove = 0.05;

    /// <summary>The change in CMLt under which the whole interval is a regression and not noise (as for keys).</summary>
    private const double RegressionFloor = -0.005;

    /// <summary>Prints a per-track and summary diff against <paramref name="baseline"/>, with the paired interval of the change in CMLt.
    /// Returns <c>false</c> (a caller should exit non-zero) when the score drops by more than <paramref name="threshold"/>, or when the
    /// whole 95 % interval of the change lies below -0.005. Tracks scored in only one of the two reports do not take part.</summary>
    internal static bool Compare(BeatReport baseline, BeatReport current, double threshold)
    {
        Console.WriteLine();
        Console.WriteLine(Invariant.Format($"Comparing against baseline from {baseline.GeneratedAt:u}:"));
        WarnIfNotLikeForLike(baseline, current);

        Dictionary<string, BeatTrackReport> baselineByName = baseline.Tracks.ToDictionary(track => track.Name);
        HashSet<string> currentNames = [.. current.Tracks.Select(track => track.Name)];
        foreach (BeatTrackReport track in current.Tracks.Where(track => !baselineByName.ContainsKey(track.Name)))
        {
            Console.WriteLine($"  {track.Name}: new track, no baseline");
        }

        foreach (string removed in baselineByName.Keys.Where(name => !currentNames.Contains(name)))
        {
            Console.WriteLine($"  {removed}: in baseline but not in this run");
        }

        PairedChange? change = PairedChange.Of(baseline, current);
        if (change is null)
        {
            Console.WriteLine("No track in this run and the baseline both; nothing to compare.");
            return true;
        }

        foreach ((string name, double before, double after) in change.Moves.Where(move => Math.Abs(move.After - move.Before) >= ListedMove))
        {
            Console.WriteLine(Invariant.Format($"  {name}: CMLt {before:F3} -> {after:F3} ({after - before:+0.000;-0.000;+0.000})"));
        }

        change.Print("  ");
        bool failed = false;
        if (change.Interval.Delta < -threshold)
        {
            failed = true;
            Console.WriteLine(Invariant.Format($"FAIL: CMLt dropped by more than the {threshold:F3} threshold."));
        }

        if (change.Interval.High < RegressionFloor)
        {
            failed = true;
            Console.WriteLine("FAIL: the whole interval of the change lies below -0.005: a regression, not noise.");
        }

        return !failed;
    }

    /// <summary><c>--pool</c>: several finished runs against their baselines, each corpus on its own line and then one interval over all
    /// of them in which every corpus weighs the same.</summary>
    internal static int Pool(IReadOnlyList<(string Run, string Baseline)> pairs)
    {
        var corpora = new List<IReadOnlyList<double>>();
        foreach ((string runPath, string baselinePath) in pairs)
        {
            BeatReport? run = BeatReportFile.Read(runPath);
            BeatReport? baseline = BeatReportFile.Read(baselinePath);
            if (run is null || baseline is null)
            {
                return 2;
            }

            Console.WriteLine($"{Path.GetFileName(runPath)} against {Path.GetFileName(baselinePath)}:");
            WarnIfNotLikeForLike(baseline, run);
            PairedChange? change = PairedChange.Of(baseline, run);
            if (change is null)
            {
                Console.WriteLine("  no track in both; left out of the pool");
                continue;
            }

            change.Print("  ");
            corpora.Add(change.Differences);
        }

        if (corpora.Count == 0)
        {
            Console.Error.WriteLine("Nothing to pool.");
            return 3;
        }

        BootstrapInterval pooled = PairedBootstrap.PooledMeanDifference(corpora);
        Console.WriteLine();
        Console.WriteLine(Invariant.Format(
            $"Pooled over {corpora.Count} corpora, each weighing the same: {pooled.Delta:+0.0000;-0.0000;+0.0000} CMLt ") + Invariant.Format(
            $"(95% interval {pooled.Low:+0.0000;-0.0000;+0.0000} to {pooled.High:+0.0000;-0.0000;+0.0000})") +
            (pooled.IsAboveZero ? ": a gain." : pooled.IsBelowZero ? ": a loss." : ": not told apart from no change."));
        return 0;
    }

    /// <summary>Says when two reports cannot be compared track for track: made with different settings, or on different machines.</summary>
    private static void WarnIfNotLikeForLike(BeatReport baseline, BeatReport current)
    {
        if (baseline.Settings is { } before && current.Settings is { } now && !string.Equals(before, now, StringComparison.Ordinal))
        {
            Console.WriteLine($"  WARNING: the baseline ran with {before}; this run with {now}. The settings move every track, so the " +
                $"differences below are partly the settings'.");
        }

        if (baseline.Machine is { } then && current.Machine is { } here && !string.Equals(then, here, StringComparison.Ordinal))
        {
            Console.WriteLine($"  Note: the baseline was made on {then}, this run on {here}: if one track's difference matters, rerun the " +
                $"baseline here.");
        }
    }

    /// <summary>The tracks two reports both scored, and how the change moved their CMLt.</summary>
    private sealed class PairedChange
    {
        private PairedChange(List<(string Name, double Before, double After)> moves)
        {
            Moves = moves;
            Differences = [.. moves.Select(move => move.After - move.Before)];
            Interval = PairedBootstrap.MeanDifference(Differences);
            Before = moves.Average(move => move.Before);
            After = moves.Average(move => move.After);
        }

        public List<(string Name, double Before, double After)> Moves { get; }

        public List<double> Differences { get; }

        public BootstrapInterval Interval { get; }

        public double Before { get; }

        public double After { get; }

        public static PairedChange? Of(BeatReport baseline, BeatReport current)
        {
            Dictionary<string, BeatTrackReport> baselineByName = baseline.Tracks.ToDictionary(track => track.Name);
            var moves = new List<(string, double, double)>();
            foreach (BeatTrackReport track in current.Tracks)
            {
                if (baselineByName.TryGetValue(track.Name, out BeatTrackReport? old))
                {
                    moves.Add((track.Name, old.Cmlt, track.Cmlt));
                }
            }

            return moves.Count == 0 ? null : new PairedChange(moves);
        }

        public void Print(string indent)
        {
            int up = Differences.Count(difference => difference >= ListedMove);
            int down = Differences.Count(difference => difference <= -ListedMove);
            Console.WriteLine(
                Invariant.Format($"{indent}Over the {Differences.Count} tracks both scored: CMLt {Before:F3} -> {After:F3}, ") +
                Invariant.Format($"{Interval.Delta:+0.0000;-0.0000;+0.0000} (95% interval {Interval.Low:+0.0000;-0.0000;+0.0000} to ") +
                Invariant.Format($"{Interval.High:+0.0000;-0.0000;+0.0000})"));
            Console.WriteLine(
                Invariant.Format($"{indent}Tracks that moved {ListedMove * 100:F0} points or more: {up} up, {down} down (sign test p = ") +
                Invariant.Format($"{SignTest.TwoSidedPValue(up, down):F3})"));
        }
    }
}
