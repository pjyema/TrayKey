# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Checks `plp.RealTimePlp` against `groupmm/real_time_plp`'s own `realtimeplp.py` (MIT; clone it and point `PLP_DIR` at it, the commit is in the README): the same activations through both,
frame for frame. They must agree on every beat, to a frame, on the tempo, and on the stability and the pulse buffer to 1e-9.

    python check_plp.py [--frames 1500]

Development only.
"""
from __future__ import annotations

import argparse
import os
import sys

import numpy as np

if "PLP_DIR" not in os.environ:
    raise SystemExit("Set PLP_DIR to a clone of groupmm/real_time_plp (the commit is in the README).")
sys.path.insert(0, os.environ["PLP_DIR"])
import realtimeplp as reference                                    # noqa: E402

from plp import RealTimePlp                                        # noqa: E402


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--frames", type=int, default=1500)
    parser.add_argument("--framerate", type=float, default=22050 / 256)
    args = parser.parse_args()

    rng = np.random.default_rng(7)
    framerate = args.framerate
    t = np.arange(args.frames) / framerate
    # A pulse train at 126 BPM that changes to 100 BPM halfway, with noise: it has beats, a tempo change and some mess.
    phase = np.where(t < t[-1] / 2, t * 126 / 60, (t[-1] / 2 * 126 / 60) + (t - t[-1] / 2) * 100 / 60)
    activation = np.clip(np.cos(2 * np.pi * phase) ** 8 + rng.normal(0, 0.05, len(t)), 0, None)

    theta = np.arange(60, 181)
    tempogram = reference.Tempogram(N_time=6, framerate=framerate, Theta=theta)
    pulse = reference.PredominantLocalPulse(N_time=6, framerate=framerate, Theta=theta)
    mine = RealTimePlp(framerate, theta)

    beats_ref, beats_mine, worst_stability, worst_buffer, tempo_differs = [], [], 0.0, 0.0, 0
    for i, value in enumerate(activation):
        x = tempogram.process(np.array([value]))
        buffer = pulse.process(x)
        detected = pulse.detect_beat(buffer)
        frame = mine.process(float(value))
        if detected:
            beats_ref.append(i)
        if frame.beat:
            beats_mine.append(i)
        worst_buffer = max(worst_buffer, float(np.abs(buffer - mine.pulse).max()))
        worst_stability = max(worst_stability, abs(pulse.stability - frame.stability))
        tempo_differs += int(pulse.current_tempo != frame.tempo)

    print(f"{len(beats_ref)} beats in the reference, {len(beats_mine)} in this one; equal: {beats_ref == beats_mine}")
    print(f"largest difference in the pulse buffer {worst_buffer:.2e}, in the stability {worst_stability:.2e}, frames with another tempo: {tempo_differs}")
    if beats_ref != beats_mine or worst_buffer > 1e-9 or worst_stability > 1e-9 or tempo_differs:
        raise SystemExit("They differ.")


if __name__ == "__main__":
    main()
