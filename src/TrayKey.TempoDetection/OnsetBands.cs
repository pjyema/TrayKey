// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>The onset analysis's frames and bands, shared by the tempo detector (a whole window of audio) and the live onsets (audio as it
/// arrives): 1,024-sample frames every 256 samples (86 a second at 22,050 Hz), folded into 40 mel bands from 30 Hz to 11 kHz. Kept in one
/// place so the two cannot drift apart: the tempo's baselines are pinned to it.</summary>
internal static class OnsetBands
{
    public const int FftSize = 1024;
    public const int HopSize = 256;
    public const int BandCount = 40;
    private const double LowestHz = 30.0;
    private const double HighestHz = 11000.0;

    /// <summary>The 40 triangular mel bands over the FFT's bins: each one's first bin, its weights, and its centre in Hz.</summary>
    public static (int FirstBin, float[] Weights, double CentreHz)[] Build(int sampleRate)
    {
        static double ToMel(double hz) => 2595.0 * Math.Log10(1 + (hz / 700.0));
        static double FromMel(double mel) => 700.0 * (Math.Pow(10, mel / 2595.0) - 1);

        double top = Math.Min(HighestHz, sampleRate / 2.0);
        double lowMel = ToMel(LowestHz);
        double highMel = ToMel(top);
        double binHz = (double)sampleRate / FftSize;

        var edges = new double[BandCount + 2];
        for (int i = 0; i < edges.Length; i++)
        {
            edges[i] = FromMel(lowMel + ((highMel - lowMel) * i / (BandCount + 1)));
        }

        var result = new (int, float[], double)[BandCount];
        for (int b = 0; b < BandCount; b++)
        {
            double left = edges[b];
            double centre = edges[b + 1];
            double right = edges[b + 2];

            // Low bands are narrower than one FFT bin; always give them at least the bin they sit in.
            int first = Math.Max(0, (int)Math.Floor(left / binHz));
            int last = Math.Min((FftSize / 2) - 1, Math.Max(first, (int)Math.Ceiling(right / binHz)));
            var weights = new float[last - first + 1];
            for (int bin = first; bin <= last; bin++)
            {
                double hz = bin * binHz;
                double weight = hz <= centre
                    ? (hz - left) / Math.Max(centre - left, 1e-9)
                    : (right - hz) / Math.Max(right - centre, 1e-9);
                weights[bin - first] = (float)Math.Max(0, weight);
            }

            if (weights.All(w => w == 0))
            {
                weights[(int)Math.Clamp(Math.Round(centre / binHz) - first, 0, weights.Length - 1)] = 1f;
            }

            result[b] = (first, weights, centre);
        }

        return result;
    }
}
