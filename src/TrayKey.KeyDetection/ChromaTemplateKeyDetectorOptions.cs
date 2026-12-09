// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>Tuning for <see cref="ChromaTemplateKeyDetector"/>.</summary>
public sealed record ChromaTemplateKeyDetectorOptions
{
    /// <summary>Which published key-profile pair to correlate against: Temperley won an <c>--eval</c> sweep of all four (0.775 mean MIREX against
    /// 0.754, 0.746 and 0.736;
    /// <c>docs/research/key.md</c>), not picked by feel.</summary>
    public ChromaKeyProfile Profile { get; init; } = ChromaKeyProfile.Temperley;

    /// <summary>Softmax temperature applied to the 24 correlation coefficients; lower sharpens. With the Temperley profile every value from 0.01 to
    /// 0.1 gave the same 0.793 mean MIREX and above it the score fell (0.757 at 0.2, 0.614 at 0.5), so 0.08 sits mid-plateau.</summary>
    public double SoftmaxTemperature { get; init; } = 0.08;

    /// <summary>Added to the twelve minor keys' correlations before the softmax: the correlation reads minor far less often than the music is (41 %
    /// of GiantSteps+, which is 83 % minor; 26 % of GTZAN, 57 %), and one constant corrects it (an adaptive mode bias, Bernardes, Davies
    /// and Guedes, ICASSP 2017). Fitted by <c>tools/research/fit_chroma_minor.py</c>: the middle of a plateau from 0.10 to 0.13.</summary>
    public double MinorBias { get; init; } = 0.12;
}
