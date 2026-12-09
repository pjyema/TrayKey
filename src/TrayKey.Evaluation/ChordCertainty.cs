// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// How often a chord was right, by how sure the analysis was of it: ten bins of a tenth of certainty (0.0 to 0.1 up to 0.9 to 1.0, a certainty
/// of exactly 1 in the last), each with the seconds shown at that certainty, the seconds of them the major-minor score could compare, and the
/// seconds of those it found right. The level under which a chord is drawn as unsure is read off these.
/// </summary>
/// <param name="ShownSeconds">The seconds of every chord, and of every stretch with no chord, in each bin: needs no reference.</param>
/// <param name="ScoredSeconds">Of those, the seconds the reference could score (<see cref="ChordScoring"/>'s major-minor comparison).</param>
/// <param name="RightSeconds">Of those, the seconds with the right chord.</param>
public sealed record ChordCertainty(IReadOnlyList<double> ShownSeconds, IReadOnlyList<double> ScoredSeconds, IReadOnlyList<double> RightSeconds)
{
    /// <summary>How many bins the certainty is split into.</summary>
    public const int Bins = 10;

    /// <summary>The share of all the scored time a bin must hold for what it says to be believed.</summary>
    public const double SmallestShare = 0.01;

    /// <summary>The share of each bin's scored seconds that was right, or <c>null</c> for a bin with none.</summary>
    public IReadOnlyList<double?> ShareRight =>
        [.. Enumerable.Range(0, Bins).Select(bin => ScoredSeconds[bin] > 0 ? (double?)(RightSeconds[bin] / ScoredSeconds[bin]) : null)];

    /// <summary>
    /// The bins of one track: <paramref name="estimate"/> with the certainty of each of its chords, against <paramref name="reference"/> where
    /// there is one. A second is scored and right exactly where <see cref="ChordScoring.Score"/> counts it so, over the time the estimate
    /// covers; what it does not cover was never shown, so it is in no bin.
    /// </summary>
    /// <exception cref="ArgumentException">There is not one certainty for each chord of the estimate.</exception>
    /// <exception cref="FormatException">A label that is not Harte's.</exception>
    public static ChordCertainty Of(
        IReadOnlyList<LabeledInterval> estimate, IReadOnlyList<double> certainty, IReadOnlyList<LabeledInterval>? reference)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(certainty);
        if (certainty.Count != estimate.Count)
        {
            throw new ArgumentException($"{estimate.Count} chords have {certainty.Count} certainties.", nameof(certainty));
        }

        var shown = new double[Bins];
        var scored = new double[Bins];
        var right = new double[Bins];
        HarteChord[] expected = [.. (reference ?? []).Select(interval => Encode(interval.Label))];
        for (int i = 0; i < estimate.Count; i++)
        {
            int bin = Math.Clamp((int)(certainty[i] * Bins), 0, Bins - 1);
            shown[bin] += Math.Max(0, estimate[i].End - estimate[i].Start);
            HarteChord heard = Encode(estimate[i].Label);
            for (int r = 0; r < expected.Length; r++)
            {
                double seconds = Math.Min(estimate[i].End, reference![r].End) - Math.Max(estimate[i].Start, reference[r].Start);
                double majMin = ChordScoring.CompareMajMin(expected[r], heard);
                if (seconds > 0 && majMin >= 0)
                {
                    scored[bin] += seconds;
                    right[bin] += majMin * seconds;
                }
            }
        }

        return new ChordCertainty(shown, scored, right);
    }

    /// <summary>The bins of several tracks as one, their seconds added.</summary>
    public static ChordCertainty Sum(IEnumerable<ChordCertainty> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        var shown = new double[Bins];
        var scored = new double[Bins];
        var right = new double[Bins];
        foreach (ChordCertainty each in all)
        {
            for (int bin = 0; bin < Bins; bin++)
            {
                shown[bin] += each.ShownSeconds[bin];
                scored[bin] += each.ScoredSeconds[bin];
                right[bin] += each.RightSeconds[bin];
            }
        }

        return new ChordCertainty(shown, scored, right);
    }

    /// <summary>The certainty under which a chord is unsure: the top of the highest bin, among those holding at least
    /// <see cref="SmallestShare"/> of the scored time, in which the chord was right less than half the time; 0 if there is none, and then
    /// nothing is unsure.</summary>
    public double UnsureBelow()
    {
        double enough = SmallestShare * ScoredSeconds.Sum();
        for (int bin = Bins - 1; bin >= 0; bin--)
        {
            if (ScoredSeconds[bin] > 0 && ScoredSeconds[bin] >= enough && RightSeconds[bin] * 2 < ScoredSeconds[bin])
            {
                return (bin + 1) / (double)Bins;
            }
        }

        return 0;
    }

    /// <summary>The share of the time shown that was at a certainty under <paramref name="level"/>, which is the top of a bin; 0 when nothing
    /// was shown.</summary>
    public double ShareShownBelow(double level)
    {
        double all = ShownSeconds.Sum();
        int bins = Math.Clamp((int)Math.Round(level * Bins), 0, Bins);
        return all > 0 ? ShownSeconds.Take(bins).Sum() / all : 0;
    }

    private static HarteChord Encode(string label) =>
        HarteLabel.TryParse(label, out HarteChord chord) ? chord : throw new FormatException($"Not a chord label: \"{label}\"");
}
