// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>How loud the last second of a microphone was, in dBFS, as it arrived (mono, at the analysis rate, before anything is done to it): the
/// level of the whole second, its loudest sample, and the 10th and 90th percentile of its 10 ms blocks, which say how far apart the quiet
/// and the loud moments are. For the CLI's <c>--levels</c> and the diagnostics. Not the music's loudness: a loudness the app acts on is
/// measured by the stage that does.</summary>
public readonly record struct LevelReading(double RmsDb, double PeakDb, double P10Db, double P90Db)
{
    /// <summary>What no sound at all reads: below any microphone's noise.</summary>
    public const double FloorDb = -120;

    public static LevelReading Silence { get; } = new(FloorDb, FloorDb, FloorDb, FloorDb);
}
