# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Labels a set with trained networks, for a student to learn from: teacher.py <set> <run>[+<run>...] -> soft-<set>-chord.npy and -key.npy

They are networks trained here, so no other model's answers, and no other model's licence, reach the student. Their answers are averaged. What people
have labelled in the set, its chords or its keys, is left to them. train.py learns from these files wherever it finds them: delete them to do without.
"""
import sys

import numpy as np
import torch

from corpora import FEATURES, X, load, trained
from network import normalise

CLASSES = dict(chord=25, key=24)


@torch.inference_mode()
def main():
    kind, runs = sys.argv[1:3]
    nets, s = [trained(run)[0].cuda() for run in runs.split("+")], load(kind)
    heads = {h: n for h, n in CLASSES.items() if (s[h] == X).all()}
    made = {h: FEATURES / f"soft-{kind}-{h}.npy" for h in heads}
    out = {h: np.lib.format.open_memmap(f"{made[h]}.part", "w+", np.uint8, (len(s["frames"]), n)) for h, n in heads.items()}
    for length in sorted({t["frames"] for t in s["table"]}):
        places = [t["offset"] for t in s["table"] if t["frames"] == length]
        for i in range(0, len(places), 32):
            some = places[i:i + 32]
            x = np.zeros((len(some), length + length % 2, s["frames"].shape[1]), np.uint8)              # the network reads frames in pairs
            x[:, :length] = np.stack([s["frames"][o:o + length] for o in some])
            x, total = torch.from_numpy(x).cuda(), dict.fromkeys(heads, 0)
            with torch.autocast("cuda", torch.bfloat16):
                for net in nets:
                    y = net(normalise(x))
                    total = {h: total[h] + y[h].float().softmax(1) for h in heads}
            for h in heads:
                p = (total[h].transpose(1, 2) / len(nets) * 255).round().to(torch.uint8).cpu().numpy()
                for o, row in zip(some, p):
                    out[h][o:o + length] = row[:length]
    for h in heads:
        out.pop(h).flush()
        made[h].with_name(f"{made[h].name}.part").replace(made[h])
    print(f"{kind}: {len(s['table'])} pieces labelled by {runs}: {' and '.join(heads)}")


if __name__ == "__main__":
    main()
