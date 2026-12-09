// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Core.Buffers;

namespace TrayKey.Core.Analysis;

/// <summary>The capture's clock: <see cref="Stopwatch"/> time (the performance counter, which WASAPI stamps its packets with) in units of 100 ns, the
/// unit <see cref="ListeningBuffer.TimeOf"/> answers in. One conversion for everything that compares a moment with that clock.</summary>
public static class Timestamps
{
    /// <summary>A <see cref="Stopwatch.GetTimestamp"/> reading in units of 100 ns.</summary>
    public static long ToTicks(long stopwatchTimestamp) => (long)(stopwatchTimestamp * (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency);
}
