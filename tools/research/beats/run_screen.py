# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Runs the beat screen: each live beat tracker over each corpus, scored by mir_eval after its trim of the first 5 s.

    python run_screen.py --candidates flux,flux-bass,net-plp,madmom-dbn --ranges full,40,15 --corpus gtzan=<manifest> --corpus ballroom=<manifest> --cache <dir> --out <dir> --jobs 12
    python run_screen.py --candidates flux --ranges full --look-aheads 0,1,2,4,6,10 --stability ...        # look-ahead and stability, for the winner

Every track is heard at 22,050 Hz mono, as the app hears it, and each tracker is given only the past. Candidates:

    flux         the real-time PLP on the app's own onset flux (flux.py), the local average looking back only
    flux-bass    the same, the bands under 150 Hz weighted up (twice)
    net-plp      the real-time PLP on madmom's online beat network (`RNNBeatProcessor(online=True)`, 100 frames a second)
    madmom-dbn   madmom's own online tracker: that network and a forward-only DBN

Ranges: `full` (60-180 BPM for the PLP, madmom's 55-215), or `40` and `15` for ±40 % and ±15 % round the annotated tempo (an oracle).
Each (candidate, range, look-ahead, rule, corpus) writes `<out>/<candidate>-r<range>-la<hops>[-<rule>]-<corpus>.json`: the per-track scores (names and numbers, never audio), and
`...-estimates.json` beside it: the beat times it issued, so that a result can be rescored (with a constant offset) without running it again. With `--stability` each pulse's stability
and whether it fell within 70 ms of an annotated beat go to `stability-...json`. Development only.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import time
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

import beatlib

HOP_SECONDS = 256 / 22050                  # a look-ahead hop: the app's flux frame
SAMPLE_RATE = 22050


def load_audio(path: Path) -> np.ndarray:
    """The track at 22,050 Hz mono, float32."""
    import soundfile as sf
    from scipy.signal import resample_poly
    x, rate = sf.read(str(path), dtype="float32", always_2d=True)
    x = x.mean(axis=1)
    if rate != SAMPLE_RATE:
        from math import gcd
        g = gcd(rate, SAMPLE_RATE)
        x = resample_poly(x, SAMPLE_RATE // g, rate // g).astype(np.float32)
    return x


def net_activation(audio: np.ndarray, cache: Path, name: str) -> np.ndarray:
    """
    madmom's online beat network on the track, 100 frames a second; cached, since it takes a second or two. The frames' window ends at the frame (`origin="online"`, madmom's own way of
    simulating a live stream): its default centres the window on the frame, which hears 23 ms of audio that has not arrived. (The first runs of the screen had that default; they are not the numbers.)
    """
    path = cache / f"netc-{name}.npy"
    if path.exists():
        return np.load(path)
    from madmom.audio.signal import Signal
    from madmom.features.beats import RNNBeatProcessor
    activation = np.asarray(RNNBeatProcessor(online=True, origin="online")(Signal(audio, sample_rate=SAMPLE_RATE)), dtype=np.float32)
    np.save(path, activation)
    return activation


def theta_for(range_name: str, tempo: float):
    import plp
    return plp.theta_around(None, None) if range_name == "full" else plp.theta_around(tempo, int(range_name) / 100)


def run_plp(activation: np.ndarray, frame_seconds: float, centre_seconds: float, theta, look_ahead_hops: int, rule: str):
    """
    The PLP over a recording: the beat times it means (the frame's centre, and the look-ahead), and, when asked, each pulse's stability. Known, and left: the pulse buffer's cursor sits one frame past
    its newest value, so a beat is really `1 + look-ahead` frames on from the frame that declares it; the times here count `look-ahead` (11.6 ms early on the flux, 10 ms on the network). The PLP is not
    the adopted tracker (docs/research/tempo-and-beat.md), and the F-measure's 70 ms hides it.
    """
    import plp
    framerate = 1.0 / frame_seconds
    look_frames = round(look_ahead_hops * HOP_SECONDS * framerate)
    tracker = plp.RealTimePlp(framerate, theta, lookahead=look_frames, rule=rule)
    times, stabilities = [], []
    for i, value in enumerate(activation):
        frame = tracker.process(float(value))
        if frame.beat:
            times.append(i * frame_seconds + centre_seconds + look_frames * frame_seconds)
            stabilities.append(frame.stability)
    return np.array(times), np.array(stabilities)


def run_madmom_dbn(activation: np.ndarray, range_name: str, tempo: float) -> np.ndarray:
    from madmom.features.beats import DBNBeatTrackingProcessor
    if range_name == "full":
        low, high = 55.0, 215.0
    else:
        share = int(range_name) / 100
        low, high = max(30.0, tempo * (1 - share)), min(300.0, tempo * (1 + share))
    return np.asarray(DBNBeatTrackingProcessor(min_bpm=low, max_bpm=high, fps=100, online=True)(activation), dtype=float)


def extrapolate(events: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """
    The beats a light could be given in advance from a tracker that reports each beat as it happens: after each event, the next beat one period on (the median of the last four intervals),
    and how steady those intervals were (1 minus five times their spread over their mean, not under 0): the stability of the prediction.
    """
    times, steadiness = [], []
    for n in range(2, len(events)):
        recent = np.diff(events[max(0, n - 4):n + 1])
        period = float(np.median(recent))
        spread = float(np.std(recent) / np.mean(recent)) if recent.mean() > 0 else 1.0
        times.append(events[n] + period)
        steadiness.append(max(0.0, 1.0 - 5.0 * spread))
    order = np.argsort(times, kind="stable")          # a long period after a short one can put a prediction before the one it follows: scorers want them in order
    return np.array(times)[order], np.array(steadiness)[order]


def make_entry(name: str, reference: np.ndarray, trimmed: np.ndarray, estimate: np.ndarray, pulses, stability: bool) -> dict:
    """One configuration's result for a track: its score, the beat times it issued, and (with --stability) each pulse's stability and whether it was right."""
    entry = {"score": beatlib.score_track(name, reference, estimate).__dict__, "estimate": np.round(estimate, 4).tolist()}
    if stability and pulses is not None and len(estimate):
        kept = estimate >= beatlib.TRIM_SECONDS
        nearest = np.abs(estimate[kept, None] - trimmed[None, :]).min(axis=1) if len(trimmed) else np.full(kept.sum(), np.inf)
        entry["stability"] = [pulses[kept].tolist(), (nearest <= beatlib.WINDOW).tolist()]
    return entry


def one_track(job: tuple) -> dict:
    """Every configuration for one track: the audio is read once, the activations made once."""
    track, candidates, ranges, look_aheads, rules, stability, cache_dir = job
    track = beatlib.Track(*track)
    reference = beatlib.read_beats(track.beats)
    tempo = beatlib.annotated_tempo(reference)
    try:
        audio = load_audio(track.audio)
    except (RuntimeError, OSError) as error:          # GTZAN's jazz.00054 is the known damaged file: neither libsndfile nor ffmpeg opens it (soundfile's own error is a RuntimeError)
        return {"name": track.name, "results": {}, "skipped": f"{type(error).__name__}: {error}"}
    cache = Path(cache_dir)
    cache.mkdir(parents=True, exist_ok=True)
    results: dict[str, dict] = {}
    activations: dict[str, tuple[np.ndarray, float, float]] = {}
    trimmed = reference[reference >= beatlib.TRIM_SECONDS]
    source = {"flux": "flux", "flux-bass": "flux-bass", "net-plp": "net", "madmom-dbn": "net"}
    for candidate in candidates:
        which = source[candidate]
        if which not in activations:
            if which == "net":
                digest = hashlib.sha1(str(track.audio).encode()).hexdigest()[:10]
                activations[which] = (net_activation(audio, cache, f"{track.name}-{digest}"), 0.01, 0.0)
            else:
                import flux
                app = flux.AppFlux(SAMPLE_RATE, bass_weight=2.0 if which == "flux-bass" else 1.0)
                # frame f covers samples f*256 .. f*256+1024: its centre is 512 samples in
                activations[which] = (app.activation(audio), 1.0 / app.frames_per_second, 512 / SAMPLE_RATE)
        for range_name in ranges:
            for hops in look_aheads:
                for rule in (["-"] if candidate == "madmom-dbn" else rules):
                    key = f"{candidate}-r{range_name}-la{hops}" + ("" if rule == "-" else f"-{rule}")
                    if candidate == "madmom-dbn":
                        if hops:
                            continue
                        events = run_madmom_dbn(activations[which][0], range_name, tempo)
                        # The tracker's own beats, and the beats a light could have been given before they happened: after each, the next one a period on.
                        predicted, steadiness = extrapolate(events)
                        for name, estimate, pulses in ((key, events, None), (key + "-pred", predicted, steadiness)):
                            results[name] = make_entry(track.name, reference, trimmed, estimate, pulses, stability)
                        continue
                    activation, frame_seconds, centre = activations[which]
                    estimate, pulses = run_plp(activation, frame_seconds, centre, theta_for(range_name, tempo), hops, rule)
                    results[key] = make_entry(track.name, reference, trimmed, estimate, pulses, stability)
    return {"name": track.name, "results": results}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--candidates", default="flux,flux-bass,net-plp,madmom-dbn")
    parser.add_argument("--ranges", default="full,40,15")
    parser.add_argument("--look-aheads", default="0", help="hops of 11.6 ms, comma separated")
    parser.add_argument("--rules", default="reference,crossing", help="how a beat is read off the pulse buffer: the reference code's, or one that wants a peak to have been near the cursor")
    parser.add_argument("--corpus", action="append", required=True, help="name=manifest")
    parser.add_argument("--cache", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--limit", type=int, default=0, help="the first N tracks of each corpus, for a quick look")
    parser.add_argument("--jobs", type=int, default=8)
    parser.add_argument("--stability", action="store_true", help="also write each pulse's stability and whether it was right")
    args = parser.parse_args()
    candidates = args.candidates.split(",")
    ranges = args.ranges.split(",")
    look_aheads = [int(v) for v in args.look_aheads.split(",")]
    rules = args.rules.split(",")
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)

    for corpus_arg in args.corpus:
        corpus, manifest = corpus_arg.split("=", 1)
        tracks = beatlib.read_manifest(manifest)[:args.limit or None]
        jobs = [((t.name, t.audio, t.beats), candidates, ranges, look_aheads, rules, args.stability, args.cache) for t in tracks]
        started = time.time()
        skipped = 0
        collected: dict[str, list[beatlib.TrackScore]] = {}
        estimates: dict[str, dict[str, list]] = {}
        pulses: dict[str, list] = {}
        with ProcessPoolExecutor(max_workers=args.jobs) as pool:
            for i, result in enumerate(pool.map(one_track, jobs, chunksize=2), 1):
                if "skipped" in result:
                    skipped += 1
                    print(f"{corpus}: {result['name']} could not be read and is left out: {result['skipped']}", flush=True)
                for key, entry in result["results"].items():
                    collected.setdefault(key, []).append(beatlib.TrackScore(**entry["score"]))
                    estimates.setdefault(key, {})[result["name"]] = entry["estimate"]
                    if "stability" in entry:
                        pulses.setdefault(key, []).append(entry["stability"])
                if i % 50 == 0 or i == len(jobs):
                    print(f"{corpus}: {i}/{len(jobs)} tracks, {time.time() - started:.0f} s", flush=True)
        if skipped > max(1, len(jobs) // 200):
            raise SystemExit(f"{corpus}: {skipped} of {len(jobs)} tracks could not be read: that is a fault, not a damaged file")
        for key, scores in collected.items():
            beatlib.save_scores(out / f"{key}-{corpus}.json", scores)
        for key, per_name in estimates.items():
            (out / f"{key}-{corpus}-estimates.json").write_text(json.dumps(per_name), encoding="utf-8", newline="\n")
        for key, per_track in pulses.items():
            (out / f"stability-{key}-{corpus}.json").write_text(json.dumps(per_track), encoding="utf-8", newline="\n")
        print(f"{corpus}: wrote {len(collected)} configurations to {out}", flush=True)


if __name__ == "__main__":
    main()
