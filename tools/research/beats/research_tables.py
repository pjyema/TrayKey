# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
The tables of the beat screen (docs/research/tempo-and-beat.md, "The beat light"), from the screen's per-track JSON: the numbers there are these, so a rerun can remake them.

    python research_tables.py --out <the screen's --out folder> [--stability-of madmom-dbn-pred-rfull]

Prints Markdown. Development only.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

import numpy as np

import beatlib

CORPORA = ["gtzan", "ballroom"]
NAMES = {
    "flux": "PLP on the app's flux (40 bands)",
    "flux-bass": "PLP on the flux, bass weighted up",
    "net-plp": "PLP on madmom's online network",
    "madmom-dbn": "madmom's online tracker",
    "madmom-dbn-pred": "madmom's tracker, each beat expected a period after the last",
}
ORDER = ["flux", "flux-bass", "net-plp", "madmom-dbn", "madmom-dbn-pred"]
RULE = "crossing"


def key(candidate: str, range_name: str, hops: int = 0, rule: str = RULE) -> str:
    if candidate.startswith("madmom-dbn"):
        return f"madmom-dbn-r{range_name}-la{hops}" + ("-pred" if candidate.endswith("-pred") else "")
    return f"{candidate}-r{range_name}-la{hops}-{rule}"


def load(out: Path, candidate: str, range_name: str, hops: int = 0, rule: str = RULE) -> dict[str, list[beatlib.TrackScore]]:
    return {corpus: beatlib.load_scores(out / f"{key(candidate, range_name, hops, rule)}-{corpus}.json") for corpus in CORPORA}


def pct(value: float) -> str:
    return f"{value * 100:.1f}"


def pooled_cmlt(scores: dict[str, list[beatlib.TrackScore]]) -> float:
    return float(np.mean([beatlib.pool(scores[c]).cmlt for c in CORPORA]))


def pooled_difference(a: dict[str, list[beatlib.TrackScore]], b: dict[str, list[beatlib.TrackScore]], metric: str = "cmlt", draws: int = 2000, seed: int = 1) -> tuple[float, float, float]:
    """The difference in a metric, the corpora weighing the same, with a 95 % interval from resampling each corpus's tracks."""
    rng = np.random.default_rng(seed)
    diffs = []
    for corpus in CORPORA:
        by_b = {s.name: s for s in b[corpus]}
        diffs.append(np.array([getattr(s, metric) - getattr(by_b[s.name], metric) for s in a[corpus] if s.name in by_b]))
    means = np.array([np.mean([d[rng.integers(0, len(d), len(d))].mean() for d in diffs]) for _ in range(draws)])
    return float(np.mean([d.mean() for d in diffs])), float(np.percentile(means, 2.5)), float(np.percentile(means, 97.5))


def error_ms(pool: beatlib.Pooled) -> str:
    return "-" if pool.median_error is None else f"{pool.median_error * 1000:+.0f}"


def full_range_table(out: Path) -> str:
    lines = [
        "| Candidate (full range) | GTZAN F / CMLt / AMLt | median error | Ballroom F / CMLt / AMLt | median error | pooled CMLt |",
        "|---|---|---|---|---|---|",
    ]
    for candidate in ORDER:
        scores = load(out, candidate, "full")
        g, b = beatlib.pool(scores["gtzan"]), beatlib.pool(scores["ballroom"])
        lines.append(f"| {NAMES[candidate]} | {pct(g.f)} / **{pct(g.cmlt)}** / {pct(g.amlt)} | {error_ms(g)} ms | {pct(b.f)} / **{pct(b.cmlt)}** / {pct(b.amlt)} | {error_ms(b)} ms | {pct(pooled_cmlt(scores))} |")
    return "\n".join(lines)


def difference_table(out: Path) -> str:
    best = max(ORDER, key=lambda c: pooled_cmlt(load(out, c, "full")))
    reference = load(out, best, "full")
    lines = [f"CMLt at the full range, each candidate minus the best ({NAMES[best]}), points, with the 95 % interval of the paired bootstrap over tracks:", "",
             "| Candidate | GTZAN | Ballroom | both, each corpus weighing the same |", "|---|---|---|---|"]
    for candidate in ORDER:
        if candidate == best:
            continue
        scores = load(out, candidate, "full")
        cells = []
        for corpus in CORPORA:
            d, low, high = beatlib.paired_bootstrap(scores[corpus], reference[corpus], "cmlt")
            cells.append(f"{d * 100:+.1f} [{low * 100:+.1f}, {high * 100:+.1f}]")
        d, low, high = pooled_difference(scores, reference)
        cells.append(f"{d * 100:+.1f} [{low * 100:+.1f}, {high * 100:+.1f}]")
        lines.append(f"| {NAMES[candidate]} | " + " | ".join(cells) + " |")
    return "\n".join(lines)


