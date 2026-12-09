// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>The arithmetic of <c>--chord-gain-db</c> and <c>--chord-detune-cents</c>, which play a chord corpus quieter or out of tune to see how
/// much the score depends on it.</summary>
internal static class ChordMeasuring
{
    /// <summary>The rate the chord model reads audio at.</summary>
    private const int ModelRate = Commands.KeyCommand.AnalysisSampleRate;

    /// <summary>The factor every sample is multiplied by to change its level by <paramref name="decibels"/>.</summary>
    public static double GainFactor(double decibels) => Math.Pow(10, decibels / 20);

    /// <summary>
    /// The rate to decode a file at so that, read as if it were the model's rate, it sounds <paramref name="cents"/> higher. The decoder already
    /// resamples, so no resampler of ours is involved.
    /// </summary>
    public static int DecodeRate(double cents) => (int)Math.Round(ModelRate / Math.Pow(2, cents / 1200));

    /// <summary>How much shorter the music gets: the ratio of the rounded rate, which the reference's times are scaled by.</summary>
    public static double TimeRatio(double cents) => (double)DecodeRate(cents) / ModelRate;

    /// <summary>The reference with every time multiplied by <paramref name="ratio"/>; the same list when that changes nothing.</summary>
    public static IReadOnlyList<LabeledInterval> ScaleTimes(IReadOnlyList<LabeledInterval> reference, double ratio) =>
        ratio == 1.0
            ? reference
            : [.. reference.Select(interval => interval with { Start = interval.Start * ratio, End = interval.End * ratio })];
}
