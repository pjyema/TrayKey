# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Fit and screen fusions of key models on --export-features files (docs/research/key.md). It screens; --eval decides.

    python tools/research/fit_fusion.py --train A.jsonl B.jsonl --test C.jsonl[=MANIFEST] D.jsonl ...

Variants, all fitted on the training files only (rule 5) and scored on the test files with the live proxy (each window
fused, then summed over the track, every window counted once, as screen.py does):

  (a) plain   the softmax of the summed log-probabilities: weights 1 on every model, nothing fitted
  (b) weights one weight per model
  (c) minor   (b) plus a bias on the twelve minor keys: how much of a corpus's minor share leaks in
  (d) pitch   (b) plus the window's own pitch evidence for each key: a Krumhansl template correlation of its chroma,
              and the chroma's and the bass chroma's share on the key's tonic

A fit is a conditional logit over the training windows, every window counted once. That is the proxy that follows the
live display (within 0.007 of --eval on five corpora); KeyTracker's own weights (the new seconds a window adds, times its
length over 15 s) put S-KEY's GTZAN proxy at 0.700 against a live 0.652, because the display's longest-shown key reflects
the first seconds more than the tracker's final evidence does. The weights are pulled towards (a) by an L2 penalty whose
strength is chosen by leave-one-corpus-out validation across the training files: fitted on one corpus, judged on the
other (one training file is split into two halves, every other track). The test files never touch the fit. A test file given as FILE=MANIFEST is relabelled by track name from the
manifest (GiantSteps+ over GiantSteps); FILE+MORE merges exports of the same run window by window.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from scipy.optimize import minimize

sys.path.insert(0, str(Path(__file__).resolve().parent))
from keyharness import EPS, Track, merge, mirex, paired_bootstrap, relabel  # noqa: E402

PENALTIES = [0.0, 0.01, 0.1, 1.0, 10.0]

# Krumhansl and Kessler's probe-tone profiles, C first.
MAJOR = np.array([6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88])
MINOR = np.array([6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17])
TEMPLATES = np.array([np.roll(MAJOR, k) for k in range(12)] + [np.roll(MINOR, k) for k in range(12)])
TEMPLATES = (TEMPLATES - TEMPLATES.mean(axis=1, keepdims=True)) / TEMPLATES.std(axis=1, keepdims=True)


@dataclass
class Corpus:
    name: str
    tracks: list[Track]
    features: list[np.ndarray]   # per track: [windows, parameters, 24]
    weights: list[np.ndarray]    # per track: [windows], each window's weight (1: every window counts once)
    truths: np.ndarray           # per track


def pitch_evidence(chroma: np.ndarray | None, bass: np.ndarray | None) -> np.ndarray:
    """[3, 24]: the template correlation, and the chroma's and the bass's share on each key's tonic."""
    out = np.zeros((3, 24))
    if chroma is None or not np.any(chroma):
        return out
    c = (chroma - chroma.mean()) / (chroma.std() + EPS)
    out[0] = TEMPLATES @ c / 12.0
    tonic = np.array(list(range(12)) * 2)
    out[1] = chroma[tonic] / (chroma.sum() + EPS)
    if bass is not None and np.any(bass):
        out[2] = bass[tonic] / (bass.sum() + EPS)
    return out


def build(name: str, tracks: list[Track], models: list[str], variant: str) -> Corpus:
    """The fit's features per window: log-probabilities of each model, then the variant's extras."""
    features, weights, truths, kept = [], [], [], []
    minor = np.array([0.0] * 12 + [1.0] * 12)
    for t in tracks:
        rows = []
        usable = [w for w in t.windows if all(m in w.scores for m in models)]
        if not usable or t.truth is None:
            continue
        for w in usable:
            f = [np.log(w.scores[m] + EPS) for m in models]
            if variant == "minor":
                f.append(minor)
            if variant == "pitch":
                f.extend(pitch_evidence(w.chroma, w.bass))
            rows.append(np.array(f))
        pruned = Track(t.name, t.truth, usable)
        kept.append(pruned)
        features.append(np.array(rows))
        weights.append(np.ones(len(usable)))
        truths.append(t.truth)
    return Corpus(name, kept, features, weights, np.array(truths))


def plain(models: list[str], variant: str) -> np.ndarray:
    """(a): weight 1 on each model, 0 on everything else."""
    extra = {"weights": 0, "minor": 1, "pitch": 3}[variant]
    return np.array([1.0] * len(models) + [0.0] * extra)


