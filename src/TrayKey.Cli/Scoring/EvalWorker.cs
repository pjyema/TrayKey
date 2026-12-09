// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Scoring;

/// <summary>One worker's detectors for an evaluation. Detectors keep scratch buffers between calls and are not thread-safe, so each
/// parallel worker (<c>--jobs</c>) owns a set. The tempo detector is <c>null</c> to score the key only, the oracle (a chroma cross-check)
/// <c>null</c> when it would agree with itself.</summary>
internal sealed record EvalWorker(
    IKeyDetector Key, ITempoDetector? Tempo, IKeyDetector? Oracle, IReadOnlyList<IKeyDetector>? Companions = null);
