# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""The spectrogram TrayKey's own network hears: 36 bins an octave over eight octaves from A0, five frames a second, from 22,050 Hz mono.

Frame k reads samples [k * HOP, k * HOP + N1) and nothing else, so a window cut from a song has the song's own frames.
"""
import numpy as np
import torch

SR, HOP, N1, N2 = 22050, 4410, 16384, 4096
PER_OCTAVE, BINS = 36, 36 * 8
FMIN = 27.5
SPLIT = 554.4                       # below it the long frame, for pitch; above it two short ones averaged, for time
DB_FLOOR, DB_SCALE = 100.0, 2.55    # how a decibel is stored in a byte


def centres() -> np.ndarray:
    """Three bins a semitone, the middle one on the note: bin 1 is A0."""
    return FMIN * 2.0 ** ((np.arange(BINS) - 1) / PER_OCTAVE)


def filterbank(n: int) -> np.ndarray:
    f = np.arange(n // 2 + 1) * SR / n
    fc = centres()[:, None]
    sigma = np.maximum(0.42 / PER_OCTAVE * np.log(2) * fc, 0.5 * SR / n)
    w = np.exp(-0.5 * ((f[None] - fc) / sigma) ** 2)
    w[w < 1e-4] = 0
    return (w / w.sum(1, keepdims=True)).astype(np.float32)


class FrontEnd(torch.nn.Module):
    """[B, samples] -> [B, BINS, frames] in dB, 0 being a full-scale sine."""

    def __init__(self):
        super().__init__()
        low = centres() < SPLIT
        self.register_buffer("w1", torch.hann_window(N1))
        self.register_buffer("w2", torch.hann_window(N2))
        self.register_buffer("f1", torch.tensor(filterbank(N1)[low]))
        self.register_buffer("f2", torch.tensor(filterbank(N2)[~low]))

    def forward(self, x):
        a = torch.stft(x, N1, HOP, window=self.w1, center=False, return_complex=True).abs() * (2 / self.w1.sum())
        frames = a.shape[-1]
        start = N1 // 2 - N2 // 2 - HOP // 4
        b = x[:, start:start + (frames - 1) * HOP + HOP // 2 + N2]
        b = torch.stft(b, N2, HOP // 2, window=self.w2, center=False, return_complex=True).abs() * (2 / self.w2.sum())
        b = (b[..., 0::2] + b[..., 1::2]) * 0.5
        return 20 * torch.log10(torch.cat([self.f1 @ a, self.f2 @ b], 1) + 1e-5)


def quantise(db):
    return ((db + DB_FLOOR) * DB_SCALE).round().clamp(0, 255).to(torch.uint8)
