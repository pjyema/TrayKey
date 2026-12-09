// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>One window's pitch features beside a key detector's answer, measured by the code that runs live: <c>Chroma</c> is the 12 pitch classes'
/// energy (C first) over 40-5000 Hz with subharmonics folded in, <c>Bass</c> the same over 30-250 Hz only (all zero when the bass has no
/// peak), <c>TuningCents</c> how far the peaks sit from A440 equal temperament.</summary>
public sealed record ChromaFeatures(double[] Chroma, double[] Bass, double TuningCents);
