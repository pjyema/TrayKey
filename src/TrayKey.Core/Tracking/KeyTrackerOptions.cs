// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Tracking;

/// <summary>Tuning for <see cref="KeyTracker"/>. The defaults were fitted to real listening logs.</summary>
public sealed record KeyTrackerOptions
{
    /// <summary>Time constant of the evidence decay, in seconds of music heard (the analyzer's clock stands still through a
    /// silence). Evidence this old counts for 1/e of fresh evidence.
    /// Longer is steadier; shorter follows key changes (and track changes without a gap) faster.</summary>
    public double MemorySeconds { get; init; } = 15.0;

    /// <summary>How far a challenger must lead the displayed key, in share of evidence, before it may
    /// replace it. This is what stops the display flickering between near-tied relative keys.</summary>
    public double SwitchMargin { get; init; } = 0.10;

    /// <summary>How long a challenger must hold that lead before the display changes, in seconds of music heard. With readings
    /// every 5 s, 4 s means "two readings in a row".</summary>
    public double SwitchHoldSeconds { get; init; } = 4.0;

    /// <summary>Lets the lead a settled key's challenger needs follow how much the latest reading resembles the evidence, in place of
    /// <see cref="SwitchMargin"/> and <see cref="SwitchHoldSeconds"/>. Off by default.</summary>
    /// <remarks>
    /// While they agree, the music is the one the evidence was gathered from and a challenger needs a wide lead; when they stop agreeing, the
    /// music has probably changed (a song nobody announced), and waiting for the old evidence to decay only keeps a dead key on show.
    /// The likeness is the sum over the keys of sqrt(evidence share x reading): 1 for the same distribution, 0 for nothing in common.
    /// </remarks>
    public bool SwitchesByLikeness { get; init; }

    /// <summary>With <see cref="SwitchesByLikeness"/>, how much of the likeness the lead must exceed.</summary>
    public double LikenessSlope { get; init; } = 1.30;

    /// <summary>With <see cref="SwitchesByLikeness"/>, what is taken off that: below a likeness of offset / slope even a key that trails
    /// a little may take over.</summary>
    public double LikenessOffset { get; init; } = 1.05;

    /// <summary>Evidence needed before an estimate is reported as settled, in seconds of full-window audio.
    /// Eight means roughly 17 s after music starts, since the first windows are short and count
    /// for less. Lower settles sooner but lets the cold-start guesses - wrong in both logged
    /// sessions - harden into a settled answer.</summary>
    public double SettledEvidenceSeconds { get; init; } = 8.0;

    /// <summary>The analysis window length at which a reading counts in full. Shorter windows - the first
    /// few seconds after music starts - count proportionally less, because a guess from 5 s of
    /// audio is worth less than one from 15 s. The logs showed exactly those early guesses being
    /// wrong.</summary>
    public double FullWindowSeconds { get; init; } = 15.0;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(MemorySeconds, 0, nameof(MemorySeconds));
        ArgumentOutOfRangeException.ThrowIfNegative(SwitchMargin, nameof(SwitchMargin));
        ArgumentOutOfRangeException.ThrowIfNegative(SwitchHoldSeconds, nameof(SwitchHoldSeconds));
        ArgumentOutOfRangeException.ThrowIfNegative(SettledEvidenceSeconds, nameof(SettledEvidenceSeconds));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(FullWindowSeconds, 0, nameof(FullWindowSeconds));
    }
}
