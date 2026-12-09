// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

/// <summary>One folder's share of an evaluation. Fields are null when the folder has no tracks of that kind.</summary>
internal sealed record GroupSummary
{
    public required string Name { get; init; }
    public required int TrackCount { get; init; }
    public int? KeyTrackCount { get; init; }
    public double? KeyExactShare { get; init; }
    public double? MeanMirex { get; init; }
    public int? TempoTrackCount { get; init; }
    public double? TempoAccurateShare { get; init; }
    public double? TempoAccurateUpToOctaveShare { get; init; }
}
