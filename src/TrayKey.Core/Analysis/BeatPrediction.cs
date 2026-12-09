// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>What a beat follower expects: the beats it has found and predicts, on the buffer's sample clock, and how sure it is. <c>BeatSamples</c>
/// are sample numbers
/// counted from the first sample given since the last reset (fractional, ascending): the last beat or two found, then those expected
/// ahead, <c>Found</c> of them being found (a light that flashes on told beats draws from those, one that wants a beat in advance from the
/// rest). <c>Stability</c> is 0 to 1 and the light fades as it falls; <c>TempoBpm</c> is 0 when there is no pulse.</summary>
public sealed record BeatPrediction(IReadOnlyList<double> BeatSamples, int Found, double TempoBpm, double Stability)
{
    /// <summary>No pulse: nothing heard yet, or nothing steady.</summary>
    public static BeatPrediction None { get; } = new([], 0, 0, 0);
}
