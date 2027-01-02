// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>madmom's chord model as it was read from disk, for comparing in a source checkout: no release carries it.</summary>
/// <param name="FrontEnd">The bytes of <c>madmom-chords-frontend.onnx</c>: audio at 22,050 Hz to spectrogram frames.</param>
/// <param name="Network">The bytes of <c>madmom-chords.onnx</c>: 23 of those frames to a score for each of the 25 chords.</param>
/// <param name="Crf">The CRF's potentials, from <c>madmom-chords-crf.json</c>.</param>
public sealed record MadmomChordModelData(byte[] FrontEnd, byte[] Network, ChordCrf Crf);
