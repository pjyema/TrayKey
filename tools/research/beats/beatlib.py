# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Shared pieces of the beat screen: manifests, beat files, the scores and the pooling.

Development only: the app never runs it. Everything here is judged by `mir_eval`, which this repository's C# scorer equals to 1e-9
(`mireval_fixtures.py`), so a number from here is the number `--eval --beats` gives.
"""
from __future__ import annotations

import json
import warnings
from dataclasses import dataclass
from pathlib import Path

import mir_eval
import numpy as np

TRIM_SECONDS = 5.0          # mir_eval's own: beats before 5 s are not scored
WINDOW = 0.07               # the F-measure's tolerance


@dataclass(frozen=True)
class Track:
    """One manifest line: the audio, and the annotated beats."""
    name: str
    audio: Path
    beats: Path


def read_manifest(path: str | Path) -> list[Track]:
    """`audio | beats` lines, the paths relative to the manifest (the format `--eval --beats` reads)."""
    path = Path(path)
    tracks = []
    for line in path.read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        audio, reference = (part.strip() for part in line.split("|", 1))
        tracks.append(Track(Path(audio).stem, (path.parent / audio).resolve(), (path.parent / reference).resolve()))
    names = [t.name for t in tracks]
    if len(set(names)) != len(names):
        raise ValueError(f"{path}: two tracks have the same file name; results are kept by name")          # the estimates and the paired bootstrap pair tracks by it
    return tracks


def read_beats(path: str | Path) -> np.ndarray:
    """A `.beats` file: the time first on each line, anything after it ignored."""
    times = []
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        parts = line.split()
        if parts:
            times.append(float(parts[0]))
    return np.sort(np.asarray(times, dtype=np.float64))


def annotated_tempo(beats: np.ndarray) -> float:
    """The tempo the annotation has, in BPM: from the median inter-beat interval (the oracle of the tempo ranges screened)."""
    if len(beats) < 3:
        return 120.0
    return 60.0 / float(np.median(np.diff(beats)))


@dataclass(frozen=True)
class TrackScore:
    """What one track scored, and what the follower said about itself."""
    name: str
    f: float
    cmlc: float
    cmlt: float
    amlc: float
    amlt: float
    median_error: float | None          # estimated minus reference, seconds, over the reference beats that an estimate came within the window of; positive is late
    estimated: int
    reference: int


def score_track(name: str, reference: np.ndarray, estimate: np.ndarray) -> TrackScore:
    """The estimate scored against the reference, by mir_eval, after its trim of the first five seconds. A reference with nothing left after the trim scores zero (mir_eval would raise): none of the corpora has one."""
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        ref = mir_eval.beat.trim_beats(np.asarray(reference, dtype=float), TRIM_SECONDS)
        est = mir_eval.beat.trim_beats(np.asarray(estimate, dtype=float), TRIM_SECONDS)
        if len(ref) == 0:
            return TrackScore(name, 0, 0, 0, 0, 0, None, len(est), 0)
        scores = mir_eval.beat.evaluate(reference, estimate) if len(est) else {}
    errors = signed_errors(ref, est)
    return TrackScore(
        name, float(scores.get("F-measure", 0.0)), float(scores.get("Correct Metric Level Continuous", 0.0)), float(scores.get("Correct Metric Level Total", 0.0)),
        float(scores.get("Any Metric Level Continuous", 0.0)), float(scores.get("Any Metric Level Total", 0.0)),
        float(np.median(errors)) if len(errors) else None, len(est), len(ref))


def signed_errors(ref: np.ndarray, est: np.ndarray) -> np.ndarray:
    """For each reference beat the nearest estimate within the window, estimate minus reference."""
    if len(est) == 0:
        return np.zeros(0)
    index = np.searchsorted(est, ref)
    left = est[np.clip(index - 1, 0, len(est) - 1)] - ref
    right = est[np.clip(index, 0, len(est) - 1)] - ref
    nearest = np.where(np.abs(left) <= np.abs(right), left, right)
    return nearest[np.abs(nearest) <= WINDOW]


@dataclass(frozen=True)
class Pooled:
    """Tracks pooled: each track once."""
    tracks: int
    f: float
    cmlt: float
    amlt: float
    median_error: float | None


def pool(scores: list[TrackScore]) -> Pooled:
    errors = [s.median_error for s in scores if s.median_error is not None]
    return Pooled(len(scores), float(np.mean([s.f for s in scores])), float(np.mean([s.cmlt for s in scores])),
                  float(np.mean([s.amlt for s in scores])), float(np.median(errors)) if errors else None)


def paired_bootstrap(a: list[TrackScore], b: list[TrackScore], metric: str = "cmlt", draws: int = 2000, seed: int = 1) -> tuple[float, float, float]:
    """The difference in a metric (a minus b) over the same tracks, with a 95 % interval from resampling the tracks."""
    by_b = {s.name: s for s in b}
    pairs = [(s, by_b[s.name]) for s in a if s.name in by_b]
    diff = np.array([getattr(p[0], metric) - getattr(p[1], metric) for p in pairs])
    rng = np.random.default_rng(seed)
    n = len(diff)
    means = np.array([diff[rng.integers(0, n, n)].mean() for _ in range(draws)])
    return float(diff.mean()), float(np.percentile(means, 2.5)), float(np.percentile(means, 97.5))


def save_scores(path: str | Path, scores: list[TrackScore]) -> None:
    """Scores as JSON: file names and numbers, never audio."""
    Path(path).write_text(json.dumps([s.__dict__ for s in scores], indent=1), encoding="utf-8", newline="\n")


def load_scores(path: str | Path) -> list[TrackScore]:
    return [TrackScore(**row) for row in json.loads(Path(path).read_text(encoding="utf-8"))]
