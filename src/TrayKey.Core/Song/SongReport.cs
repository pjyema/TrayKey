// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Tracking;

namespace TrayKey.Core.Song;

/// <summary>What the analysis of one whole song found. The samples are not part of it: a host keeps this and lets the audio go.</summary>
/// <param name="DurationSeconds">The length of the audio.</param>
/// <param name="Key">The key the live path showed for longest, or <c>null</c> (a silent song, or no key detector).</param>
/// <param name="Tempo">The typical tempo the live path showed, or <c>null</c>.</param>
/// <param name="KeySections">The key's changes (see <see cref="KeySections"/>); one section when the key never changes, none without a key.</param>
/// <param name="TempoCurve">The tempo shown at each reading that had one.</param>
/// <param name="BeatSeconds">The beats the pulse told of, in order; empty without a beat follower.</param>
/// <param name="Chords">The chords through the song, or <c>null</c> when there was no chord model to ask.</param>
/// <param name="Waveform">The audio's outline, 100 buckets a second.</param>
/// <param name="Notes">The notes heard every 0.2 s.</param>
public sealed record SongReport(
    double DurationSeconds, KeyEstimate? Key, TempoEstimate? Tempo, IReadOnlyList<KeySection> KeySections, IReadOnlyList<TempoPoint> TempoCurve,
    IReadOnlyList<double> BeatSeconds, IReadOnlyList<ChordSegment>? Chords, Waveform Waveform, NotesTimeline Notes);
