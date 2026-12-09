# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""A learned combiner, steps 3 and 4 (`docs/research/key.md`): learned combiners of S-KEY and madmom, fitted on FMAKv2-train, judged against the shipped fusion (c).

    python tools/research/fit_combiner.py --selftest
    python tools/research/fit_combiner.py --train fmakv2-train.2models.jsonl --out coefficients.json \\
        --test "GiantSteps+=giantsteps-key.2models.jsonl=manifest-gsplus.txt" "GTZAN=gtzan.2models.jsonl" \\
               "FMAKv2-test=fmakv2-test.2models.jsonl" "GiantSteps Key=giantsteps-key.2models.jsonl"

Every candidate scores a window's 24 keys as a linear function of per-key features (a conditional logit, every window counted once, the
proxy of fit_fusion.py and screen.py: the windows' fused distributions are summed over the track and the largest wins). All are anchored on (c)
(S-KEY 0.387, madmom 0.445, +0.202 on the minor keys, FusedKeyDetector.Default): at their anchor they ARE (c), and an L2 penalty pulls the fit
towards it, its strength chosen by 5-fold cross-validation inside the training file (folds by track), by the held-out live proxy.

  e  confidence gating: each model's weight is a + b.z, z = that model's window entropy, the other model's, the window's length, whether the two top
     keys agree (z standardised on the training windows)
  f  one bias per key in place of the minor bias (24 deviations from it)
  g  a transposition-equivariant linear scorer: for candidate key k, both models' log-probabilities at k and at its relative, dominant, subdominant and
     parallel key, and the window's chroma evidence for k (template correlation, chroma and bass share on the tonic), one coefficient set per mode

