// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>Answers "when the display claimed this much confidence, how often was it right?" - the check the
/// certainty words on screen rest on.</summary>
/// <remarks>
/// Time-weighted, like <see cref="ReplayStatistics"/>: what matters is how long a listener saw a claim
/// that was wrong, not how many readings made it. Confidence here is <see cref="KeyEstimate.Confidence"/>
/// or <see cref="KeyEstimate.CamelotConfidence"/>, never a detector's raw softmax.
/// </remarks>
public sealed class CalibrationTable
{
    private static readonly double[] Edges = [0.0, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9];

    private readonly double[] seconds = new double[Edges.Length];
    private readonly double[] hitSeconds = new double[Edges.Length];
    private readonly double[] confidenceSeconds = new double[Edges.Length];

    public double TotalSeconds => seconds.Sum();

    public IReadOnlyList<CalibrationBand> Bands =>
    [
        .. Edges.Select((lower, i) => new CalibrationBand(
            lower, i + 1 < Edges.Length ? Edges[i + 1] : 1.0, seconds[i], hitSeconds[i], confidenceSeconds[i])),
    ];

    /// <summary>Records <paramref name="durationSeconds"/> of display at <paramref name="confidence"/> (clamped to 0-1); a non-positive
    /// span is ignored.</summary>
    public void Add(double confidence, double durationSeconds, bool wasRight)
    {
        if (double.IsNaN(confidence) || durationSeconds <= 0)
        {
            return;
        }

        double clamped = Math.Clamp(confidence, 0.0, 1.0);
        int band = Edges.Length - 1;
        while (band > 0 && clamped < Edges[band])
        {
            band--;
        }

        seconds[band] += durationSeconds;
        confidenceSeconds[band] += clamped * durationSeconds;
        if (wasRight)
        {
            hitSeconds[band] += durationSeconds;
        }
    }
}
