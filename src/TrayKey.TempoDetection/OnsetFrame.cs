// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>One frame of the live onsets: its number since the stream began (frame <c>n</c> covers samples <c>n * 256</c> to <c>n * 256 +
/// 1024</c>), the sum of the 40 bands' positive rises (the tempo's own flux), and that flux less its mean over the last 0.107 s, rectified
/// (the real-time PLP's normalisation, which looks back only).</summary>
public readonly record struct OnsetFrame(long Index, double Flux, double Onset);
