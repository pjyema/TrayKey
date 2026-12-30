# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Puts the two trained networks, their front ends and their fusion in one ONNX graph, and checks it against PyTorch.

    export.py <out.onnx> <own run> <fine run> --weights own,fine,minor <a few songs>

    traykey-key.onnx   audio [1, samples], 22,050 Hz mono float  ->  probs [1, 24], C major .. B major, C minor .. B minor

It writes nothing unless the graph gives PyTorch's own probabilities to TOLERANCE on windows of every song at every length the app reads. An
exporter can bake in the length it traced at without saying so, so the lengths are the point.
"""
import argparse
import copy
import hashlib
import json
import time
import warnings
from pathlib import Path

import numpy as np
import onnx
import onnxruntime
import torch
import torch.nn as nn
import torch.nn.functional as F

from features import decode
from frontend import DB_FLOOR, DB_SCALE, HOP, N1, N2, SR, FrontEnd
from networks import fine_input, fine_rows, fine_spectrogram, lifted, normalise
from teacher import trained

TOLERANCE = 1e-4
LENGTHS = (3, 5.5, 6, 8.5, 11, 13.5, 15)
HALVING = 32                        # outputs the halving filter gives at a step: more makes its kernel longer, fewer makes more steps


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


class OwnGraph(nn.Module):
    """PitchNet from samples: the front end and the window's normalising in operations ONNX has, the filters' zeros left out."""

    def __init__(self, net):
        super().__init__()
        fe = FrontEnd()
        self.net = fold_scales(net)
        low, high = fe.f1.any(0).nonzero(), fe.f2.any(0).nonzero()
        low_end, high_start, high_end = int(low.max()) + 1, int(high.min()), int(high.max()) + 1
        self.long, self.short = BandedDft(N1, 64, fe.w1, 0, low_end), BandedDft(N2, 64, fe.w2, high_start, high_end)
        self.register_buffer("f1", self.long.bank(fe.f1[:, :low_end].numpy(), 0) * float(2 / fe.w1.sum()))
        self.register_buffer("f2", self.short.bank(fe.f2[:, high_start:high_end].numpy(), high_start) * float(2 / fe.w2.sum()))

    def forward(self, audio):
        count = (audio.shape[1] - N1) // HOP + 1
        audio = F.pad(audio, (0, HOP))                                          # the last frame's last row need not be whole
        a = self.long(framed(audio, N1, HOP, count))
        b = self.short(framed(audio[:, N1 // 2 - N2 // 2 - HOP // 4:], N2, HOP // 2, 2 * count))
        b = b.reshape(-1, 2, b.shape[1]).mean(1)
        x = torch.cat([a @ self.f1, b @ self.f2], 1).transpose(0, 1)[None]
        x = (20 * torch.log10(x + 1e-5)).clamp(-100, 0)
        x = torch.maximum(x, x.amax((1, 2), keepdim=True) - 80)
        mean, size = x.mean((1, 2), keepdim=True), x.shape[1] * x.shape[2]
        spread = torch.sqrt(((x - mean) ** 2).mean((1, 2), keepdim=True) * size / (size - 1))
        return F.log_softmax(self.net(((x - mean) / spread.clamp_min(3.0)).unsqueeze(1)), 1)


def fold_scales(net):
    """Each block's layer scale, multiplied into the convolution before it. A scale of one is left behind, which the runtime drops."""
    with torch.no_grad():
        for block in (*net.b1, *net.b2):
            block.b.weight.mul_(block.gamma.reshape(-1, 1, 1, 1))
            block.b.bias.mul_(block.gamma.reshape(-1))
            block.gamma = nn.Parameter(torch.ones(1))
    return net


