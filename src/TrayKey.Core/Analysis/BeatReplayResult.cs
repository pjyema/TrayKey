// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>What a replay found: the beats told, the audio's length, the time the pulse took (its frames' reading and following on the replaying
/// thread, not the tempo or the file's reading), and the median of the tempos the panel showed (<c>null</c> if it showed none).</summary>
public sealed record BeatReplayResult(IReadOnlyList<ToldBeat> Beats, double AudioSeconds, double WorkSeconds, double? ShownTempo)
{
    /// <summary>The beats as a list of times, for <c>BeatScoring</c>.</summary>
    public IReadOnlyList<double> Times { get; } = [.. Beats.Select(beat => beat.Seconds)];

    /// <summary>The beats the pulse expected a period ahead of each told one, in order (the next beat of each).</summary>
    public IReadOnlyList<double> ExpectedTimes { get; } =
        [.. Beats.Where(beat => beat.ExpectedNextSeconds is not null).Select(beat => beat.ExpectedNextSeconds!.Value).Order()];
}
