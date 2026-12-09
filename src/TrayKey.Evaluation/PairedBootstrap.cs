// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>How sure a change in mean MIREX is: the paired bootstrap every adopt-if is read from.</summary>
/// <remarks>
/// Each track is scored before and after a change, so the unit resampled is the track's difference; resampling with replacement gives the
/// spread of the mean difference a corpus of that size could show by chance (a timing change alone once moved GTZAN by 0.009). Pooled over
/// corpora, each is resampled within itself and weighs the same, so GTZAN's 837 tracks do not drown GiantSteps+' 544. The generator is
/// seeded, so the same numbers always give the same interval.
/// </remarks>
public static class PairedBootstrap
{
    /// <summary>Enough resamples that the percentiles settle to the third decimal.</summary>
    public const int DefaultResamples = 10_000;

    /// <summary>A fixed seed: an interval is part of a result, and results must reproduce.</summary>
    public const int DefaultSeed = 20260928;

    /// <summary>The interval round the mean of <paramref name="differences"/>, one per track (after minus before).</summary>
    public static BootstrapInterval MeanDifference(
        IReadOnlyList<double> differences, int resamples = DefaultResamples, int seed = DefaultSeed) =>
        PooledMeanDifference([differences], resamples, seed);

    /// <summary>The interval round the mean, over corpora, of each corpus's mean difference: every corpus weighs the same. Empty corpora
    /// are left out.</summary>
    public static BootstrapInterval PooledMeanDifference(
        IReadOnlyList<IReadOnlyList<double>> corpora, int resamples = DefaultResamples, int seed = DefaultSeed)
    {
        ArgumentNullException.ThrowIfNull(corpora);
        ArgumentOutOfRangeException.ThrowIfLessThan(resamples, 1);

        IReadOnlyList<double>[] used = [.. corpora.Where(c => c.Count > 0)];
        if (used.Length == 0)
        {
            throw new ArgumentException("Nothing to resample: every corpus is empty.", nameof(corpora));
        }

        double delta = used.Average(c => c.Average());

        var random = new Random(seed);
        var means = new double[resamples];
        for (int r = 0; r < resamples; r++)
        {
            double sumOfMeans = 0;
            foreach (IReadOnlyList<double> corpus in used)
            {
                double sum = 0;
                for (int i = 0; i < corpus.Count; i++)
                {
                    sum += corpus[random.Next(corpus.Count)];
                }

                sumOfMeans += sum / corpus.Count;
            }

            means[r] = sumOfMeans / used.Length;
        }

        Array.Sort(means);
        return new BootstrapInterval(delta, Statistics.Percentile(means, 0.025), Statistics.Percentile(means, 0.975));
    }

    /// <summary>The interval round the mean of <paramref name="differences"/> when each track counts for its <paramref name="weights"/> (its
    /// seconds, say): the change in a score that is itself weighted by time, so a long track moves it more. With equal weights it is
    /// <see cref="MeanDifference"/>.</summary>
    public static BootstrapInterval WeightedMeanDifference(
        IReadOnlyList<double> differences, IReadOnlyList<double> weights, int resamples = DefaultResamples, int seed = DefaultSeed) =>
        PooledWeightedMeanDifference([(differences, weights)], resamples, seed);

    /// <summary>The interval round the mean, over corpora, of each corpus's weighted mean difference: every corpus weighs the same, each track
    /// within its corpus for its weight.</summary>
    public static BootstrapInterval PooledWeightedMeanDifference(
        IReadOnlyList<(IReadOnlyList<double> Differences, IReadOnlyList<double> Weights)> corpora,
        int resamples = DefaultResamples,
        int seed = DefaultSeed)
    {
        ArgumentNullException.ThrowIfNull(corpora);
        ArgumentOutOfRangeException.ThrowIfLessThan(resamples, 1);

        (IReadOnlyList<double> Differences, IReadOnlyList<double> Weights)[] used = [.. corpora.Where(c => c.Differences.Count > 0)];
        if (used.Length == 0)
        {
            throw new ArgumentException("Nothing to resample: every corpus is empty.", nameof(corpora));
        }

        foreach ((IReadOnlyList<double> differences, IReadOnlyList<double> weights) in used)
        {
            if (differences.Count != weights.Count)
            {
                throw new ArgumentException("There must be one weight for each difference.", nameof(corpora));
            }

            if (weights.Any(weight => !(weight > 0)))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(corpora), "Every weight must be above zero: a track that counts for nothing is left out.");
            }
        }

        double delta = used.Average(corpus => WeightedMean(corpus.Differences, corpus.Weights));

        var random = new Random(seed);
        var means = new double[resamples];
        for (int r = 0; r < resamples; r++)
        {
            double sumOfMeans = 0;
            foreach ((IReadOnlyList<double> differences, IReadOnlyList<double> weights) in used)
            {
                double weighted = 0;
                double total = 0;
                for (int i = 0; i < differences.Count; i++)
                {
                    int pick = random.Next(differences.Count);
                    weighted += differences[pick] * weights[pick];
                    total += weights[pick];
                }

                sumOfMeans += weighted / total;
            }

            means[r] = sumOfMeans / used.Length;
        }

        Array.Sort(means);
        return new BootstrapInterval(delta, Statistics.Percentile(means, 0.025), Statistics.Percentile(means, 0.975));
    }

    private static double WeightedMean(IReadOnlyList<double> values, IReadOnlyList<double> weights)
    {
        double weighted = 0;
        double total = 0;
        for (int i = 0; i < values.Count; i++)
        {
            weighted += values[i] * weights[i];
            total += weights[i];
        }

        return weighted / total;
    }
}
