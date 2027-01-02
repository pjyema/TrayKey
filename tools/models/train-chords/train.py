# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Trains one chord network and scores it on the pieces held out: train.py <run> --sets aam=.3,rubato=.2,... [--notes] [--steps 6000]

Each window teaches what its set knows: its chords, its key (--key), the bass and the pitch classes of its score (--aux), or a teacher's answers. With
--notes the network reads scores and not sound: it is the one that gives chords to the sets that have only notes (labels.py).
"""
import argparse
import json
import math
import time

import numpy as np
import torch
import torch.nn.functional as F

from corpora import FEATURES, NONE, ROOT, RUNS, X, Batches, load
from network import Harmony, normalise, rolls
from score import held_scores


def chord_loss(y, chord):
    """Cross-entropy where the chord is known; where only its root is, the chance of major or minor on that root, at half the weight."""
    logp = F.log_softmax(y.float(), 1)
    known, root = chord <= NONE, (chord >= ROOT) & (chord < ROOT + 12)
    whole = -logp.gather(1, torch.where(known, chord, 0).long()[:, None])[:, 0]
    r = torch.where(root, chord - ROOT, 0).long()[:, None]
    half = -torch.logaddexp(logp.gather(1, r), logp.gather(1, r + 12))[:, 0]
    return (whole * known + .5 * half * root).sum() / (known.sum() + .5 * root.sum()).clamp_min(1)


def key_loss(y, key):
    known = key != X
    return (F.cross_entropy(y.float(), torch.where(known, key, 0).long(), reduction="none") * known).sum() / known.sum().clamp_min(1)


def score_loss(y, roll):
    """The bass's pitch class (12: none) and the pitch classes sounding, where there is a score at all."""
    there, low, on = roll[:, :, 0] < 128, ((roll >> 2) & 1).bool(), (roll & 1).float()
    bass = torch.where(low.any(2), low.int().argmax(2) % 12, 12)
    pitch = on.reshape(*on.shape[:2], 8, 12).amax(2).transpose(1, 2)
    wrong = F.cross_entropy(y["bass"].float(), bass, reduction="none")
    wrong = wrong + 2 * F.binary_cross_entropy_with_logits(y["pitch"].float(), pitch, reduction="none").mean(1)
    return (wrong * there).sum() / there.sum().clamp_min(1)


def teacher_loss(y, soft):
    """Against a teacher's probabilities, stored as 0..255 and all zero where it has none; and the share of the frames where it has some."""
    total = soft.sum(2)
    there, p = total > 0, soft.float() / total.clamp_min(1)[..., None]
    wrong = -(p.transpose(1, 2) * F.log_softmax(y.float(), 1)).sum(1)
    return (wrong * there).sum() / there.sum().clamp_min(1), there.float().mean()


def augment(x, tuning, most=.45, colour=6., missing=24, noise=.5):
    """Stored frames [B, T, BINS] in another tuning, another colour, with bands missing and a noise floor. Whatever a recording's own tuning is, it
    ends up at most `most` semitones from its score."""
    n, t, f = x.shape
    d, x = x.device, x.float()
    shift = 3 * (tuning - (torch.rand(n, device=d) * 2 - 1) * most)                       # in bins of a third of a semitone
    at = torch.arange(f, device=d)[None] + shift[:, None]
    low = at.floor().clamp(0, f - 2).long()
    share = (at - low).clamp(0, 1)[:, None]
    x = x.gather(2, low[:, None].expand(n, t, f)) * (1 - share) + x.gather(2, (low + 1)[:, None].expand(n, t, f)) * share
    x = x + F.interpolate(torch.randn(n, 1, 9, device=d) * colour * 2.55, f, mode="linear", align_corners=True)
    floor = x.amax((1, 2), keepdim=True) - (25 + 45 * torch.rand(n, 1, 1, device=d)) * 2.55 + torch.randn(n, t, f, device=d) * 8
    x = torch.where(torch.rand(n, 1, 1, device=d) < noise, torch.maximum(x, floor), x)
    first = torch.randint(0, f, (n, 2), device=d)
    last, bins = first + torch.randint(0, missing + 1, (n, 2), device=d), torch.arange(f, device=d)[None, None]
    return x.masked_fill(((bins >= first[..., None]) & (bins < last[..., None])).any(1)[:, None], 0.)


