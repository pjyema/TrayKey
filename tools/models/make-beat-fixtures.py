#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Writes the fixtures that pin the C# beat follower (TrayKey.TempoDetection) to madmom (docs/research/tempo-and-beat.md, "The beat light"):

    python make-beat-fixtures.py --export models --out tests/TrayKey.Tests/Fixtures

    beat-frontend.json     the front end's bands (madmom's filterbank cut at 22,050 Hz) and, for a test signal the C# makes the same way, the features of some frames
    beat-lstm.json         a small random LSTM network (and an ensemble of two), its weights in the layout of madmom-beats.json, and what madmom's own LSTM classes say of a random input
    beat-dbn.json          activations and the beats madmom's online DBN tracker issues on them, at the full range and in two narrower ones
    beat-activation.json   the real model's activation for a test signal, at some frames (the C# test needs madmom-beats.json and skips without it)

Numbers only: no audio and none of the model's weights (the small network is random). The signal is `export-madmom-beats.py`'s test signal, a formula both sides evaluate. Dev-only.
"""
from __future__ import annotations

import argparse
import base64
import importlib.util
import json
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent


def load(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


def numbers(array: np.ndarray, digits: int | None = None) -> list:
    flat = np.asarray(array).reshape(-1).astype(float)
    return [round(float(v), digits) if digits is not None else float(v) for v in flat]


def frontend_fixture(export, document: dict, filterbank: np.ndarray) -> dict:
    audio = export.test_audio(export.RATE, 3.0, 0.5)
    features = export.native_features(audio, filterbank)
    frames = [0, 1, 2, 3, 7, 40, 41, 42, 99, 100, 101, 150, 151, len(features) - 2, len(features) - 1]
    return {"sampleRate": export.RATE, "seconds": 3.0, "period": 0.5, "frames": len(features), "bands": document["bands"],
            "checked": [{"frame": f, "features": numbers(features[f], 7)} for f in frames]}


def small_network(rng: np.random.Generator, inputs: int, units: int, layers: int):
    """A random LSTM network built from madmom's own classes, and the same weights in the exporter's layout."""
    from madmom.ml.nn import NeuralNetwork
    from madmom.ml.nn.activations import sigmoid, tanh
    from madmom.ml.nn.layers import Cell, FeedForwardLayer, Gate, LSTMLayer

    madmom_layers, described, size = [], [], inputs
    for _ in range(layers):
        def gate(peephole: bool):
            w = rng.normal(0, 0.6, (size, units)).astype(np.float32)
            r = rng.normal(0, 0.6, (units, units)).astype(np.float32)
            b = rng.normal(0, 0.3, units).astype(np.float32)
            p = rng.normal(0, 0.3, units).astype(np.float32) if peephole else None
            return w, r, b, p

        g = {name: gate(name != "cell") for name in ("input", "forget", "cell", "output")}
        layer = LSTMLayer(Gate(g["input"][0], g["input"][2], g["input"][1], g["input"][3]),
                          Gate(g["forget"][0], g["forget"][2], g["forget"][1], g["forget"][3]),
                          Cell(g["cell"][0], g["cell"][2], g["cell"][1]),
                          Gate(g["output"][0], g["output"][2], g["output"][1], g["output"][3]), activation_fn=tanh)
        madmom_layers.append(layer)
        weights = np.zeros((4, units, size + units), dtype=np.float32)
        bias = np.zeros((4, units), dtype=np.float32)
        peephole = np.zeros((4, units), dtype=np.float32)
        for k, name in enumerate(("input", "forget", "cell", "output")):
            w, r, b, p = g[name]
            weights[k, :, :size] = w.T
            weights[k, :, size:] = r.T
            bias[k] = b
            if p is not None:
                peephole[k] = p
        described.append({"inputs": size, "units": units, "weights": base64.b64encode(weights.astype("<f4").tobytes()).decode(),
                          "bias": base64.b64encode(bias.astype("<f4").tobytes()).decode(), "peephole": base64.b64encode(peephole.astype("<f4").tobytes()).decode()})
        size = units
    out_w = rng.normal(0, 0.8, (units, 1)).astype(np.float32)
    out_b = np.float32(rng.normal(0, 0.3))
    madmom_layers.append(FeedForwardLayer(out_w, np.array([out_b], dtype=np.float32), activation_fn=sigmoid))
    network = NeuralNetwork(madmom_layers)
    return network, {"layers": described, "output": {"weights": base64.b64encode(out_w.reshape(-1).astype("<f4").tobytes()).decode(), "bias": float(out_b)}}


def lstm_fixture() -> dict:
    rng = np.random.default_rng(1)
    inputs, units, layers, steps = 6, 5, 3, 60
    first, first_json = small_network(rng, inputs, units, layers)
    second, second_json = small_network(rng, inputs, units, layers)
    x = np.abs(rng.normal(0.5, 0.7, (steps, inputs))).astype(np.float32)
    a = np.asarray(first(x.copy()), dtype=np.float32).reshape(-1)
    b = np.asarray(second(x.copy()), dtype=np.float32).reshape(-1)
    return {"inputs": inputs, "steps": steps, "input": numbers(x, 7), "networks": [first_json, second_json],
            "outputs": [numbers(a, 8), numbers(b, 8)], "average": numbers((a + b) / 2, 8)}


def train(frames: int, tempos: list[tuple[float, float]], noise: float, seed: int) -> np.ndarray:
    """A beat activation like a network's: a pulse a beat (its tempo changing along `tempos`, the BPM from each fraction of the run on), a little noise, between 0.02 and 0.98."""
    rng = np.random.default_rng(seed)
    bpm = np.zeros(frames)
    for start, value in tempos:
        bpm[int(start * frames):] = value
    phase = np.cumsum(bpm / 60.0 / 100.0)
    pulse = np.exp(-0.5 * ((((phase + 0.5) % 1.0) - 0.5) / 0.03) ** 2)                       # a bump at each whole phase
    return np.round(np.clip(0.03 + 0.9 * pulse + rng.normal(0, noise, frames), 0.02, 0.98), 6)


