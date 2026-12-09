# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Fit the chroma fallback's minor bias on exported windows (docs/research/key.md). It screens; --eval decides.

    python tools/research/fit_chroma_minor.py --train A.jsonl B.jsonl --test C.jsonl[=MANIFEST] ...

The chroma fallback (ChromaTemplateKeyDetector) correlates each window's chroma with Temperley's 24 key profiles and
turns the correlations into a distribution with a softmax at temperature 0.08. It reads minor far less often than
the music is (40 % of GiantSteps, 85 % minor). Adding one constant to the twelve minor keys' correlations corrects
that (an adaptive mode bias, Bernardes, Davies and Guedes, ICASSP 2017). The exports carry the same raw chroma the
detector correlates, so this recomputes its scores exactly, finds the bias that maximises the live proxy on the
training files, and reports it on the test files against no bias.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from keyharness import load, mirex, paired_bootstrap, relabel  # noqa: E402

# ChromaKeyProfiles.cs: Temperley (2001), as Essentia reproduces it; tonic first.
MAJOR = np.array([5.0, 2.0, 3.5, 2.0, 4.5, 4.0, 2.0, 4.5, 2.0, 3.5, 1.5, 4.0])
MINOR = np.array([5.0, 2.0, 3.5, 4.5, 2.0, 4.0, 2.0, 4.5, 3.5, 2.0, 1.5, 4.0])
TEMPERATURE = 0.08
BIASES = np.round(np.arange(0.0, 0.1501, 0.005), 3)


def templates() -> np.ndarray:
    """[24, 12]: each key's profile rotated to its tonic, standardised (Pearson against a standardised chroma)."""
    rows = [np.roll(MAJOR, k) for k in range(12)] + [np.roll(MINOR, k) for k in range(12)]
    t = np.array(rows)
    return (t - t.mean(axis=1, keepdims=True)) / t.std(axis=1, keepdims=True)


TEMPLATES = templates()


def correlations(chroma: np.ndarray) -> np.ndarray:
    """[windows, 24]: Pearson correlation of each window's chroma with each key's profile, as the C# detector."""
    c = (chroma - chroma.mean(axis=1, keepdims=True)) / (chroma.std(axis=1, keepdims=True) + 1e-12)
    return c @ TEMPLATES.T / 12.0


def proxy(corr: list[np.ndarray], truths: list[int], bias: float) -> np.ndarray:
    """Per-track MIREX of the live proxy: each window's softmax, summed over the track."""
    out = []
    for c, truth in zip(corr, truths):
        s = (c + bias * (np.arange(24) >= 12)) / TEMPERATURE
        s -= s.max(axis=1, keepdims=True)
        p = np.exp(s)
        p /= p.sum(axis=1, keepdims=True)
        out.append(mirex(truth, int(p.sum(axis=0).argmax())))
    return np.array(out)


def read(spec: str) -> tuple[str, list[np.ndarray], list[int]]:
    path, _, manifest = spec.partition("=")
    tracks = load(path)
    if manifest:
        tracks = relabel(tracks, manifest)
    corr, truths = [], []
    for t in tracks:
        chroma = [w.chroma for w in t.windows if w.chroma is not None]
        if t.truth is None or not chroma:
            continue
        corr.append(correlations(np.array(chroma)))
        truths.append(t.truth)
    return Path(manifest or path).stem, corr, truths


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--train", nargs="+", required=True)
    parser.add_argument("--test", nargs="+", required=True)
    args = parser.parse_args()

    train = [read(s) for s in args.train]
    print("bias   " + "   ".join(f"{name[:22]:>22s}" for name, _, _ in train) + "   mean (each corpus equal)")
    best, best_score = 0.0, -1.0
    for bias in BIASES:
        scores = [proxy(c, t, bias).mean() for _, c, t in train]
        if np.mean(scores) > best_score:
            best, best_score = float(bias), float(np.mean(scores))
        print(f"{bias:5.3f}  " + "   ".join(f"{s:22.4f}" for s in scores) + f"   {np.mean(scores):.4f}")
    print(f"\nfitted minor bias: {best} (training proxy {best_score:.4f})\n")

    for spec in args.test:
        name, c, t = read(spec)
        base, fitted = proxy(c, t, 0.0), proxy(c, t, best)
        d, lo, hi = paired_bootstrap(fitted - base)
        minor_share = lambda b: np.mean([int((cc + b * (np.arange(24) >= 12)).sum(axis=0).argmax() >= 12) for cc in c])  # noqa: E731
        print(f"{name:24s} {len(t):5d} tracks  no bias {base.mean():.4f}  bias {fitted.mean():.4f}  "
              f"{d:+.4f} [{lo:+.4f}, {hi:+.4f}]  minor answers {minor_share(0.0):.0%} -> {minor_share(best):.0%}"
              f" (truth {np.mean([x >= 12 for x in t]):.0%})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
