// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>ITU-R BS.1770's K-weighting: a high-shelving filter (+4 dB from about 1.7 kHz, the head's acoustics) and a 38 Hz high-pass, two
/// biquads. The standard gives their coefficients at 48 kHz only; these are derived for any rate from the analogue prototypes' frequency,
/// gain and Q (De Man's and pyloudnorm's derivation) and equal the standard's at 48 kHz to 1e-6.</summary>
public static class KWeighting
{
    private const double ShelfFrequency = 1681.974450955533;
    private const double ShelfGainDb = 3.999843853973347;
    private const double ShelfQ = 0.7071752369554196;
    private const double HighPassFrequency = 38.13547087602444;
    private const double HighPassQ = 0.5003270373238773;

    /// <summary>The two biquads' coefficients at <paramref name="sampleRate"/>: the shelf's numerator and denominator, then the high-pass's, each as
    /// <c>[b0, b1, b2]</c> and <c>[1, a1, a2]</c>.</summary>
    public static (double[] ShelfB, double[] ShelfA, double[] HighPassB, double[] HighPassA) Coefficients(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);

        double k = Math.Tan(Math.PI * ShelfFrequency / sampleRate);
        double vh = Math.Pow(10, ShelfGainDb / 20);
        double vb = Math.Pow(vh, 0.4996667741545416);
        double a0 = 1 + (k / ShelfQ) + (k * k);
        double[] shelfB = [(vh + (vb * k / ShelfQ) + (k * k)) / a0, 2 * ((k * k) - vh) / a0, (vh - (vb * k / ShelfQ) + (k * k)) / a0];
        double[] shelfA = [1.0, 2 * ((k * k) - 1) / a0, (1 - (k / ShelfQ) + (k * k)) / a0];

        k = Math.Tan(Math.PI * HighPassFrequency / sampleRate);
        a0 = 1 + (k / HighPassQ) + (k * k);
        double[] highPassB = [1.0, -2.0, 1.0];
        double[] highPassA = [1.0, 2 * ((k * k) - 1) / a0, (1 - (k / HighPassQ) + (k * k)) / a0];
        return (shelfB, shelfA, highPassB, highPassA);
    }
}
