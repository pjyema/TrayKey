#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Checks madmom-beats.json, the live beat follower's model, on real tracks: the chain the app runs (the 22,050 Hz front end, the networks from the JSON alone, madmom's
online DBN) against madmom's own on the same audio, and both against the annotated beats.

    python verify-madmom-beats-export.py --export models --manifest <gtzan>\\manifest-beats.txt [--manifest <ballroom>\\manifest-beats.txt] --tracks 40 --out report.json

Per track: the largest and mean difference of the beat activation, the share of the DBN's beats that the two chains issue within 70 ms of each other, and each chain's F-measure and CMLt (mir_eval,
after its 5 s trim, through tools/research/beats/beatlib.py). Pooled at the end. madmom's chain hears the track as the beat screen did: at 22,050 Hz mono, which it resamples up. Dev-only.
"""
from __future__ import annotations

import argparse
import importlib.util
import json
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent


def load(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--export", required=True, type=Path, help="the folder madmom-beats.json is in")
    parser.add_argument("--manifest", action="append", required=True, help="a manifest of `audio | beats`, as the beat screen's")
    parser.add_argument("--tracks", type=int, default=40, help="tracks from each manifest, evenly spread")
    parser.add_argument("--out", type=Path, default=None)
    args = parser.parse_args()

    export = load("export_madmom_beats", HERE / "export-madmom-beats.py")
    beatlib = load("beatlib", HERE.parent / "research" / "beats" / "beatlib.py")
    run_screen = load("run_screen", HERE.parent / "research" / "beats" / "run_screen.py")
    from madmom.features.beats import DBNBeatTrackingProcessor, RNNBeatProcessor

    document = json.loads((args.export / "madmom-beats.json").read_text(encoding="utf-8"))
    networks, _ = export.load_networks()
    filterbank = export.madmom_frontend_filterbank()
    if export.cut_filterbank(filterbank) != document["bands"]:
        sys.exit("verify-madmom-beats-export: the bands in the file are not madmom's")
    online = RNNBeatProcessor(online=True, origin="online")

    rows = []
    for manifest in args.manifest:
        tracks = beatlib.read_manifest(manifest)
        picked = [tracks[i] for i in np.linspace(0, len(tracks) - 1, min(args.tracks, len(tracks))).astype(int)]
        for track in picked:
            try:
                audio = run_screen.load_audio(track.audio)
            except (RuntimeError, OSError):
                continue
            from madmom.audio.signal import Signal
            theirs = np.asarray(online(Signal(audio, sample_rate=22050)), dtype=np.float32)
            mine = export.reimplemented_activation(document, export.native_features(audio, filterbank))
            frames = min(len(theirs), len(mine))
            difference = np.abs(theirs[:frames] - mine[:frames])
            beats = {}
            for name, activation in (("madmom", theirs), ("export", mine)):
                beats[name] = np.asarray(DBNBeatTrackingProcessor(fps=100, online=True)(activation.astype(np.float64)), dtype=float)
            reference = beatlib.read_beats(track.beats)
            scores = {name: beatlib.score_track(track.name, reference, estimate) for name, estimate in beats.items()}
            agree = float(np.mean([np.abs(beats["madmom"] - b).min() <= 0.07 for b in beats["export"]])) if len(beats["madmom"]) and len(beats["export"]) else 0.0
            rows.append({"track": track.name, "corpus": Path(manifest).parent.name, "max_diff": float(difference.max()), "mean_diff": float(difference.mean()),
                         "agree": agree, "f_madmom": scores["madmom"].f, "f_export": scores["export"].f, "cmlt_madmom": scores["madmom"].cmlt, "cmlt_export": scores["export"].cmlt})
            print(f"{rows[-1]['corpus']}/{track.name}: activation max {rows[-1]['max_diff']:.3f} mean {rows[-1]['mean_diff']:.4f}, beats agree {agree:.2f}, F {scores['madmom'].f:.2f} -> {scores['export'].f:.2f}", flush=True)

    for corpus in sorted({r["corpus"] for r in rows}):
        group = [r for r in rows if r["corpus"] == corpus]
        print(f"{corpus}: {len(group)} tracks, activation mean difference {np.mean([r['mean_diff'] for r in group]):.4f} (largest {max(r['max_diff'] for r in group):.3f}), "
              f"beats within 70 ms of madmom's {np.mean([r['agree'] for r in group]) * 100:.1f} %, F {np.mean([r['f_madmom'] for r in group]) * 100:.1f} -> {np.mean([r['f_export'] for r in group]) * 100:.1f}, "
              f"CMLt {np.mean([r['cmlt_madmom'] for r in group]) * 100:.1f} -> {np.mean([r['cmlt_export'] for r in group]) * 100:.1f}")
    if args.out:
        args.out.write_text(json.dumps(rows, indent=1), encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
