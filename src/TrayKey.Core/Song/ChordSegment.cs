// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;

namespace TrayKey.Core.Song;

/// <summary>A stretch of a song on one chord (<c>null</c>: no chord), from <paramref name="StartSeconds"/> to
/// <paramref name="EndSeconds"/>.</summary>
/// <param name="StartSeconds">Where the stretch begins.</param>
/// <param name="EndSeconds">Where it ends.</param>
/// <param name="Chord">The chord, or <c>null</c> for none.</param>
/// <param name="Confidence">How sure the chord is, from 0 to 1: the mean over the stretch of the probability the model gave it
/// (<see cref="ChordOffline.Posteriors"/>). 1 for a chord nobody measured, and for one a person chose.</param>
public sealed record ChordSegment(double StartSeconds, double EndSeconds, Chord? Chord, double Confidence = 1)
{
    /// <summary>Whether the chord is one of those that were more often wrong than right when measured
    /// (<see cref="ChordSegments.UnsureBelow"/>).</summary>
    public bool Unsure => Confidence < ChordSegments.UnsureBelow;
}
