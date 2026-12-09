// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>One confidence band of a <see cref="CalibrationTable"/>: [Lower, Upper) (the top band includes 1.0), the settled display time that fell
/// in it, how much of that time the display was right, and the confidence it claimed, summed weighted by time.</summary>
public sealed record CalibrationBand(double Lower, double Upper, double Seconds, double HitSeconds, double ConfidenceSeconds)
{
    public double? HitRate => Seconds > 0 ? HitSeconds / Seconds : null;

    /// <summary>How sure the display claimed to be, on average, in this band. A calibrated display has this equal to <see cref="HitRate"/>.</summary>
    public double? MeanConfidence => Seconds > 0 ? ConfidenceSeconds / Seconds : null;
}
