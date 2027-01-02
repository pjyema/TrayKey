# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Scores networks on the pieces held out of their training: score.py <run>[+<run>...] <set> [...]

A set's score is the share of its time on the right major or minor chord, as mir_eval counts it. Joined runs answer together, as a teacher does.
"""
import sys

import numpy as np

from corpora import X, load, score, trained, viterbi, whole
from network import normalise, rolls

CHANGE = 1.                                         # what a change of chord costs in the path, as in traykey-chords-crf.json


def answers(nets, frames, prepare, heads=("chord", "key")):
    """The networks' mean log-probabilities for a whole piece."""
    each = [whole(net, frames, prepare, heads) for net in nets]
    return {h: sum(y[h] for y in each) / len(each) for h in heads}


def held_scores(nets, sets, prepare):
    out = []
    for s in sets:
        right = scored = root = key_right = keyed = 0
        for t in (t for t in s["table"] if t["held"]):
            part = slice(t["offset"], t["offset"] + t["frames"])
            y = answers(nets, np.asarray(s["frames"][part]), prepare)
            a, b, c = score(viterbi(y["chord"], CHANGE), s["chord"][part])
            right, scored, root = right + a, scored + b, root + c
            key = s["key"][part]
            key_right, keyed = key_right + int((y["key"].argmax(1) == key).sum()), keyed + int((key != X).sum())
        said = [f"{name} {a / b:.3f}" for name, a, b in (("major-minor", right, scored), ("root", root, scored), ("key", key_right, keyed)) if b]
        out += [f"{s['kind']}: {', '.join(said)}"] if said else []
    return "; ".join(out)


if __name__ == "__main__":
    made = [trained(run) for run in sys.argv[1].split("+")]
    print(sys.argv[1], held_scores([net.cuda() for net, _ in made], [load(k, made[0][1]) for k in sys.argv[2:]], rolls if made[0][1] else normalise))
