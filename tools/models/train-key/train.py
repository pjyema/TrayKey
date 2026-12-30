# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Trains one network, and saves what it answers on the songs of the fold it did not hear.

    train.py own  <name> --fold K                          PitchNet from nothing, on the labelled songs
    train.py skey <name> --fold K                          S-KEY's ChromaNet from Deezer's weights, on the labelled songs
    train.py own|skey <name> --fold K --teacher <labels>   the same recipe with FMA large's clips, labelled by teacher.py, beside the songs

K is 0 to 4; 5 holds nothing out. The windows are cut as the app hears them: 15 s, or shorter as while the first 15 s fill.
"""
import argparse
import time

import numpy as np
import torch
import torch.nn as nn
import torch.nn.functional as F

from corpora import (BINS, CORPUS_SHARE, FEATURES, FOLDS, LABELLED, OWN_WINDOW, RUNS, SKEY_BINS, SKEY_WINDOW, Average, ClipStream, frames, labelled,
                     own_span, reading_times, skey_span, soft_target, warm_cosine)
from networks import PitchNet, load_skey, normalise, skey_input, skey_logits

OWN = dict(steps=3000, batch=128, rate=2e-3, decay=0.05, block_drop=0.2, drop=0.3, detune=20.0, eq=6.0, mask=12, short=0.65, average=0.999)
OWN_STUDENT = dict(OWN, steps=8000, batch=192, decay=0.02, block_drop=0.1, drop=0.2, clips=0.6)
SKEY = dict(steps=8000, batch=48, rate=2e-3, decay=0.01, eq=6.0, mask=4, short=0.4, average=0.998)
SKEY_STUDENT = dict(SKEY, batch=64, clips=0.6)
SPREAD = 0.1                                            # how much of a label goes to the keys next to it


def rotate_labels(y, up):
    """The labels of music moved up by some semitones, per row."""
    pc = torch.arange(24, device=y.device)
    return torch.gather(y, 1, (pc % 12 - up[:, None]) % 12 + 12 * (pc // 12))


def augment(x, y, cfg):
    """PitchNet's stored frames [B, T, BINS]: transposed, detuned, equalised and masked at random -> its input and the labels that go with it."""
    n, t, _ = x.shape
    dev = x.device
    up = torch.randint(-5, 7, (n,), device=dev)
    idx = torch.arange(BINS, device=dev)[None] - 3 * up[:, None]
    x = torch.gather(x, 2, idx.clamp(0, BINS - 1)[:, None].expand(-1, t, -1)).float()
    y = rotate_labels(y, up)

    # Half the windows a fraction of a semitone off, by interpolation between thirds of one.
    d = (torch.randn(n, 1, 1, device=dev) * cfg["detune"] / 33.33).clamp(-1, 1) * (torch.rand(n, 1, 1, device=dev) < 0.5)
    above, below = torch.cat([x[..., :1], x[..., :-1]], 2), torch.cat([x[..., 1:], x[..., -1:]], 2)
    x = x * (1 - d.abs()) + above * d.clamp_min(0) + below * (-d).clamp_min(0)
    x = x + F.interpolate(torch.randn(n, 1, 7, device=dev) * cfg["eq"] * 2.55, BINS, mode="linear", align_corners=True)
    z = normalise(x.clamp(0, 255))

    start = torch.randint(0, t, (n, 1), device=dev)
    width = torch.randint(0, max(1, int(min(6, t * 0.2))) + 1, (n, 1), device=dev)
    at = torch.arange(t, device=dev)[None]
    z = z.masked_fill(((at >= start) & (at < start + width))[:, None, None, :], 0.0)
    low = torch.randint(0, BINS, (n, 2), device=dev)
    width = torch.randint(0, cfg["mask"] + 1, (n, 2), device=dev)
    f = torch.arange(BINS, device=dev)[None, None]
    return z.masked_fill(((f >= low[..., None]) & (f < (low + width)[..., None])).any(1)[:, None, :, None], 0.0), y


