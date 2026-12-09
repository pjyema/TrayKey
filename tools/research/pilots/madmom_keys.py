# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
madmom's 2018 genre-agnostic key CNN (Korzeniowski & Widmer), one pass per track, probabilities in canonical order.

    menv/Scripts/python.exe madmom_keys.py <manifest> <out-dir> [workers]
"""
from __future__ import annotations

import os
import sys
import time
from multiprocessing import Pool
from pathlib import Path

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from common import key_index, read_manifest  # noqa: E402

_proc = None
_map = None


def _init():
    global _proc, _map
    from madmom.features.key import CNNKeyRecognitionProcessor, key_prediction_to_label
    _proc = CNNKeyRecognitionProcessor()
    # madmom's own class order, read from its label function rather than assumed
    labels = [key_prediction_to_label(np.eye(24)[i]) for i in range(24)]
    _map = np.array([key_index(l) for l in labels])
    assert sorted(_map.tolist()) == list(range(24)), labels


def work(item):
    path, key, out = item
    if os.path.exists(out):
        return out, "cached"
    try:
        import librosa
        t0 = time.time()
        # madmom's model expects 44.1 kHz mono; decode once with librosa so every tool reads the same samples
        y, _ = librosa.load(path, sr=44100, mono=True, res_type="soxr_hq")
        from madmom.audio.signal import Signal
        sig = Signal(y.astype(np.float32), sample_rate=44100, num_channels=1)
        raw = np.asarray(_proc(sig)).reshape(-1)
        p = np.zeros(24)
        p[_map] = raw
        np.savez_compressed(out, key=key, p_madmom=p, elapsed=time.time() - t0)
        return out, f"ok {time.time() - t0:.1f}s"
    except Exception as exc:
        return out, "error " + repr(exc)


def main():
    manifest, cache = sys.argv[1], Path(sys.argv[2])
    workers = int(sys.argv[3]) if len(sys.argv) > 3 else 4
    cache.mkdir(parents=True, exist_ok=True)
    items = [(p, k, str(cache / f"{Path(p).stem}.npz")) for p, k in read_manifest(manifest)]
    print(f"{len(items)} tracks, {workers} workers", flush=True)
    t0 = time.time()
    with Pool(workers, initializer=_init) as pool:
        for i, (out, status) in enumerate(pool.imap_unordered(work, items), 1):
            if not status.startswith(("ok", "cached")) or i % 100 == 0:
                print(f"[{i}/{len(items)} {time.time() - t0:.0f}s] {Path(out).stem}: {status}", flush=True)
    print(f"done in {time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    main()