def loss(theta: np.ndarray, corpora: list[Corpus], anchor: np.ndarray, penalty: float) -> tuple[float, np.ndarray]:
    total, grad, mass = 0.0, np.zeros_like(theta), 0.0
    for c in corpora:
        for f, w, truth in zip(c.features, c.weights, c.truths):
            s = np.einsum("p,wpk->wk", theta, f)
            s -= s.max(axis=1, keepdims=True)
            p = np.exp(s)
            p /= p.sum(axis=1, keepdims=True)
            total -= float(w @ np.log(p[:, truth] + 1e-12))
            grad -= np.einsum("w,wp->p", w, f[:, :, truth] - np.einsum("wk,wpk->wp", p, f))
            mass += float(w.sum())
    total, grad = total / mass, grad / mass
    return total + penalty * float(((theta - anchor) ** 2).sum()), grad + 2 * penalty * (theta - anchor)


def fit(corpora: list[Corpus], anchor: np.ndarray, penalty: float) -> np.ndarray:
    result = minimize(loss, anchor.copy(), args=(corpora, anchor, penalty), jac=True, method="L-BFGS-B")
    return result.x


def proxy(corpus: Corpus, theta: np.ndarray) -> np.ndarray:
    """Per-track MIREX of the live proxy: each window's fused distribution, summed over the track."""
    scores = []
    for f, w, truth in zip(corpus.features, corpus.weights, corpus.truths):
        s = np.einsum("p,wpk->wk", theta, f)
        s -= s.max(axis=1, keepdims=True)
        p = np.exp(s)
        p /= p.sum(axis=1, keepdims=True)
        scores.append(mirex(int(truth), int((w @ p).argmax())))
    return np.array(scores)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--train", nargs="+", required=True,
                        help="training --export-features files; one is split into two halves for the validation")
    parser.add_argument("--test", nargs="+", required=True, help="test files, FILE or FILE=MANIFEST to relabel")
    parser.add_argument("--models", default="skey,madmom", help="the models to fuse, as named in the files")
    args = parser.parse_args()
    models = args.models.split(",")

    def read(spec: str) -> tuple[str, list[Track]]:
        # FILE, FILE+MORE (merged window by window, e.g. a two-model export and keynet_windows.py's), =MANIFEST relabels
        path, _, manifest = spec.partition("=")
        tracks = merge(path.split("+"))
        if manifest:
            tracks = relabel(tracks, manifest)
        return Path(manifest or path.split("+")[0]).stem, tracks

    train_raw = [read(s) for s in args.train]
    if len(train_raw) == 1:
        # One training corpus: every other track makes the two halves the penalty is validated across.
        name, tracks = train_raw[0]
        train_raw = [(f"{name} (even)", tracks[0::2]), (f"{name} (odd)", tracks[1::2])]
    test_raw = [read(s) for s in args.test]
    print(f"models: {', '.join(models)}; training: {', '.join(n for n, _ in train_raw)}; "
          f"testing: {', '.join(n for n, _ in test_raw)}")

    results = {}
    for variant in ("weights", "minor", "pitch"):
        train = [build(n, t, models, variant) for n, t in train_raw]
        anchor = plain(models, variant)
        # Leave one training corpus out: fit on the others, judge on it, for each penalty.
        best, best_score = None, -np.inf
        for penalty in PENALTIES:
            held = [proxy(c, fit([o for o in train if o is not c], anchor, penalty)).mean() for c in train]
            if np.mean(held) > best_score:
                best, best_score = penalty, float(np.mean(held))
        theta = fit(train, anchor, best)
        results[variant] = (theta, best)
        print(f"({variant}) penalty {best} (held-out proxy {best_score:.4f}); weights {np.round(theta, 3).tolist()}")

    print()
    print(f"{'test corpus':24s} {'tracks':>6s} {'(a) plain':>10s} {'(b) weights':>22s} {'(c) minor':>22s} {'(d) pitch':>22s}")
    for name, tracks in test_raw:
        base_corpus = build(name, tracks, models, "weights")
        a = proxy(base_corpus, plain(models, "weights"))
        line = f"{name:24s} {len(a):6d} {a.mean():10.4f}"
        for variant in ("weights", "minor", "pitch"):
            corpus = build(name, tracks, models, variant)
            scores = proxy(corpus, results[variant][0])
            d, lo, hi = paired_bootstrap(scores - a)
            line += f"  {scores.mean():.4f} {d:+.4f} [{lo:+.3f},{hi:+.3f}]"
        print(line)
    return 0


if __name__ == "__main__":
    sys.exit(main())
