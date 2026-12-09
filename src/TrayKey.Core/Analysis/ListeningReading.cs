// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Tracking;

namespace TrayKey.Core.Analysis;

/// <summary>One tick of the listener. <c>Key</c> and <c>Tempo</c> are the smoothed estimates for the current segment (<c>null</c> if none yet);
/// while idle or quiet they are the last made before the music stopped. <c>KeyRaw</c> and <c>TempoRaw</c> are this tick's raw detector
/// output, the latter a <see cref="TempoScores.NoPulse"/>
/// diagnostic when it found no pulse. <c>WindowSeconds</c> is the audio analysed or buffered so far and <c>LevelDb</c> its level in dBFS;
/// <c>StartedNewSegment</c>
/// is true when this tick found a pause or track change and reset, and <c>NextAnalysisDelay</c> says when the host should call again.</summary>
public sealed record ListeningReading(
    ListeningState State,
    KeyEstimate? Key,
    KeyScores? KeyRaw,
    TempoEstimate? Tempo,
    TempoScores? TempoRaw,
    double WindowSeconds,
    double LevelDb,
    TimeSpan KeyTime,
    TimeSpan TempoTime,
    bool StartedNewSegment,
    TimeSpan NextAnalysisDelay)
{
    /// <summary>The notes heard in this tick's window, for the notes view: present only when the host asked
    /// (<see cref="LiveAnalyzer.ProfilesPitch"/>) and there were notes to hear. A measurement of this tick's audio, not a smoothed answer
    /// like <see cref="Key"/>.</summary>
    public PitchProfile? Pitch { get; init; }
}
