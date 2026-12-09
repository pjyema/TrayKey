#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Checks madmom-key.onnx against madmom itself on real tracks: the parity check the export was adopted on.

madmom's CNNKeyRecognitionProcessor reads each file at 44.1 kHz (its own loader, through ffmpeg); the graph gets the
same file at 22,050 Hz (librosa, soxr), which is where the app's pipeline hands it audio. Required: the same key on
at least 98 % of the tracks, and no probability more than 0.02 apart. It also times one 15 s window on one thread,
the cost the tray would pay per analysis.

    menv\\Scripts\\python.exe tools/models/verify-madmom-export.py --export models ^
        --manifest %USERPROFILE%\\datasets\\giantsteps-key\\manifest.txt --manifest %USERPROFILE%\\datasets\\gtzan\\manifest.txt --limit 50
"""
from __future__ import annotations

import argparse
import sys
import time
from pathlib import Path

import numpy as np
import onnxruntime as ort

RATE = 22050
REQUIRED_AGREEMENT = 0.98
MAX_PROBABILITY_DIFFERENCE = 0.02


def tracks(manifest: Path, limit: int) -> list[Path]:
    """The first `limit` tracks with a key label, spread over the manifest (every n-th), so genres mix."""
    base = manifest.parent
    paths = []
    for line in manifest.read_text(encoding="utf-8").splitlines():
        parts = [p.strip() for p in line.split("|")]
        if len(parts) >= 2 and parts[1] not in ("", "-"):
            path = Path(parts[0])
            paths.append(path if path.is_absolute() else base / path)
    step = max(1, len(paths) // limit)
    return paths[::step][:limit]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--export", required=True, type=Path, help="the folder with madmom-key.onnx")
    parser.add_argument("--manifest", required=True, type=Path, action="append", help="a corpus manifest; repeatable")
    parser.add_argument("--limit", type=int, default=50, help="tracks per manifest")
    args = parser.parse_args()

    import librosa
    from madmom.features.key import CNNKeyRecognitionProcessor

    options = ort.SessionOptions()
    options.intra_op_num_threads = 1
    options.inter_op_num_threads = 1
    graph = ort.InferenceSession(str(args.export / "madmom-key.onnx"), options, providers=["CPUExecutionProvider"])
    madmom = CNNKeyRecognitionProcessor()

    same, worst, count = 0, 0.0, 0
    for manifest in args.manifest:
        for path in tracks(manifest, args.limit):
            theirs = np.asarray(madmom(str(path)), dtype=np.float64).ravel()
            audio, _ = librosa.load(str(path), sr=RATE, mono=True, res_type="soxr_hq")
            ours = graph.run(None, {"audio": audio.astype(np.float32)[None, :]})[0][0]
            difference = float(np.abs(ours - theirs).max())
            agree = int(ours.argmax()) == int(theirs.argmax())
            same += agree
            worst = max(worst, difference)
            count += 1
            if not agree or difference > MAX_PROBABILITY_DIFFERENCE:
                print(f"  {path.name}: madmom {theirs.argmax()} ({theirs.max():.3f}), graph {ours.argmax()} "
                      f"({ours.max():.3f}), largest difference {difference:.4f}")

    window = np.random.default_rng(0).standard_normal(RATE * 15).astype(np.float32) * 0.1
    graph.run(None, {"audio": window[None, :]})
    started = time.perf_counter()
    for _ in range(20):
        graph.run(None, {"audio": window[None, :]})
    milliseconds = (time.perf_counter() - started) / 20 * 1000

    agreement = same / count
    print(f"{count} tracks: the same key on {same} ({agreement:.1%}); largest probability difference {worst:.4f}")
    print(f"one 15 s window on one thread: {milliseconds:.1f} ms")
    if agreement < REQUIRED_AGREEMENT or worst > MAX_PROBABILITY_DIFFERENCE:
        print(f"FAIL: needs {REQUIRED_AGREEMENT:.0%} agreement and differences under {MAX_PROBABILITY_DIFFERENCE}")
        return 1
    print("OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