class OwnTask:
    """PitchNet and its batches: every song's frames on the GPU, windows cut at random."""

    def __init__(self, args):
        self.cfg = cfg = OWN_STUDENT if args.teacher else OWN
        self.songs = [s for c in LABELLED for s in labelled(c)]
        base = 0
        parts = {c: frames(c, BINS) for c in LABELLED}
        self.x = torch.empty((sum(len(p) for p in parts.values()), BINS), dtype=torch.uint8, device="cuda")
        for c, p in parts.items():
            for i in range(0, len(p), 200000):          # in pieces: the whole of it twice in memory is more than it needs
                q = torch.from_numpy(np.array(p[i:i + 200000]))
                self.x[base + i:base + i + len(q)] = q.cuda()
            for s in self.songs:
                if s["corpus"] == c:
                    s["offset"] += base
            base += len(p)
        kept = [s for s in self.songs if s["usable"] and s["fold"] != args.fold and s["frames"] >= OWN_WINDOW]
        self.offset, self.length, self.key = (torch.tensor([s[k] for s in kept], device="cuda") for k in ("offset", "frames", "key"))
        self.share = shares(kept)
        self.net = PitchNet(drop=cfg["block_drop"], p=cfg["drop"]).cuda()
        ends = lambda p: p.ndim == 4 and (p.shape[1] != 1 or p.shape[-1] * p.shape[-2] > 1)  # noqa: E731
        self.groups = [dict(params=[p for p in self.net.parameters() if ends(p)], weight_decay=cfg["decay"]),
                       dict(params=[p for p in self.net.parameters() if not ends(p)], weight_decay=0)]
        self.betas, self.warm, self.rng = (0.9, 0.98), 300, np.random.default_rng(args.fold)
        self.clips = args.teacher and ClipStream("fmalarge", BINS, args.teacher, args.fold, int(cfg["batch"] * cfg["clips"]), OWN_WINDOW, args.fold)
        print(f"{len(kept)} songs, {self.clips.count if self.clips else 0} clips", flush=True)

    def loss(self):
        self.net.train()
        cfg = self.cfg
        t = OWN_WINDOW if self.rng.random() > cfg["short"] else int(self.rng.integers(12, OWN_WINDOW))
        i = torch.multinomial(self.share, cfg["batch"], replacement=True)
        start = (torch.rand(len(i), device="cuda") * (self.length[i] - t + 1)).long().clamp_min(0)
        x = self.x[(self.offset[i] + start)[:, None] + torch.arange(t, device="cuda")[None]]
        y = soft_target(self.key[i], SPREAD)
        if self.clips:
            px, _, py = self.clips.next()
            x[:len(px)], y[:len(px)] = px[:, :t], py
        z, y = augment(x, y, cfg)
        with torch.autocast("cuda", torch.bfloat16):
            out = self.net(z)
        return cross_entropy(out.float(), y)

    @torch.inference_mode()
    def answers(self, song, readings):
        spans = [own_span(at, w, song["frames"]) for at, w in readings]
        return each_length(spans, lambda i: self.net(normalise(self.x[song["offset"] + i])).float())


