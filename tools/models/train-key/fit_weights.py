# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Fits how much each network counts, and a bias on the minor keys, on what the networks of folds 0 to 4 said of the songs they did not hear.

    fit_weights.py --own n1-f0 n1-f1 n1-f2 n1-f3 n1-f4 --fine f1-f0 f1-f1 f1-f2 f1-f3 f1-f4

Three numbers, by log loss over the app's own readings of FMAKv2's training songs. Every song counts the same, and the major songs together count
as much as the minor ones: fitted on the songs as they come, the bias only repeats how many of them are minor.
"""
import argparse

import numpy as np
from scipy.optimize import minimize

from corpora import RUNS

MINOR = (np.arange(24) >= 12) * 1.0


def held_out(runs):
    """-> {(song, when): log-probabilities}, {song: key}"""
    answers, keys = {}, {}
    for run in runs:
        d = np.load(RUNS / f"{run}.held-out.npz")
        for name, key, at, a in zip(d["names"].tolist(), d["keys"].tolist(), d["at"].tolist(), d["answers"]):
            answers[name, round(at, 3)] = a
            keys[name] = key
    return answers, keys


def fuse(scores, theta):
    z = np.tensordot(theta[:-1], scores, 1) + theta[-1] * MINOR
    p = np.exp(z - z.max(1, keepdims=True))
    return p / p.sum(1, keepdims=True)


def fit(scores, y, w):
    def loss(theta):
        p = fuse(scores, theta)
        error = p.copy()
        error[np.arange(len(y)), y] -= 1
        gradient = [(w[:, None] * error * s).sum() for s in (*scores, MINOR[None])]
        return -(w * np.log(p[np.arange(len(y)), y] + 1e-12)).sum() + 1e-3 * (theta ** 2).sum(), np.array(gradient) + 2e-3 * theta
    return minimize(loss, np.full(len(scores) + 1, .3), jac=True, method="L-BFGS-B").x


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--own", nargs="+", required=True)
    p.add_argument("--fine", nargs="+", required=True)
    args = p.parse_args()
    (a, keys), (b, _) = held_out(args.own), held_out(args.fine)
    readings = sorted(a.keys() & b.keys())
    names, song = np.unique([r[0] for r in readings], return_inverse=True)
    y = np.array([keys[r[0]] for r in readings])
    w = 1.0 / np.bincount(song)[song]
    for mode in (y < 12, y >= 12):
        w[mode] *= .5 / w[mode].sum()
    theta = fit(np.stack([[s[r] for r in readings] for s in (a, b)]), y, w)
    print(f"{len(names)} songs, {len(readings)} readings: --weights {','.join(f'{t:.3f}' for t in theta)}")


if __name__ == "__main__":
    main()
