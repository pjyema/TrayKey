# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
madmom's key CNN on non-overlapping 15 s windows (ending at 15, 30, 45 ... s): the live window length, as a proxy for
window-level fusion. S-KEY's windows ending at the same seconds are already in the main pilot cache.

    menv/Scripts/python.exe madmom_windows.py <manifest> <out-dir> [workers]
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
SR = 44100


def _init():
    global _proc, _map
    from madmom.features.key import CNNKeyRecognitionProcessor, key_prediction_to_label
    _proc = CNNKeyRecognitionProcessor()
    _map = np.array([key_index(key_prediction_to_label(np.eye(24)[i])) for i in range(24)])


def work(item):
    path, key, out = item
    if os.path.exists(out):
        return out, "cached"
    try:
        import librosa
        from madmom.audio.signal import Signal
        y, _ = librosa.load(path, sr=SR, mono=True, res_type="soxr_hq")
        ends, probs = [], []
        end = 15.0
        while end * SR <= len(y) + 1:
            seg = y[int((end - 15.0) * SR):int(end * SR)].astype(np.float32)
            if np.max(np.abs(seg)) > 1e-4:
                raw = np.asarray(_proc(Signal(seg, sample_rate=SR, num_channels=1))).reshape(-1)
                p = np.zeros(24)
                p[_map] = raw
                ends.append(end)
                probs.append(p)
            end += 15.0
        np.savez_compressed(out, key=key, window_ends=np.array(ends), p_madmom_windows=np.array(probs))
        return out, f"ok {len(ends)} windows"
    except Exception as exc:
        return out, "error " + repr(exc)


def main():
    manifest, cache = sys.argv[1], Path(sys.argv[2])
    workers = int(sys.argv[3]) if len(sys.argv) > 3 else 16
    cache.mkdir(parents=True, exist_ok=True)
    items = [(p, k, str(cache / f"{Path(p).stem}.npz")) for p, k in read_manifest(manifest)]
    t0 = time.time()
    with Pool(workers, initializer=_init) as pool:
        for i, (out, status) in enumerate(pool.imap_unordered(work, items), 1):
            if not status.startswith(("ok", "cached")) or i % 100 == 0:
                print(f"[{i}/{len(items)} {time.time() - t0:.0f}s] {Path(out).stem}: {status}", flush=True)
    print(f"done in {time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    main()
