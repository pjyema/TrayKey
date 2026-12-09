// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

internal sealed record TempoSummary
{
    public required int TrackCount { get; init; }
    public required int AccurateCount { get; init; }
    public required double AccurateShare { get; init; }
    public required int AccurateUpToOctaveCount { get; init; }
    public required double AccurateUpToOctaveShare { get; init; }
}