class FineGraph(nn.Module):
    """FineNet and its VQT from samples: the same sums as nnAudio's own code, in the forms the runtime is quick at."""

    def __init__(self, vqt, net):
        super().__init__()
        self.net = fold_scales(net)
        self.octaves, self.hop, self.bins = vqt.n_octaves, vqt.hop_length, vqt.n_bins
        real, imag = vqt.cqt_kernels_real_0, vqt.cqt_kernels_imag_0
        same = all(torch.equal(getattr(vqt, f"cqt_kernels_{part}_{i}"), k)
                   for part, k in (("real", real), ("imag", imag)) for i in range(self.octaves))
        if not same or vqt.earlydownsample or vqt.downsample_factor != 1 or vqt.pad_mode != "reflect" or vqt.lowpass_filter.shape[2] != 256:
            raise SystemExit("This VQT is not the one FineGraph rewrites.")
        self.register_buffer("kernels", torch.cat([real, imag]))
        taps = vqt.lowpass_filter[0, 0]
        halving = torch.zeros(HALVING, 1, len(taps) + 2 * (HALVING - 1))
        for i in range(HALVING):
            halving[i, 0, 2 * i:2 * i + len(taps)] = taps
        self.register_buffer("halving", halving)
        self.register_buffer("power", vqt.lenghts[None, :, None].clone())

    def halved(self, x):
        """nnAudio's downsampling_by_2, HALVING outputs from each step: one at a time, the runtime copies the 256 samples under every output."""
        y = F.conv1d(F.pad(x, (127, 125 + 2 * HALVING)), self.halving, stride=2 * HALVING)
        return y.transpose(1, 2).reshape(1, 1, -1)[..., :x.shape[2] // 2]

    def decibels(self, audio):
        peak = audio.abs().amax(1, keepdim=True).clamp_min(1e-4)              # both floors are the training's: they only show in a near silence
        x, out, half = audio[:, None], [], self.kernels.shape[2] // 2
        for i in range(self.octaves):
            x = self.halved(x) if i else x
            y = F.conv1d(F.pad(x, (half, half), mode="reflect"), self.kernels, stride=self.hop >> i)
            out.insert(0, y.reshape(2, self.kernels.shape[0] // 2, -1))
        x = torch.cat(out, 1)[:, -self.bins:]
        return 10 * torch.log10(((x * x).sum(0, keepdim=True) * self.power).clamp_min(1e-10) / (peak * peak))

    def forward(self, audio):
        x = self.decibels(audio)
        x = torch.maximum(x, x.amax((1, 2), keepdim=True) - 80) / 80 + 1        # under the loudest of all the rows, as in fine_input; then the crop
        return lifted(F.log_softmax(self.net(fine_rows(x[:, None])), 1))


class Fused(nn.Module):
    def __init__(self, own, fine, own_weight, fine_weight, minor):
        super().__init__()
        self.own, self.fine, self.own_weight, self.fine_weight = own, fine, own_weight, fine_weight
        self.register_buffer("bias", torch.tensor([0.0] * 12 + [minor] * 12)[None])

    def forward(self, audio):
        return torch.softmax(self.own_weight * self.own(audio) + self.fine_weight * self.fine(audio) + self.bias, 1)


class Trained:
    """The two networks' answers as the training works them out: features.py's spectrograms through networks.py's normalise and fine_input. This
    is what the graph is held to. `stored` also rounds the spectrograms to bytes, as they are on disk: not the graph's business, but worth knowing."""

    def __init__(self, own, fine, stored=False):
        self.front, self.vqt, self.nets, self.stored = FrontEnd().eval(), fine_spectrogram().eval(), (own, fine), stored

    def kept(self, x):
        return (x.round().clamp(0, 255) if self.stored else x).transpose(1, 2)

    def own(self, audio):
        x = self.kept(((self.front(audio) + DB_FLOOR) * DB_SCALE).clamp(0, 255))
        return F.log_softmax(self.nets[0](normalise(x)), 1)

    def fine(self, audio):
        x = self.kept((20 * torch.log10(self.vqt(audio, "Magnitude", "librosa").clamp_min(1e-5)) + 90) * 2)
        return lifted(F.log_softmax(self.nets[1](fine_rows(fine_input(x, audio.abs()))), 1))


def main():
    p = argparse.ArgumentParser()
    p.add_argument("out")
    p.add_argument("own")
    p.add_argument("fine")
    p.add_argument("--weights", required=True)
    p.add_argument("songs", nargs="+")
    args = p.parse_args()
    warnings.filterwarnings("ignore")
    (own_kind, own), (fine_kind, fine) = trained(args.own), trained(args.fine)
    if (own_kind, fine_kind) != ("own", "fine"):
        raise SystemExit(f"{args.own} is {own_kind} and {args.fine} is {fine_kind}: an own run and a fine run are wanted, in that order.")
    fusion = [float(w) for w in args.weights.split(",")]
    graph = Fused(OwnGraph(copy.deepcopy(own)), FineGraph(fine_spectrogram(), copy.deepcopy(fine)), *fusion).eval()
    reference, stored = (Fused(t.own, t.fine, *fusion) for t in (Trained(own, fine), Trained(own, fine, stored=True)))

    out = Path(args.out)
    part = out.with_suffix(".part")
    with torch.no_grad():
        torch.onnx.export(graph, (torch.randn(1, SR * 15) * .1,), str(part), opset_version=17, dynamo=False, input_names=["audio"],
                          output_names=["probs"], dynamic_axes={"audio": {1: "samples"}})
    model = onnx.load(str(part))
    model.ir_version = 8
    onnx.checker.check_model(model)
    onnx.save(model, str(part))

    options = onnxruntime.SessionOptions()
    options.intra_op_num_threads = options.inter_op_num_threads = 1
    session = onnxruntime.InferenceSession(str(part), options, providers=["CPUExecutionProvider"])
    worst, rounding, windows, spent = 0.0, 0.0, 0, []
    for song in args.songs:
        x = decode(song)
        for seconds in LENGTHS:
            for start, short in ((0, 0), (max(0, len(x) - int(seconds * SR)) // 2, 1)):     # `short`: a length that is no round number
                w = x[None, start:start + int(seconds * SR) - short]
                if w.shape[1] < 3 * SR:
                    w = x[None, start:start + 3 * SR + short]
                began = time.perf_counter()
                got = session.run(None, {"audio": w})[0]
                if seconds == 15:
                    spent.append(time.perf_counter() - began)
                with torch.no_grad():
                    worst = max(worst, float(np.abs(got - reference(torch.from_numpy(w)).numpy()).max()))
                    rounding = max(rounding, float(np.abs(got - stored(torch.from_numpy(w)).numpy()).max()))
                windows += 1
    if worst > TOLERANCE:
        raise SystemExit(f"The graph is {worst:.1e} from PyTorch: not written.")
    part.replace(out)
    digest = hashlib.sha256(out.read_bytes()).hexdigest()
    out.with_name(out.stem + "-manifest.json").write_text(json.dumps(dict(
        file=out.name, sha256=digest, own_run=args.own, fine_run=args.fine, weights=dict(zip(("own", "fine", "minor"), fusion)),
        torch=torch.__version__, opset=17, checked=dict(songs=len(args.songs), windows=windows, largest_difference=worst)), indent=2) + "\n")
    print(f"{out}: {out.stat().st_size / 1e6:.1f} MB, SHA-256 {digest}\n{windows} windows, {worst:.1e} at most from PyTorch ({rounding:.1e} with "
          f"the spectrograms rounded to bytes, as the training reads them), "
          f"{np.median(spent) * 1000:.0f} ms for 15 s on one thread")


if __name__ == "__main__":
    main()
