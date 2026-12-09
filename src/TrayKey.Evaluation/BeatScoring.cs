// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2014 Colin Raffel
// SPDX-License-Identifier: GPL-3.0-or-later AND MIT
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// Scores a beat annotation against another the way <c>mir_eval</c> does, so the numbers can be set beside any published one. Beats before
/// 5 s are not scored (mir_eval's <c>trim_beats</c>: many annotations start late and trackers need a few beats to lock on). The continuity
/// scores copy <c>mir_eval.beat.continuity</c> step for step, quirks included, and are pinned to it to 1e-9 by <c>Fixtures/beat-scoring.json</c>.
/// </summary>
public static class BeatScoring
{
    /// <summary>Beats before this are not scored (mir_eval's default).</summary>
    public const double TrimSeconds = 5.0;

    /// <summary>The window within which a beat is right for the F-measure: 70 ms either side.</summary>
    public const double FMeasureWindowSeconds = 0.07;

    /// <summary>How far off, as a share of the beat interval, a beat may be in phase and in period to count for the continuity scores.</summary>
    public const double ContinuityThreshold = 0.175;

    /// <summary>Scores <paramref name="estimate"/> against <paramref name="reference"/>. Both are beat times in seconds; either may be out
    /// of order.</summary>
    public static BeatScore Score(IReadOnlyList<double> reference, IReadOnlyList<double> estimate)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(estimate);

        double[] estimated = [.. estimate.Order()];
        double[] referenceTrimmed = [.. reference.Order().Where(beat => beat >= TrimSeconds)];
        double[] estimatedTrimmed = [.. estimated.Where(beat => beat >= TrimSeconds)];

        List<double> errors = Match(referenceTrimmed, estimatedTrimmed);
        double fMeasure = 0;
        if (estimatedTrimmed.Length > 0 && referenceTrimmed.Length > 0)
        {
            double precision = (double)errors.Count / estimatedTrimmed.Length;
            double recall = (double)errors.Count / referenceTrimmed.Length;
            fMeasure = precision == 0 && recall == 0 ? 0 : 2 * precision * recall / (precision + recall);
        }

