// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Tracking;

namespace TrayKey.Core.Analysis;

/// <summary>
/// Estimates tempo from a block of mono audio, under the contract of <see cref="IKeyDetector"/>: the answer depends only on the window given, and
/// smoothing is left to <see cref="TempoTracker"/>.
/// </summary>
public interface ITempoDetector
{
    string Name { get; }

    int RequiredSampleRate { get; }

    int MinimumSampleCount { get; }

    /// <summary>Analyses <paramref name="monoSamples"/> into a tempo salience curve.</summary>
    /// <returns>
    /// False when there is no usable pulse (too short, silent, or not rhythmic: a sustained pad has a key but no tempo), an expected outcome.
    /// A detector may still set <paramref name="scores"/> to a <see cref="TempoScores.NoPulse"/> diagnostic then.
    /// </returns>
    bool TryAnalyze(ReadOnlySpan<float> monoSamples, out TempoScores? scores);
}
