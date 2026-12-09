// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>A change in a mean, with the 95 % interval a bootstrap puts round it: <c>Delta</c> is the mean of the paired differences (after minus
/// before), <c>Low</c> and <c>High</c>
/// the 2.5th and 97.5th percentiles of the resampled changes.</summary>
public readonly record struct BootstrapInterval(double Delta, double Low, double High)
{
    /// <summary>True when the whole interval lies above zero: the change is an improvement, not noise.</summary>
    public bool IsAboveZero => Low > 0;

    /// <summary>True when the whole interval lies below zero: the change is a regression, not noise.</summary>
    public bool IsBelowZero => High < 0;
}
