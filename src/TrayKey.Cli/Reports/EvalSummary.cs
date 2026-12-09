// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

internal sealed record EvalSummary
{
    public required int TrackCount { get; init; }

    /// <summary>Null when no track in the run has key ground truth (a tempo-only dataset).</summary>
    public KeySummary? Key { get; init; }

    /// <summary>Null when no track in the run has a BPM label.</summary>
    public TempoSummary? Tempo { get; init; }

    /// <summary>Null when the oracle did not run (see <see cref="TrackReport.OracleKey"/>).</summary>
    public OracleSummary? Oracle { get; init; }

    /// <summary>Per-folder results, when the corpus is organised into folders (genres). Null otherwise.</summary>
    public IReadOnlyList<GroupSummary>? Groups { get; init; }

    /// <summary>How sure the display said it was against how often it was right. Null when nothing settled.</summary>
    public CalibrationSummary? Calibration { get; init; }

    /// <summary>Tracks spliced back to back. Null unless <c>--transitions</c> ran.</summary>
    public TransitionSummary? Transitions { get; init; }

    /// <summary>The silence inserted into every track, as <c>sound:silence</c> seconds (<c>--gaps</c>). Null for the tracks as they are.</summary>
    public string? Gaps { get; init; }
}
