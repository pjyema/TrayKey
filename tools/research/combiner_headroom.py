# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""A learned combiner, step 1 (`docs/research/key.md`): the shipped fusion (c) on the live proxy, and what an oracle could win over it.

    python tools/research/combiner_headroom.py --features <datasets>\\_features\\night1 --gsplus-manifest <giantsteps-key>\\manifest-gsplus.txt
    python tools/research/combiner_headroom.py --selftest

Reads the two-model --export-features files (README.md). Per corpus it prints the live proxy (each window fused, then summed over the
track, as screen.py and KeyTracker do) of S-KEY alone, madmom alone, the plain sum, and (c), the fusion the app runs
(FusedKeyDetector.Default: S-KEY 0.387, madmom 0.445, +0.202 on the minor keys), then the oracles: the best of the answers per track,
the answer known. An oracle is a ceiling no rule reaches; it says how much room there is, not how much there is to win.

The gate: (c)'s proxies must match the numbers measured on night 1's features (2026-11-10) within 0.0005, or the script exits 1.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from keyharness import EPS, Track, Window, merge, mirex, relabel, track_estimate  # noqa: E402

# (c): FusedKeyDetector.DefaultSKeyWeight, DefaultMadmomWeight, DefaultMinorBias.
S_WEIGHT, M_WEIGHT, MINOR_BIAS = 0.387, 0.445, 0.202
MINOR = np.array([0.0] * 12 + [1.0] * 12)

# Night 1's features, 2026-11-10: (c)'s mean MIREX on the live proxy, and the gate's tolerance.
EXPECTED = {"GiantSteps+": 0.8211, "GTZAN": 0.7136, "FMAKv2-test": 0.7697, "GiantSteps Key": 0.7328}
TOLERANCE = 0.0005
DECIDING = ("GiantSteps+", "GTZAN")
HELD_OUT = ("FMAKv2-test", "GiantSteps Key")


def answer(track: Track, s_weight: float, m_weight: float, minor_bias: float) -> int | None:
    """The track's key by the live proxy: each window's weighted product of S-KEY and madmom, plus the minor bias, summed."""
    rows = [w for w in track.windows if "skey" in w.scores and "madmom" in w.scores]
    if not rows:
        return None
    s = np.array([w.scores["skey"] for w in rows])
    m = np.array([w.scores["madmom"] for w in rows])
    logit = s_weight * np.log(s + EPS) + m_weight * np.log(m + EPS) + minor_bias * MINOR
    logit -= logit.max(axis=1, keepdims=True)
    p = np.exp(logit)
    p /= p.sum(axis=1, keepdims=True)
    return int(p.sum(axis=0).argmax())


def score_corpus(tracks: list[Track]) -> dict[str, np.ndarray]:
    """Per-track MIREX of each answer, over the tracks that have a truth and both models' windows."""
    rows: list[dict[str, float]] = []
    for t in tracks:
        if t.truth is None:
            continue
        answers = {
            "skey": answer(t, 1.0, 0.0, 0.0),
            "madmom": answer(t, 0.0, 1.0, 0.0),
            "plain": answer(t, 1.0, 1.0, 0.0),
            "c": answer(t, S_WEIGHT, M_WEIGHT, MINOR_BIAS),
        }
        if any(a is None for a in answers.values()):
            continue
        rows.append({k: mirex(t.truth, a) for k, a in answers.items()})
    return {k: np.array([r[k] for r in rows]) for k in rows[0]}


def oracle(scores: dict[str, np.ndarray], names: tuple[str, ...]) -> np.ndarray:
    return np.maximum.reduce([scores[n] for n in names])


