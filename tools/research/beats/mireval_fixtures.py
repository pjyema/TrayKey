# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Fixtures that pin TrayKey.Core's beat scorer to mir_eval.

Writes tests/TrayKey.Tests/Fixtures/beat-scoring.json: pairs of beat sequences (reference and estimate, in seconds) with
mir_eval.beat.evaluate's F-measure and its four continuity scores (CMLc, CMLt, AMLc, AMLt). evaluate drops beats before 5 s itself,
so the sequences start before it. Times only, no audio. Deterministic: one seed, and times on a millisecond grid so C# reads the
very doubles mir_eval used.

    uv venv beatenv --python 3.11
    uv pip install --python beatenv\\Scripts\\python.exe -r requirements.txt
    beatenv\\Scripts\\python.exe tools\\research\\beats\\mireval_fixtures.py
"""

import json
import random
import sys
import warnings
from pathlib import Path

import mir_eval
import numpy as np

SEED = 20261003
OUT = Path(__file__).resolve().parents[3] / "tests" / "TrayKey.Tests" / "Fixtures" / "beat-scoring.json"


def grid(values):
    return sorted(round(max(v, 0.0), 3) for v in values)


def reference(rng):
    """Beats at a steady or slowly drifting tempo, 10 to 70 s long, now and then with a doubled beat (mir_eval has a case for beats that are not unique)."""
    bpm = rng.uniform(60, 200)
    period = 60.0 / bpm
    length = rng.choice([10, 18, 30, 45, 70])
    t = rng.uniform(0.1, 0.9)
    beats = []
    drift = rng.choice([0.0, 0.0, 0.002, -0.002])
    while t < length:
        beats.append(t)
        period *= 1 + drift
        t += period
    if rng.random() < 0.08 and len(beats) > 6:
        beats.insert(3, beats[3])
    return grid(beats)


def estimate(rng, ref):
    """A tracker's answer, wrong in the ways trackers are: right, jittered, off the beat, at double or half time, late, missing beats, extra beats, short."""
    kind = rng.choice(["right", "jitter", "offbeat", "double", "half-odd", "half-even", "late", "early", "dropped", "extra", "short", "late-start", "empty", "single", "noise"])
    period = (ref[-1] - ref[0]) / max(len(ref) - 1, 1)
    if kind == "right":
        return grid(ref)
    if kind == "jitter":
        return grid(b + rng.gauss(0, 0.03) for b in ref)
    if kind == "offbeat":
        return grid(b + period / 2 for b in ref)
    if kind == "double":
        out = []
        for a, b in zip(ref, ref[1:]):
            out += [a, (a + b) / 2]
        return grid(out + [ref[-1]])
    if kind == "half-odd":
        return grid(ref[::2])
    if kind == "half-even":
        return grid(ref[1::2])
    if kind == "late":
        return grid(b + rng.choice([0.04, 0.07, 0.1, 0.2]) for b in ref)
    if kind == "early":
        return grid(b - rng.choice([0.04, 0.07, 0.1, 0.2]) for b in ref)
    if kind == "dropped":
        return grid(b + rng.gauss(0, 0.01) for b in ref if rng.random() > 0.15)
    if kind == "extra":
        return grid([b + rng.gauss(0, 0.01) for b in ref] + [rng.uniform(0, ref[-1]) for _ in range(len(ref) // 4)])
    if kind == "short":
        return grid(b for b in ref if b < ref[-1] * rng.uniform(0.3, 0.7))
    if kind == "late-start":
        return grid(b for b in ref if b > ref[-1] * rng.uniform(0.2, 0.5))
    if kind == "empty":
        return []
    if kind == "single":
        return [round(rng.choice(ref), 3)]
    return grid(rng.uniform(0, ref[-1]) for _ in range(len(ref)))


def main():
    rng = random.Random(SEED)
    warnings.simplefilter("ignore")
    cases = []
    for _ in range(160):
        ref = reference(rng)
        est = estimate(rng, ref)
        scores = mir_eval.beat.evaluate(np.array(ref), np.array(est))
        cases.append({
            "reference": ref,
            "estimate": est,
            "fmeasure": float(scores["F-measure"]),
            "cmlc": float(scores["Correct Metric Level Continuous"]),
            "cmlt": float(scores["Correct Metric Level Total"]),
            "amlc": float(scores["Any Metric Level Continuous"]),
            "amlt": float(scores["Any Metric Level Total"]),
        })

    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps({"mir_eval": mir_eval.__version__, "cases": cases}, separators=(",", ":")) + "\n", encoding="utf-8", newline="\n")
    print(f"{OUT}: {len(cases)} cases, mir_eval {mir_eval.__version__}")


if __name__ == "__main__":
    sys.exit(main())