class SkeyTask:
    """S-KEY's ChromaNet and its batches: a minute from inside each song on the GPU."""

    def __init__(self, args):
        self.cfg = cfg = SKEY_STUDENT if args.teacher else SKEY
        self.songs = [s for c in LABELLED for s in labelled(c, "skey-")]
        self.stored = {c: (frames(f"skey-{c}", SKEY_BINS), np.fromfile(FEATURES / f"skey-{c}.peak", np.float32)) for c in LABELLED}
        kept = [s for s in self.songs if s["usable"] and s["fold"] != args.fold and s["frames"] > SKEY_WINDOW]
        self.minute = n = 43 * 60
        cut = [self._cut(s, max(0, (s["frames"] - n) // 3), n) for s in kept]
        self.x, self.peak = torch.stack([q for q, _ in cut]).cuda(), torch.stack([p for _, p in cut]).cuda()
        self.key, self.share = torch.tensor([s["key"] for s in kept], device="cuda"), shares(kept)
        _, self.net, order = load_skey()
        self.order = torch.tensor(order, device="cuda")
        self.groups = [dict(params=list(self.net.parameters()), weight_decay=cfg["decay"])]
        self.betas, self.warm = (0.9, 0.999), 200
        self.clips = args.teacher and ClipStream("skey-fmalarge", SKEY_BINS, args.teacher, args.fold, int(cfg["batch"] * cfg["clips"]), SKEY_WINDOW,
                                                 args.fold, peaks=True)
        print(f"{len(kept)} songs, {self.clips.count if self.clips else 0} clips", flush=True)

    def _cut(self, song, start, length):
        """Stored frames and peaks from a moment of a song on; a song shorter than that is repeated."""
        q, p = (a[song["offset"] + start:song["offset"] + min(start + length, song["frames"])] for a in self.stored[song["corpus"]])
        again = -(-length // len(q))
        return torch.from_numpy(np.tile(q, (again, 1))[:length]), torch.from_numpy(np.tile(p, again)[:length])

    def loss(self):
        self.net.train()
        self.net.batch_norm.eval()                      # its statistics are Deezer's, from a million songs
        cfg = self.cfg
        t = SKEY_WINDOW if torch.rand(1) > cfg["short"] else int(torch.randint(130, SKEY_WINDOW, (1,)))
        i = torch.multinomial(self.share, cfg["batch"], replacement=True)
        start = torch.randint(0, self.minute - t + 1, (cfg["batch"],), device="cuda")
        at = start[:, None] + torch.arange(t, device="cuda")[None]
        x, peak, y = self.x[i[:, None], at], self.peak[i[:, None], at], soft_target(self.key[i], SPREAD)
        if self.clips:
            px, pp, py = self.clips.next()
            x[:len(px)], peak[:len(px)], y[:len(px)] = px[:, :t], pp[:, :t], py
        x = skey_input(x, peak, cfg["eq"], cfg["mask"])
        crop = torch.randint(0, 16, (cfg["batch"],), device="cuda")            # a crop some bins up is the music as many semitones down
        rows = crop[:, None] + torch.arange(84, device="cuda")[None]
        x = torch.gather(x, 2, rows[:, None, :, None].expand(-1, 1, -1, t))
        return cross_entropy(skey_logits(self.net, self.order, x), rotate_labels(y, -crop))

    @torch.inference_mode()
    def answers(self, song, readings):
        q, p = (a.cuda() for a in self._cut(song, 0, song["frames"]))
        spans = [skey_span(at, w, song["frames"]) for at, w in readings]
        return each_length(spans, lambda i: skey_logits(self.net, self.order, skey_input(q[i], p[i])[:, :, :84]))


def shares(songs):
    corpus = np.array([s["corpus"] for s in songs])
    p = np.select([corpus == c for c in LABELLED], [CORPUS_SHARE[c] / max(1, (corpus == c).sum()) for c in LABELLED])
    return torch.tensor(p / p.sum(), device="cuda", dtype=torch.float)


def cross_entropy(logits, y):
    return -(y * F.log_softmax(logits, 1)).sum(1).mean()


def each_length(spans, run):
    """Runs a song's readings, those of one length together; -> log-probabilities [readings, 24]."""
    first, count = np.array([s[0] for s in spans]), np.array([s[1] - s[0] for s in spans])
    out = np.zeros((len(spans), 24), np.float32)
    for n in np.unique(count):
        w = np.flatnonzero(count == n)
        at = torch.as_tensor(first[w], device="cuda")[:, None] + torch.arange(int(n), device="cuda")[None]
        out[w] = F.log_softmax(run(at), 1).cpu().numpy()
    return out


def main():
    p = argparse.ArgumentParser()
    p.add_argument("kind", choices=("own", "skey"))
    p.add_argument("name")
    p.add_argument("--fold", type=int, required=True)
    p.add_argument("--teacher")
    p.add_argument("--stop-after", type=int, help="a trial run: stop after this many steps and save nothing")
    args = p.parse_args()
    torch.manual_seed(args.fold)
    task, began, running = (OwnTask if args.kind == "own" else SkeyTask)(args), time.time(), None
    cfg, net = task.cfg, task.net
    average = Average(net, cfg["average"])
    optimiser = torch.optim.AdamW(task.groups, lr=cfg["rate"], betas=task.betas)
    schedule = torch.optim.lr_scheduler.LambdaLR(optimiser, warm_cosine(cfg["steps"], task.warm))
    for step in range(cfg["steps"]):
        loss = task.loss()
        optimiser.zero_grad(set_to_none=True)
        loss.backward()
        nn.utils.clip_grad_norm_(net.parameters(), 1.0)
        optimiser.step()
        schedule.step()
        average.update(net, step)
        running = loss.item() if running is None else 0.98 * running + 0.02 * loss.item()
        if step + 1 == args.stop_after or step % 500 == 499:
            print(f"{step + 1} loss {running:.4f} {time.time() - began:.0f}s", flush=True)
        if step + 1 == args.stop_after:
            return
    net.load_state_dict(average.state)
    net.eval()
    RUNS.mkdir(parents=True, exist_ok=True)
    torch.save(dict(net=average.state, kind=args.kind, fold=args.fold, recipe=cfg), RUNS / f"{args.name}.pt")
    if args.fold < FOLDS:
        songs = [s for s in task.songs if s["usable"] and s["fold"] == args.fold and s["corpus"] == "fmaktrain"]
        times = [reading_times(s["samples"] / 22050) for s in songs]
        answers = [task.answers(s, [(t, min(t, 15.0)) for t in at]) for s, at in zip(songs, times)]
        np.savez(RUNS / f"{args.name}.held-out.npz", names=np.repeat([s["name"] for s in songs], [len(t) for t in times]),
                 keys=np.repeat([s["key"] for s in songs], [len(t) for t in times]), at=np.concatenate(times), answers=np.concatenate(answers))


if __name__ == "__main__":
    main()
