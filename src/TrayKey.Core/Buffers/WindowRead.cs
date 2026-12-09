// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Buffers;

/// <summary>What <see cref="ListeningBuffer.ReadMostRecent"/> read, taken together so that its parts cannot disagree.</summary>
/// <param name="Count">How many samples were copied out.</param>
/// <param name="Segment">The segment they belong to (<see cref="ListeningBuffer.Segment"/>).</param>
/// <param name="AudibleSamples">
/// Every audible sample the buffer has been given since it was made, across all its segments: the clock of music heard,
/// which stands still through a silence.
/// </param>
/// <param name="MusicCount">How many samples of the music-only window were copied out (see <see cref="ListeningBuffer.ReadMostRecent"/>).</param>
public readonly record struct WindowRead(int Count, long Segment, long AudibleSamples, int MusicCount);
