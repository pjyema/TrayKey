# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
KeyNet (a1ex90/MusicalKeyCNN @ 61d8fc1, MIT) one pass per track, probabilities in canonical order.
Preprocessing copied from its predict_keys.py: librosa CQT at 44.1 kHz, hop 8820, 105 bins, 24 per octave from 65 Hz,
log1p, the last two frames dropped.

    xenv/Scripts/python.exe keynet_keys.py <manifest> <out-dir> [workers]

KEYNET_DIR holds model.py and keynet.pt from a1ex90/MusicalKeyCNN at 61d8fc1 (keynet.pt is 1,874,533 bytes, SHA-256
fc92072f1b9b19552ce3b74a9c8ce0cecb97633a12ae524ac0d93c05800e354e); by default a "keynet" folder beside this script.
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

KEYNET = Path(os.environ.get("KEYNET_DIR", Path(__file__).resolve().parent / "keynet"))
# KeyNet's classes follow the Camelot wheel: 0-11 are 1A..12A (minor), 12-23 are 1B..12B (major)
CAMELOT_MINOR = ["G# minor", "D# minor", "Bb minor", "F minor", "C minor", "G minor", "D minor", "A minor", "E minor",
                 "B minor", "F# minor", "C# minor"]
CAMELOT_MAJOR = ["B major", "F# major", "C# major", "G# major", "D# major", "Bb major", "F major", "C major", "G major",
                 "D major", "A major", "E major"]
_model = None
_map = np.array([key_index(k) for k in CAMELOT_MINOR + CAMELOT_MAJOR])


def _init():
    global _model
    import torch
    torch.set_num_threads(1)
    sys.path.insert(0, str(KEYNET))
    from model import KeyNet
    _model = KeyNet(num_classes=24, in_channels=1, Nf=20)
    _model.load_state_dict(torch.load(KEYNET / "keynet.pt", map_location="cpu"))
    _model.eval()


def work(item):
    path, key, out = item
    if os.path.exists(out):
        return out, "cached"
    try:
        import librosa
        import torch
        y, _ = librosa.load(path, sr=44100, mono=True, res_type="soxr_hq")
        cqt = np.abs(librosa.cqt(y, sr=44100, hop_length=8820, n_bins=105, bins_per_octave=24, fmin=65))
        spec = np.log1p(cqt)[:, 0:-2]
        with torch.no_grad():
            logits = _model(torch.tensor(spec, dtype=torch.float32)[None, None])[0].numpy()
        e = np.exp(logits - logits.max())
        p = np.zeros(24)
        p[_map] = e / e.sum()
        np.savez_compressed(out, key=key, p_keynet=p)
        return out, "ok"
    except Exception as exc:
        return out, "error " + repr(exc)


def main():
    manifest, cache = sys.argv[1], Path(sys.argv[2])
    workers = int(sys.argv[3]) if len(sys.argv) > 3 else 4
    cache.mkdir(parents=True, exist_ok=True)
    assert sorted(_map.tolist()) == list(range(24))
    items = [(p, k, str(cache / f"{Path(p).stem}.npz")) for p, k in read_manifest(manifest)]
    t0 = time.time()
    with Pool(workers, initializer=_init) as pool:
        for i, (out, status) in enumerate(pool.imap_unordered(work, items), 1):
            if not status.startswith(("ok", "cached")) or i % 200 == 0:
                print(f"[{i}/{len(items)} {time.time() - t0:.0f}s] {Path(out).stem}: {status}", flush=True)
    print(f"done in {time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    main()
