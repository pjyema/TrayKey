// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>One band of the beat front end's filterbank: the first FFT bin it uses and the weight of each bin from there.</summary>
public sealed record BeatBand(int FirstBin, float[] Weights);
