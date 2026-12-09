// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Chords;

namespace TrayKey.Core.Song;

/// <summary>The detectors one analysis runs, made by the host (the Core knows no model). Each belongs to one stage and is used by one thread, so
/// none needs to be thread-safe; the analyzer disposes what it was given when it ends.</summary>
/// <param name="Key">The key detector, or <c>null</c> for an analysis with no key (a build without the model).</param>
/// <param name="Tempo">The tempo detector the overall BPM is read with.</param>
/// <param name="Beats">The beat follower, or <c>null</c> for no beat times.</param>
/// <param name="Chords">The chord model, or <c>null</c> for no chords.</param>
/// <param name="Crf">The chord model's CRF; the chords need it as well as <paramref name="Chords"/>.</param>
/// <param name="Notes">The profiler the notes timeline is measured with, or <c>null</c> for none.</param>
/// <param name="Options">How the key and tempo are smoothed; <c>null</c> for the app's defaults.</param>
/// <param name="WindowSeconds">The length of audio each key and tempo reading looks at: 15 s, the live window.</param>
/// <param name="ChordOptions">How the chord network's scores become chords; <c>null</c> for <see cref="Song.ChordOptions.Default"/>.</param>
public sealed record SongAnalyzerParts(
    IKeyDetector? Key, ITempoDetector Tempo, IBeatFollower? Beats, IChordDetector? Chords, ChordCrf? Crf, IPitchProfiler? Notes,
    LiveAnalyzerOptions? Options = null, double WindowSeconds = 15, ChordOptions? ChordOptions = null);
