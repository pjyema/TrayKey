# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""The two networks that ship, PitchNet and FineNet, and a third that only helps to label the clips: ChromaNet, the shape S-KEY uses, from random
weights."""
import os
import sys
from pathlib import Path

import nnAudio.features.vqt as vqt_module
import torch
import torch.nn as nn
import torch.nn.functional as F

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "research"))
from keyharness import key_index  # noqa: E402

OCTAVES, FINE_OCTAVES = 8, 7
FINE_ROW = 7                        # training cuts 84 of the 99 rows from row 0 to 15 at random; read from the middle, it hears what it knows best


class LayerNorm(nn.Module):
    """Over the channels only, so the answer does not depend on the window's length."""

    def __init__(self, c):
        super().__init__()
        self.g = nn.Parameter(torch.ones(1, c, 1, 1))
        self.b = nn.Parameter(torch.zeros(1, c, 1, 1))

    def forward(self, x):
        return F.layer_norm(x.permute(0, 2, 3, 1), (self.g.shape[1],), self.g.view(-1), self.b.view(-1), 1e-5).permute(0, 3, 1, 2)


class Block(nn.Module):
    """A depthwise convolution over pitch and time and a pointwise expansion; circular over the twelve pitch classes when asked."""

    def __init__(self, c, kf, kt, circular=False, drop=0.0, mult=3):
        super().__init__()
        self.circ, self.kf, self.drop = circular, kf, drop
        self.dw = nn.Conv2d(c, c, (kf, kt), padding=(0 if circular else kf // 2, kt // 2), groups=c)
        self.n = LayerNorm(c)
        self.a = nn.Conv2d(c, mult * c, 1)
        self.b = nn.Conv2d(mult * c, c, 1)
        self.gamma = nn.Parameter(torch.full((1, c, 1, 1), 0.1))

    def forward(self, x):
        y = torch.cat([x, x[:, :, :self.kf - 1]], 2) if self.circ else x
        y = self.gamma * self.b(F.gelu(self.a(self.n(self.dw(y)))))
        if self.training and self.drop > 0:
            y = y * (torch.rand(len(y), 1, 1, 1, device=y.device) >= self.drop) / (1 - self.drop)
        return x + y


class PitchNet(nn.Module):
    """36 bins an octave -> semitones -> pitch classes. Equivariant: the music a semitone up gives the same answer a semitone up.

    The octaves are folded by learned weights for each, so the bass keeps its own say. Output: C major .. B major, C minor .. B minor.
    """

    octaves = OCTAVES

    def __init__(self, c=48, d=128, n1=3, n2=3, drop=0.1, p=0.2):
        super().__init__()
        self.stem = nn.Conv2d(1, c, (9, 4), stride=(3, 2), padding=(3, 1))      # a semitone a row, row 0 = A0; 2.5 frames a second
        self.b1 = nn.ModuleList([Block(c, 13, 3, drop=drop) for _ in range(n1)])
        self.down = nn.ModuleList([nn.Conv2d(c, c, (1, 2), stride=(1, 2)) if i < 1 else nn.Identity() for i in range(n1)])
        self.fold = nn.Conv2d(c * OCTAVES, d, 1)
        self.n = LayerNorm(d)
        self.b2 = nn.ModuleList([Block(d, 12, 3, circular=True, drop=drop) for _ in range(n2)])
        self.att = nn.Conv2d(d, 1, 1)
        self.dropout = nn.Dropout(p)
        self.out = nn.Conv2d(2 * d, 2, 1)
        self.nf = LayerNorm(2 * d)

    def forward(self, x):                                                       # [B, 1, 288, T]
        x = self.stem(x)
        for block, down in zip(self.b1, self.down):
            x = down(block(x))
        n, c, s, t = x.shape
        x = x.reshape(n, c * self.octaves, 12, t)
        x = F.gelu(self.n(self.fold(x)))
        for block in self.b2:
            x = block(x)
        w = torch.softmax(self.att(x).mean(2, keepdim=True), 3)                 # which moments speak, the same for every key
        x = torch.cat([(x * w).sum(3, keepdim=True), x.mean(3, keepdim=True)], 1)
        y = self.out(self.dropout(self.nf(x)))[..., 0]                          # [B, 2, 12], pitch class 0 = A
        return torch.roll(y, -3, 2).reshape(n, 24)


def normalise(x):
    """Stored frames [B, T, BINS] -> [B, 1, BINS, T], in dB with the window's own level and spread taken out."""
    x = x.float().transpose(1, 2) / 2.55
    x = torch.maximum(x, x.amax((1, 2), keepdim=True) - 80)
    m = x.mean((1, 2), keepdim=True)
    s = x.std((1, 2), keepdim=True).clamp_min(3.0)
    return ((x - m) / s).unsqueeze(1)


class FineNet(PitchNet):
    """PitchNet's shape on the other spectrogram: a bin a semitone over seven octaves from A0, 43 frames a second, so where chords change is sharp."""

    octaves = FINE_OCTAVES

    def __init__(self, c=32, d=96, n1=3, n2=3, drop=0.1, p=0.2):
        super().__init__(c, d, n1, n2, drop, p)
        self.stem = nn.Conv2d(1, c, (3, 9), stride=(1, 5), padding=(1, 4))
        self.fold = nn.Conv2d(c * FINE_OCTAVES, d, 1)

    def forward(self, x):                                                       # [B, 1, 84, T], as fine_input gives it
        return super().forward((x - 0.5) / 0.25)


class Chroma(nn.Module):
    """ChromaNet as in S-KEY's source (MIT), none of whose weights are read: its softmax left out, its answers in the app's order."""

    def __init__(self):
        super().__init__()
        source = os.environ["SKEY_SOURCE"]                                      # a checkout of deezer/skey at the commit README.md names
        if source not in sys.path:
            sys.path.insert(0, source)
        from skey.chromanet import ChromaNet
        from skey.key_detection import key_map
        self.net = ChromaNet(n_bins=84, n_harmonics=1, out_channels=[2, 3, 40, 40, 30, 10, 3], kernels=[7, 7, 7, 7, 7, 5, 5], temperature=1)
        for m in self.net.modules():
            if getattr(m, "gamma", None) is not None:
                nn.init.constant_(m.gamma, 0.1)
        order = [0] * 24
        for i, name in key_map.items():
            tonic, mode = name.split()
            order[key_index(("Eb" if tonic == "D#" else tonic) + " " + mode.lower())] = i
        self.register_buffer("order", torch.tensor(order))

    def forward(self, x):
        net = self.net
        for block, down in zip(net.convnext_blocks, net.time_downsampling_blocks):
            x = block(down(x))
        x = net.global_average_pool(net.octave_pool(x))
        return net.flatten(net.batch_norm(net.classifier(x)))[:, self.order]


def fine_spectrogram():
    """nnAudio's variable-Q transform with the settings S-KEY chose: 99 semitones from A0, a frame every 512 samples at 22,050 Hz."""
    return vqt_module.VQT(fmin=27.5, n_bins=99, verbose=False)


def fine_input(q, peak, eq=0.0, fmask=0):
    """Stored VQT frames [B, T, 99] and frame peaks [B, T] -> [B, 1, 99, T]: the window peak-normalised, 80 dB of range as 0 to 1."""
    db = q.float() / 2 - 90 - 20 * torch.log10(peak.amax(1).clamp_min(1e-4))[:, None, None]
    if eq > 0:
        db = db + F.interpolate(torch.randn(len(q), 1, 7, device=q.device) * eq, 99, mode="linear", align_corners=True)
    if fmask > 0:
        f0 = torch.randint(0, 99, (len(q), 2), device=q.device)
        w = torch.randint(0, fmask + 1, (len(q), 2), device=q.device)
        f = torch.arange(99, device=q.device)[None, None]
        db = db.masked_fill(((f >= f0[..., None]) & (f < (f0 + w)[..., None])).any(1)[:, None, :], -200.)
    db = torch.maximum(db, db.amax((1, 2), keepdim=True) - 80)
    return (db / 80 + 1).transpose(1, 2)[:, None]


def fine_rows(x):
    """The 84 rows FineNet is read on, of fine_input's 99."""
    return x[:, :, FINE_ROW:FINE_ROW + 12 * FINE_OCTAVES]


def lifted(answers):
    """[B, 24] for fine_rows, which are the music FINE_ROW semitones down -> for the music itself."""
    return torch.roll(answers.reshape(-1, 2, 12), FINE_ROW, 2).reshape(-1, 24)
