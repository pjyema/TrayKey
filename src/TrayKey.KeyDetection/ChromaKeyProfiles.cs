// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>
/// The four candidate key-profile pairs, each indexed 0 = tonic through 11. The values are transcribed from published sources, not
/// re-derived, so a change here should come with a citation; correlation is invariant to scale and offset, so only the relative shape matters.
/// </summary>
internal static class ChromaKeyProfiles
{
    // Krumhansl & Kessler (1982), Psychological Review 89(4): values as widely reproduced (music21, Essentia).
    private static readonly double[] KrumhanslKesslerMajor =
        [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];
    private static readonly double[] KrumhanslKesslerMinor =
        [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    // Temperley (2001), The Cognition of Basic Musical Structures, as reproduced in Essentia's key.cpp.
    private static readonly double[] TemperleyMajor =
        [5.0, 2.0, 3.5, 2.0, 4.5, 4.0, 2.0, 4.5, 2.0, 3.5, 1.5, 4.0];
    private static readonly double[] TemperleyMinor =
        [5.0, 2.0, 3.5, 4.5, 2.0, 4.0, 2.0, 4.5, 3.5, 2.0, 1.5, 4.0];

    // Albrecht & Shanahan (2013), Music Perception 31(1): weights trained on notated scores rather than listener judgements.
    private static readonly double[] AlbrechtShanahanMajor =
        [0.238, 0.006, 0.111, 0.006, 0.137, 0.094, 0.016, 0.214, 0.009, 0.080, 0.008, 0.081];
    private static readonly double[] AlbrechtShanahanMinor =
        [0.220, 0.006, 0.104, 0.123, 0.019, 0.103, 0.012, 0.214, 0.062, 0.022, 0.061, 0.052];

    // Faraldo's EDM profile ("edma" in Essentia's key.cpp): automatic profiles from electronic dance music, chosen over "edmm", whose
    // major profile is a degenerate uniform distribution.
    private static readonly double[] FaraldoEdmMajor =
        [1.00, 0.29, 0.50, 0.40, 0.60, 0.56, 0.32, 0.80, 0.31, 0.45, 0.42, 0.39];
    private static readonly double[] FaraldoEdmMinor =
        [1.00, 0.31, 0.44, 0.58, 0.33, 0.49, 0.29, 0.78, 0.43, 0.29, 0.53, 0.32];

    public static (double[] Major, double[] Minor) Get(ChromaKeyProfile profile) => profile switch
    {
        ChromaKeyProfile.KrumhanslKessler => (KrumhanslKesslerMajor, KrumhanslKesslerMinor),
        ChromaKeyProfile.Temperley => (TemperleyMajor, TemperleyMinor),
        ChromaKeyProfile.AlbrechtShanahan => (AlbrechtShanahanMajor, AlbrechtShanahanMinor),
        ChromaKeyProfile.FaraldoEdm => (FaraldoEdmMajor, FaraldoEdmMinor),
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, null),
    };
}
