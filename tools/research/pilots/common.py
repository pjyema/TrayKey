# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Shared helpers for the key pilot experiments (docs/research/key.md). Development only, never shipped."""
from __future__ import annotations

import json
import os
from pathlib import Path

import numpy as np

# models/ at the repository root (this folder is three levels down), unless TRAYKEY_MODELS says otherwise
MODEL_DIR = Path(os.environ.get("TRAYKEY_MODELS", Path(__file__).resolve().parents[3] / "models"))
SR = 22050

PCS = {"C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4, "F": 5, "F#": 6, "Gb": 6, "G": 7,
       "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11, "Cb": 11}
NAMES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "Bb", "B"]


def key_index(label: str) -> int | None:
    """'A minor' / 'Bb Major' / 'Am' -> canonical 0-23 (majors C.., then minors C..)."""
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


def relation(t: int, p: int) -> str:
    if t == p:
        return "same"
    tm, pm = t >= 12, p >= 12
    iv = (p % 12 - t % 12) % 12
    if tm == pm:
        return {7: "fifth above", 5: "fifth below"}.get(iv, "other")
    if relative(t) == p:
        return "relative"
    if iv == 0:
        return "parallel"
    return "other"


def mirex(t: int, p: int, symmetric: bool = False) -> float:
    r = relation(t, p)
    if r == "fifth below" and symmetric:
        return 0.5
    return {"same": 1.0, "fifth above": 0.5, "relative": 0.3, "parallel": 0.2}.get(r, 0.0)


def read_manifest(path: str | Path) -> list[tuple[str, int]]:
    base = Path(path).parent
    out = []
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        parts = [p.strip() for p in line.replace("\t", "|").split("|")]
        if len(parts) < 2 or parts[1] in ("", "-"):
            continue
        k = key_index(parts[1])
        if k is None:
            continue
        p = Path(parts[0])
        if not p.is_absolute():
            p = base / p
        out.append((str(p), k))
    return out


class SKey:
    """The community export, one pass, probabilities mapped to canonical order."""

    def __init__(self) -> None:
        import onnxruntime as ort
        so = ort.SessionOptions()
        so.intra_op_num_threads = 1
        so.inter_op_num_threads = 1
        so.graph_optimization_level = ort.GraphOptimizationLevel.ORT_ENABLE_ALL
        self.sess = ort.InferenceSession(str(MODEL_DIR / "skey.onnx"), so, providers=["CPUExecutionProvider"])
        self.inp = self.sess.get_inputs()[0].name
        labels = json.loads((MODEL_DIR / "skey-keys.json").read_text(encoding="utf-8"))
        self.map = np.array([key_index(l) for l in labels])

    def probs(self, y: np.ndarray) -> np.ndarray:
        raw = self.sess.run(None, {self.inp: y.astype(np.float32)[None, :]})[0][0]
        out = np.zeros(24, dtype=np.float64)
        out[self.map] = raw
        return out


def load_audio(path: str) -> np.ndarray:
    import librosa
    y, _ = librosa.load(path, sr=SR, mono=True, res_type="soxr_hq")
    return y


def summarize(truths, preds, label=""):
    n = len(truths)
    exact = sum(t == p for t, p in zip(truths, preds)) / n
    m = sum(mirex(t, p) for t, p in zip(truths, preds)) / n
    ms = sum(mirex(t, p, True) for t, p in zip(truths, preds)) / n
    cam = sum((t == p) or (relative(t) == p) for t, p in zip(truths, preds)) / n
    return f"{label:38s} n={n:4d} exact={exact:.3f} MIREX={m:.3f} (sym {ms:.3f}) camelot#={cam:.3f}"


def bootstrap_delta(a: np.ndarray, b: np.ndarray, iters: int = 5000, seed: int = 0):
    """Paired bootstrap of mean(b - a): returns (delta, lo95, hi95)."""
    rng = np.random.default_rng(seed)
    d = np.asarray(b, float) - np.asarray(a, float)
    idx = rng.integers(0, len(d), size=(iters, len(d)))
    means = d[idx].mean(axis=1)
    return d.mean(), np.percentile(means, 2.5), np.percentile(means, 97.5)
