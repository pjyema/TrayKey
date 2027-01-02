# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""The spectrogram the chord network hears: 36 bins an octave over eight octaves from A0, ten frames a second, from 22,050 Hz mono.

Frame k is centred on k * HOP samples; what lies before the start and after the end is silence. Three window lengths: long ones for the bass,
where semitones are close together, short ones above, where the time of a change is what matters. export.py puts the same sums in the ONNX graph.
"""
import numpy as np
import torch

SR, HOP = 22050, 2205
WINDOWS, SPLITS = (16384, 8192, 4096), (220.0 * 2 ** (-1.5 / 36), 880.0 * 2 ** (-1.5 / 36))      # a split falls between two semitones
PER_OCTAVE, BINS = 36, 36 * 8
FMIN = 27.5
DB_FLOOR, DB_SCALE = 100.0, 2.55    # how a decibel is stored in a byte


def centres():
    """Three bins a semitone, the middle one on the note: bin 1 is A0."""
    return FMIN * 2.0 ** ((np.arange(BINS) - 1) / PER_OCTAVE)


def band(i):
    fc = centres()
    return (fc >= (0 if i == 0 else SPLITS[i - 1])) & (fc < (np.inf if i == 2 else SPLITS[i]))


def filterbank(n):
    f = np.arange(n // 2 + 1) * SR / n
    fc = centres()[:, None]
    sigma = np.maximum(0.42 / PER_OCTAVE * np.log(2) * fc, 0.5 * SR / n)
    w = np.exp(-0.5 * ((f[None] - fc) / sigma) ** 2)
    w[w < 1e-4] = 0
    return (w / w.sum(1, keepdims=True)).astype(np.float32)


class Front(torch.nn.Module):
    """[B, samples] -> [B, BINS, samples // HOP + 1] in dB, 0 being a full-scale sine."""

    def __init__(self):
        super().__init__()
        for i, n in enumerate(WINDOWS):
            self.register_buffer(f"w{i}", torch.hann_window(n))
            self.register_buffer(f"f{i}", torch.tensor(filterbank(n)[band(i)]))

    def forward(self, x):
        out = []
        for i, n in enumerate(WINDOWS):
            w = getattr(self, f"w{i}")
            s = torch.stft(x, n, HOP, window=w, center=True, pad_mode="constant", return_complex=True).abs() * (2 / w.sum())
            out.append(getattr(self, f"f{i}") @ s)
        return 20 * torch.log10(torch.cat(out, 1) + 1e-5)


def quantise(db):
    return ((db + DB_FLOOR) * DB_SCALE).round().clamp(0, 255).to(torch.uint8)

