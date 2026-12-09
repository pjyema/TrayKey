# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Screen key models and their fusion on --export-features files. It screens; it never decides (--eval does).

    python tools/research/screen.py FEATURES.jsonl [MORE.jsonl ...] [--truth MANIFEST] [--against skey]

For each model in the files, and for the plain fusion of every combination of two or more, it prints:

- per track: each window's models fused (softmax of the summed log-probabilities), summed over the track's windows
  (what KeyTracker does with evidence), and scored with MIREX: the live proxy. On --one-shot files, the one pass.
- per window: every window scored on its own, as the live display's first seconds are.
- a paired 95 % interval against --against, over tracks (and over windows).

Several files are merged by (track, time, window): a second model's export adds its scores to the same windows.
--truth relabels by track name from a manifest, e.g. GiantSteps Key's features scored against GiantSteps+.
"""
from __future__ import annotations

import argparse
import itertools
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from keyharness import fuse, merge, mirex, paired_bootstrap, relabel, summary, track_estimate  # noqa: E402


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("features", nargs="+", help="--export-features files; several are merged window by window")
    parser.add_argument("--truth", help="a manifest whose labels replace the files' (matched by track name)")
    parser.add_argument("--against", default="skey", help="the model the intervals are taken against (default skey)")
    args = parser.parse_args()

    tracks = merge(args.features)
    if args.truth:
        tracks = relabel(tracks, args.truth)
    tracks = [t for t in tracks if t.truth is not None and t.windows]
    if not tracks:
        print("No labelled track with windows.", file=sys.stderr)
        return 2

    models = sorted({m for t in tracks for m in t.models()})
    variants = [[m] for m in models]
    for size in range(2, len(models) + 1):
        variants += [list(c) for c in itertools.combinations(models, size)]
    if args.against not in models:
        print(f"--against {args.against}: not in the files ({', '.join(models)}).", file=sys.stderr)
        return 2

    # Only tracks every model scored, so every variant is judged on the same tracks.
    tracks = [t for t in tracks if all(len(t.matrix(m)) for m in models)]
    truths = [t.truth for t in tracks]
    windows = sum(len(t.windows) for t in tracks)
    print(f"{len(tracks)} tracks, {windows} windows, models: {', '.join(models)}"
          + (f"; labels from {Path(args.truth).name}" if args.truth else ""))
    print()

    base_track = np.array([mirex(t.truth, track_estimate(t, [args.against])) for t in tracks])
    base_window = np.concatenate([[mirex(t.truth, int(p.argmax())) for p in t.matrix(args.against)] for t in tracks])

    header = f"{'variant':24s} {'exact':>6s} {'MIREX':>6s} {'both 5ths':>9s} {'key sig':>7s}   {'per window':>10s}   vs {args.against} (tracks)          (windows)"
    print(header)
    print("-" * len(header))
    for variant in variants:
        estimates = [track_estimate(t, variant) for t in tracks]
        s = summary(truths, estimates)
        per_track = np.array([mirex(truth, e) for truth, e in zip(truths, estimates)])
        per_window = np.concatenate([
            [mirex(t.truth, int(p.argmax())) for p in fuse([t.matrix(m) for m in variant])] for t in tracks])
        name = " + ".join(variant)
        line = (f"{name:24s} {s['exact']:6.3f} {s['mirex']:6.3f} {s['mirex_both_fifths']:9.3f} {s['key_signature']:7.3f}"
                f"   {per_window.mean():10.3f}")
        if variant != [args.against]:
            d, lo, hi = paired_bootstrap(per_track - base_track)
            dw, low, hiw = paired_bootstrap(per_window - base_window)
            line += f"   {d:+.4f} [{lo:+.4f}, {hi:+.4f}]   {dw:+.4f} [{low:+.4f}, {hiw:+.4f}]"
        print(line)
    return 0


if __name__ == "__main__":
    sys.exit(main())
