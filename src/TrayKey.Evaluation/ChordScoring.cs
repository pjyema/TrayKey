// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2014 Colin Raffel
// SPDX-License-Identifier: GPL-3.0-or-later AND MIT
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// Scores a chord annotation against another the way <c>mir_eval</c> does, so the numbers can be set beside any published one. The reference's
/// major and minor chords and its "no chord" are scored by the major-minor comparison, which looks at a chord up to its
/// fifth: a reference C7 or Cmaj7 counts as C, and Am7 as Am. Suspended, diminished, augmented and power chords, and anything marked <c>X</c>,
/// are left out of the score rather than counted wrong.
/// </summary>
public static class ChordScoring
{
    private const string NoChordLabel = "N";

    /// <summary>
    /// The major-minor comparison of one pair of labels, as mir_eval makes it: 1 for the same chord (or both "no chord"), 0 for different ones, and
    /// -1 when the reference is something this score leaves out.
    /// </summary>
    /// <exception cref="FormatException">A label that is not Harte's.</exception>
    public static double CompareMajMin(string reference, string estimate) => CompareMajMin(Encode(reference), Encode(estimate));

    /// <summary>The root comparison of one pair of labels: 1 for the same root, 0 for another, and -1 when the reference is marked
    /// <c>X</c>.</summary>
    /// <exception cref="FormatException">A label that is not Harte's.</exception>
    public static double CompareRoot(string reference, string estimate) => CompareRoot(Encode(reference), Encode(estimate));

    /// <summary>
    /// Scores an estimate against a reference. The estimate is cut to the reference's span, and what it leaves uncovered is "no chord". The
    /// reference's intervals must not overlap.
    /// </summary>
    /// <exception cref="ArgumentException">The reference is empty or overlaps itself.</exception>
    /// <exception cref="FormatException">A label that is not Harte's.</exception>
    public static ChordScore Score(IReadOnlyList<LabeledInterval> reference, IReadOnlyList<LabeledInterval> estimate)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(estimate);
        if (reference.Count == 0)
        {
            throw new ArgumentException("The reference has no chords.", nameof(reference));
        }

        for (int i = 1; i < reference.Count; i++)
        {
            if (reference[i].Start < reference[i - 1].Start)
            {
                throw new ArgumentException("The reference's chords are not in time order.", nameof(reference));
            }

            if (reference[i - 1].End > reference[i].Start)
            {
                throw new ArgumentException("The reference's chords overlap.", nameof(reference));
            }
        }

        double start = reference.Min(interval => interval.Start);
        double end = reference.Max(interval => interval.End);
        if (end <= start)
        {
            throw new ArgumentException("The reference's chords last no time.", nameof(reference));
        }

        // An estimate written out of order is put in order (stably, so one already in order is untouched): the walk below needs it sorted.
        List<LabeledInterval> fitted = FitToSpan([.. estimate.OrderBy(interval => interval.Start)], start, end);

        // The comparisons are made between the labels as written; the segmentation merges neighbours that are the same chord once extended
        // chords are folded in, which is how mir_eval does it.
        (double Start, double End)[] mergedReference = MergeSameChord(reference);
        (double Start, double End)[] mergedEstimate = MergeSameChord(fitted);
        double over = 1 - DirectionalHammingDistance(mergedReference, mergedEstimate);
        double under = 1 - DirectionalHammingDistance(mergedEstimate, mergedReference);

        HarteChord[] referenceChords = [.. reference.Select(interval => Encode(interval.Label))];
        HarteChord[] estimateChords = [.. fitted.Select(interval => Encode(interval.Label))];
        double[] boundaries = [.. reference.SelectMany(interval => new[] { interval.Start, interval.End })
            .Concat(fitted.SelectMany(interval => new[] { interval.Start, interval.End }))
            .Distinct()
            .Order()];

        double majMinScored = 0, majMinRight = 0, rootScored = 0, rootRight = 0, total = 0;
        int inReference = 0, inEstimate = 0;
        for (int i = 0; i + 1 < boundaries.Length; i++)
        {
            double t0 = boundaries[i];
            double seconds = boundaries[i + 1] - t0;

            // The chord sounding at t0 is the last one that starts at or before it (mir_eval's merge of labelled intervals); both lists are sorted.
            while (inReference + 1 < reference.Count && reference[inReference + 1].Start <= t0)
            {
                inReference++;
            }

            while (inEstimate + 1 < fitted.Count && fitted[inEstimate + 1].Start <= t0)
            {
                inEstimate++;
            }

            HarteChord referenceChord = referenceChords[inReference];
            HarteChord estimateChord = estimateChords[inEstimate];
            total += seconds;

            double majMin = CompareMajMin(referenceChord, estimateChord);
            if (majMin >= 0)
            {
                majMinScored += seconds;
                majMinRight += majMin * seconds;
            }

            double root = CompareRoot(referenceChord, estimateChord);
            if (root >= 0)
            {
                rootScored += seconds;
                rootRight += root * seconds;
            }
        }

