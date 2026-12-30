# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Labels FMA large's clips with a pair of trained networks, for the students to learn from: train.py --teacher.

    teacher.py <out.npz> <own run> <S-KEY run> [--weights 0.57,0.48]

The pair is the networks trained here and nothing else, so no other model's answers, and no other model's licence, reach the students.
"""
import argparse

import numpy as np
import torch
import torch.nn.functional as F

from corpora import BINS, FEATURES, RUNS, SKEY_BINS, frames, table
from networks import PitchNet, load_skey, normalise, skey_input, skey_logits


def weights(run):
    return torch.load(RUNS / f"{run}.pt", map_location="cpu", weights_only=True)["net"]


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
    p.add_argument("own")
    p.add_argument("skey")
    p.add_argument("--weights", default="0.57,0.48")
    args = p.parse_args()
    own_weight, skey_weight = map(float, args.weights.split(","))

    own = PitchNet().cuda().eval()
    own.load_state_dict(weights(args.own))

    def run_own(x, _):
        with torch.autocast("cuda", torch.bfloat16):
            return own(normalise(x))

    names, a = answers("fmalarge", BINS, 256, run_own)
    _, chroma, order = load_skey()
    chroma.load_state_dict(weights(args.skey))
    chroma.eval()
    others, b = answers("skey-fmalarge", SKEY_BINS, 48, lambda x, peak: skey_logits(chroma, order, skey_input(x, peak)[:, :, :84]), peaks=True)
    assert names == others
    z = own_weight * a + skey_weight * b
    q = np.exp(z - z.max(1, keepdims=True))
    q /= q.sum(1, keepdims=True)
    np.savez(args.out, names=np.array(names), probs=q.astype(np.float32))
    print(f"{len(q)} clips, mean top probability {q.max(1).mean():.3f}, minor {(q.argmax(1) >= 12).mean():.3f}")


if __name__ == "__main__":
    main()
