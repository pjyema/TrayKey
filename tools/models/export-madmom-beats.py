#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Exports madmom's online beat networks (Böck, Krebs and Widmer, "Joint Beat and Downbeat Tracking with Recurrent Neural Networks", ISMIR 2016; `RNNBeatProcessor(online=True)`: eight LSTM networks, averaged)
as one JSON file for the live beat follower (docs/research/tempo-and-beat.md, "The beat light"):

    madmom-beats.json   the networks' weights (float32, base64), the filterbank of the front end at 22,050 Hz, and the tracker's constants

The app reads it with plain C# (TrayKey.TempoDetection's BeatNetworks): a streaming LSTM wants its state kept between frames, which a graph runtime would only make clumsy. The front end the
networks were trained on is madmom's at 44,100 Hz: frames of 2,048 samples every 441 (100 a second), the window ending at the frame's time, `np.hanning`, the magnitudes of a half spectrum,
filtered by madmom's logarithmic filterbank (12 bands an octave, 30-17,000 Hz, area-normalised: 81 bands), `log10(1 + x)`, and the positive rise since the frame before, stacked on it: 162
inputs. At 22,050 Hz the same frame is 1,024 samples every 220.5, the window madmom's, at the samples that fall on the audio's own (every second one, from the first or the second, as the frame's place falls), the magnitudes doubled (the same sound in half the samples has half the
magnitude, and the bins stay 21.5 Hz apart: the key's and the chords' front ends do the same), and the bands above the Nyquist frequency (11 kHz) are not there: the same as madmom's own front
end gives for audio that has been resampled up from 22,050 Hz, which is what docs/research/tempo-and-beat.md, "The beat light", measured.

Dev-only: never shipped by the app's code, never run by the app; the file it writes is a release asset (L6). It refuses to run unless madmom's model files are the pinned ones, and refuses to write
anything unless its numpy re-implementation of the networks matches madmom's on test input and the 22,050 Hz front end matches madmom's on audio resampled up from 22,050 Hz (TOLERANCES), and two runs
give one SHA-256. verify-madmom-beats-export.py then checks the whole chain on real tracks.

    uv pip install --python menv\\Scripts\\python.exe numpy scipy
    menv\\Scripts\\python.exe tools/models/export-madmom-beats.py --out models
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import shutil
import sys
import tempfile
from pathlib import Path

import numpy as np

MADMOM_COMMIT = "27f032e8947204902c675e5e341a3faf5dc86dae"          # CPJKU/madmom, built from git
MODELS_COMMIT = "7e3dc1b0cad499792767074d03c38b194b9b0a79"          # CPJKU/madmom_models, madmom's submodule there
NETWORK_SHA256 = {
    "beats/2016/beats_lstm_1.pkl": "baab78a188d220d6972fdb91040f375ae711d96489bdb471ff7268124cc47725",
    "beats/2016/beats_lstm_2.pkl": "af222e0cb79f49b680a87952e13dd755b71f5b81128b3318d4e99bdd458dba26",
    "beats/2016/beats_lstm_3.pkl": "fc54ea5248fca54385312e17974cac07ca4a1a97432dc1dd1c02c364b4cd717a",
    "beats/2016/beats_lstm_4.pkl": "7a355cf7167607f3543e73b8b2ba06ffa481d1cd7443376d4e3378ef6d28f1ae",
    "beats/2016/beats_lstm_5.pkl": "849d563129e1b77df72c9b5e0d13a02f5a3eeffe3189b91a3edb73f864dc19c9",
    "beats/2016/beats_lstm_6.pkl": "cae69664e3058ad3fed74dcd53414284096913cae8c9b2726375a555701202c8",
    "beats/2016/beats_lstm_7.pkl": "bbc47b60c3c7e3f2026e234847aa91b41d3faf8cc61f81b8f523c4567a7b6c46",
    "beats/2016/beats_lstm_8.pkl": "78459e9ef8af334ffa88eb8a36ababf04e51d7abdad2daaabd56dd99ccad2f3e",
}
LICENSE_SHA256 = "fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8"    # madmom_models' LICENSE (CC BY-NC-SA 4.0)

RATE = 22050
FRAME = 1024
MADMOM_RATE = 44100
MADMOM_FRAME = 2048
MADMOM_HOP = 441
FPS = 100
MAGNITUDE_SCALE = 2.0
INPUTS = 162
BANDS = 81
UNITS = 25
LAYERS = 3
GATES = ("input", "forget", "cell", "output")

