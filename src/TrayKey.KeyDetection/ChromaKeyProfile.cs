// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>A named pitch-class weighting to correlate against <see cref="ChromaTemplateKeyDetector"/>'s chroma vector; which one wins was settled
/// by <c>--eval</c>, not by taste.</summary>
public enum ChromaKeyProfile
{
    KrumhanslKessler,

    Temperley,

    AlbrechtShanahan,

    /// <summary>Faraldo's profile, extracted from an EDM corpus.</summary>
    FaraldoEdm,
}
