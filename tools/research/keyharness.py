# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""The research harness's shared code: reading --export-features files, key names, MIREX, the paired bootstrap.

Development only (docs/research/key.md). The file format is written by the C# CLI:

    traykey --eval <manifest> --export-features <file.jsonl>

one JSON object per key analysis, in manifest order:

    {"track": "1004923.LOFI", "truth": "C minor", "at": 18.0, "window": 15.0,
     "scores": {"skey": [24 probabilities]}, "chroma": [12], "bass": [12], "tuning": -9.56}

Scores are in canonical key order (C major .. B major, then C minor .. B minor); chroma and bass start at C. With
--one-shot there is one line per track, its window the whole track.
"""
from __future__ import annotations

import json
from collections import OrderedDict
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np

PCS = {"C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4, "F": 5, "F#": 6, "Gb": 6, "G": 7,
       "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11, "Cb": 11}
NAMES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "Bb", "B"]
EPS = 1e-9

# The C# PairedBootstrap's defaults, so the harness and --compare agree on what an interval is.
RESAMPLES = 10_000
SEED = 20260928


def key_index(label: str | None) -> int | None:
    """'A minor', 'Bb major', 'Am' -> canonical 0-23 (majors from C, then minors from C); None if not a key."""
    if label is None:
        return None
    s = label.strip()
    parts = s.split()
    if len(parts) >= 2 and parts[0] in PCS and parts[1].lower() in ("major", "minor", "maj", "min"):
        return PCS[parts[0]] + (12 if parts[1].lower().startswith("min") else 0)
    if s.endswith("m") and s[:-1] in PCS:
        return PCS[s[:-1]] + 12
    if s in PCS:
        return PCS[s]
    return None


def key_name(i: int) -> str:
    return f"{NAMES[i % 12]} {'minor' if i >= 12 else 'major'}"


def relative(i: int) -> int:
    return (i % 12 + 9) % 12 + 12 if i < 12 else (i % 12 + 3) % 12


def relation(truth: int, estimate: int) -> str:
    """The error class, as the C# KeyComparison.Classify names it."""
    if truth == estimate:
        return "same"
    truth_minor, estimate_minor = truth >= 12, estimate >= 12
    interval = (estimate % 12 - truth % 12) % 12
    if truth_minor == estimate_minor:
        return {7: "fifth above", 5: "fifth below"}.get(interval, "other")
    if relative(truth) == estimate:
        return "relative"
    if interval == 0:
        return "parallel"
    return "other"


def mirex(truth: int, estimate: int, fifth_below: bool = False) -> float:
    """MIREX's weighted score. mir_eval's default counts only a fifth above; the S-KEY paper counts both."""
    r = relation(truth, estimate)
    if r == "fifth below" and fifth_below:
        return 0.5
    return {"same": 1.0, "fifth above": 0.5, "relative": 0.3, "parallel": 0.2}.get(r, 0.0)


@dataclass
class Window:
    at: float
    seconds: float
    scores: dict[str, np.ndarray]
    chroma: np.ndarray | None
    bass: np.ndarray | None
    tuning: float | None


@dataclass
class Track:
    name: str
    truth: int | None
    windows: list[Window] = field(default_factory=list)

    def models(self) -> list[str]:
        return sorted({m for w in self.windows for m in w.scores})

    def matrix(self, model: str) -> np.ndarray:
        """The model's scores, one row per window."""
        return np.array([w.scores[model] for w in self.windows if model in w.scores], dtype=np.float64)