def selftest() -> int:
    """(c) with weights (1, 0) and no bias is S-KEY alone; with (0, 1), madmom alone; a minor bias moves a tie to the minor key."""
    rng = np.random.default_rng(7)
    windows = []
    for i in range(6):
        sk, mm = rng.dirichlet(np.ones(24) * 0.3), rng.dirichlet(np.ones(24) * 0.3)
        windows.append(Window(at=3.0 + 2.5 * i, seconds=3.0 + 2.5 * i, scores={"skey": sk, "madmom": mm}, chroma=None, bass=None, tuning=None))
    track = Track("synthetic", 0, windows)
    assert answer(track, 1.0, 0.0, 0.0) == track_estimate(track, ["skey"]), "weights (1, 0) must be S-KEY alone"
    assert answer(track, 0.0, 1.0, 0.0) == track_estimate(track, ["madmom"]), "weights (0, 1) must be madmom alone"
    assert answer(track, 1.0, 1.0, 0.0) == track_estimate(track, ["skey", "madmom"]), "weights (1, 1) must be the plain sum"
    tie = np.full(24, 1 / 24)
    flat = Track("flat", 0, [Window(3.0, 3.0, {"skey": tie, "madmom": tie}, None, None, None)])
    assert answer(flat, 1.0, 1.0, 0.0) == 0 and answer(flat, 1.0, 1.0, 0.5) == 12, "the minor bias must move a tie to the first minor key"
    print("selftest: ok")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--features", help="folder of night 1's two-model exports")
    parser.add_argument("--gsplus-manifest", help="giantsteps-key's manifest-gsplus.txt, which relabels GiantSteps Key's features")
    parser.add_argument("--selftest", action="store_true")
    args = parser.parse_args()
    if args.selftest:
        return selftest()
    if not args.features or not args.gsplus_manifest:
        parser.error("--features and --gsplus-manifest are required (or --selftest)")

    folder = Path(args.features)
    corpora = [
        ("GiantSteps+", folder / "giantsteps-key.2models.jsonl", args.gsplus_manifest),
        ("GTZAN", folder / "gtzan.2models.jsonl", None),
        ("FMAKv2-test", folder / "fmakv2-test.2models.jsonl", None),
        ("GiantSteps Key", folder / "giantsteps-key.2models.jsonl", None),
    ]
    results: dict[str, dict[str, np.ndarray]] = {}
    failed = []
    print(f"{'corpus':15s} {'tracks':>6s} {'S-KEY':>7s} {'madmom':>7s} {'plain':>7s} {'(c)':>7s}   {'oracle(S-KEY, madmom)':>22s} {'oracle(S-KEY, madmom, c)':>26s}")
    for name, path, manifest in corpora:
        tracks = merge([path])
        if manifest:
            tracks = relabel(tracks, manifest)
        s = results[name] = score_corpus(tracks)
        o2, o3 = oracle(s, ("skey", "madmom")), oracle(s, ("skey", "madmom", "c"))
        c = s["c"].mean()
        print(f"{name:15s} {len(s['c']):6d} {s['skey'].mean():7.4f} {s['madmom'].mean():7.4f} {s['plain'].mean():7.4f} {c:7.4f}   "
              f"{o2.mean():7.4f} ({o2.mean() - c:+.4f})      {o3.mean():7.4f} ({o3.mean() - c:+.4f})")
        if abs(c - EXPECTED[name]) > TOLERANCE:
            failed.append(f"{name}: (c) {c:.4f}, expected {EXPECTED[name]:.4f}")

    print()
    for label, names in (("deciding pool (GiantSteps+, GTZAN)", DECIDING), ("held-out pool (FMAKv2-test, GiantSteps Key)", HELD_OUT)):
        gain = np.mean([oracle(results[n], ("skey", "madmom", "c")).mean() - results[n]["c"].mean() for n in names])
        print(f"{label}: the oracle's ceiling over (c), each corpus weighing the same: {gain:+.4f}")

    if failed:
        print("\nGATE FAILED: " + "; ".join(failed), file=sys.stderr)
        return 1
    print(f"\ngate: (c) reproduces night 1's four proxies within {TOLERANCE}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
