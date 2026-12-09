// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli.Reports;
using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>Reading evaluation reports against each other: <c>--compare</c> (this run against a committed baseline, with the tracks that
/// moved a whole error class) and <c>--pool</c> (several corpora at once). Nothing here runs a corpus; that is <see cref="KeyEvaluation"/>.</summary>
internal static class EvaluationComparison
{
    /// <summary>Prints a per-track and summary diff against <paramref name="baseline"/>, with the paired interval of the change. Returns
    /// <c>false</c> (a caller should exit non-zero) when mean MIREX drops by more than <paramref name="threshold"/>, or when the whole 95
    /// % interval of the change lies below -0.005. Tracks that moved a whole error class are counted each way and tested, not failed on
    /// one by one; tracks with no key ground truth in either report do not take part.</summary>
    internal static bool Compare(EvalReport baseline, EvalReport current, double threshold)
    {
        Dictionary<string, TrackReport> baselineByName = baseline.Tracks.ToDictionary(t => t.Name);
        var currentNames = current.Tracks.Select(t => t.Name).ToHashSet();

        Console.WriteLine();
        Console.WriteLine(Invariant.Format($"Comparing against baseline from {baseline.GeneratedAt:u}:"));
        WarnIfNotLikeForLike(baseline, current);

        foreach (TrackReport track in current.Tracks)
        {
            if (!baselineByName.TryGetValue(track.Name, out TrackReport? before))
            {
                Console.WriteLine($"  {track.Name}: new track, no baseline");
                continue;
            }

            if (track.Mirex is not { } currentMirex || before.Mirex is not { } beforeMirex)
            {
                continue;
            }

            double delta = currentMirex - beforeMirex;
            if (delta != 0)
            {
                string marker = Severity(currentMirex) > Severity(beforeMirex) ? "  a whole error class worse"
                    : Severity(currentMirex) < Severity(beforeMirex) ? "  a whole error class better"
                    : string.Empty;
                Console.WriteLine(Invariant.Format(
                    $"  {track.Name}: MIREX {beforeMirex:F2} -> {currentMirex:F2} ({delta:+0.00;-0.00;+0.00}){marker}"));
            }
        }

        foreach (string removedName in baselineByName.Keys.Where(name => !currentNames.Contains(name)))
        {
            Console.WriteLine($"  {removedName}: in baseline but not in this run");
        }

        bool failed = false;
        if (current.Summary.Key is { } currentKey && baseline.Summary.Key is { } baselineKey)
        {
            double meanDelta = currentKey.MeanMirex - baselineKey.MeanMirex;
            Console.WriteLine(Invariant.Format(
                $"Mean MIREX: {baselineKey.MeanMirex:F3} -> {currentKey.MeanMirex:F3} ({meanDelta:+0.000;-0.000;+0.000})"));
            if (meanDelta < -threshold)
            {
                failed = true;
                Console.WriteLine(Invariant.Format($"FAIL: mean MIREX dropped by more than the {threshold:F3} threshold."));
            }

            PairedChange? change = PairedChange.Of(baseline, current);
            if (change is not null)
            {
                change.Print("  ");
                if (change.Interval.High < -0.005)
                {
                    failed = true;
                    Console.WriteLine("FAIL: the whole interval of the change lies below -0.005: a regression, not noise.");
                }
            }
        }
        else
        {
            Console.WriteLine("No key ground truth in this run and the baseline both; nothing to compare for key accuracy.");
        }

        if (current.Summary.Key?.KeyChangesPerMinute is { } changesNow && baseline.Summary.Key?.KeyChangesPerMinute is { } changesBefore)
        {
            Console.WriteLine(Invariant.Format($"Key changes per minute on display: {changesBefore:F2} -> {changesNow:F2}"));
        }

        return !failed;
    }

    /// <summary><c>--pool</c>: several finished runs against their baselines, each corpus on its own line and then one interval over all
    /// of them in which every corpus weighs the same (<see cref="PairedBootstrap.PooledMeanDifference"/>).</summary>
    internal static int Pool(IReadOnlyList<(string Run, string Baseline)> pairs)
    {
        var corpora = new List<IReadOnlyList<double>>();
        foreach ((string runPath, string baselinePath) in pairs)
        {
            EvalReport? run = EvalReportFile.Read(runPath);
            EvalReport? baseline = EvalReportFile.Read(baselinePath);
            if (run is null || baseline is null)
            {
                return 2;
            }

            Console.WriteLine($"{Path.GetFileName(runPath)} against {Path.GetFileName(baselinePath)}:");
            WarnIfNotLikeForLike(baseline, run);
            PairedChange? change = PairedChange.Of(baseline, run);
            if (change is null)
            {
                Console.WriteLine("  no track scored for key in both; left out of the pool");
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
            $"Pooled over {corpora.Count} corpora, each weighing the same: {pooled.Delta:+0.0000;-0.0000;+0.0000} mean MIREX ") + Invariant.Format(
            $"(95% interval {pooled.Low:+0.0000;-0.0000;+0.0000} to {pooled.High:+0.0000;-0.0000;+0.0000})") +
            (pooled.IsAboveZero ? ": a gain." : pooled.IsBelowZero ? ": a loss." : ": not told apart from no change."));
        return 0;
    }

    /// <summary>Says when two reports cannot be compared track for track: made with different settings (<c>--key-only</c> alone moves
    /// borderline tracks), or on different machines (another CPU or ONNX Runtime version may differ). Older reports name
    /// neither, and are not warned about.</summary>
    private static void WarnIfNotLikeForLike(EvalReport baseline, EvalReport current)
    {
        // The key detector is what a comparison of detectors changes on purpose; the rest must match.
        if (baseline.Settings is { } before && current.Settings is { } now
            && !string.Equals(WithoutDetector(before), WithoutDetector(now), StringComparison.Ordinal))
        {
            Console.WriteLine(
                $"  WARNING: the baseline ran with {before}, this run with {now}. Settings that change when or how the key is " +
                "analysed move borderline tracks by themselves, so the differences below are partly the settings'.");
        }

        if (baseline.KeyDetector is { } was && current.KeyDetector is { } isNow && !string.Equals(was, isNow, StringComparison.Ordinal))
        {
            Console.WriteLine($"  Note: the baseline's key detector was {was}, this run's is {isNow}.");
        }

        if (baseline.Machine is { } then && current.Machine is { } here && !string.Equals(then, here, StringComparison.Ordinal))
        {
            Console.WriteLine(
                $"  Note: the baseline was made on {then}, this run on {here}. Machines of the same kind give identical " +
                "answers, but another CPU or ONNX Runtime version may not: if one track's difference matters, rerun the baseline here.");
        }
    }

    /// <summary>A report's settings without the key detector's own: "--key-only --key-detector fused" is "--key-only".</summary>
    private static string WithoutDetector(string settings)
    {
        string[] words = settings.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var kept = new List<string>();
        for (int i = 0; i < words.Length; i++)
        {
            if (words[i] is "--key-detector" or "--fusion-weights")
            {
                i++;
                continue;
            }

            kept.Add(words[i]);
        }

        return kept.Count == 0 || (kept.Count == 1 && kept[0] == "defaults") ? "defaults" : string.Join(' ', kept);
    }

    /// <summary>The tracks two reports both scored for key, and how the change moved them.</summary>
    private sealed class PairedChange
    {
        private PairedChange(List<double> differences, double before, double after, int up, int down)
        {
            Differences = differences;
            Before = before;
            After = after;
            Up = up;
            Down = down;
            Interval = PairedBootstrap.MeanDifference(differences);
        }

        public List<double> Differences { get; }

        public double Before { get; }

        public double After { get; }

        public int Up { get; }

        public int Down { get; }

        public BootstrapInterval Interval { get; }

        public static PairedChange? Of(EvalReport baseline, EvalReport current)
        {
            Dictionary<string, TrackReport> baselineByName = baseline.Tracks.ToDictionary(t => t.Name);
            var differences = new List<double>();
            double before = 0, after = 0;
            int up = 0, down = 0;
            foreach (TrackReport track in current.Tracks)
            {
                if (track.Mirex is not { } now || !baselineByName.TryGetValue(track.Name, out TrackReport? old) || old.Mirex is not { } then)
                {
                    continue;
                }

                differences.Add(now - then);
                before += then;
                after += now;
                up += Severity(now) < Severity(then) ? 1 : 0;
                down += Severity(now) > Severity(then) ? 1 : 0;
            }

            return differences.Count == 0
                ? null
                : new PairedChange(differences, before / differences.Count, after / differences.Count, up, down);
        }

        public void Print(string indent)
        {
            Console.WriteLine(
                Invariant.Format($"{indent}Over the {Differences.Count} tracks both scored: mean MIREX {Before:F3} -> {After:F3}, ") +
                Invariant.Format($"{Interval.Delta:+0.0000;-0.0000;+0.0000} (95% interval {Interval.Low:+0.0000;-0.0000;+0.0000} to ") +
                Invariant.Format($"{Interval.High:+0.0000;-0.0000;+0.0000})"));
            Console.WriteLine(Invariant.Format(
                $"{indent}Tracks moved a whole error class: {Up} up, {Down} down (sign test p = {SignTest.TwoSidedPValue(Up, Down):F3})"));
        }
    }

    /// <summary>Rank of a MIREX score, best (0) to worst (4) - the discrete error classes it stands for.</summary>
    private static int Severity(double mirex) => mirex switch
    {
        1.0 => 0,
        0.5 => 1,
        0.3 => 2,
        0.2 => 3,
        _ => 4,
    };
}