        return new ChordScore(
            majMinScored > 0 ? majMinRight / majMinScored : 0,
            rootScored > 0 ? rootRight / rootScored : 0,
            over,
            under,
            total,
            majMinScored,
            majMinRight,
            rootScored,
            rootRight);
    }

    internal static double CompareMajMin(HarteChord reference, HarteChord estimate)
    {
        if (reference.Kind == HarteKind.NotScored)
        {
            return -1;
        }

        bool same = !estimate.IsUnscored && reference.Root == estimate.Root && reference.ThroughFifth == estimate.ThroughFifth;
        return same ? 1 : 0;
    }

    private static double CompareRoot(HarteChord reference, HarteChord estimate) =>
        reference.IsUnscored ? -1 : reference.Root == estimate.Root ? 1 : 0;

    private static HarteChord Encode(string label) =>
        HarteLabel.TryParse(label, out HarteChord chord) ? chord : throw new FormatException($"Not a chord label: \"{label}\"");

    /// <summary>
    /// The estimate over exactly the reference's span: cropped where it runs past it, and "no chord" where it does not reach. Follows mir_eval's
    /// <c>adjust_intervals</c>, including keeping an interval that ends exactly where the span starts.
    /// </summary>
    internal static List<LabeledInterval> FitToSpan(IReadOnlyList<LabeledInterval> estimate, double start, double end)
    {
        if (estimate.Count == 0)
        {
            return [new LabeledInterval(start, end, NoChordLabel)];
        }

        int first = estimate.ToList().FindIndex(interval => interval.End >= start);
        List<LabeledInterval> fitted =
        [
            .. (first < 0 ? estimate : estimate.Skip(first))
                .Select(interval => interval with { Start = Math.Max(start, interval.Start), End = Math.Max(start, interval.End) }),
        ];
        double lowest = fitted.Min(interval => Math.Min(interval.Start, interval.End));
        if (lowest > start)
        {
            fitted.Insert(0, new LabeledInterval(start, lowest, NoChordLabel));
        }

        int past = fitted.FindIndex(interval => interval.Start > end);
        if (past >= 0)
        {
            fitted = fitted[..past];
        }

        fitted = [.. fitted.Select(interval => interval with { Start = Math.Min(end, interval.Start), End = Math.Min(end, interval.End) })];
        double highest = fitted.Count == 0 ? start : fitted.Max(interval => Math.Max(interval.Start, interval.End));
        if (highest < end)
        {
            fitted.Add(new LabeledInterval(highest, end, NoChordLabel));
        }

        return fitted;
    }

    /// <summary>Neighbouring intervals that carry the same chord become one (mir_eval's <c>merge_chord_intervals</c>, which folds extended
    /// chords first).</summary>
    private static (double Start, double End)[] MergeSameChord(IReadOnlyList<LabeledInterval> intervals)
    {
        var merged = new List<(double Start, double End)>();
        HarteChord? previous = null;
        foreach (LabeledInterval interval in intervals)
        {
            HarteChord chord = HarteLabel.TryParse(interval.Label, out HarteChord parsed, reduceExtended: true)
                ? parsed
                : throw new FormatException($"Not a chord label: \"{interval.Label}\"");
            if (previous != chord)
            {
                previous = chord;
                merged.Add((interval.Start, interval.End));
            }
            else
            {
                merged[^1] = (merged[^1].Start, interval.End);
            }
        }

        return [.. merged];
    }

    /// <summary>
    /// The directional Hamming distance of Harte (2010), as mir_eval has it: how much of each reference interval is not covered by the one longest
    /// piece the estimate's changes leave of it, over the reference's length.
    /// </summary>
    private static double DirectionalHammingDistance((double Start, double End)[] reference, (double Start, double End)[] estimate)
    {
        double[] changes = [.. estimate.SelectMany(interval => new[] { interval.Start, interval.End }).Distinct().Order()];
        double missed = 0;
        foreach ((double start, double end) in reference)
        {
            // The estimate's changes inside [start, end) cut the interval into pieces; the longest piece is what it keeps.
            int at = Array.BinarySearch(changes, start);
            at = at < 0 ? ~at : at;
            double longest = 0;
            double previous = start;
            for (; at < changes.Length && changes[at] < end; at++)
            {
                longest = Math.Max(longest, changes[at] - previous);
                previous = changes[at];
            }

            longest = Math.Max(longest, end - previous);

            missed += (end - start) - longest;
        }

        return missed / (reference[^1].End - reference[0].Start);
    }
}
