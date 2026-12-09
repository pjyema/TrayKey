// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>What <see cref="LiveNotes.Measure"/> found: <c>Profile</c> is the notes of the last few seconds of music (<c>null</c> when nothing
/// plays or there is too little to hear notes in), <c>Idle</c> whether the buffer was idle, so the host may sleep on the audio and start
/// no timer, and <c>Segment</c> the segment the audio belongs to.</summary>
public readonly record struct LiveNotesReading(PitchProfile? Profile, bool Idle, long Segment);
