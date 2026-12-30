# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Labels FMA large's clips with trained networks, for the students to learn from: train.py --teacher.

    teacher.py <out.npz> <run>=<weight> ...

Their log-probabilities are added up with those weights. They are networks trained here on songs' labels and nothing else, so no other model's
answers, and no other model's licence, reach the students.
"""
import argparse

import numpy as np
import torch
import torch.nn.functional as F

from corpora import BINS, FEATURES, FINE_BINS, RUNS, frames, table
from networks import Chroma, FineNet, PitchNet, fine_input, normalise


KINDS = dict(own=PitchNet, fine=FineNet, chroma=Chroma)


def trained(run):
    """-> what train.py made of a run: its kind, and the network ready to answer"""
    saved = torch.load(RUNS / f"{run}.pt", map_location="cpu", weights_only=True)
    net = KINDS[saved["kind"]]()
    net.load_state_dict(saved["net"])
    return saved["kind"], net.eval()


def answers(name, bins, batch, run, peaks=False):
    """What a network says of each whole clip: log-probabilities [clips, 24]."""
    clips, stored = table(name), frames(name, bins)
    peak = np.memmap(FEATURES / f"{name}.peak", np.float32, "r") if peaks else None
    offset, length = np.array([t["offset"] for t in clips]), np.array([t["frames"] for t in clips])
    out = np.zeros((len(clips), 24), np.float32)
    for n in np.unique(length):
        w = np.flatnonzero(length == n)
        for s in range(0, len(w), batch):
            i = w[s:s + batch]
            x = torch.from_numpy(np.stack([stored[o:o + n] for o in offset[i]])).cuda()
            p = torch.from_numpy(np.stack([peak[o:o + n] for o in offset[i]])).cuda() if peaks else None
            out[i] = F.log_softmax(run(x, p).float(), 1).cpu().numpy()
    return [t["name"] for t in clips], out


@torch.inference_mode()
def main():
    p = argparse.ArgumentParser()
    p.add_argument("out")
    p.add_argument("runs", nargs="+")
    args = p.parse_args()

    total, names = 0, None
    for run, weight in (r.split("=") for r in args.runs):
        kind, net = trained(run)
        net.cuda()

        def hear(x, peak):
            # The 84 rows from the bottom, not fine_rows: it is how the shipped pair's clips were labelled.
            with torch.autocast("cuda", torch.bfloat16, enabled=kind == "own"):
                return net(normalise(x) if kind == "own" else fine_input(x, peak)[:, :, :84])

        clips, a = answers("fmalarge", BINS, 256, hear) if kind == "own" else answers("fine-fmalarge", FINE_BINS, 48, hear, peaks=True)
        assert names in (None, clips)
        names, total = clips, total + float(weight) * a
    q = np.exp(total - total.max(1, keepdims=True))
    q /= q.sum(1, keepdims=True)
    np.savez(args.out, names=np.array(names), probs=q.astype(np.float32))
    print(f"{len(q)} clips, mean top probability {q.max(1).mean():.3f}, minor {(q.argmax(1) >= 12).mean():.3f}")


if __name__ == "__main__":
    main()
