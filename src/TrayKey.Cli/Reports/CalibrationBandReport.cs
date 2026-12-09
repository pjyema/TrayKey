// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

internal sealed record CalibrationBandReport
{
    public required double Lower { get; init; }
    public required double Upper { get; init; }
    public required double Seconds { get; init; }
    public required double MeanConfidence { get; init; }
    public required double HitRate { get; init; }
}