def drummed(x, bank, share):
    """Stored frames with a drum track of drums.py laid over some of the windows, 12 dB under the music to 8 over it, each in its own colour."""
    n, t, f = x.shape
    d, x = x.device, x.float()
    pick, at = torch.randint(0, len(bank), (n,), device=d), torch.randint(0, bank.shape[1] - t + 1, (n,), device=d)
    drums = bank[pick[:, None], at[:, None] + torch.arange(t, device=d)].float() / 2.55
    drums = drums + F.interpolate(torch.randn(n, 1, 5, device=d) * 4, f, mode="linear", align_corners=True)
    music, drums = 10 ** (x / 25.5), 10 ** (drums / 10)                                  # powers add up, decibels do not
    gain = music.mean((1, 2), keepdim=True) / drums.mean((1, 2), keepdim=True) * 10 ** (2 * torch.rand(n, 1, 1, device=d) - 1.2)
    return torch.where(torch.rand(n, 1, 1, device=d) < share, 25.5 * torch.log10(music + gain * drums), x)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("run")
    p.add_argument("--sets", required=True, help="set=share,...")
    p.add_argument("--notes", action="store_true")
    p.add_argument("--steps", type=int, default=6000)
    p.add_argument("--batch", type=int, default=32)
    p.add_argument("--length", type=int, default=200, help="frames a window")
    p.add_argument("--lr", type=float, default=2e-3)
    p.add_argument("--seed", type=int, default=0)
    p.add_argument("--net", default="{}", help="Harmony's arguments as JSON")
    p.add_argument("--key", type=float, default=.3)
    p.add_argument("--aux", type=float, default=.3)
    p.add_argument("--drums", type=float, default=0, help="the share of the windows with a drum track over them (drums.py)")
    p.add_argument("--every", action="store_true", help="learn from the pieces held out too: no score can then be trusted")
    a = p.parse_args()

    RUNS.mkdir(parents=True, exist_ok=True)
    torch.manual_seed(a.seed)
    torch.backends.cudnn.benchmark = True
    shares = {k: float(v) for k, v in (s.split("=") for s in a.sets.split(","))}
    sets = [load(k, a.notes) for k in shares]
    print("answers of a teacher, found in the features:", [(s["kind"], h) for s in sets for h in s["soft"] if s["soft"][h] is not None], flush=True)
    net = Harmony("notes" if a.notes else "audio", **json.loads(a.net)).cuda()
    bank = torch.from_numpy(np.load(FEATURES / "drums.npy")).cuda() if a.drums else None
    batches = Batches(sets, shares, a.batch, a.length, a.seed, a.every)
    opt = torch.optim.AdamW(net.parameters(), a.lr, weight_decay=.02, betas=(.9, .98), fused=True)
    warm = torch.optim.lr_scheduler.LambdaLR(opt, lambda s: min(1, (s + 1) / 300) * .5 * (1 + math.cos(math.pi * s / a.steps)) + 1e-3)
    kept, began, seen = {k: v.detach().clone() for k, v in net.state_dict().items()}, time.time(), []
    for step in range(a.steps):
        x, chord, key, roll, soft_chord, soft_key, tuning = batches.next()
        if a.drums:
            x = drummed(x, bank, a.drums)
        with torch.autocast("cuda", torch.bfloat16):
            y = net(rolls(x) if a.notes else normalise(augment(x, tuning)))
        taught, share = teacher_loss(y["chord"], soft_chord)
        loss = (1 - share) * chord_loss(y["chord"], chord) + share * taught + a.key * key_loss(y["key"], key)
        loss = loss + a.key * teacher_loss(y["key"], soft_key)[0] + a.aux * score_loss(y, roll)
        opt.zero_grad(set_to_none=True)
        loss.backward()
        torch.nn.utils.clip_grad_norm_(net.parameters(), 1.)
        opt.step()
        warm.step()
        with torch.no_grad():                                                            # what is kept is the running average of the weights
            for name, v in net.state_dict().items():
                kept[name].lerp_(v, 1 - min(.999, (step + 1) / (step + 20)))
        seen.append(loss.detach())
        if step % 500 == 499:
            print(f"{step + 1} loss {float(torch.stack(seen).mean()):.3f} {time.time() - began:.0f} s", flush=True)
            seen = []
    net.load_state_dict(kept)
    torch.save(dict(net=kept, args=vars(a)), RUNS / f"{a.run}.pt")
    if not a.every:
        print(a.run, held_scores([net.eval()], sets, rolls if a.notes else normalise))


if __name__ == "__main__":
    main()
