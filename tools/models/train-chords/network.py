# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""The chord network. Transposition is built in: the music a semitone up gives the same answer a semitone up. Pitch class 0 is A, as in the
spectrogram's first row.

Harmony("audio") hears frontend.py's 288 bins, Harmony("notes") a piano roll (notes.py). Both give, ten times a second: 25 chord scores (major on
A .. G#, minor on A .. G#, none), and beside them the bass (12 and none), the pitch classes sounding (12) and the key of the moment (24, major on A
first).
"""
import torch
import torch.nn as nn
import torch.nn.functional as F


class LayerNorm(nn.Module):
    """Over the channels only, so the answer does not depend on the window's length."""

    def __init__(self, c):
        super().__init__()
        self.g, self.b = nn.Parameter(torch.ones(c)), nn.Parameter(torch.zeros(c))

    def forward(self, x):
        return F.layer_norm(x.permute(0, 2, 3, 1), self.g.shape, self.g, self.b, 1e-5).permute(0, 3, 1, 2)


class Block(nn.Module):
    """A depthwise convolution over pitch and time and a pointwise expansion; circular over the twelve pitch classes when asked."""

    def __init__(self, c, kf, kt, dilation=1, circular=False, drop=0.0, mult=2):
        super().__init__()
        self.circular, self.kf, self.drop = circular, kf, drop
        self.dw = nn.Conv2d(c, c, (kf, kt), padding=(0 if circular else kf // 2, kt // 2 * dilation), dilation=(1, dilation), groups=c)
        self.n, self.a, self.b = LayerNorm(c), nn.Conv2d(c, mult * c, 1), nn.Conv2d(mult * c, c, 1)
        self.gamma = nn.Parameter(torch.full((1, c, 1, 1), 0.1))

    def forward(self, x):
        y = torch.cat([x, x[:, :, :self.kf - 1]], 2) if self.circular else x
        y = self.gamma * self.b(F.gelu(self.a(self.n(self.dw(y)))))
        if self.training and self.drop > 0:
            y = y * (torch.rand(len(y), 1, 1, 1, device=y.device) >= self.drop) / (1 - self.drop)
        return x + y


class Harmony(nn.Module):
    """Semitones first, then the octaves folded by learned weights, so the bass keeps its own say; then the twelve pitch classes, at ten frames a
    second for where a chord changes and at five, far into the past and the future, for which chord it is."""

    def __init__(self, kind="audio", c=32, d=112, n1=2, near=2, far=6, kt=5, drop=0.1, p=0.1, octaves=8,
                 dilations=(1, 2, 4, 8, 16, 1)):
        super().__init__()
        self.octaves, self.kind = octaves, kind
        self.stem = (nn.Conv2d(1, c, (9, 3), stride=(3, 1), padding=(3, 1)) if kind == "audio"
                     else nn.Conv2d(3, c, (1, 3), padding=(0, 1)))
        self.b1 = nn.ModuleList([Block(c, 13, 3, drop=drop) for _ in range(n1)])
        self.fold, self.n = nn.Conv2d(c * octaves, d, 1), LayerNorm(d)
        self.near = nn.ModuleList([Block(d, 12, kt, 1, True, drop) for _ in range(near)])
        self.down = nn.Conv2d(d, d, (1, 2), stride=(1, 2))
        self.far = nn.ModuleList([Block(d, 12, kt, dilations[i % len(dilations)], True, drop) for i in range(far)])
        self.up = nn.Conv2d(d, d, 1)
        self.end = Block(d, 12, kt, 1, True, drop)
        self.last, self.dropout = LayerNorm(d), nn.Dropout(p)
        self.pitch = nn.Conv2d(d, 6, 1)             # for each pitch class: major, minor, bass, sounding, key major, key minor
        self.none = nn.Conv1d(2 * d, 2, 1)          # no chord, no bass

    def forward(self, x):                           # [B, 1, 288, T] or [B, 3, 96, T]; T even
        x = self.stem(x)
        for block in self.b1:
            x = block(x)
        n, c, s, t = x.shape
        x = F.gelu(self.n(self.fold(x.reshape(n, c * self.octaves, 12, t))))
        for block in self.near:
            x = block(x)
        y = self.down(x)
        for block in self.far:
            y = block(y)
        x = self.end(x + self.up(y).repeat_interleave(2, 3))
        x = self.dropout(self.last(x))
        y, none = self.pitch(x), self.none(torch.cat([x.mean(2), x.amax(2)], 1))
        return dict(chord=torch.cat([y[:, 0], y[:, 1], none[:, :1]], 1), bass=torch.cat([y[:, 2], none[:, 1:]], 1), pitch=y[:, 3],
                    key=torch.cat([y[:, 4], y[:, 5]], 1))


def normalise(x):
    """Stored frames [B, T, 288] -> [B, 1, 288, T], in dB with the window's own level and spread taken out."""
    x = x.float().transpose(1, 2) / 2.55
    x = torch.maximum(x, x.amax((1, 2), keepdim=True) - 80)
    m = x.mean((1, 2), keepdim=True)
    s = x.std((1, 2), keepdim=True).clamp_min(3.0)
    return ((x - m) / s).unsqueeze(1)


def rolls(a):
    """Stored piano rolls [B, T, 96] -> [B, 3, 96, T]: sounding, starting, lowest."""
    a = a.transpose(1, 2)
    return torch.stack([(a & 1).float(), ((a >> 1) & 1).float(), ((a >> 2) & 1).float()], 1)

