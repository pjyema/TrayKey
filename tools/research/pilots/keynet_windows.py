# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""KeyNet (a1ex90/MusicalKeyCNN @ 61d8fc1, MIT) on the live windows of an --export-features file: the screen
that dropped it (docs/research/key.md).

    xenv/Scripts/python.exe keynet_windows.py <features.jsonl> <manifest> <out.jsonl> [workers]

KEYNET_DIR as for keynet_keys.py. The output merges with the export in screen.py and fit_fusion.py (FILE+MORE).

For each track of the export, the audio is read at 44.1 kHz and KeyNet runs on each window the C# replay analysed: the
last `window` seconds before `at`, offset by the track's leading silence (the replay's clock starts at the first sound).
The output has the export's track, at and window, and the scores under "keynet", so screen.py merges it window by window.
"""
from __future__ import annotations

import json
import os
import sys
import time
from multiprocessing import Pool
from pathlib import Path

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import key_index  # noqa: E402

KEYNET = Path(os.environ.get("KEYNET_DIR", Path(__file__).resolve().parent / "keynet"))
CAMELOT_MINOR = ["G# minor", "D# minor", "Bb minor", "F minor", "C minor", "G minor", "D minor", "A minor", "E minor",
                 "B minor", "F# minor", "C# minor"]
CAMELOT_MAJOR = ["B major", "F# major", "C# major", "G# major", "D# major", "Bb major", "F major", "C major", "G major",
                 "D major", "A major", "E major"]
MAP = np.array([key_index(k) for k in CAMELOT_MINOR + CAMELOT_MAJOR])
RATE = 44100
_model = None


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
    track, path, windows = item
    import librosa
    import torch
    try:
        y, _ = librosa.load(path, sr=RATE, mono=True, res_type="soxr_hq")
    except Exception as exc:  # an unreadable file is left out, as --eval leaves it out
        return track, [], repr(exc)
    audible = np.nonzero(np.abs(y) > 1e-4)[0]
    offset = audible[0] / RATE if len(audible) else 0.0
    lines = []
    for at, window in windows:
        end = int(round((offset + at) * RATE))
        start = max(0, end - int(round(window * RATE)))
        piece = y[start:min(end, len(y))]
        if len(piece) < RATE * 2:
            continue
        cqt = np.abs(librosa.cqt(piece, sr=RATE, hop_length=8820, n_bins=105, bins_per_octave=24, fmin=65))
        spec = np.log1p(cqt)[:, 0:-2]
        with torch.no_grad():
            logits = _model(torch.tensor(spec, dtype=torch.float32)[None, None])[0].numpy()
        e = np.exp(logits - logits.max())
        p = np.zeros(24)
        p[MAP] = e / e.sum()
        lines.append(json.dumps({"track": track, "at": at, "window": window, "scores": {"keynet": p.round(7).tolist()}}))
    return track, lines, "ok"


def main():
    features, manifest, out = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    workers = int(sys.argv[4]) if len(sys.argv) > 4 else 12
    assert sorted(MAP.tolist()) == list(range(24))
    paths = {}
    for line in manifest.read_text(encoding="utf-8").splitlines():
        parts = [p.strip() for p in line.split("|")]
        if len(parts) >= 2 and parts[0]:
            p = Path(parts[0])
            paths[p.stem] = str(p if p.is_absolute() else manifest.parent / p)
    windows: dict[str, list] = {}
    order = []
    for line in open(features, encoding="utf-8"):
        d = json.loads(line)
        if d["track"] not in windows:
            windows[d["track"]] = []
            order.append(d["track"])
        windows[d["track"]].append((d["at"], d["window"]))
    items = [(t, paths[t], windows[t]) for t in order if t in paths]
    t0 = time.time()
    results = {}
    with Pool(workers, initializer=_init) as pool:
        for i, (track, lines, status) in enumerate(pool.imap_unordered(work, items), 1):
            results[track] = lines
            if status != "ok" or i % 100 == 0:
                print(f"[{i}/{len(items)} {time.time() - t0:.0f}s] {track}: {status}", flush=True)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        for t in order:
            for line in results.get(t, []):
                f.write(line + "\n")
    print(f"done in {time.time() - t0:.0f}s: {sum(len(v) for v in results.values())} windows", flush=True)


if __name__ == "__main__":
    main()
