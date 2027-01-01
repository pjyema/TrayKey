// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>What a chord model says of a stretch of music, frame after frame (<see cref="IChordDetector"/>).</summary>
/// <param name="Chords">The score of each class, <c>frames * 25</c> values in the order of <see cref="ChordClasses"/>.</param>
/// <param name="Keys">The logarithm of each key's probability around each frame, <c>frames * 24</c> values in the order of
/// <see cref="Music.MusicalKey.Index"/>; empty for a model that only knows chords.</param>
public sealed record ChordFrames(float[] Chords, float[] Keys);
