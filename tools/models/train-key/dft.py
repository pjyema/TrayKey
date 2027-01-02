# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""A spectrogram's sums in operations ONNX Runtime is quick at, for the graphs that start from samples: this export.py and train-chords's."""
import numpy as np
import torch
import torch.nn as nn


class BandedDft(nn.Module):
    """|X[k]| of every windowed frame, for the wanted bins only, in two matrix products. ONNX Runtime's STFT does a whole complex FFT in plain
    loops, and was over half of a reading's cost; the filters read 427 of its 8,193 bins.

    A frame is `first` rows of n / first samples. The first product goes down the rows and gives the first / 2 + 1 residues a bin number can
    have modulo `first` (the others are their conjugates). The second goes along them with the twiddles folded in, one matrix a residue. The
    bins come out in the order of `bins`, residue by residue; one that only fills up a row is -1 there.
    """

    def __init__(self, n, first, window, low, high):
        super().__init__()
        self.n, self.first, self.rest, self.groups = n, first, n // first, first // 2 + 1
        turn = 2 * np.pi * np.arange(first) / first
        self.register_buffer("rows", torch.tensor(np.stack([f(g * turn) for g in range(self.groups) for f in (np.cos, np.sin)]), dtype=torch.float32))
        self.register_buffer("window", window)
        by_residue = [[k for k in range(low, high) if min(k % first, first - k % first) == g] for g in range(self.groups)]
        self.width = max(map(len, by_residue))
        self.bins = np.array([b + [-1] * (self.width - len(b)) for b in by_residue])
        k = np.maximum(self.bins, 0)
        self.register_buffer("k", torch.from_numpy(k)[:, None].double())
        self.register_buffer("t", torch.arange(self.rest)[None, :, None].double())
        self.register_buffer("sign", torch.from_numpy(np.where(k % first == np.arange(self.groups)[:, None], 1.0, -1.0))[:, None])

    def bank(self, filters, low):
        """A filterbank [filters, bins from `low`] with its columns in this module's order."""
        out = np.zeros((len(filters), self.bins.size), np.float32)
        real = self.bins.ravel() >= 0
        out[:, real] = filters[:, self.bins.ravel()[real] - low]
        return torch.from_numpy(out.T.copy())

    def forward(self, frames):                                                  # [frames, n] -> [frames, bins]
        # From the bin numbers and not stored: the runtime works this out once, as it loads, and the file stays 3 MB instead of 6. A matrix
        # product, because the exporter would work a plain one out itself and store it.
        angle = (self.t @ self.k) * (2 * np.pi / self.n)
        c, d = torch.cos(angle), torch.sin(angle)
        twiddles = torch.cat([torch.cat([c, -d], 2), torch.cat([-self.sign * d, -self.sign * c], 2)], 1).float()
        x = self.rows @ (frames * self.window).reshape(-1, self.first, self.rest)
        x = x.reshape(-1, self.groups, 2 * self.rest).transpose(0, 1) @ twiddles
        return torch.sqrt(x[..., :self.width] ** 2 + x[..., self.width:] ** 2).transpose(0, 1).reshape(-1, self.groups * self.width)


def framed(x, n, hop, count):
    """Frames [count, n] of [1, samples], cut as rows of `hop` samples laid side by side: a copy, where indices would be a lookup a sample."""
    whole, tail = divmod(n, hop)
    x = x[:, :(count + whole) * hop].reshape(-1, hop)
    return torch.cat([x[i:count + i] for i in range(whole)] + [x[whole:count + whole, :tail]], 1)
