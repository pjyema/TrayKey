// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>Estimates musical key from a block of mono audio. An answer depends only on the buffer given, never on earlier calls: smoothing across
/// calls belongs to the smoothing layer, so a detector can be swapped without changing how results settle. Implementations are not
/// thread-safe (they may keep scratch buffers between calls), so each thread needs its own instance.</summary>
public interface IKeyDetector : IDisposable
{
    string Name { get; }

    /// <summary>Names everything that decides what this detector says: two detectors with the same identity
    /// give the same scores for the same audio, which is what lets the evaluation's readings cache
    /// reuse a stored answer. A detector that loads weights adds them to the name; a variant of a
    /// detector must not share its identity.</summary>
    string Identity => Name;

    int RequiredSampleRate { get; }

    int MinimumSampleCount { get; }

    /// <summary>Analyses <paramref name="monoSamples"/> (mono audio at <see cref="RequiredSampleRate"/>) into scores for all 24 keys.</summary>
    /// <returns>False when the buffer is unusable (too short, or silent), an expected outcome: nothing is playing, or not enough has
    /// played yet.</returns>
    bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores);
}
