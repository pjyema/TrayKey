// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>How steady a song's chords are, measured without any reference: a flickering result and a calm one look different here even when
/// nobody knows which chords are right.</summary>
/// <param name="ChangesPerMinute">Chord changes for each minute of the song.</param>
/// <param name="ShortShare">The share of chord segments shorter than the median beat interval (0.5 s when there are fewer than two beats).</param>
/// <param name="ReturnShare">The share of changes from A to B where B lasts under a second and A follows it again: a flicker.</param>
/// <param name="OnBeatShare">The share of changes within 70 ms of a beat or of the midpoint between two beats; <c>null</c> without two beats.</param>
/// <param name="NoChordShare">The share of the song with no chord.</param>
/// <param name="DiatonicShare">The share of the chord time on the key's own triads; <c>null</c> without a key or without chord time.</param>
/// <param name="Changes">How many changes there were, which the shares above are shares of.</param>
public sealed record ChordSteadinessScore(
    double ChangesPerMinute, double ShortShare, double ReturnShare, double? OnBeatShare, double NoChordShare, double? DiatonicShare, int Changes);
