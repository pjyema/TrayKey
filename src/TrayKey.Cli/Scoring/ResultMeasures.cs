// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Scoring;

/// <summary>The measures taken over the results of an evaluation, which both its printout and its report give.</summary>
internal static class ResultMeasures
{
    public static string DescribeRelation(KeyRelation relation) => relation switch
    {
        KeyRelation.FifthAbove => "fifth above",
        KeyRelation.FifthBelow => "fifth below",
        KeyRelation.Relative => "relative",
        KeyRelation.Parallel => "parallel",
        KeyRelation.Same => "same",
        _ => "other",
    };

    public static double? NullIfNaN(double value) => double.IsNaN(value) ? null : value;

    /// <summary>Mean MIREX with a fifth below counted as 0.5 too, the paper's convention; a missing answer scores 0.</summary>
    public static double MeanMirexBothFifths(List<TrackResult> keyResults) =>
        keyResults.Average(r => r.Overall is { } o ? KeyComparison.MirexScore(r.Track.Key!.Value, o, countFifthBelow: true) : 0);

    /// <summary>Share of tracks whose answer has the right key signature: the key or its relative.</summary>
    public static double KeySignatureShare(List<TrackResult> keyResults) =>
        keyResults.Average(r => r.Overall is { } o && KeyComparison.HasRightKeySignature(r.Track.Key!.Value, o) ? 1.0 : 0.0);

    /// <summary>How often the displayed key changed, over all the tracks together: every change divided by every minute a key was on
    /// display, so a long track weighs as much as its length.</summary>
    public static double? KeyChangesPerMinute(IEnumerable<TrackResult> results)
    {
        TrackResult[] replayed = [.. results.Where(r => r.Statistics is not null)];
        double seconds = replayed.Sum(r => r.Statistics!.KeyDisplaySeconds);
        return seconds <= 0 ? null : replayed.Sum(r => r.Statistics!.KeyChanges) / (seconds / 60);
    }

    public static double NaNFreeMedian(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Where(v => !double.IsNaN(v)).Order()];
        if (sorted.Length == 0)
        {
            return double.NaN;
        }

        return Statistics.Median(sorted);
    }
}
