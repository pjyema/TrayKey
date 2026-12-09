// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Tracking;

namespace TrayKey.Core.Analysis;

/// <summary>Tuning for <see cref="LiveAnalyzer"/>.</summary>
public sealed record LiveAnalyzerOptions
{
    /// <summary>Seconds between analyses once the key has settled.</summary>
    public double IntervalSeconds { get; init; } = 5.0;

    /// <summary>Seconds between analyses before it has settled, and while idle: shorter, so a first answer appears quickly; the trackers' time-based
    /// weighting stops the extra readings over-counting.</summary>
    public double WarmUpIntervalSeconds { get; init; } = 2.5;

    /// <summary>Key smoothing; <see cref="KeyTrackerOptions.FullWindowSeconds"/> is overridden with the buffer length, the window every
    /// settled reading sees.</summary>
    public KeyTrackerOptions Key { get; init; } = new();

    /// <summary>Tempo smoothing; <see cref="TempoTrackerOptions.FullWindowSeconds"/> is overridden with the buffer length.</summary>
    public TempoTrackerOptions Tempo { get; init; } = new();
}
