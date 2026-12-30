# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Puts the two trained networks, their front ends and their fusion in one ONNX graph, and checks it against PyTorch.

    export.py <out.onnx> <own run> <S-KEY run> --weights own,skey,minor <a few songs>

    traykey-key.onnx   audio [1, samples], 22,050 Hz mono float  ->  probs [1, 24], C major .. B major, C minor .. B minor

It writes nothing unless the graph gives PyTorch's own probabilities to TOLERANCE on windows of every song at every length the app reads. An
exporter can bake in the length it traced at without saying so, so the lengths are the point.
"""
import argparse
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
from frontend import HOP, N1, N2, SR, FrontEnd
from networks import PitchNet, load_skey
from teacher import weights

TOLERANCE = 1e-4
LENGTHS = (3, 4.1, 5.5, 8, 10.5, 13, 15)


class OwnGraph(nn.Module):
    """PitchNet from samples: the front end and the window's normalising in operations ONNX has, the filters' zeros left out."""

    def __init__(self, net):
        super().__init__()
        fe = FrontEnd()
        self.net = net
        low, high = fe.f1.any(0).nonzero(), fe.f2.any(0).nonzero()
        self.low_end, self.high_start, self.high_end = int(low.max()) + 1, int(high.min()), int(high.max()) + 1
        self.register_buffer("w1", fe.w1)
        self.register_buffer("w2", fe.w2)
        self.register_buffer("f1", fe.f1[:, :self.low_end].clone())
        self.register_buffer("f2", fe.f2[:, self.high_start:self.high_end].clone())
        self.scale1, self.scale2 = float(2 / fe.w1.sum()), float(2 / fe.w2.sum())

    @staticmethod
    def magnitude(x, n, hop, window):
        c = torch.stft(x, n, hop, window=window, center=False, return_complex=False)
        return torch.sqrt(c[..., 0] ** 2 + c[..., 1] ** 2)

    def forward(self, audio):
        a = self.magnitude(audio, N1, HOP, self.w1) * self.scale1
        start = N1 // 2 - N2 // 2 - HOP // 4
        b = self.magnitude(audio[:, start:start + (a.shape[2] - 1) * HOP + HOP // 2 + N2], N2, HOP // 2, self.w2) * self.scale2
        b = (b[..., 0::2] + b[..., 1::2]) * .5
        x = torch.cat([self.f1 @ a[:, :self.low_end], self.f2 @ b[:, self.high_start:self.high_end]], 1)
        x = (20 * torch.log10(x + 1e-5)).clamp(-100, 0)
        x = torch.maximum(x, x.amax((1, 2), keepdim=True) - 80)
        mean, size = x.mean((1, 2), keepdim=True), x.shape[1] * x.shape[2]
        spread = torch.sqrt(((x - mean) ** 2).mean((1, 2), keepdim=True) * size / (size - 1))
        return F.log_softmax(self.net(((x - mean) / spread.clamp_min(3.0)).unsqueeze(1)), 1)


def global_norm(x):
    """S-KEY's layer norm: over channels, frequency and time together, a shape the exporter cannot see."""
    centred = x - x.mean((1, 2, 3), keepdim=True)
    return centred / torch.sqrt((centred * centred).mean((1, 2, 3), keepdim=True) + 1e-5)


class SkeyGraph(nn.Module):
    """S-KEY's VQT and ChromaNet from samples, its norms and pools rewritten for the exporter."""

    def __init__(self, vqt, net, order):
        super().__init__()
        self.vqt, self.net = vqt, net
        self.register_buffer("order", torch.tensor(order))

    def forward(self, audio):
        x = audio / audio.abs().amax(1, keepdim=True).clamp_min(1e-6)
        x = super(type(self.vqt), self.vqt).forward(x, "Magnitude", "librosa").clamp_min(1e-5)
        x = 20 * torch.log10(x)
        x = (torch.maximum(x, x.amax((1, 2), keepdim=True) - 80) / 80 + 1)[:, None, :84]
        for block, down in zip(self.net.convnext_blocks, self.net.time_downsampling_blocks):
            x = down.act(down.conv(global_norm(x)))
            y = global_norm(block.dwconv(x)).permute(0, 2, 3, 1)
            y = block.pwconv2(block.act(block.pwconv1(y)))
            x = x + (y if block.gamma is None else block.gamma * y).permute(0, 3, 1, 2)
        x = x.reshape(x.shape[0], x.shape[1], 7, 12, x.shape[3]).mean(2).mean(3, keepdim=True)
        return F.log_softmax(self.net.batch_norm(self.net.classifier(x)).reshape(-1, 24)[:, self.order], 1)


class Fused(nn.Module):
    def __init__(self, own, skey, own_weight, skey_weight, minor):
        super().__init__()
        self.own, self.skey, self.own_weight, self.skey_weight = own, skey, own_weight, skey_weight
        self.register_buffer("bias", torch.tensor([0.0] * 12 + [minor] * 12)[None])

    def forward(self, audio):
        return torch.softmax(self.own_weight * self.own(audio) + self.skey_weight * self.skey(audio) + self.bias, 1)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("out")
    p.add_argument("own")
    p.add_argument("skey")
    p.add_argument("--weights", required=True)
    p.add_argument("songs", nargs="+")
    args = p.parse_args()
    warnings.filterwarnings("ignore")
    own = PitchNet().eval()
    own.load_state_dict(weights(args.own))
    vqt, chroma, order = load_skey("cpu")
    chroma.load_state_dict(weights(args.skey))
    fusion = [float(w) for w in args.weights.split(",")]
    graph = Fused(OwnGraph(own), SkeyGraph(vqt, chroma.eval(), order), *fusion).eval()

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
    worst, windows, spent = 0.0, 0, []
    for song in args.songs:
        x = decode(song)
        for seconds in LENGTHS:
            for start in (0, max(0, len(x) - int(seconds * SR)) // 2):
                w = x[None, start:start + int(seconds * SR)]
                began = time.perf_counter()
                got = session.run(None, {"audio": w})[0]
                if seconds == 15:
                    spent.append(time.perf_counter() - began)
                with torch.no_grad():
                    worst = max(worst, float(np.abs(got - graph(torch.from_numpy(w)).numpy()).max()))
                windows += 1
    if worst > TOLERANCE:
        raise SystemExit(f"The graph is {worst:.1e} from PyTorch: not written.")
    part.replace(out)
    digest = hashlib.sha256(out.read_bytes()).hexdigest()
    out.with_name(out.stem + "-manifest.json").write_text(json.dumps(dict(
        file=out.name, sha256=digest, own_run=args.own, skey_run=args.skey, weights=dict(zip(("own", "skey", "minor"), fusion)),
        torch=torch.__version__, opset=17, checked=dict(songs=len(args.songs), windows=windows, largest_difference=worst)), indent=2) + "\n")
    print(f"{out}: {out.stat().st_size / 1e6:.1f} MB, SHA-256 {digest}\n{windows} windows, {worst:.1e} at most from PyTorch, "
          f"{np.median(spent) * 1000:.0f} ms for 15 s on one thread")


if __name__ == "__main__":
    main()
