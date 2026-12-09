// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>The steps of analysing a song, in the order a host says them. <see cref="Reading"/> is the host's own (decoding the file, which
/// happens before <see cref="SongAnalyzer"/> has any audio); the analyzer reports the stages it runs, each as it starts and again as it ends, and
/// <see cref="Done"/> when its report is complete. <see cref="Notes"/> is the waveform and the notes, the longest stage.</summary>
public enum SongStage
{
    Reading,
    KeyAndTempo,
    Beats,
    Chords,
    Notes,
    Done,
}
