// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>Scoring for tempo estimates, using the standard MIREX tempo accuracies.</summary>
public static class TempoComparison
{
    /// <summary>The conventional tolerance: within 4% of the reference.</summary>
    public const double DefaultTolerance = 0.04;

    /// <summary>"Accuracy 1": the estimate is within tolerance of the reference.</summary>
    public static bool IsAccurate(double reference, double estimate, double tolerance = DefaultTolerance) =>
        Math.Abs(estimate - reference) <= tolerance * reference;

    /// <summary>"Accuracy 2": within tolerance of the reference or of its double, half, triple or third -
    /// the right pulse counted at a different metrical level.</summary>
    public static bool IsAccurateUpToOctave(double reference, double estimate, double tolerance = DefaultTolerance) =>
        new[] { 1.0, 2.0, 0.5, 3.0, 1.0 / 3.0 }.Any(factor => IsAccurate(reference * factor, estimate, tolerance));
}
