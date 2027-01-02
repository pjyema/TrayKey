// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>
/// TrayKey's chord model as it was read from disk: the network, audio to scores, as the bytes of its ONNX file, and the CRF that
/// <see cref="ChordOffline.Decode"/> reads. Bytes and not paths, so what a detector opens is exactly what was checked against its pin, and the
/// project that runs the model needs nothing from the one that finds it.
/// </summary>
/// <param name="Network">The bytes of <c>traykey-chords.onnx</c>.</param>
/// <param name="Crf">The CRF's potentials, from <c>traykey-chords-crf.json</c>.</param>
public sealed record ChordModelData(byte[] Network, ChordCrf Crf);
