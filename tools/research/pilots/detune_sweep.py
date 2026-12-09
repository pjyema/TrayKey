# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
S-KEY one pass at small fixed detunings (-10, +10, +15 cents), cached beside the main pilot features.

    xenv/Scripts/python.exe detune_sweep.py <manifest> <out-dir> [workers]
"""
from __future__ import annotations

import os
import sys
import time
from multiprocessing import Pool
from pathlib import Path

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from common import SKey, load_audio, read_manifest  # noqa: E402
from extract import shift_cents  # noqa: E402

OFFSETS = (-10, 10, 15)
_skey = None


def _init():
    global _skey
    _skey = SKey()


def work(item):
    path, key, out = item
    if os.path.exists(out):
        return out, "cached"
    try:
        y = load_audio(path)
        res = {"key": key}
        for c in OFFSETS:
            res[f"p_detune{c:+d}"] = _skey.probs(shift_cents(y, c))
        np.savez_compressed(out, **res)
        return out, "ok"
    except Exception as exc:
        return out, "error " + repr(exc)


def main():
    manifest, cache = sys.argv[1], Path(sys.argv[2])
    workers = int(sys.argv[3]) if len(sys.argv) > 3 else 12
    cache.mkdir(parents=True, exist_ok=True)
    items = [(p, k, str(cache / f"{Path(p).stem}.npz")) for p, k in read_manifest(manifest)]
    t0 = time.time()
    with Pool(workers, initializer=_init) as pool:
        for i, (out, status) in enumerate(pool.imap_unordered(work, items), 1):
            if not status.startswith(("ok", "cached")) or i % 200 == 0:
                print(f"[{i}/{len(items)} {time.time() - t0:.0f}s] {Path(out).stem}: {status}", flush=True)
    print(f"done in {time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    main()
