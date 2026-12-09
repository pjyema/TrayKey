// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>A stretch of a song at one tempo, as <see cref="TempoMap"/> holds it.</summary>
/// <param name="StartSeconds">Where the stretch begins.</param>
/// <param name="EndSeconds">Where it ends.</param>
/// <param name="Bpm">The tempo, in the octave of the song's headline tempo.</param>
/// <param name="Unsure">The beats the analysis found over this stretch say another tempo: the number is the live path's, and there is reason
/// to doubt it.</param>
public sealed record TempoStep(double StartSeconds, double EndSeconds, double Bpm, bool Unsure);