The fit reads the training file only. The judging files are read after the coefficients are written (stage 2), never before: nothing of them can enter a fit
or a choice. Judging: the live proxy per track, the change against (c) paired over tracks with a 95 % bootstrap interval (keyharness's), two pools in which
each corpus weighs the same, and where the change sits: tracks where S-KEY alone and madmom alone settle on the same key, and where they differ.
"""
from __future__ import annotations

import argparse
import json
import sys
import time
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from scipy.optimize import minimize

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fit_fusion import TEMPLATES  # noqa: E402
from keyharness import EPS, RESAMPLES, SEED, Track, Window, merge, mirex, relabel  # noqa: E402

S_WEIGHT, M_WEIGHT, MINOR_BIAS = 0.387, 0.445, 0.202   # (c): FusedKeyDetector.Default
PENALTIES = [0.0, 0.01, 0.1, 1.0, 10.0]
FOLDS = 5
MAX_ITER = 200
DECIDING = ("GiantSteps+", "GTZAN")
HELD_OUT = ("FMAKv2-test", "GiantSteps Key")
LN24 = np.log(24.0)
MIREX_TABLE = np.array([[mirex(t, e) for e in range(24)] for t in range(24)])

# Key neighbours by canonical index (0-11 majors from C, 12-23 minors from C).
_KEYS = np.arange(24)
_PC, _MODE = _KEYS % 12, _KEYS // 12
DOMINANT = ((_PC + 7) % 12) + 12 * _MODE
SUBDOMINANT = ((_PC + 5) % 12) + 12 * _MODE
RELATIVE = np.where(_MODE == 0, ((_PC + 9) % 12) + 12, (_PC + 3) % 12)
PARALLEL = _PC + 12 * (1 - _MODE)


@dataclass
class Data:
    """Every usable window of a file's keyed tracks, in track order: arrays of N windows, track starts, truths."""
    names: list[str]
    truth: np.ndarray      # [tracks]
    starts: np.ndarray     # [tracks] first window of each
    track_of: np.ndarray   # [N]
    log_s: np.ndarray      # [N, 24]
    log_m: np.ndarray      # [N, 24]
    chroma: np.ndarray     # [N, 12], zeros where the window has none
    bass: np.ndarray       # [N, 12]
    seconds: np.ndarray    # [N]
    entropy_s: np.ndarray  # [N] normalised to 0..1
    entropy_m: np.ndarray
    agree: np.ndarray      # [N] 1 when both models' top keys are the same

    @property
    def n(self) -> int:
        return len(self.seconds)


def entropy(p: np.ndarray) -> np.ndarray:
    q = np.clip(p, 1e-12, None)
    return -(q * np.log(q)).sum(axis=1) / LN24


def flatten(tracks: list[Track]) -> Data:
    names, truth, starts, track_of = [], [], [], []
    s_rows, m_rows, c_rows, b_rows, sec = [], [], [], [], []
    n = 0
    for t in tracks:
        usable = [w for w in t.windows if "skey" in w.scores and "madmom" in w.scores]
        if t.truth is None or not usable:
            continue
        names.append(t.name)
        truth.append(t.truth)
        starts.append(n)
        for w in usable:
            s_rows.append(w.scores["skey"])
            m_rows.append(w.scores["madmom"])
            c_rows.append(w.chroma if w.chroma is not None else np.zeros(12))
            b_rows.append(w.bass if w.bass is not None else np.zeros(12))
            sec.append(w.seconds)
            track_of.append(len(names) - 1)
        n += len(usable)
    s, m = np.array(s_rows), np.array(m_rows)
    return Data(names, np.array(truth), np.array(starts), np.array(track_of), np.log(s + EPS), np.log(m + EPS),
                np.array(c_rows), np.array(b_rows), np.array(sec), entropy(s), entropy(m),
                (s.argmax(axis=1) == m.argmax(axis=1)).astype(np.float64))


def z_columns(d: Data) -> np.ndarray:
    """[N, 4] the gating features, before standardising."""
    return np.stack([d.entropy_s, d.entropy_m, np.log(d.seconds), d.agree], axis=1)


def pitch_evidence(d: Data) -> np.ndarray:
    """[N, 3, 24]: the template correlation, the chroma's and the bass's share on each key's tonic (fit_fusion.py's (d))."""
    c = (d.chroma - d.chroma.mean(axis=1, keepdims=True)) / (d.chroma.std(axis=1, keepdims=True) + EPS)
    corr = c @ TEMPLATES.T / 12.0
    tonic = _PC
    share_c = d.chroma[:, tonic] / (d.chroma.sum(axis=1, keepdims=True) + EPS)
    share_b = d.bass[:, tonic] / (d.bass.sum(axis=1, keepdims=True) + EPS)
    corr[~np.any(d.chroma, axis=1)] = 0.0
    return np.stack([corr, share_c, share_b], axis=1)


MINOR_COLUMN = (_MODE == 1).astype(np.float64)   # [24]


def features(variant: str, d: Data, z_mean: np.ndarray, z_std: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """[N, 24, P] float32 per-key features and the anchor coefficients [P] at which the variant is exactly (c)."""
    n = d.n
    minor = np.broadcast_to(MINOR_COLUMN, (n, 24))
    if variant == "c":
        cols = [d.log_s, d.log_m, minor]
        anchor = [S_WEIGHT, M_WEIGHT, MINOR_BIAS]
    elif variant == "e":
        z = (z_columns(d) - z_mean) / z_std
        cols = [d.log_s] + [z[:, [j]] * d.log_s for j in range(4)] + [d.log_m] + [z[:, [j]] * d.log_m for j in range(4)] + [minor]
        anchor = [S_WEIGHT] + [0.0] * 4 + [M_WEIGHT] + [0.0] * 4 + [MINOR_BIAS]
    elif variant == "f":
        cols = [d.log_s, d.log_m, minor] + [np.broadcast_to((_KEYS == j).astype(np.float64), (n, 24)) for j in range(24)]
        anchor = [S_WEIGHT, M_WEIGHT, MINOR_BIAS] + [0.0] * 24
    elif variant == "g":
        base = []
        for log_p in (d.log_s, d.log_m):
            base += [log_p, log_p[:, DOMINANT], log_p[:, SUBDOMINANT], log_p[:, RELATIVE], log_p[:, PARALLEL]]
        pe = pitch_evidence(d)
        base += [pe[:, 0], pe[:, 1], pe[:, 2]]
        major, mino = (1.0 - MINOR_COLUMN), MINOR_COLUMN
        cols = [b * major for b in base] + [b * mino for b in base] + [minor]
        block = [S_WEIGHT, 0, 0, 0, 0, M_WEIGHT, 0, 0, 0, 0, 0, 0, 0]
        anchor = block + block + [MINOR_BIAS]
    else:
        raise ValueError(variant)
    return np.stack(cols, axis=2).astype(np.float32), np.array(anchor, dtype=np.float64)


def scores(f: np.ndarray, theta: np.ndarray) -> np.ndarray:
    """[N, 24] the window logits."""
    n, k, p = f.shape
    return (f.reshape(n * k, p) @ theta.astype(np.float32)).reshape(n, k).astype(np.float64)


def softmax(s: np.ndarray) -> np.ndarray:
    s = s - s.max(axis=1, keepdims=True)
    e = np.exp(s)
    return e / e.sum(axis=1, keepdims=True)


def track_mirex(d: Data, p: np.ndarray, tracks: np.ndarray | None = None) -> np.ndarray:
    """Per-track MIREX of the live proxy: each window's distribution summed over its track, the largest key."""
    summed = np.add.reduceat(p, d.starts, axis=0)
    est = summed.argmax(axis=1)
    out = MIREX_TABLE[d.truth, est]
    return out if tracks is None else out[tracks]


def fit(f: np.ndarray, truth_of_window: np.ndarray, weight: np.ndarray, anchor: np.ndarray, penalty: float) -> np.ndarray:
    n, k, p = f.shape
    f2 = f.reshape(n * k, p)
    mass = float(weight.sum())
    onehot = np.zeros((n, k), dtype=np.float32)
    onehot[np.arange(n), truth_of_window] = 1.0
    chunk = 20000

    def fun(theta: np.ndarray) -> tuple[float, np.ndarray]:
        th = theta.astype(np.float32)
        total, grad = 0.0, np.zeros(p)
        for a in range(0, n, chunk):
            b = min(n, a + chunk)
            s = (f2[a * k:b * k] @ th).reshape(b - a, k)
            s -= s.max(axis=1, keepdims=True)
            e = np.exp(s)
            z = e.sum(axis=1, keepdims=True)
            w = weight[a:b, None]
            total -= float((w[:, 0] * (np.log(np.take_along_axis(e, truth_of_window[a:b, None], 1)[:, 0] / z[:, 0] + 1e-30))).sum())
            r = (onehot[a:b] - e / z) * w.astype(np.float32)
            grad -= (r.reshape(1, -1) @ f2[a * k:b * k]).ravel().astype(np.float64)
        diff = theta - anchor
        return total / mass + penalty * float(diff @ diff), grad / mass + 2 * penalty * diff

    return minimize(fun, anchor.copy(), jac=True, method="L-BFGS-B", options={"maxiter": MAX_ITER}).x


def cross_validate(variant: str, train: Data, f: np.ndarray, anchor: np.ndarray) -> tuple[float, dict[float, float], float]:
    """The penalty with the best held-out live proxy over FOLDS folds by track; also the anchor's own proxy on the same folds."""
    fold_of_track = np.arange(len(train.truth)) % FOLDS
    fold_of_window = fold_of_track[train.track_of]
    truth_of_window = train.truth[train.track_of]
    anchor_p = softmax(scores(f, anchor))
    anchor_proxy = float(track_mirex(train, anchor_p).mean())
    results: dict[float, list[float]] = {pen: [] for pen in PENALTIES}
    for fold in range(FOLDS):
        weight = (fold_of_window != fold).astype(np.float32)
        held = np.where(fold_of_track == fold)[0]
        for pen in PENALTIES:
            theta = fit(f, truth_of_window, weight, anchor, pen)
            results[pen].append(float(track_mirex(train, softmax(scores(f, theta)), held).mean()))
    means = {pen: float(np.mean(v)) for pen, v in results.items()}
    best = max(means, key=means.get)
    return best, means, anchor_proxy


def pooled(diffs: list[np.ndarray]) -> tuple[float, float, float]:
    """Mean over corpora of each corpus's mean difference, with a 95 % interval from resampling within each corpus (each weighing the same)."""
    rng = np.random.default_rng(SEED)
    boots = np.mean([d[rng.integers(0, len(d), size=(RESAMPLES, len(d)))].mean(axis=1) for d in diffs], axis=0)
    return float(np.mean([d.mean() for d in diffs])), float(np.percentile(boots, 2.5)), float(np.percentile(boots, 97.5))


def single(d: np.ndarray) -> tuple[float, float, float]:
    rng = np.random.default_rng(SEED)
    boots = d[rng.integers(0, len(d), size=(RESAMPLES, len(d)))].mean(axis=1)
    return float(d.mean()), float(np.percentile(boots, 2.5)), float(np.percentile(boots, 97.5))


def rotate(a: np.ndarray, r: int) -> np.ndarray:
    """Transpose 24 key columns up by r semitones: each block of twelve is rolled."""
    return np.concatenate([np.roll(a[..., :12], r, axis=-1), np.roll(a[..., 12:], r, axis=-1)], axis=-1)


def synthetic(rng: np.random.Generator, tracks: int = 12) -> list[Track]:
    out = []
    for i in range(tracks):
        windows = []
        for j in range(5):
            sec = 3.0 + 3.0 * j
            windows.append(Window(2.0 + 3 * j, sec, {"skey": rng.dirichlet(np.ones(24) * 0.3), "madmom": rng.dirichlet(np.ones(24) * 0.3)},
                                  rng.dirichlet(np.ones(12)), rng.dirichlet(np.ones(12)), None))
        out.append(Track(f"t{i}", int(rng.integers(0, 24)), windows))
    return out


def selftest() -> int:
    from combiner_headroom import answer
    rng = np.random.default_rng(11)
    tracks = synthetic(rng)
    d = flatten(tracks)
    z_mean, z_std = z_columns(d).mean(axis=0), z_columns(d).std(axis=0) + 1e-9
    # 1. At its anchor every variant is (c): the same answer per track as combiner_headroom's.
    expected = [answer(t, S_WEIGHT, M_WEIGHT, MINOR_BIAS) for t in tracks]
    for v in "cefg":
        f, anchor = features(v, d, z_mean, z_std)
        got = softmax(scores(f, anchor))
        est = np.add.reduceat(got, d.starts, axis=0).argmax(axis=1).tolist()
        assert est == expected, f"variant {v} at its anchor is not (c)"
    # 2. Equivariance (e and g): transposing every input by r semitones rotates the scores by r. (f's per-key biases are not equivariant, by design.)
    for v in "eg":
        f, anchor = features(v, d, z_mean, z_std)
        theta = anchor + rng.normal(0, 0.3, size=anchor.shape)
        base = scores(f, theta)
        for r in (1, 5, 11):
            d2 = Data(d.names, d.truth, d.starts, d.track_of, rotate(d.log_s, r), rotate(d.log_m, r), np.roll(d.chroma, r, axis=1),
                      np.roll(d.bass, r, axis=1), d.seconds, d.entropy_s, d.entropy_m, d.agree)
            f2, _ = features(v, d2, z_mean, z_std)
            assert np.allclose(scores(f2, theta), rotate(base, r), atol=1e-4), f"variant {v} is not transposition-equivariant (r={r})"
    # 3. The fit moves towards the data and stays at the anchor under a huge penalty.
    f, anchor = features("e", d, z_mean, z_std)
    truth_w = d.truth[d.track_of]
    ones = np.ones(d.n, dtype=np.float32)
    assert np.allclose(fit(f, truth_w, ones, anchor, 1e6), anchor, atol=1e-3), "a huge penalty must keep the anchor"
    theta = fit(f, truth_w, ones, anchor, 0.0)
    ll = lambda th: -np.log(softmax(scores(f, th))[np.arange(d.n), truth_w] + 1e-30).mean()  # noqa: E731
    assert ll(theta) <= ll(anchor) + 1e-6, "the fit must not raise the training loss"
    print("selftest: ok")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--selftest", action="store_true")
    parser.add_argument("--train")
    parser.add_argument("--out", help="where the fitted coefficients are written (stage 1), before any judging file is read")
    parser.add_argument("--test", nargs="+", help='NAME=FILE or NAME=FILE=MANIFEST (a manifest relabels, GiantSteps Key as GiantSteps+)')
    parser.add_argument("--variants", default="e,f,g")
    args = parser.parse_args()
    if args.selftest:
        return selftest()
    if not (args.train and args.out and args.test):
        parser.error("--train, --out and --test are required (or --selftest)")
    variants = args.variants.split(",")

    # ---- stage 1: the training file only ----
    t0 = time.time()
    train = flatten(merge([args.train]))
    z_raw = z_columns(train)
    z_mean, z_std = z_raw.mean(axis=0), z_raw.std(axis=0) + 1e-9
    print(f"training: {len(train.truth)} songs, {train.n} windows ({time.time() - t0:.0f} s)", flush=True)
    coefficients: dict[str, dict] = {"z_mean": z_mean.tolist(), "z_std": z_std.tolist()}
    truth_w = train.truth[train.track_of]
    ones = np.ones(train.n, dtype=np.float32)
    for v in variants:
        t1 = time.time()
        f, anchor = features(v, train, z_mean, z_std)
        penalty, cv, anchor_cv = cross_validate(v, train, f, anchor)
        theta = fit(f, truth_w, ones, anchor, penalty)
        coefficients[v] = {"penalty": penalty, "cv_proxy": cv, "anchor_proxy_on_train": anchor_cv, "anchor": anchor.tolist(), "theta": theta.tolist()}
        print(f"({v}) P={len(anchor)} penalty {penalty}; held-out proxy by penalty "
              + ", ".join(f"{p}: {m:.4f}" for p, m in cv.items()) + f"; (c) on the same train windows {anchor_cv:.4f} ({time.time() - t1:.0f} s)", flush=True)
        del f
    Path(args.out).write_text(json.dumps(coefficients, indent=1), encoding="utf-8")
    print(f"coefficients written to {args.out}; the judging files are read from here on\n", flush=True)

    # ---- stage 2: judging ----
    judged: dict[str, dict[str, np.ndarray]] = {}
    agree_mask: dict[str, np.ndarray] = {}
    for spec in args.test:
        name, _, rest = spec.partition("=")
        path, _, manifest = rest.partition("=")
        tracks = merge([path])
        if manifest:
            tracks = relabel(tracks, manifest)
        d = flatten(tracks)
        per = {}
        f, anchor = features("c", d, z_mean, z_std)
        per["c"] = track_mirex(d, softmax(scores(f, anchor)))
        s_alone = np.add.reduceat(softmax(d.log_s), d.starts, axis=0).argmax(axis=1)
        m_alone = np.add.reduceat(softmax(d.log_m), d.starts, axis=0).argmax(axis=1)
        agree_mask[name] = s_alone == m_alone
        for v in variants:
            f, _ = features(v, d, z_mean, z_std)
            per[v] = track_mirex(d, softmax(scores(f, np.array(coefficients[v]["theta"]))))
            del f
        judged[name] = per
        print(f"{name}: {len(d.truth)} tracks, (c) {per['c'].mean():.4f}", flush=True)

    print(f"\n{'variant':8s} " + " ".join(f"{n:>26s}" for n in judged) + f" {'deciding pool':>26s} {'held-out pool':>26s}")
    for v in variants:
        cells, diffs = [], {}
        for n, per in judged.items():
            diffs[n] = per[v] - per["c"]
            m, lo, hi = single(diffs[n])
            cells.append(f"{per[v].mean():.4f} {m:+.4f} [{lo:+.3f},{hi:+.3f}]")
        pools = []
        for names in (DECIDING, HELD_OUT):
            m, lo, hi = pooled([diffs[n] for n in names])
            pools.append(f"{m:+.4f} [{lo:+.4f},{hi:+.4f}]")
        print(f"({v})     " + " ".join(f"{c:>26s}" for c in cells) + f" {pools[0]:>26s} {pools[1]:>26s}")

    print("\nup / down (tracks whose MIREX rose / fell against (c)), and the change in tracks where S-KEY alone and madmom alone agree / differ:")
    for v in variants:
        for n, per in judged.items():
            diff = per[v] - per["c"]
            a = agree_mask[n]
            print(f"  ({v}) {n:15s} up {int((diff > 0).sum()):4d} down {int((diff < 0).sum()):4d}   agree ({int(a.sum())}): {diff[a].mean():+.4f}   differ ({int((~a).sum())}): {diff[~a].mean():+.4f}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