def dbn_fixture() -> dict:
    from madmom.features.beats import DBNBeatTrackingProcessor

    cases = []
    for name, activation, low, high in (
            ("120 bpm, the full range", train(1500, [(0, 120.0)], 0.04, 1), 55.0, 215.0),
            ("a change from 100 to 150 bpm, the full range", train(2000, [(0, 100.0), (0.5, 150.0)], 0.05, 2), 55.0, 215.0),
            ("128 bpm, narrowed to 100-140", train(1500, [(0, 128.0)], 0.04, 3), 100.0, 140.0),
            ("90 bpm with a silence, the full range", np.concatenate([train(700, [(0, 90.0)], 0.03, 4), np.full(400, 0.02), train(700, [(0, 90.0)], 0.03, 5)]), 55.0, 215.0)):
        beats = np.asarray(DBNBeatTrackingProcessor(min_bpm=low, max_bpm=high, fps=100, online=True)(activation.astype(np.float64)), dtype=float)
        cases.append({"name": name, "low": low, "high": high, "activation": numbers(activation, 6), "beats": numbers(beats)})
    return {"fps": 100, "cases": cases}


def activation_fixture(export, document: dict, filterbank: np.ndarray) -> dict:
    audio = export.test_audio(export.RATE, 10.0, 0.5)
    activation = export.reimplemented_activation(document, export.native_features(audio, filterbank))
    frames = list(range(0, len(activation), 7))
    return {"sampleRate": export.RATE, "seconds": 10.0, "period": 0.5, "frames": len(activation),
            "checked": [{"frame": f, "activation": round(float(activation[f]), 7)} for f in frames]}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--export", required=True, type=Path, help="the folder madmom-beats.json is in")
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    export = load("export_madmom_beats", HERE / "export-madmom-beats.py")
    document = json.loads((args.export / "madmom-beats.json").read_text(encoding="utf-8"))
    filterbank = export.madmom_frontend_filterbank()
    args.out.mkdir(parents=True, exist_ok=True)
    for name, content in (("beat-frontend.json", frontend_fixture(export, document, filterbank)), ("beat-lstm.json", lstm_fixture()), ("beat-dbn.json", dbn_fixture()),
                          ("beat-activation.json", activation_fixture(export, document, filterbank))):
        path = args.out / name
        path.write_text(json.dumps(content, separators=(",", ":")), encoding="utf-8", newline="\n")
        print(f"{name}: {path.stat().st_size / 1024:.0f} KB")


if __name__ == "__main__":
    main()
