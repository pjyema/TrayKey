// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>
/// madmom's chord model as it was read from disk: the front end that turns audio at 22,050 Hz into spectrogram frames and the network that turns 23
/// of
/// them into a score for each of the 25 chords, both as the bytes of their ONNX files, and the CRF that <see cref="ChordOffline.Decode"/> reads.
/// Bytes and not
/// paths, so what a detector opens is exactly what was checked against its pin, and the project that runs the model needs nothing from the one that
/// finds it.
/// </summary>
/// <param name="FrontEnd">The bytes of <c>madmom-chords-frontend.onnx</c>.</param>
/// <param name="Network">The bytes of <c>madmom-chords.onnx</c>.</param>
/// <param name="Crf">The CRF's start and transition potentials, from <c>madmom-chords-crf.json</c>.</param>
public sealed record ChordModelData(byte[] FrontEnd, byte[] Network, ChordCrf Crf);
