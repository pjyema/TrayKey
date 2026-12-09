// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

/// <summary>One track's result. <see cref="Name"/> only, never the file path: baselines get committed. <see cref="TrueKey"/> and the
/// key-scoring fields are all <c>null</c> together for a tempo-only track, which is not the same as scoring 0.</summary>
internal sealed record TrackReport
{
    public required string Name { get; init; }

    /// <summary>The folder the track sits in - the genre, for GTZAN and Ballroom. Names only, never the path.</summary>
    public string? Folder { get; init; }

    public string? TrueKey { get; init; }
    public string? SettledKey { get; init; }
    public string? Relation { get; init; }
    public double? Mirex { get; init; }
    public double? OnKeyShare { get; init; }
    public double? MixableShare { get; init; }

    /// <summary>With <c>--local-keys</c>: the share of settled time the display showed the key of that moment, and a compatible one.</summary>
    public double? LocalOnKeyShare { get; init; }
    public double? LocalMixableShare { get; init; }
    public double? SettleSeconds { get; init; }

    /// <summary>How often the key on display changed while music played, per minute of display time: how much it flapped.</summary>
    public double? KeyChangesPerMinute { get; init; }

    /// <summary>What the display was claiming when the replay ended: the confidences of the last settled estimate. Null if the display
    /// never settled, or the key came from another tool.</summary>
    public double? Confidence { get; init; }

    public double? CamelotConfidence { get; init; }

    public double? TrueBpm { get; init; }
    public double? TypicalBpm { get; init; }
    public bool? BpmAccurate { get; init; }
    public bool? BpmAccurateUpToOctave { get; init; }

    /// <summary>What the chroma-template detector settled on for this track, run alongside the primary one. Null when no oracle ran,
    /// including when the primary already is the chroma detector, which would trivially agree with itself.</summary>
    public string? OracleKey { get; init; }

    /// <summary>Whether the oracle's settled key exactly matches the primary detector's, truth aside.</summary>
    public bool? OracleAgrees { get; init; }
}
