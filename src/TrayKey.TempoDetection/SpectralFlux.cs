// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Dsp;

namespace TrayKey.TempoDetection;

/// <summary>The step the tempo detector and the live onsets share: a frame's spectrum folded into the mel bands, each band's energy compressed
/// logarithmically, and the sum of how much each band rose since the frame before. Kept in one place, in one order of operations, so that
/// the two give the same flux to the last digit.</summary>
internal static class SpectralFlux
{
    /// <summary>How hard the band energies are compressed before they are differenced: <c>log(1 + 10 * energy)</c>.</summary>
    public const double DefaultCompression = 10.0;

    public static void Magnitudes(Complex[] spectrum, double[] magnitudes)
    {
        for (int bin = 0; bin < spectrum.Length; bin++)
        {
            magnitudes[bin] = Math.Sqrt((spectrum[bin].X * spectrum[bin].X) + (spectrum[bin].Y * spectrum[bin].Y));
        }
    }

    /// <summary>
    /// The frame's flux: the bands' compressed energies go into <paramref name="current"/>, and what they rose over <paramref name="previous"/>
    /// is summed (nothing rises over a frame that has no frame before it).
    /// </summary>
    public static double Rise(
        double[] magnitudes,
        (int FirstBin, float[] Weights, double CentreHz)[] bands,
        double compression,
        double[] current,
        double[] previous,
        bool hasPrevious)
    {
        double rise = 0;
        for (int b = 0; b < bands.Length; b++)
        {
            (int firstBin, float[] weights, _) = bands[b];
            double energy = 0;
            for (int w = 0; w < weights.Length; w++)
            {
                energy += weights[w] * magnitudes[firstBin + w];
            }

            current[b] = Math.Log(1 + (compression * energy));
            if (hasPrevious)
            {
                rise += Math.Max(0, current[b] - previous[b]);
            }
        }

        return rise;
    }
}
