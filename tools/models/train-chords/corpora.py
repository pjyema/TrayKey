# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""What the scripts share: the sets with their labels at each frame, the splits, the batches and the score.

Three folders, all outside the repository: TRAYKEY_DATASETS holds the corpora, TRAYKEY_FEATURES what the scripts make of them, TRAYKEY_RUNS the
networks. For a set NAME, NAME.u8 and NAME.json are the spectrogram's frames and the table of pieces (features.py); labels-NAME.npz a chord and a key
for each frame (labels.py); notes-NAME.npy the score beside the sound, as a piano roll (notes.py); soft-NAME-chord.npy and -key.npy a teacher's
answers (teacher.py). A table gives each piece its place in those, its "work" where others of the set must stay on its side of the split, and its
"tuning", how far above its score it sounds, in semitones (notes.py).

A chord is 0 to 11 for major on A .. G#, 12 to 23 for minor, NONE, ROOT + 0 to 11 where only the root is sure, or X: not taught and not scored. A
key is 0 to 23 the same way, or X.
"""
import json
import os
import queue
import threading
import zlib
from pathlib import Path

import numpy as np
import torch

from frontend import BINS

DATASETS, FEATURES, RUNS = (Path(os.environ[f"TRAYKEY_{n}"]) for n in ("DATASETS", "FEATURES", "RUNS"))
NOTES = 96                                          # a piano roll's semitones, from A0
MOST_OFF = .45                                      # semitones: a recording further from its score is nearer the next one's
NONE, ROOT, X = 24, 100, 255
RUBATO_HELD = ("Mondnacht_VPno", "Picts_Pno", "AveVerum_ChoOrch", "MilitaryMarch_Pno4", "Spring_StrQ")     # a third of its works


def held_out(kind, piece):
    """Whether a piece is kept for validation, with all of its work, so that no other recording of it is heard in training."""
    if piece.get("side") == "taught":
        return False
    if kind == "rubato":
        return piece["work"] in RUBATO_HELD
    if kind == "guitar":                            # single chords: nothing in them to hold a piece of
        return False
    return zlib.crc32(piece.get("work", piece["name"]).encode()) % (5 if kind == "musicnet" else 10) == 0


def load(kind, notes=False):
    """A set: its frames (or its piano rolls), its table, and labels for all its frames."""
    table = json.loads((FEATURES / f"{kind}.json").read_text(encoding="utf-8"))["tracks"]
    made, rolls = FEATURES / f"notes-{kind}.npy", None
    frames = np.load(made, mmap_mode="r") if notes else np.memmap(FEATURES / f"{kind}.u8", np.uint8, "r").reshape(-1, BINS)
    if made.exists() and not notes:
        rolls = np.load(made, mmap_mode="r")
    labels = FEATURES / f"labels-{kind}.npz"
    chord, key = (np.load(labels)[h] if labels.exists() else np.full(len(frames), X, np.uint8) for h in ("chord", "key"))
    soft = {h: np.load(p, mmap_mode="r") if (p := FEATURES / f"soft-{kind}-{h}.npy").exists() else None for h in ("chord", "key")}
    assert all(len(a) == len(frames) for a in (chord, key, *(s for s in (rolls, *soft.values()) if s is not None))), kind
    if notes:                                       # a piece without a score would teach that an empty one has its chords
        table = [t for t in table if not frames[t["offset"], 0] & 128]
    for t in table:
        t["taught"] = not held_out(kind, t)
        t["held"] = not t["taught"] and abs(t.get("tuning", 0)) <= MOST_OFF
    return dict(kind=kind, table=table, frames=frames, chord=chord, key=key, rolls=rolls, soft=soft)


class Batches:
    """Random windows, read by a thread. shares: set -> its part of a batch; every: the pieces held out for validation too."""

    def __init__(self, sets, shares, size, length, seed, every=False):
        self.sets, self.size, self.length = sets, size, length
        self.rng, self.ready, self.pick = np.random.default_rng(seed), queue.Queue(6), []
        self.p = np.array([shares[s["kind"]] for s in sets], float)
        self.p /= self.p.sum()
        for s in sets:
            t = [t for t in s["table"] if (every or t["taught"]) and t["frames"] >= length]
            frames, tuning = np.array([x["frames"] for x in t]), np.array([x.get("tuning", 0) for x in t], np.float32)
            self.pick.append((np.array([x["offset"] for x in t]), frames, np.cumsum(frames / frames.sum()), tuning))
        threading.Thread(target=self._read, daemon=True).start()

    def _read(self):
        while True:
            try:
                self.ready.put(self._batch())
            except Exception as e:                  # the trainer must stop too, not wait for ever
                self.ready.put(e)
                return

    def _batch(self):
        def cut(a, width, blank):
            return a[at:at + self.length] if a is not None else np.full((self.length, width), blank, np.uint8)

        rows = []
        for i in np.sort(self.rng.choice(len(self.sets), self.size, p=self.p)):
            s, (offset, frames, share, tuning) = self.sets[i], self.pick[i]
            j = min(int(np.searchsorted(share, self.rng.random())), len(offset) - 1)
            at = offset[j] + int(self.rng.integers(0, frames[j] - self.length + 1))
            rows.append((cut(s["frames"], 0, 0), cut(s["chord"], 0, 0), cut(s["key"], 0, 0), cut(s["rolls"], NOTES, 128),
                         cut(s["soft"]["chord"], 25, 0), cut(s["soft"]["key"], 24, 0), tuning[j]))
        return [torch.from_numpy(np.stack(column)) for column in zip(*rows)]

    def next(self):
        batch = self.ready.get()
        if isinstance(batch, Exception):
            raise batch
        return [v.cuda(non_blocking=True) for v in batch]


def trained(run):
    """-> the network train.py made, ready to answer, and whether it reads notes"""
    from network import Harmony

    saved = torch.load(RUNS / f"{run}.pt", map_location="cpu", weights_only=True)
    notes = saved["args"]["notes"]
    net = Harmony("notes" if notes else "audio", **json.loads(saved["args"]["net"]))
    net.load_state_dict(saved["net"])
    return net.eval(), notes


def whole(net, frames, prepare, heads=("chord",), window=300, hop=200):
    """A whole piece through the network in windows that overlap, each frame from the window in whose middle it lies: {head: [frames, classes]}."""
    n, edge = len(frames), (window - hop) // 2
    if n < window:                                  # a short piece has its own window: silence in it would change how loud the rest seems
        window = n + n % 2
        frames = np.concatenate([frames, np.zeros((n % 2, frames.shape[1]), frames.dtype)])
    starts = [0] if n <= window else [*range(0, n - window, hop), n - window]
    parts = {h: [] for h in heads}
    for i in range(0, len(starts), 24):
        x = torch.from_numpy(np.stack([frames[a:a + window] for a in starts[i:i + 24]])).cuda()
        with torch.inference_mode(), torch.autocast("cuda", torch.bfloat16):
            y = net(prepare(x))
        for h in heads:
            parts[h].append(torch.log_softmax(y[h].float(), 1).cpu().numpy())
    out = {}
    for h in heads:
        y = np.concatenate(parts[h])
        out[h] = np.zeros((n, y.shape[1]), np.float32)
        for k, start in enumerate(starts):
            first = 0 if k == 0 else edge
            out[h][start + first:start + window] = y[k, :, first:n - start].T      # the next window writes over its last frames
    return out


def viterbi(logp, cost):
    """The likeliest path with one cost for any change."""
    n, classes = logp.shape
    back, best = np.zeros((n, classes), np.uint8), logp[0].copy()
    for t in range(1, n):
        top = int(best.argmax())
        move = best[top] - cost > best
        back[t] = np.where(move, top, np.arange(classes))
        best = np.where(move, best[top] - cost, best) + logp[t]
    path = np.zeros(n, np.uint8)
    path[-1] = best.argmax()
    for t in range(n - 1, 0, -1):
        path[t - 1] = back[t, path[t]]
    return path


def score(path, truth):
    """(right, scored) frames by mir_eval's major-minor rule, and how many have the right root"""
    def root(a):
        return np.where(a == NONE, X, a % 12)

    known = truth <= NONE
    return int(((path == truth) & known).sum()), int(known.sum()), int(((root(path) == root(truth)) & known).sum())