        (double cmlc, double cmlt, double amlc, double amlt) = Continuity(referenceTrimmed, estimatedTrimmed);
        return new BeatScore(
            fMeasure, cmlc, cmlt, amlc, amlt, Median(errors), MostInASecond(estimated), referenceTrimmed.Length, estimatedTrimmed.Length);
    }

    /// <summary>The estimated minus the reference time of each pair in a largest matching of beats within the F-measure window. Both lists are
    /// sorted, so taking the earliest reference beat still in reach of each estimated beat is a largest matching.</summary>
    private static List<double> Match(double[] reference, double[] estimate)
    {
        var errors = new List<double>();
        int next = 0;
        foreach (double beat in estimate)
        {
            while (next < reference.Length && reference[next] < beat - FMeasureWindowSeconds)
            {
                next++;
            }

            if (next < reference.Length && reference[next] <= beat + FMeasureWindowSeconds)
            {
                errors.Add(beat - reference[next]);
                next++;
            }
        }

        return errors;
    }

    /// <summary>The median, the mean of the two middle values when there is an even number of them; <c>null</c> for none.</summary>
    internal static double? Median(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        if (sorted.Length == 0)
        {
            return null;
        }

        return Statistics.Median(sorted);
    }

    /// <summary>The most beats in any half-open second [t, t + 1) that starts at a beat.</summary>
    private static int MostInASecond(double[] sorted)
    {
        int most = 0;
        int end = 0;
        for (int start = 0; start < sorted.Length; start++)
        {
            while (end < sorted.Length && sorted[end] < sorted[start] + 1.0)
            {
                end++;
            }

            most = Math.Max(most, end - start);
        }

        return most;
    }

    private static (double Cmlc, double Cmlt, double Amlc, double Amlt) Continuity(double[] reference, double[] estimate)
    {
        if (estimate.Length <= 1 || reference.Length <= 1)
        {
            return (0, 0, 0, 0);
        }

        double[][] levels = Levels(reference);
        double[] continuous = new double[levels.Length];
        double[] total = new double[levels.Length];
        for (int level = 0; level < levels.Length; level++)
        {
            (continuous[level], total[level]) = ContinuityAt(levels[level], estimate);
        }

        return (continuous[0], total[0], continuous.Max(), total.Max());
    }

    /// <summary>The reference at the metric level it has, the off-beat, double time, and the two half times: the levels "any metric level"
    /// tries.</summary>
    private static double[][] Levels(double[] reference)
    {
        // Double time: a beat halfway between each pair, so 2n - 1 beats; the off-beats are the ones in between.
        var doubled = new double[(2 * reference.Length) - 1];
        for (int i = 0; i < reference.Length; i++)
        {
            doubled[2 * i] = reference[i];
            if (i + 1 < reference.Length)
            {
                doubled[(2 * i) + 1] = reference[i] + ((reference[i + 1] - reference[i]) * 0.5);
            }
        }

        return
        [
            reference,
            [.. doubled.Where((_, index) => index % 2 == 1)],
            doubled,
            [.. reference.Where((_, index) => index % 2 == 0)],
            [.. reference.Where((_, index) => index % 2 == 1)],
        ];
    }

    /// <summary>mir_eval's continuity for one metric level: each estimated beat is right when it is near the closest reference beat in
    /// phase and its interval matches the reference's.</summary>
    private static (double Continuous, double Total) ContinuityAt(double[] reference, double[] estimate)
    {
        // mir_eval sizes its arrays by the longer of the two lists, so a shorter estimate is divided by the reference's length.
        int size = Math.Max(reference.Length, estimate.Length);
        var used = new bool[size];
        var success = new bool[size];
        for (int m = 0; m < estimate.Length; m++)
        {
            int nearest = Nearest(reference, estimate[m]);
            if (used[nearest])
            {
                continue;
            }

            double difference = Math.Abs(estimate[m] - reference[nearest]);
            double referenceInterval;
            double estimatedInterval;
            double phase;
            double period;
            if (m == 0 || nearest == 0)
            {
                // The first beat, or the first annotation: look forward.
                referenceInterval = nearest + 1 < reference.Length
                    ? reference[nearest + 1] - reference[nearest]
                    : nearest >= 1 ? reference[nearest] - reference[nearest - 1] : 0;
                estimatedInterval = m + 1 < estimate.Length ? estimate[m + 1] - estimate[m] : estimate[m] - estimate[m - 1];
                if (referenceInterval == 0)
                {
                    phase = difference == 0 ? 1 : double.PositiveInfinity;
                    period = estimatedInterval == 0 ? 0 : double.PositiveInfinity;
                }
                else
                {
                    phase = Math.Abs(difference / referenceInterval);
                    period = Math.Abs(1 - (estimatedInterval / referenceInterval));
                }
            }
            else
            {
                referenceInterval = reference[nearest] - reference[nearest - 1];
                estimatedInterval = estimate[m] - estimate[m - 1];
                phase = Math.Abs(difference / referenceInterval);
                period = Math.Abs(1 - (estimatedInterval / referenceInterval));
            }

            if (phase < ContinuityThreshold && period < ContinuityThreshold)
            {
                used[nearest] = true;
                success[m] = true;
            }
        }

        int longest = 0;
        int run = 0;
        int right = 0;
        foreach (bool hit in success)
        {
            run = hit ? run + 1 : 0;
            longest = Math.Max(longest, run);
            right += hit ? 1 : 0;
        }

        return ((double)longest / size, (double)right / size);
    }

    /// <summary>The index of the reference beat closest to <paramref name="time"/>; the first of any that tie, as numpy's <c>argmin</c>
    /// has it.</summary>
    private static int Nearest(double[] sorted, double time)
    {
        int at = Array.BinarySearch(sorted, time);
        if (at < 0)
        {
            at = ~at;
        }

        int best = at;
        if (at >= sorted.Length || (at > 0 && Math.Abs(time - sorted[at - 1]) <= Math.Abs(sorted[at] - time)))
        {
            best = at - 1;
        }

        // Equal reference beats (an annotation that lists a beat twice): argmin finds the first.
        while (best > 0 && sorted[best - 1] == sorted[best])
        {
            best--;
        }

        return best;
    }
}