def load(path: str | Path) -> list[Track]:
    """The file's tracks in the order they appear (the manifest's), each with its windows in time order."""
    tracks: OrderedDict[str, Track] = OrderedDict()
    with open(path, encoding="utf-8") as lines:
        for line in lines:
            if not line.strip():
                continue
            d = json.loads(line)
            track = tracks.get(d["track"])
            if track is None:
                track = tracks[d["track"]] = Track(d["track"], key_index(d.get("truth")))
            track.windows.append(Window(
                at=d["at"],
                seconds=d["window"],
                scores={m: np.asarray(v, dtype=np.float64) for m, v in d["scores"].items()},
                chroma=None if d.get("chroma") is None else np.asarray(d["chroma"], dtype=np.float64),
                bass=None if d.get("bass") is None else np.asarray(d["bass"], dtype=np.float64),
                tuning=d.get("tuning")))
    return list(tracks.values())


def merge(files: list[str | Path]) -> list[Track]:
    """
    Several exports of the same run as one: a second model's scores (a --with export, or keynet_windows.py's) join the
    first file's windows with the same track, time and length. Windows only the later files have are left out.
    """
    tracks = load(files[0])
    by_window = {(t.name, round(w.at, 3), round(w.seconds, 3)): w for t in tracks for w in t.windows}
    for extra in files[1:]:
        for t in load(extra):
            for w in t.windows:
                target = by_window.get((t.name, round(w.at, 3), round(w.seconds, 3)))
                if target is not None:
                    target.scores.update(w.scores)
    return tracks


def relabel(tracks: list[Track], manifest: str | Path) -> list[Track]:
    """
    The tracks a manifest labels, with its labels: e.g. GiantSteps Key's features scored against GiantSteps+.
    A track is matched by its name, the file name without its extension, as the C# report names it.
    """
    labels: dict[str, int] = {}
    for line in Path(manifest).read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        parts = [p.strip() for p in line.replace("\t", "|").replace(";", "|").split("|")]
        if len(parts) < 2:
            continue
        k = key_index(parts[1])
        if k is not None:
            labels[Path(parts[0]).stem] = k
    return [Track(t.name, labels[t.name], t.windows) for t in tracks if t.name in labels]


def fuse(probabilities: list[np.ndarray], weights: list[float] | None = None) -> np.ndarray:
    """Log-linear fusion: the softmax of the (weighted) sum of log-probabilities, row by row."""
    weights = weights or [1.0] * len(probabilities)
    logits = sum(w * np.log(p + EPS) for w, p in zip(weights, probabilities))
    logits = logits - logits.max(axis=-1, keepdims=True)
    e = np.exp(logits)
    return e / e.sum(axis=-1, keepdims=True)


def track_estimate(track: Track, models: list[str], weights: list[float] | None = None) -> int | None:
    """
    The live proxy: each window's models fused (or the one model alone), then summed over the track's windows, the
    way KeyTracker sums evidence. With --one-shot features there is one window, so it is the one-pass answer.
    """
    rows = [w for w in track.windows if all(m in w.scores for m in models)]
    if not rows:
        return None
    fused = fuse([np.array([w.scores[m] for w in rows]) for m in models], weights)
    return int(fused.sum(axis=0).argmax())


def paired_bootstrap(differences: np.ndarray, resamples: int = RESAMPLES, seed: int = SEED) -> tuple[float, float, float]:
    """Mean paired difference and its 95 % interval (percentiles 2.5 and 97.5, as the C# PairedBootstrap)."""
    d = np.asarray(differences, dtype=np.float64)
    rng = np.random.default_rng(seed)
    means = d[rng.integers(0, len(d), size=(resamples, len(d)))].mean(axis=1)
    return float(d.mean()), float(np.percentile(means, 2.5)), float(np.percentile(means, 97.5))


def summary(truths: list[int], estimates: list[int]) -> dict[str, float]:
    n = len(truths)
    return {
        "tracks": n,
        "exact": sum(t == e for t, e in zip(truths, estimates)) / n,
        "mirex": sum(mirex(t, e) for t, e in zip(truths, estimates)) / n,
        "mirex_both_fifths": sum(mirex(t, e, True) for t, e in zip(truths, estimates)) / n,
        "key_signature": sum((t == e) or (relative(t) == e) for t, e in zip(truths, estimates)) / n,
    }
