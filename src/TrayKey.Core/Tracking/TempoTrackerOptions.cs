// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Tracking;

/// <summary>Tuning for <see cref="TempoTracker"/>. What <see cref="KeyTrackerOptions"/> also has means the same here.</summary>
public sealed record TempoTrackerOptions
{
    public double MemorySeconds { get; init; } = 15.0;

    /// <summary>Lead a different tempo needs, in share of evidence, before the display jumps to it.</summary>
    public double SwitchMargin { get; init; } = 0.10;

    /// <summary>How long it must hold that lead, in seconds of music heard. With readings every 5 s, 4 s means "two readings in a row".</summary>
    public double SwitchHoldSeconds { get; init; } = 4.0;

    public double SettledEvidenceSeconds { get; init; } = 8.0;

    public double FullWindowSeconds { get; init; } = 15.0;

    /// <summary>Tempos this close (as a fraction) are the same tempo drifting, not a different one: the
    /// display follows them smoothly instead of treating them as a challenger.</summary>
    public double SameTempoTolerance { get; init; } = 0.02;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(MemorySeconds, 0, nameof(MemorySeconds));
        ArgumentOutOfRangeException.ThrowIfNegative(SwitchMargin, nameof(SwitchMargin));
        ArgumentOutOfRangeException.ThrowIfNegative(SwitchHoldSeconds, nameof(SwitchHoldSeconds));
        ArgumentOutOfRangeException.ThrowIfNegative(SettledEvidenceSeconds, nameof(SettledEvidenceSeconds));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(FullWindowSeconds, 0, nameof(FullWindowSeconds));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(SameTempoTolerance, 0, nameof(SameTempoTolerance));
    }
}
