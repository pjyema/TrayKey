// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>
/// One beat the light was told of: <c>Seconds</c> is when it falls in the audio's own timeline, <c>AtSeconds</c> the audio time of the
/// frame that first had it, and <c>ExpectedNextSeconds</c> where the pulse expected the beat after it (<c>null</c> if it said nothing of one).
/// </summary>
public sealed record ToldBeat(double Seconds, double AtSeconds, double Stability, double? ExpectedNextSeconds, double? TempoShown);
