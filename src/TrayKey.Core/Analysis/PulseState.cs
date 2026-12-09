// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;

namespace TrayKey.Core.Analysis;

/// <summary>What the light is drawn from at a moment: the beats, as times on the capture's own clock; how sure the pulse is; the energy; and the
/// latest peak. All times are QueryPerformanceCounter ticks (100 ns), the clock of <see cref="ListeningBuffer.TimeOf"/>, so the tile can
/// draw the light for any moment on it, with the person's
/// <i>Light delay</i> taken off. <c>BeatTicks</c> are the last one or two beats found and then those expected (empty with no pulse or no
/// QPC time), <c>Found</c> of them found; <c>Energy</c> is 0 to 1 against the music's own recent level; <c>PeakTicks</c> is the latest
/// peak (an onset that stood out), <c>null</c> if none; the tile starts the light over when <c>Segment</c> changes.</summary>
public sealed record PulseState(
    IReadOnlyList<long> BeatTicks, int Found, double PeriodSeconds, double Stability, double Energy, long? PeakTicks, double PeakHeight, long Segment)
{
    public bool HasPulse => BeatTicks.Count > 0 && PeriodSeconds > 0;
}
