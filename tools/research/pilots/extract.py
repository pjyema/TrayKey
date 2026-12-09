# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Per-track features for the key-fusion pilots, cached one .npz per track so a run can resume.

For every labelled track: S-KEY one pass on the raw audio, on tuning-corrected audio, on deliberately detuned
audio (+25, +50, -25 cents), on the harmonic part of an HPSS split (two margins); S-KEY on 15 s windows every
5 s (the live window, for tracker experiments); the tuning estimate; full-band and bass chroma.

    xenv/Scripts/python.exe extract.py <manifest> <cache-dir> [workers]
"""
from __future__ import annotations

import os
import sys
import time
import traceback
from multiprocessing import Pool
from pathlib import Path

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from common import SR, SKey, load_audio, read_manifest  # noqa: E402

_skey = None


def _init():
    global _skey
    os.environ.setdefault("OMP_NUM_THREADS", "1")
    _skey = SKey()


def shift_cents(y: np.ndarray, cents: float) -> np.ndarray:
    """Raise the pitch by `cents` (negative lowers it) by resampling: duration changes, which a key model ignores."""
    import librosa
    if abs(cents) < 0.5:
        return y
    r = 2.0 ** (-cents / 1200.0)
    return librosa.resample(y, orig_sr=SR, target_sr=int(round(SR * r)), res_type="soxr_hq")


def work(item):
    path, key, out = item
    if os.path.exists(out):
        return out, "cached"
    try:
        import librosa
        t0 = time.time()
        y = load_audio(path)
        if len(y) < SR * 3 or np.max(np.abs(y)) < 1e-4:
            return out, "too short or silent"
        res = {"key": key}
        res["p_base"] = _skey.probs(y)

        tuning = float(librosa.estimate_tuning(y=y, sr=SR, bins_per_octave=12, resolution=0.01))  # semitones, [-0.5, 0.5)
        res["tuning"] = tuning
        res["p_tuned"] = _skey.probs(shift_cents(y, -100.0 * tuning))  # a track 30 cents sharp is lowered by 30
        for c in (25, 50, -25):
            res[f"p_detune{c:+d}"] = _skey.probs(shift_cents(y, c))

        stft = librosa.stft(y, n_fft=4096, hop_length=1024)
        for margin in (1.0, 3.0):
            h, _ = librosa.decompose.hpss(stft, margin=margin)
            yh = librosa.istft(h, hop_length=1024, length=len(y))
            res[f"p_harm{margin:g}"] = _skey.probs(yh)
            if margin == 1.0:
                yh1 = yh

        # the live window: 15 s every 5 s once full, earlier windows shorter (first reading at 3 s)
        wins, ends = [], []
        for end_s in [3.0, 5.0, 7.5, 10.0, 12.5] + list(np.arange(15.0, len(y) / SR + 1e-6, 5.0)):
            e = int(end_s * SR)
            if e > len(y):
                break
            s = max(0, e - 15 * SR)
            wins.append(_skey.probs(y[s:e]))
            ends.append(end_s)
        res["p_windows"] = np.array(wins)
        res["window_ends"] = np.array(ends)

        # chroma: full band (C1..C8) and bass (C1..C3), on the audio and on the harmonic part
        for tag, sig in (("", y), ("_h", yh1)):
            full = librosa.feature.chroma_cqt(y=sig, sr=SR, tuning=tuning, fmin=librosa.note_to_hz("C1"), n_octaves=7,
                                              hop_length=2048, norm=None)
            bass = librosa.feature.chroma_cqt(y=sig, sr=SR, tuning=tuning, fmin=librosa.note_to_hz("C1"), n_octaves=2,
                                              hop_length=2048, norm=None)
            res["chroma" + tag] = full.mean(axis=1)
            res["bass" + tag] = bass.mean(axis=1)
            # per-frame lowest-note histogram: which pitch class dominates the bass frame by frame
            dom = np.argmax(bass, axis=0)
            w = bass.max(axis=0)
            res["basshist" + tag] = np.bincount(dom, weights=w, minlength=12)
        res["seconds"] = len(y) / SR
        res["elapsed"] = time.time() - t0
        np.savez_compressed(out, **res)
        return out, f"ok {res['elapsed']:.1f}s"
    except Exception as exc:  # keep the batch going; report the failure
        return out, "error " + repr(exc) + " " + traceback.format_exc().splitlines()[-1]


def main():
    manifest, cache = sys.argv[1], Path(sys.argv[2])
    workers = int(sys.argv[3]) if len(sys.argv) > 3 else 12
    cache.mkdir(parents=True, exist_ok=True)
    items = []
    for path, key in read_manifest(manifest):
        name = Path(path).stem
        items.append((path, key, str(cache / f"{name}.npz")))
    print(f"{len(items)} tracks, {workers} workers", flush=True)
    done = 0
    t0 = time.time()
    with Pool(workers, initializer=_init) as pool:
        for out, status in pool.imap_unordered(work, items, chunksize=1):
            done += 1
            if not status.startswith(("ok", "cached")) or done % 50 == 0:
                print(f"[{done}/{len(items)} {time.time() - t0:.0f}s] {Path(out).stem}: {status}", flush=True)
    print(f"done in {time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    main()
