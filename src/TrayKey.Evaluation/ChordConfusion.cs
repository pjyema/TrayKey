// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// Sorts the time an estimate gets wrong into kinds of mistake, over the same stretches and the same scorable reference chords as
/// <see cref="ChordScoring"/>'s major-minor score, so the wrong seconds here are exactly what that score counts against.
/// </summary>
public static class ChordConfusion
{

    /// <summary>The wrong seconds of <paramref name="estimate"/> against <paramref name="reference"/>, by kind.</summary>
    /// <exception cref="ArgumentException">The reference is empty or out of time order.</exception>
    /// <exception cref="FormatException">A label that is not Harte's.</exception>
    public static ChordConfusionSeconds Of(IReadOnlyList<LabeledInterval> reference, IReadOnlyList<LabeledInterval> estimate)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(estimate);
        if (reference.Count == 0)
        {
            throw new ArgumentException("The reference has no chords.", nameof(reference));
        }

        double start = reference.Min(interval => interval.Start);
        double end = reference.Max(interval => interval.End);
        List<LabeledInterval> fitted = ChordScoring.FitToSpan([.. estimate.OrderBy(interval => interval.Start)], start, end);
        HarteChord[] referenceChords = [.. reference.Select(interval => Encode(interval.Label))];
        HarteChord[] estimateChords = [.. fitted.Select(interval => Encode(interval.Label))];
        double[] boundaries = [.. reference.SelectMany(interval => new[] { interval.Start, interval.End })
            .Concat(fitted.SelectMany(interval => new[] { interval.Start, interval.End }))
            .Distinct()
            .Order()];

        double[] seconds = new double[7];
        int inReference = 0, inEstimate = 0;
        for (int i = 0; i + 1 < boundaries.Length; i++)
        {
            double t0 = boundaries[i];
            while (inReference + 1 < reference.Count && reference[inReference + 1].Start <= t0)
            {
                inReference++;
            }

            while (inEstimate + 1 < fitted.Count && fitted[inEstimate + 1].Start <= t0)
            {
                inEstimate++;
            }

            HarteChord expected = referenceChords[inReference];
            HarteChord heard = estimateChords[inEstimate];
            if (expected.Kind == HarteKind.NotScored || ChordScoring.CompareMajMin(expected, heard) == 1)
            {
                continue;
            }

            seconds[(int)Classify(expected, heard)] += boundaries[i + 1] - t0;
        }

        return new ChordConfusionSeconds(seconds[0], seconds[1], seconds[2], seconds[3], seconds[4], seconds[5], seconds[6]);
    }

    private enum Kind
    {
        Parallel,
        Relative,
        Fifth,
        Semitone,
        MissedChord,
        FalseChord,
        Other,
    }

    private static Kind Classify(HarteChord expected, HarteChord heard)
    {
        bool bothChords = expected.Kind is HarteKind.Major or HarteKind.Minor && heard.Root >= 0 && !heard.IsUnscored;
        if (bothChords)
        {
            int up = ((heard.Root - expected.Root) % 12 + 12) % 12;
            if (up == 0)
            {
                return Kind.Parallel;
            }

            // A major's relative minor is its root plus 9 semitones; the other way round it is plus 3.
            if (heard.Kind != expected.Kind && up == (expected.Kind == HarteKind.Major ? 9 : 3))
            {
                return Kind.Relative;
            }

            if (up is 5 or 7)
            {
                return Kind.Fifth;
            }

            if (up is 1 or 11)
            {
                return Kind.Semitone;
            }

            return Kind.Other;
        }

        if (expected.Kind is HarteKind.Major or HarteKind.Minor && (heard.Root < 0 || heard.IsUnscored))
        {
            return Kind.MissedChord;
        }

        return expected.Kind == HarteKind.NoChord && heard.Root >= 0 && !heard.IsUnscored ? Kind.FalseChord : Kind.Other;
    }

    private static HarteChord Encode(string label) =>
        HarteLabel.TryParse(label, out HarteChord chord) ? chord : throw new FormatException($"Not a chord label: \"{label}\"");
}