def ladder_table(out: Path) -> str:
    lines = ["| Candidate | range | GTZAN F / CMLt | Ballroom F / CMLt |", "|---|---|---|---|"]
    for candidate in ORDER:
        for range_name, label in (("full", "60-180 BPM"), ("40", "±40 %"), ("15", "±15 %")):
            scores = load(out, candidate, range_name)
            g, b = beatlib.pool(scores["gtzan"]), beatlib.pool(scores["ballroom"])
            lines.append(f"| {NAMES[candidate] if range_name == 'full' else ''} | {label if not candidate.startswith('madmom-dbn') else {'full': '55-215 BPM', '40': '±40 %', '15': '±15 %'}[range_name]} | {pct(g.f)} / {pct(g.cmlt)} | {pct(b.f)} / {pct(b.cmlt)} |")
    return "\n".join(lines)


def rule_table(out: Path) -> str:
    lines = ["| Candidate (full range) | rule | GTZAN F / CMLt | Ballroom F / CMLt |", "|---|---|---|---|"]
    for candidate in ("flux", "net-plp"):
        for rule, label in (("reference", "the reference code's"), ("crossing", "a peak must reach the cursor")):
            try:
                scores = load(out, candidate, "full", 0, rule)
            except FileNotFoundError:
                continue
            g, b = beatlib.pool(scores["gtzan"]), beatlib.pool(scores["ballroom"])
            lines.append(f"| {NAMES[candidate] if rule == 'reference' else ''} | {label} | {pct(g.f)} / {pct(g.cmlt)} | {pct(b.f)} / {pct(b.cmlt)} |")
    return "\n".join(lines)


def look_ahead_table(out: Path, candidate: str, range_name: str) -> str:
    lines = [f"| Look-ahead | what it is | GTZAN F / CMLt | Ballroom F / CMLt | pooled F |", "|---|---|---|---|---|"]
    for hops in (0, 1, 2, 4, 6, 10):
        try:
            scores = load(out, candidate, range_name, hops)
        except FileNotFoundError:
            continue
        g, b = beatlib.pool(scores["gtzan"]), beatlib.pool(scores["ballroom"])
        lines.append(f"| {hops} hops | {hops * 256 / 22050 * 1000:.0f} ms | {pct(g.f)} / {pct(g.cmlt)} | {pct(b.f)} / {pct(b.cmlt)} | {pct((g.f + b.f) / 2)} |")
    return "\n".join(lines)


def stability_table(out: Path, candidate: str, range_name: str) -> str:
    """Of the pulses issued at each stability (bins of 0.1), the share within 70 ms of an annotated beat."""
    right = np.zeros(11)
    total = np.zeros(11)
    for corpus in CORPORA:
        path = out / f"stability-{key(candidate, range_name, 0)}-{corpus}.json"
        if not path.exists():
            return "(no stability run)"
        for stabilities, were_right in json.loads(path.read_text(encoding="utf-8")):
            bins = np.minimum((np.asarray(stabilities) * 10).astype(int), 10)
            for b, ok in zip(bins, were_right):
                total[b] += 1
                right[b] += ok
    lines = ["| Stability | pulses | within 70 ms of a beat |", "|---|---|---|"]
    for b in range(11):
        if total[b]:
            label = "1.0" if b == 10 else f"{b / 10:.1f}-{(b + 1) / 10:.1f}"
            lines.append(f"| {label} | {int(total[b])} | {right[b] / total[b] * 100:.1f} % |")
    return "\n".join(lines)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", required=True)
    parser.add_argument("--look-ahead-of", default=None, help="candidate-range for the look-ahead table, e.g. flux-rfull (a PLP run with --look-aheads)")
    parser.add_argument("--stability-of", default=None, help="candidate-range for the stability table, e.g. madmom-dbn-pred-rfull")
    args = parser.parse_args()
    out = Path(args.out)
    print("**Each candidate, the full range, a beat read by the rule fixed before the run (the reference code's own rule is below)**\n")
    print(full_range_table(out))
    print("\n" + difference_table(out))
    print("\n**The range**\n")
    print(ladder_table(out))
    print("\n**How a beat is read off the pulse buffer**\n")
    print(rule_table(out))
    if args.look_ahead_of:
        candidate, range_name = args.look_ahead_of.rsplit("-r", 1)
        print(f"\n**The look-ahead: {NAMES[candidate]}, range {range_name}**\n")
        print(look_ahead_table(out, candidate, range_name))
    if args.stability_of:
        candidate, range_name = args.stability_of.rsplit("-r", 1)
        print(f"\n**The stability: {NAMES[candidate]}, range {range_name}: how often a beat it expects is right, by its stability**\n")
        print(stability_table(out, candidate, range_name))


if __name__ == "__main__":
    main()
