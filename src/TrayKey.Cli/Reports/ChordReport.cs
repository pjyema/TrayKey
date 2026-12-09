// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Cli.Reports;

/// <summary>The machine-readable result of a chord evaluation.</summary>
internal sealed record ChordReport
{
    public required DateTimeOffset GeneratedAt { get; init; }

    /// <summary>What was scored: the manifest's or the folder's name.</summary>
    public required string Source { get; init; }

    public required IReadOnlyList<ChordTrackReport> Tracks { get; init; }

    /// <summary>The tracks with a reference, pooled; <c>null</c> when none had one.</summary>
    public ChordPool? Pooled { get; init; }

    /// <summary>The wrong time of all the tracks with a reference, by kind of mistake, in seconds.</summary>
    public ChordConfusionSeconds? Confusion { get; init; }

    /// <summary>The same as shares of the wrong time, in the order parallel, relative, fifth, semitone, missed, false, other.</summary>
    public IReadOnlyList<double>? ConfusionShares { get; init; }

    /// <summary>The steadiness measures averaged over the tracks (the number of changes is the total).</summary>
    public required ChordSteadinessScore MeanSteadiness { get; init; }

    /// <summary>How often a chord of each certainty was right, over all the tracks; <c>null</c> in a report made before chords had one.</summary>
    public ChordCertainty? Certainty { get; init; }

    /// <summary>The level these bins give for "unsure" (<see cref="ChordCertainty.UnsureBelow"/>); <c>null</c> when no track had a
    /// reference.</summary>
    public double? UnsureBelow { get; init; }

    /// <summary>The level the analysis ran with (<c>ChordSegments.UnsureBelow</c>), which a later measurement may have moved.</summary>
    public double? UnsureBelowInUse { get; init; }

    /// <summary>The share of the time shown that was unsure at the level in use, stretches with no chord included.</summary>
    public double? UnsureShare { get; init; }

    /// <summary>The settings the analysis ran with, in words; empty while the decoding has none to change.</summary>
    public string Settings { get; init; } = string.Empty;

    /// <summary>The machine it ran on (<see cref="MachineDescription"/>).</summary>
    public string? Machine { get; init; }
}