# The tracker is madmom's DBNBeatTrackingProcessor(online=True) at its defaults.
DBN = {"min_bpm": 55.0, "max_bpm": 215.0, "fps": FPS, "transition_lambda": 100.0, "observation_lambda": 16.0}

# Networks: float32 arithmetic both sides (a few thousand multiply-adds a unit, three layers deep): the activation, 0 to 1. Front end: log10(1 + x) units, as for the chords (their measured 8.4e-4).
TOLERANCES = {"network": 2e-5, "frontend": 1e-2}


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def fail(message: str) -> None:
    print(f"export-madmom-beats: {message}", file=sys.stderr)
    sys.exit(1)


def load_networks():
    """madmom's eight online beat networks, after checking their files are the pinned ones."""
    from madmom.ml.nn import NeuralNetwork
    from madmom.models import BEATS_LSTM

    if len(BEATS_LSTM) != len(NETWORK_SHA256):
        fail(f"expected {len(NETWORK_SHA256)} networks, madmom lists {len(BEATS_LSTM)}")
    networks = []
    for path, (name, digest) in zip(sorted(Path(p) for p in BEATS_LSTM), sorted(NETWORK_SHA256.items())):
        if path.as_posix().split("/models/")[-1] != name or sha256(path) != digest:
            fail(f"{path} is not the pinned {name} (madmom_models {MODELS_COMMIT})")
        networks.append(NeuralNetwork.load(str(path)))
    license_path = Path(sorted(BEATS_LSTM)[0]).parents[2] / "LICENSE"
    if not license_path.exists() or sha256(license_path) != LICENSE_SHA256:
        fail(f"{license_path} is not madmom_models' pinned licence")
    return networks, license_path


def madmom_frontend_filterbank() -> np.ndarray:
    """The filterbank madmom's online beat front end builds, from a spectrogram it computes: [1,024 bins, 81 bands] at 44,100 Hz."""
    from madmom.audio.signal import FramedSignal, Signal
    from madmom.audio.spectrogram import FilteredSpectrogram
    from madmom.audio.stft import ShortTimeFourierTransform

    frames = FramedSignal(Signal(np.zeros(MADMOM_RATE * 2, dtype=np.float32), sample_rate=MADMOM_RATE), frame_size=MADMOM_FRAME, fps=FPS, origin="online")
    spec = FilteredSpectrogram(ShortTimeFourierTransform(frames), num_bands=12, fmin=30, fmax=17000, norm_filters=True)
    return np.asarray(spec.filterbank, dtype=np.float64)


def madmom_features(audio: np.ndarray, rate: int) -> np.ndarray:
    """madmom's online beat features on float audio: [frames, 162]; at a rate other than 44,100 Hz madmom resamples first."""
    from madmom.audio.signal import Signal
    from madmom.features.beats import RNNBeatProcessor

    processor = RNNBeatProcessor(online=True, origin="online")
    return np.asarray(processor.processors[0](Signal(audio.astype(np.float32), sample_rate=rate)), dtype=np.float32)


