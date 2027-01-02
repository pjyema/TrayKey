# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Puts the front end and a trained network in one ONNX graph, and checks it against PyTorch: export.py <out.onnx> <run> <a few songs>

    traykey-chords.onnx   audio [1, samples], 22,050 Hz mono float, the first frame's middle 8,192 samples in, for an even number of frames
                          ->  chords [frames, 25], major on A .. G#, minor on A .. G#, none; keys [frames, 24], C major .. B major, C minor .. B minor

Both are log-probabilities. It writes nothing unless the graph gives PyTorch's own to TOLERANCE on windows of every song. Beside it goes
traykey-chords-crf.json, what the app's decoder charges: the same for every change of chord, nothing for staying, starting or ending.
"""
import argparse
import hashlib
import json
import sys
import time
import warnings
from pathlib import Path

import numpy as np
import onnx
import onnxruntime
import torch
import torch.nn as nn
import torch.nn.functional as F

from corpora import trained
from features import decode
from frontend import DB_FLOOR, HOP, SR, WINDOWS, Front, band, filterbank
from network import normalise

sys.path.append(str(Path(__file__).resolve().parents[1] / "train-key"))
from dft import BandedDft, framed  # noqa: E402

TOLERANCE = 1e-3
FRAMES = 300                        # the most the app gives it at a time (TrayKeyOnnxChordDetector); a short file is given at its own length
CHANGE = -1.                        # the charge that did best on the songs held out: score.py
C_FIRST = [(c + 3) % 12 + 12 * minor for minor in (0, 1) for c in range(12)]        # the network's keys start at A, the app's at C


class Graph(nn.Module):
    """The same sums as Front, normalise and the network, in operations ONNX has, the filters' zeros left out."""

    def __init__(self, net):
        super().__init__()
        self.net, self.dfts = net, nn.ModuleList()
        self.register_buffer("c_first", torch.tensor(C_FIRST))
        for i, n in enumerate(WINDOWS):
            bank, window = filterbank(n)[band(i)], torch.hann_window(n)
            used = np.flatnonzero(bank.any(0))
            low, high = int(used[0]), int(used[-1]) + 1
            self.dfts.append(BandedDft(n, 64, window, low, high))
            self.register_buffer(f"bank{i}", self.dfts[i].bank(bank[:, low:high], low) * float(2 / window.sum()))

    def forward(self, audio):
        count = (audio.shape[1] - WINDOWS[0]) // HOP + 1
        audio, parts = F.pad(audio, (0, HOP)), []                                   # the last frame's last row need not be whole
        for i, n in enumerate(WINDOWS):
            parts.append(self.dfts[i](framed(audio[:, (WINDOWS[0] - n) // 2:], n, HOP, count)) @ getattr(self, f"bank{i}"))
        x = (20 * torch.log10(torch.cat(parts, 1) + 1e-5) + DB_FLOOR).clamp(0, 100).transpose(0, 1)[None]
        x = torch.maximum(x, x.amax((1, 2), keepdim=True) - 80)
        mean, size = x.mean((1, 2), keepdim=True), x.shape[1] * x.shape[2]
        spread = torch.sqrt(((x - mean) ** 2).mean((1, 2), keepdim=True) * size / (size - 1))
        y = self.net(((x - mean) / spread.clamp_min(3.)).unsqueeze(1))
        chords, keys = (F.log_softmax(y[h], 1)[0].transpose(0, 1) for h in ("chord", "key"))
        return chords, keys[:, self.c_first]


@torch.no_grad()
def reference(front, net, audio, frames):
    """PyTorch's answer for the same window, by training's own front end, with silence before its first frame."""
    half = WINDOWS[0] // 2
    skipped = -(-half // HOP)                                                       # so the window starts on a frame, with its own past before it
    x = F.pad(torch.from_numpy(audio), (skipped * HOP - half, HOP))
    db = front(x)[:, :, skipped:skipped + frames]
    y = net(normalise(((db + DB_FLOOR) * 2.55).clamp(0, 255).transpose(1, 2)))
    chords, keys = (F.softmax(y[h], 1)[0].T.numpy() for h in ("chord", "key"))
    return chords, keys[:, C_FIRST]


def main():
    warnings.filterwarnings("ignore")
    p = argparse.ArgumentParser()
    p.add_argument("out")
    p.add_argument("run")
    p.add_argument("songs", nargs="+")
    a = p.parse_args()

    net, front, part = trained(a.run)[0], Front().eval(), Path(f"{a.out}.part")
    size = (FRAMES - 1) * HOP + WINDOWS[0]
    with torch.no_grad():
        torch.onnx.export(Graph(net).eval(), (torch.randn(1, size) * .1,), str(part), opset_version=17, dynamo=False, input_names=["audio"],
                          output_names=["chords", "keys"],
                          dynamic_axes=dict(audio={1: "samples"}, chords={0: "frames"}, keys={0: "frames"}))
    model = onnx.load(part)
    model.ir_version = 8
    onnx.checker.check_model(model)
    onnx.save(model, part)

    options = onnxruntime.SessionOptions()
    options.intra_op_num_threads = options.inter_op_num_threads = 1
    session = onnxruntime.InferenceSession(str(part), options, providers=["CPUExecutionProvider"])
    worst, spent = 0., []
    for song in a.songs:
        x = decode(song)
        for start, frames in ((0, FRAMES), (len(x) // 3, FRAMES), (len(x) // 2, FRAMES), (0, 100), (0, 2)):
            size = (frames - 1) * HOP + WINDOWS[0]
            window = np.pad(x[start:start + size], (0, size))[None, :size]
            began = time.perf_counter()
            got = session.run(None, {"audio": window})
            if frames == FRAMES:
                spent.append(time.perf_counter() - began)
            worst = max(worst, *(float(np.abs(np.exp(g) - want).max()) for g, want in zip(got, reference(front, net, window, frames))))
    cost = np.median(spent) * 1000 / (FRAMES * HOP / SR)
    print(f"at most {worst:.1e} from PyTorch; {cost:.1f} ms a second of music; {part.stat().st_size:,} bytes")
    if worst > TOLERANCE:
        raise SystemExit("not written")
    part.replace(a.out)
    names = [f"{root}:{mode}" for mode in ("maj", "min") for root in "A A# B C C# D D# E F F# G G#".split()] + ["N"]
    moves = [[0. if i == j else CHANGE for j in range(len(names))] for i in range(len(names))]
    crf = dict(labels=names, pi=[0.] * len(names), A=moves, tau=[0.] * len(names))
    Path(a.out).with_name(f"{Path(a.out).stem}-crf.json").write_bytes(json.dumps(crf).encode())
    print(hashlib.sha256(Path(a.out).read_bytes()).hexdigest())


if __name__ == "__main__":
    main()
