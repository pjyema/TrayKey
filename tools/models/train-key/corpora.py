# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""What the training scripts share: where the files are, the folds, the label's soft targets, the pseudo-labelled clips and the live windows.

Two folders, both outside the repository: TRAYKEY_FEATURES holds what features.py makes, TRAYKEY_RUNS the networks and their held-out answers.
For a corpus NAME, NAME.u8 and NAME.json are PitchNet's frames and the table of songs; fine-NAME.u8, .peak and .json are FineNet's.
"""
import json
import math
import os
import queue
import sys
import threading
import zlib
from pathlib import Path

import numpy as np
import torch

from frontend import BINS, HOP, N1, SR

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "research"))
from keyharness import key_index  # noqa: E402

FEATURES, RUNS = Path(os.environ["TRAYKEY_FEATURES"]), Path(os.environ["TRAYKEY_RUNS"])
LABELLED = ("fmaktrain", "beatport")
FOLDS = 5                           # fold 5 holds nothing out: the networks that ship
FINE_HOP, FINE_BINS = 512, 99
OWN_WINDOW, FINE_WINDOW = 72, 646   # 15 s of each network's frames
CORPUS_SHARE = {"fmaktrain": 0.75, "beatport": 0.25}


def table(name: str) -> list[dict]:
    return json.loads((FEATURES / f"{name}.json").read_text(encoding="utf-8"))["tracks"]


def frames(name: str, bins: int) -> np.memmap:
    return np.memmap(FEATURES / f"{name}.u8", np.uint8, "r").reshape(-1, bins)


def metadata() -> dict:
    """FMA's artist of each track, the ids in FMAKv2's two parts, and the artists nothing is trained on: those of its test part, whatever name
    they go by."""
    return json.loads((FEATURES / "fma-meta.json").read_text())


def labelled(corpus: str, prefix: str = "") -> list[dict]:
    """A labelled corpus's songs with their key, their fold (by artist where it is known) and whether they may be used at all."""
    meta = metadata()
    art, held_out = meta["artist"], set(meta["test_artists"])
    label = {t["name"]: key_index(t["label"]) for t in table(corpus)}
    songs = []
    for t in table(prefix + corpus):
        artist = art[str(int(t["name"]))] if corpus == "fmaktrain" else None
        fold = zlib.crc32((t["name"] if artist is None else f"a{artist}").encode()) % FOLDS
        songs.append(dict(t, corpus=corpus, key=label.get(t["name"]), fold=fold, usable=artist not in held_out and label.get(t["name"]) is not None))
    return songs


def soft_target(k, lam):
    """The key's own class, with lam spread over the fifths, the relative and the parallel by their MIREX weight."""
    y = torch.zeros(len(k), 24, device=k.device)
    r = torch.arange(len(k))
    y[r, k] = 1 - lam
    pc, mode = k % 12, k // 12
    relative = torch.where(mode == 0, (pc + 9) % 12 + 12, (pc + 3) % 12)
    for idx, w in (((pc + 7) % 12 + 12 * mode, .5), ((pc + 5) % 12 + 12 * mode, .5), (relative, .3), (pc + 12 * (1 - mode), .2)):
        y[r, idx] += lam * w / 1.5
    return y


def warm_cosine(steps, warm, final=1e-3):
    return lambda s: min(1, (s + 1) / warm) * .5 * (1 + math.cos(math.pi * min(1, s / steps))) + final


class Average:
    """The running average of a network's weights, which is what is kept."""

    def __init__(self, net, decay):
        self.decay, self.state = decay, {k: v.detach().clone() for k, v in net.state_dict().items()}

    @torch.no_grad()
    def update(self, net, step):
        m = min(self.decay, (step + 1) / (step + 20))
        for k, v in net.state_dict().items():
            if v.is_floating_point():
                self.state[k].lerp_(v, 1 - m)
            else:
                self.state[k].copy_(v)


class ClipStream:
    """Batches of pseudo-labelled clips read from disk by a thread: stored frames, frame peaks (FineNet's only) and the teacher's probabilities.

    Never a labelled song, a clip by an artist of FMAKv2's test part, or one by an artist of the held-out fold.
    """

    def __init__(self, name, bins, teacher, fold, size, length, seed, peaks=False):
        meta = metadata()
        art, labelled_ids = meta["artist"], set(meta["test"]) | set(meta["train"])
        test_artists = set(meta["test_artists"])
        answers = np.load(teacher)
        answers = dict(zip(answers["names"].tolist(), answers["probs"]))

        def usable(t):
            artist = art[str(int(t["name"]))]
            return (t["frames"] >= length and t["name"] in answers and int(t["name"]) not in labelled_ids and artist not in test_artists
                    and zlib.crc32(f"a{artist}".encode()) % FOLDS != fold)

        clips = [t for t in table(name) if usable(t)]
        self.count = len(clips)
        self.frames = frames(name, bins)
        self.peaks = np.memmap(FEATURES / f"{name}.peak", np.float32, "r") if peaks else None
        q = np.stack([answers[t["name"]] for t in clips])
        self.answers = (q / q.sum(1, keepdims=True)).astype(np.float32)
        self.offset, self.length = np.array([t["offset"] for t in clips]), np.array([t["frames"] for t in clips])
        self.size, self.window, self.rng, self.ready = size, length, np.random.default_rng(seed + 7), queue.Queue(8)
        threading.Thread(target=self._read, daemon=True).start()

    def _read(self):
        while True:
            i = self.rng.integers(0, self.count, self.size)
            start = self.offset[i] + (self.rng.random(self.size) * (self.length[i] - self.window + 1)).astype(np.int64)
            cut = lambda a: torch.from_numpy(np.stack([a[s:s + self.window] for s in start]))  # noqa: E731
            self.ready.put((cut(self.frames), None if self.peaks is None else cut(self.peaks), torch.from_numpy(self.answers[i])))

    def next(self, device="cuda"):
        return [None if x is None else x.to(device) for x in self.ready.get()]


def reading_times(seconds: float) -> np.ndarray:
    """When the app reads a song from its start: at 3 s, every 2.5 s until the key settles (18 s or so), then every 5 s; and at 6 s, when the
    tempo has heard enough to start."""
    at, t, evidence, last = [], 3.0, 0.0, None
    while t <= seconds:
        window = min(t, 15.0)
        elapsed = window if last is None else t - last
        evidence = evidence * (1 if last is None else math.exp(-elapsed / 15)) + min(elapsed, window) * window / 15
        at.append(t)
        after = t + (5.0 if evidence >= 8 else 2.5)
        last, t = t, 6.0 if t < 6 < after else after
    return np.array(at)


def own_span(end: float, window: float, count: int) -> tuple[int, int]:
    """The frames of PitchNet's that lie wholly inside the window that ends at a moment of a song."""
    last = min(math.floor((round(end * SR) - N1) / HOP) + 1, count)
    first = max(0, min(math.ceil(round((end - window) * SR) / HOP), last - 8))
    return first, max(last, first + 1)


def fine_span(end: float, window: float, count: int) -> tuple[int, int]:
    first = max(0, round((end - window) * SR / FINE_HOP))
    return first, min(count, first + round(window * SR / FINE_HOP) + 1)


__all__ = ["BINS", "SR", "key_index"]
