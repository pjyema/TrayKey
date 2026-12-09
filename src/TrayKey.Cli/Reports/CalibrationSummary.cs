// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

/// <summary>Calibration of the two confidences the display reports, over settled display time: the key's own share of the evidence, and
/// the share on the key or its relative (the Camelot number).</summary>
internal sealed record CalibrationSummary
{
    public required IReadOnlyList<CalibrationBandReport> Key { get; init; }
    public required IReadOnlyList<CalibrationBandReport> Camelot { get; init; }

    /// <summary>The Camelot confidence again, over only the time the key's own confidence was below "Fairly sure"
    /// (<see cref="TrayKey.Core.Tracking.KeyCertaintyScale.FairlySureAt"/>): the only time the "probably the relative" grade is shown.
    /// Null in older reports.</summary>
    public IReadOnlyList<CalibrationBandReport>? Relative { get; init; }
}