def cut_filterbank(filterbank: np.ndarray) -> list[dict]:
    """The bands that have anything under the Nyquist frequency of 22,050 Hz audio (bins 0-511), each as its first bin and its weights."""
    half = filterbank[:FRAME // 2]
    bands = []
    for band in range(filterbank.shape[1]):
        nonzero = np.nonzero(half[:, band])[0]
        if len(nonzero) == 0:
            bands.append({"first": 0, "weights": []})
            continue
        first, last = int(nonzero[0]), int(nonzero[-1])
        bands.append({"first": first, "weights": [float(w) for w in half[first:last + 1, band]]})
    return bands


def encode(array: np.ndarray) -> str:
    return base64.b64encode(np.ascontiguousarray(array, dtype="<f4").tobytes()).decode("ascii")


def layer_arrays(layer, inputs: int) -> dict:
    """One LSTM layer as the arrays the C# reads: the weights of each gate and unit over [the layer's input, then the previous output], in the order GATES; the biases; the peepholes."""
    gates = [layer.input_gate, layer.forget_gate, layer.cell, layer.output_gate]
    weights = np.zeros((4, UNITS, inputs + UNITS), dtype=np.float32)
    bias = np.zeros((4, UNITS), dtype=np.float32)
    peephole = np.zeros((4, UNITS), dtype=np.float32)
    for g, gate in enumerate(gates):
        w = np.asarray(gate.weights, dtype=np.float32)
        r = np.asarray(gate.recurrent_weights, dtype=np.float32)
        if w.shape != (inputs, UNITS) or r.shape != (UNITS, UNITS):
            fail(f"unexpected gate shapes {w.shape}, {r.shape}")
        weights[g, :, :inputs] = w.T
        weights[g, :, inputs:] = r.T
        bias[g] = np.broadcast_to(np.asarray(gate.bias, dtype=np.float32), (UNITS,))
        if g != 2:
            if gate.peephole_weights is None:
                fail("a gate without peepholes")
            peephole[g] = np.asarray(gate.peephole_weights, dtype=np.float32)
        elif getattr(gate, "peephole_weights", None) is not None:
            fail("the cell has peepholes")
    if layer.activation_fn.__name__ != "tanh":
        fail(f"unexpected LSTM activation {layer.activation_fn.__name__}")
    if np.any(layer.init) or np.any(layer.cell_init):
        fail("an LSTM layer does not start from zero")
    return {"inputs": inputs, "units": UNITS, "weights": encode(weights), "bias": encode(bias), "peephole": encode(peephole)}


def network_json(network) -> dict:
    layers = network.layers
    kinds = [type(layer).__name__ for layer in layers]
    if kinds != ["LSTMLayer"] * LAYERS + ["FeedForwardLayer"]:
        fail(f"unexpected layers {kinds}")
    out = layers[-1]
    if out.activation_fn.__name__ != "sigmoid":
        fail(f"unexpected output activation {out.activation_fn.__name__}")
    weights = np.asarray(out.weights, dtype=np.float32).reshape(-1)
    if weights.shape != (UNITS,):
        fail(f"unexpected output weights {np.asarray(out.weights).shape}")
    return {"layers": [layer_arrays(layer, INPUTS if k == 0 else UNITS) for k, layer in enumerate(layers[:LAYERS])],
            "output": {"weights": encode(weights), "bias": float(np.asarray(out.bias, dtype=np.float32).reshape(-1)[0])}}


def sigmoid(x: np.ndarray) -> np.ndarray:
    return 0.5 + 0.5 * np.tanh(0.5 * x)          # madmom's


def reimplemented_activation(document: dict, features: np.ndarray) -> np.ndarray:
    """The networks as the C# runs them, from the JSON alone, in numpy: the average of the eight outputs, frame by frame."""
    outputs = []
    for network in document["networks"]:
        states = []
        for layer in network["layers"]:
            inputs, units = layer["inputs"], layer["units"]
            weights = np.frombuffer(base64.b64decode(layer["weights"]), dtype="<f4").reshape(4, units, inputs + units)
            bias = np.frombuffer(base64.b64decode(layer["bias"]), dtype="<f4").reshape(4, units)
            peephole = np.frombuffer(base64.b64decode(layer["peephole"]), dtype="<f4").reshape(4, units)
            states.append((weights, bias, peephole, np.zeros(units, dtype=np.float32), np.zeros(units, dtype=np.float32)))
        out_w = np.frombuffer(base64.b64decode(network["output"]["weights"]), dtype="<f4")
        out_b = np.float32(network["output"]["bias"])
        result = np.zeros(len(features), dtype=np.float32)
        for t, x in enumerate(features):
            for k, (weights, bias, peephole, prev, state) in enumerate(states):
                z = np.concatenate([x, prev]).astype(np.float32)
                pre = weights @ z + bias                                            # [4, units]
                i = sigmoid(pre[0] + peephole[0] * state)
                f = sigmoid(pre[1] + peephole[1] * state)
                c = np.tanh(pre[2])
                state = c * i + state * f
                o = sigmoid(pre[3] + peephole[3] * state)
                prev = (np.tanh(state) * o).astype(np.float32)
                states[k] = (weights, bias, peephole, prev, state.astype(np.float32))
                x = prev
            result[t] = sigmoid(np.float32(x @ out_w + out_b))
        outputs.append(result)
    return np.mean(outputs, axis=0)


def frame_position(n: int) -> tuple[int, int]:
    """Frame n of madmom's 44,100 Hz front end in 22,050 Hz audio: its last sample, and the offset (0 or 1) of the 2,048-point window's samples that fall on the audio's own samples.
    The frame's window covers samples 441 n - 2,047 to 441 n at 44,100 Hz, and the audio's samples sit at the even ones: 1,024 of them, ending at 441 n // 2."""
    end = (MADMOM_HOP * n) // 2
    first = end - (FRAME - 1)
    return end, 2 * first - (MADMOM_HOP * n - (MADMOM_FRAME - 1))


def native_features(audio_22k: np.ndarray, filterbank: np.ndarray) -> np.ndarray:
    """The front end at 22,050 Hz as the C# runs it: [frames, 162], frame n ending where madmom's does, zeros before the start."""
    window = np.hanning(MADMOM_FRAME)
    bands = cut_filterbank(filterbank)
    count = (2 * len(audio_22k) - 1) // MADMOM_HOP + 1                    # madmom's frames for the audio at twice the rate: ceil(2 samples / 441)
    padded = np.concatenate([np.zeros(FRAME - 1, dtype=np.float32), audio_22k.astype(np.float32)])
    spec = np.zeros((count, BANDS), dtype=np.float64)
    for n in range(count):
        end, offset = frame_position(n)
        frame = padded[end:end + FRAME] * window[offset::2][:FRAME]
        magnitude = np.abs(np.fft.rfft(frame))[:FRAME // 2] * MAGNITUDE_SCALE
        for b, band in enumerate(bands):
            if band["weights"]:
                w = np.asarray(band["weights"])
                spec[n, b] = float(np.dot(magnitude[band["first"]:band["first"] + len(w)], w))
    logs = np.log10(1.0 + spec)
    rise = np.zeros_like(logs)
    rise[1:] = np.maximum(logs[1:] - logs[:-1], 0)
    return np.hstack([logs, rise]).astype(np.float32)


def test_audio(rate: int, seconds: float, period: float = 0.5) -> np.ndarray:
    """Clicks every `period` seconds over a drone, the same continuous signal at any rate, faded in and out."""
    t = np.arange(int(rate * seconds)) / rate
    signal = 0.15 * np.sin(2 * np.pi * 110 * t) + 0.05 * np.sin(2 * np.pi * 220.5 * t + 1.0)
    for beat in np.arange(period / 2, seconds, period):
        local = t - beat
        after = np.maximum(local, 0)
        signal += np.where(local >= 0, 0.5 * np.exp(-after * 60) * np.sin(2 * np.pi * 180 * local), 0)
        signal += np.where(local >= 0, 0.1 * np.exp(-after * 200) * np.sin(2 * np.pi * 2400 * local), 0)
    fade = np.minimum(1.0, np.minimum(t, t[-1] - t) / 0.05)
    return (signal * (0.5 - 0.5 * np.cos(np.pi * fade))).astype(np.float32)


def upsampled(audio_22k: np.ndarray) -> np.ndarray:
    """What the screen gave madmom: the 22,050 Hz audio at 44,100 Hz, by scipy's polyphase filter."""
    from scipy.signal import resample_poly
    return resample_poly(audio_22k, 2, 1).astype(np.float32)


def check_network(networks, document: dict) -> float:
    """The numpy re-implementation of the networks (the C#'s arithmetic) against madmom's own, on stand-in features of several lengths."""
    from madmom.ml.nn import NeuralNetworkEnsemble
    from madmom.models import BEATS_LSTM

    ensemble = NeuralNetworkEnsemble.load(BEATS_LSTM)
    worst = 0.0
    rng = np.random.default_rng(2016)
    for frames in (1, 7, 60, 250):
        features = np.abs(rng.normal(0.4, 0.5, size=(frames, INPUTS))).astype(np.float32)
        theirs = np.asarray(ensemble(features), dtype=np.float32).reshape(-1)
        mine = reimplemented_activation(document, features)
        worst = max(worst, float(np.abs(mine - theirs).max()))
    return worst


def check_frontend(filterbank: np.ndarray) -> float:
    """The 22,050 Hz front end against madmom's on the same audio resampled up to 44,100 Hz, over the frames both have: the largest difference in a feature."""
    worst = 0.0
    for seconds, period in ((4.0, 0.5), (9.3, 0.43), (2.2, 0.6)):
        audio = test_audio(RATE, seconds, period)
        theirs = madmom_features(upsampled(audio), MADMOM_RATE)
        mine = native_features(audio, filterbank)
        frames = min(len(mine), len(theirs))
        worst = max(worst, float(np.abs(mine[:frames] - theirs[:frames]).max()))
    return worst


def build_document(networks, filterbank: np.ndarray) -> dict:
    return {
        "model": "madmom 2016 online beat networks (Böck, Krebs and Widmer, ISMIR 2016), eight LSTMs, their outputs averaged",
        "format": 1,
        "licence": "CC BY-NC-SA 4.0 (madmom-LICENSE); changed: weights re-laid out, front end at 22,050 Hz",
        "sampleRate": RATE,
        "fps": FPS,
        "frame": {"samples": FRAME, "hopAt44100": MADMOM_HOP, "window": "np.hanning(2048), the samples of it that fall on the audio's own: from offset 0 or 1 at every second sample",
                  "magnitudeScale": MAGNITUDE_SCALE,
                  "first": "frame n ends at sample 441 n // 2 (the frame's time is that of its last sample); zeros before the start; offset = 2 (end - 1,023) - (441 n - 2,047)"},
        "inputs": INPUTS,
        "bands": cut_filterbank(filterbank),
        "layout": {"gates": list(GATES), "weights": "[gate][unit][input then previous output], float32 little endian", "bias": "[gate][unit]",
                   "peephole": "[gate][unit], none for the cell", "network": "three LSTM layers of 25 units, then sigmoid(output . weights + bias)"},
        "dbn": DBN,
        "networks": [network_json(network) for network in networks],
    }


def write_all(out: Path, networks, filterbank: np.ndarray, license_path: Path) -> dict[str, str]:
    out.mkdir(parents=True, exist_ok=True)
    text = json.dumps(build_document(networks, filterbank), separators=(",", ":"), ensure_ascii=False)
    (out / "madmom-beats.json").write_text(text + "\n", encoding="utf-8", newline="\n")
    shutil.copyfile(license_path, out / "madmom-LICENSE")
    return {"madmom-beats.json": sha256(out / "madmom-beats.json"), "madmom-LICENSE": sha256(out / "madmom-LICENSE")}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", required=True, type=Path, help="where to write the files")
    args = parser.parse_args()

    networks, license_path = load_networks()
    filterbank = madmom_frontend_filterbank()
    if filterbank.shape != (MADMOM_FRAME // 2, BANDS):
        fail(f"madmom's filterbank is {filterbank.shape}, not {(MADMOM_FRAME // 2, BANDS)}")

    document = build_document(networks, filterbank)
    network_error = check_network(networks, document)
    print(f"networks against madmom's: largest activation difference {network_error:.2e}")
    if network_error > TOLERANCES["network"]:
        fail(f"the networks differ from madmom's by {network_error:.2e} (limit {TOLERANCES['network']})")

    frontend_error = check_frontend(filterbank)
    print(f"front end against madmom's on audio resampled up: largest feature difference {frontend_error:.2e}")
    if frontend_error > TOLERANCES["frontend"]:
        fail(f"the front end differs from madmom's by {frontend_error:.2e} (limit {TOLERANCES['frontend']})")

    hashes = write_all(args.out, networks, filterbank, license_path)
    with tempfile.TemporaryDirectory() as scratch:
        again = write_all(Path(scratch), networks, filterbank, license_path)
    if again != hashes:
        fail(f"two exports differ: {hashes} against {again}")
    print("two exports give the same files")

    manifest = {
        "model": "madmom 2016 online beat networks (Böck, Krebs and Widmer, ISMIR 2016)",
        "source": {"madmom": MADMOM_COMMIT, "madmom_models": MODELS_COMMIT, "files": NETWORK_SHA256},
        "licence": "CC BY-NC-SA 4.0 (madmom-LICENSE); changed: weights re-laid out as JSON, front end at 22,050 Hz",
        "input": {"madmom-beats.json": "read by TrayKey.TempoDetection's BeatNetworks: audio at 22,050 Hz mono float, not normalised, 100 feature frames a second"},
        "output": {"madmom-beats.json": "a beat activation per frame, 0 to 1, for madmom's DBN tracker (55-215 BPM) to follow"},
        "checks": {"network_max_activation_difference": network_error, "frontend_max_feature_difference": frontend_error},
        "versions": {"numpy": np.__version__},
        "files": hashes,
    }
    (args.out / "madmom-beats-export-manifest.json").write_text(json.dumps(manifest, indent=1) + "\n", encoding="utf-8", newline="\n")
    for name, digest in hashes.items():
        print(f"wrote {name} sha256 {digest}")


if __name__ == "__main__":
    main()
