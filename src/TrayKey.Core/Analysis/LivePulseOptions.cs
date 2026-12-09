// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

public sealed record LivePulseOptions
{
    /// <summary>How much of the past the first call runs through the follower at once, so that the pulse is on the beat as the panel appears: the
    /// follower's own six-second window.</summary>
    public double WarmUpSeconds { get; init; } = 6.0;

    /// <summary>The most audio one call reads, so that a follower's work on the UI thread stays small (madmom's takes about 7 ms for each second of
    /// audio); the rest is read by the next calls, which spreads the warm-up. No limit by default.</summary>
    public double MaxSecondsPerAdvance { get; init; } = double.PositiveInfinity;
}
