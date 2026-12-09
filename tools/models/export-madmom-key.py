#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Exports madmom's 2018 key network (Korzeniowski and Widmer, "Genre-agnostic key classification with convolutional
neural networks", ISMIR 2018) as one ONNX graph that takes raw audio, as models/skey.onnx does.
(docs/research/key.md, "The fusion".)

    madmom-key.onnx   audio [1, samples], 22,050 Hz mono float  ->  probs [1, 24]
                      in madmom's class order (majors from A, then minors from A): madmom-key-keys.json

Inside the graph is madmom's own pipeline, at half its sample rate:

- frames of 4,096 samples (the 185.8 ms of madmom's 8,192 at 44.1 kHz) every 4,410 (0.2 s), centred on their
  reference sample and zero-padded at the edges, ceil(samples / 4,410) of them, as madmom's FramedSignal;
- madmom's Hann window sampled at the lower rate, the FFT's magnitude, doubled: the same sound in half the samples
  has half the magnitude, and the bins stay 5.38 Hz apart;
- madmom's logarithmic filterbank (24 bands per octave, 65-2,100 Hz, unique, normalised), a constant taken from madmom;
- log10(1 + x);
- the network: convolutions with batch norm (folded into them) and ELU, three 2x2 max pools, a 1x1 convolution to
  24 maps, the mean over time and frequency, and a softmax.

madmom convolves (scipy flips the kernel) where ONNX correlates, so every kernel is flipped here.

Dev-only: never shipped, never run by the app. It refuses to run unless madmom's model file is the pinned one, and
refuses to write anything unless the graph's network matches madmom's on stand-in spectrograms and its front end
matches madmom's on test tones (TOLERANCES). verify-madmom-export.py then checks it against madmom on real tracks.

    uv pip install --python menv\\Scripts\\python.exe onnx==1.23.0 onnxruntime==1.30.0
    menv\\Scripts\\python.exe tools/models/export-madmom-key.py --out models
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import sys
from pathlib import Path

import numpy as np
import onnx
import onnxruntime as ort
from onnx import TensorProto, helper, numpy_helper

MADMOM_COMMIT = "27f032e8947204902c675e5e341a3faf5dc86dae"          # CPJKU/madmom, built from git
MODELS_COMMIT = "7e3dc1b0cad499792767074d03c38b194b9b0a79"          # CPJKU/madmom_models, madmom's submodule there
MODEL_SHA256 = "c58ba553be1048877662a663a2670c0051b3c2c66d109b6042ba722ed0bfc7a6"   # key/2018/key_cnn.pkl, 2,670,279 bytes
LICENSE_SHA256 = "fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8"  # madmom_models' LICENSE (CC BY-NC-SA 4.0)
OPSET = 17
IR_VERSION = 8  # opset 17's own; onnx 1.23 would write 14, which ONNX Runtime 1.30 cannot read

RATE = 22050
FRAME = 4096
HOP = 4410
MADMOM_RATE = 44100
MADMOM_FRAME = 8192
MAGNITUDE_SCALE = 2.0

# Network: float32 arithmetic both sides. Front end: test tones synthesised at both rates, so the only differences are
# the window's sampling and float32 (8.4e-4 measured); in log10(1 + x) units.
TOLERANCES = {"network": 1e-4, "frontend": 5e-3}

KEY_LABELS = ["A major", "Bb major", "B major", "C major", "Db major", "D major", "Eb major", "E major", "F major",
              "F# major", "G major", "Ab major", "A minor", "Bb minor", "B minor", "C minor", "C# minor", "D minor",
              "D# minor", "E minor", "F minor", "F# minor", "G minor", "G# minor"]


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def fail(message: str) -> None:
    print(f"export-madmom-key: {message}", file=sys.stderr)
    sys.exit(1)


def load_network():
    """madmom's network, after checking its file is the pinned one."""
    from madmom.features.key import KEY_LABELS as MADMOM_LABELS
    from madmom.ml.nn import NeuralNetwork
    from madmom.models import KEY_CNN

    if list(MADMOM_LABELS) != KEY_LABELS:
        fail(f"madmom's key labels are not the ones this script writes: {MADMOM_LABELS}")
    if len(KEY_CNN) != 1:
        fail(f"expected one key network, madmom lists {len(KEY_CNN)}")
    path = Path(KEY_CNN[0])
    if sha256(path) != MODEL_SHA256:
        fail(f"{path} is not the pinned key_cnn.pkl (madmom_models {MODELS_COMMIT})")
    license_path = path.parents[2] / "LICENSE"
    if not license_path.exists() or sha256(license_path) != LICENSE_SHA256:
        fail(f"{license_path} is not madmom_models' pinned licence")
    return NeuralNetwork.load(str(path)), path, license_path


def madmom_filterbank() -> np.ndarray:
    """The filterbank madmom's key processor builds, taken from a spectrogram it computes: [4096 bins, bands]."""
    from madmom.audio.signal import FramedSignal, Signal
    from madmom.audio.spectrogram import LogarithmicFilteredSpectrogram
    from madmom.audio.stft import ShortTimeFourierTransform

    frames = FramedSignal(Signal(np.zeros(MADMOM_RATE * 2, dtype=np.float32), sample_rate=MADMOM_RATE),
                          frame_size=MADMOM_FRAME, fps=5)
    spec = LogarithmicFilteredSpectrogram(ShortTimeFourierTransform(frames), num_bands=24, fmin=65, fmax=2100,
                                          unique_filters=True)
    return np.asarray(spec.filterbank, dtype=np.float64)


def madmom_spectrogram(audio_44k: np.ndarray) -> np.ndarray:
    """madmom's key front end on float audio at 44.1 kHz: [frames, bands]."""
    from madmom.audio.signal import FramedSignal, Signal
    from madmom.audio.spectrogram import LogarithmicFilteredSpectrogram
    from madmom.audio.stft import ShortTimeFourierTransform

    frames = FramedSignal(Signal(audio_44k.astype(np.float32), sample_rate=MADMOM_RATE), frame_size=MADMOM_FRAME, fps=5)
    spec = LogarithmicFilteredSpectrogram(ShortTimeFourierTransform(frames), num_bands=24, fmin=65, fmax=2100,
                                          unique_filters=True)
    return np.asarray(spec, dtype=np.float64)


def network_nodes(network, source: str) -> tuple[list, list]:
    """madmom's layers as ONNX nodes from source [1, 1, time, bands] to 'probs' [1, 24]."""
    nodes, initializers = [], []
    layers = network.layers
    x, pad, k, conv = source, 0, 0, 0
    while k < len(layers):
        layer = layers[k]
        kind = type(layer).__name__
        if kind == "PadLayer":
            if tuple(layer.axes) != (0, 1) or layer.value != 0.0:
                fail(f"unexpected padding: {vars(layer)}")
            pad = int(layer.width)
        elif kind == "ConvolutionalLayer":
            if layer.stride != 1 or layer.pad != "valid":
                fail(f"unexpected convolution: stride {layer.stride}, pad {layer.pad}")
            weights = np.asarray(layer.weights, dtype=np.float64)                  # [in, out, time, bands]
            bias = np.broadcast_to(np.asarray(layer.bias, dtype=np.float64), (weights.shape[1],)).copy()
            weights = weights.transpose(1, 0, 2, 3)[:, :, ::-1, ::-1].copy()       # [out, in, ...], flipped
            activation = layer.activation_fn.__name__
            following = layers[k + 1] if k + 1 < len(layers) else None
            if type(following).__name__ == "BatchNormLayer":
                scale = np.asarray(following.gamma, np.float64) * np.asarray(following.inv_std, np.float64)
                shift = np.asarray(following.beta, np.float64) - np.asarray(following.mean, np.float64) * scale
                weights = weights * scale[:, None, None, None]
                bias = bias * scale + shift
                activation = following.activation_fn.__name__
                k += 1
            name = f"conv{conv}"
            initializers += [numpy_helper.from_array(weights.astype(np.float32), f"{name}.weight"),
                             numpy_helper.from_array(bias.astype(np.float32), f"{name}.bias")]
            nodes.append(helper.make_node("Conv", [x, f"{name}.weight", f"{name}.bias"], [name],
                                          kernel_shape=list(weights.shape[2:]), pads=[pad] * 4))
            x, pad = name, 0
            if activation == "elu":
                nodes.append(helper.make_node("Elu", [x], [f"{name}.elu"], alpha=1.0))
                x = f"{name}.elu"
            elif activation != "linear":
                fail(f"unexpected activation {activation}")
            conv += 1
        elif kind == "MaxPoolLayer":
            if tuple(layer.size) != (2, 2) or tuple(layer.stride) != (2, 2):
                fail(f"unexpected pooling: {vars(layer)}")
            nodes.append(helper.make_node("MaxPool", [x], [f"pool{k}"], kernel_shape=[2, 2], strides=[2, 2]))
            x = f"pool{k}"
        elif kind == "AverageLayer":
            if tuple(layer.axis) != (0, 1):
                fail(f"unexpected average: {vars(layer)}")
            nodes.append(helper.make_node("ReduceMean", [x], ["logits"], axes=[2, 3], keepdims=0))
            x = "logits"
        else:
            fail(f"unexpected layer {kind}")
        k += 1
    if x != "logits":
        fail("the network does not end in an average")
    nodes.append(helper.make_node("Softmax", ["logits"], ["probs"], axis=1))
    return nodes, initializers


def frontend_nodes(filterbank: np.ndarray) -> tuple[list, list, int]:
    """audio [1, samples] -> 'spectrogram' [1, 1, frames, bands]: madmom's front end at 22,050 Hz."""
    rows = int(np.nonzero(filterbank.any(axis=1))[0].max()) + 1            # the bins any band uses
    window = np.hanning(MADMOM_FRAME)[::2]                                   # madmom's window, sampled at half the rate
    initializers = [
        numpy_helper.from_array(np.array([0, FRAME // 2, 0, FRAME // 2], dtype=np.int64), "pads"),
        numpy_helper.from_array(np.array(HOP, dtype=np.int64), "hop"),
        numpy_helper.from_array(window.astype(np.float32), "window"),
        numpy_helper.from_array(np.array(FRAME, dtype=np.int64), "frame_length"),
        numpy_helper.from_array(np.array([0], dtype=np.int64), "zero"),
        numpy_helper.from_array(np.array([1], dtype=np.int64), "one"),
        numpy_helper.from_array(np.array([2], dtype=np.int64), "two"),
        numpy_helper.from_array(np.array([3], dtype=np.int64), "three"),
        numpy_helper.from_array(np.array([rows], dtype=np.int64), "rows"),
        numpy_helper.from_array(np.array([HOP - 1], dtype=np.int64), "hop_less_one"),
        numpy_helper.from_array(np.array([HOP], dtype=np.int64), "hop_vector"),
        numpy_helper.from_array(np.array(MAGNITUDE_SCALE, dtype=np.float32), "scale"),
        numpy_helper.from_array(filterbank[:rows].astype(np.float32), "filterbank"),
        numpy_helper.from_array(np.array(1.0, dtype=np.float32), "one_float"),
        numpy_helper.from_array(np.array(1.0 / np.log(10.0), dtype=np.float32), "inverse_ln10"),
    ]
    nodes = [
        # ceil(samples / hop) frames, as madmom's FramedSignal (end='normal')
        helper.make_node("Shape", ["audio"], ["audio_shape"]),
        helper.make_node("Gather", ["audio_shape", "one"], ["samples"], axis=0),
        helper.make_node("Add", ["samples", "hop_less_one"], ["samples_up"]),
        helper.make_node("Div", ["samples_up", "hop_vector"], ["frames"]),
        # centred frames: frame i starts at i * hop - frame / 2, zeros outside the audio
        helper.make_node("Pad", ["audio", "pads"], ["padded"], mode="constant"),
        helper.make_node("Unsqueeze", ["padded", "two"], ["signal"]),
        helper.make_node("STFT", ["signal", "hop", "window", "frame_length"], ["stft"], onesided=1),
        helper.make_node("Slice", ["stft", "zero", "frames", "one"], ["stft_frames"]),
        helper.make_node("Slice", ["stft_frames", "zero", "rows", "two"], ["stft_bins"]),
        helper.make_node("Mul", ["stft_bins", "stft_bins"], ["squares"]),
        helper.make_node("ReduceSum", ["squares", "three"], ["power"], keepdims=0),
        helper.make_node("Sqrt", ["power"], ["magnitude"]),
        helper.make_node("Mul", ["magnitude", "scale"], ["magnitude_44k"]),
        helper.make_node("MatMul", ["magnitude_44k", "filterbank"], ["filtered"]),
        helper.make_node("Add", ["filtered", "one_float"], ["filtered_plus_one"]),
        helper.make_node("Log", ["filtered_plus_one"], ["ln"]),
        helper.make_node("Mul", ["ln", "inverse_ln10"], ["log_spec"]),
        helper.make_node("Unsqueeze", ["log_spec", "one"], ["spectrogram"]),
    ]
    return nodes, initializers, rows


def build(network, filterbank: np.ndarray, outputs: list[str]) -> onnx.ModelProto:
    front, front_init, _ = frontend_nodes(filterbank)
    net, net_init = network_nodes(network, "spectrogram")
    bands = filterbank.shape[1]
    declared = {
        "probs": helper.make_tensor_value_info("probs", TensorProto.FLOAT, [1, 24]),
        "spectrogram": helper.make_tensor_value_info("spectrogram", TensorProto.FLOAT, [1, 1, "frames", bands]),
    }
    graph = helper.make_graph(
        front + net, "madmom_key_2018",
        [helper.make_tensor_value_info("audio", TensorProto.FLOAT, [1, "samples"])],
        [declared[o] for o in outputs],
        front_init + net_init)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", OPSET)], producer_name="TrayKey",
                              ir_version=IR_VERSION)
    model.doc_string = ("madmom 2018 key CNN (Korzeniowski and Widmer, ISMIR 2018), madmom_models "
                        f"{MODELS_COMMIT}, weights CC BY-NC-SA 4.0; converted to ONNX with its front end at 22,050 Hz")
    onnx.checker.check_model(model)
    return model


def network_only(network, bands: int) -> onnx.ModelProto:
    nodes, initializers = network_nodes(network, "spectrogram")
    graph = helper.make_graph(
        nodes, "madmom_key_network",
        [helper.make_tensor_value_info("spectrogram", TensorProto.FLOAT, [1, 1, "frames", bands])],
        [helper.make_tensor_value_info("probs", TensorProto.FLOAT, [1, 24])], initializers)
    return helper.make_model(graph, opset_imports=[helper.make_opsetid("", OPSET)], ir_version=IR_VERSION)


def session(model: onnx.ModelProto) -> ort.InferenceSession:
    options = ort.SessionOptions()
    options.intra_op_num_threads = 1
    options.inter_op_num_threads = 1
    return ort.InferenceSession(model.SerializeToString(), options, providers=["CPUExecutionProvider"])


def softmax(x: np.ndarray) -> np.ndarray:
    e = np.exp(x - x.max())
    return e / e.sum()


def tones(rate: int, seconds: float, seed: int) -> np.ndarray:
    """A chord of harmonic tones and a little noise below 5 kHz, the same continuous signal at any rate."""
    rng = np.random.default_rng(seed)
    t = np.arange(int(rate * seconds)) / rate
    signal = np.zeros_like(t)
    total = 0.0
    for midi in rng.choice(np.arange(36, 84), size=5, replace=False):
        f = 440.0 * 2 ** ((midi - 69) / 12) * (1 + rng.uniform(-0.01, 0.01))
        for h in range(1, 6):
            if f * h < 5000:
                signal += (0.2 / h) * np.sin(2 * np.pi * f * h * t + rng.uniform(0, 2 * np.pi))
                total += 0.2 / h
    # Faded in and out over 50 ms: a tone that starts at full level is a step, which has no bandwidth limit and aliases
    # differently at the two rates (real audio has been through a resampler's low-pass filter). Scaled by the partials'
    # total amplitude, not the sampled peak, which also differs between the two rates.
    fade = np.minimum(1.0, np.minimum(t, t[-1] - t) / 0.05)
    return (signal * (0.5 - 0.5 * np.cos(np.pi * fade)) * (0.8 / total)).astype(np.float32)


def check_network(network, bands: int) -> float:
    """The graph's network against madmom's on stand-in spectrograms of several lengths."""
    ours = session(network_only(network, bands))
    worst = 0.0
    rng = np.random.default_rng(2018)
    for frames in (15, 16, 17, 40, 75, 76, 301):
        spec = rng.uniform(0.0, 3.0, size=(frames, bands)).astype(np.float32)
        theirs = softmax(np.asarray(network.process(spec), dtype=np.float64).ravel())
        mine = ours.run(None, {"spectrogram": spec[None, None]})[0][0]
        worst = max(worst, float(np.abs(mine - theirs).max()))
    return worst


def check_frontend(model: onnx.ModelProto) -> float:
    """The graph's spectrogram at 22,050 Hz against madmom's at 44,100 Hz, on the same test tones."""
    ours = session(model)
    worst = 0.0
    for seconds, seed in ((3.0, 1), (15.0, 2), (7.3, 3), (4410 * 3 / RATE, 4)):
        theirs = madmom_spectrogram(tones(MADMOM_RATE, seconds, seed))
        mine = ours.run(["spectrogram"], {"audio": tones(RATE, seconds, seed)[None, :]})[0][0, 0]
        if mine.shape != theirs.shape:
            fail(f"front end: {mine.shape} frames x bands here, madmom {theirs.shape} ({seconds} s)")
        worst = max(worst, float(np.abs(mine - theirs).max()))
    return worst


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", required=True, type=Path, help="where to write madmom-key.onnx and its files")
    args = parser.parse_args()

    network, model_path, license_path = load_network()
    filterbank = madmom_filterbank()
    bands = filterbank.shape[1]

    network_error = check_network(network, bands)
    print(f"network against madmom's: largest probability difference {network_error:.2e}")
    if network_error > TOLERANCES["network"]:
        fail(f"the network differs from madmom's by {network_error:.2e} (limit {TOLERANCES['network']})")

    frontend_error = check_frontend(build(network, filterbank, ["probs", "spectrogram"]))
    print(f"front end against madmom's: largest log-magnitude difference {frontend_error:.2e}")
    if frontend_error > TOLERANCES["frontend"]:
        fail(f"the front end differs from madmom's by {frontend_error:.2e} (limit {TOLERANCES['frontend']})")

    args.out.mkdir(parents=True, exist_ok=True)
    onnx_path = args.out / "madmom-key.onnx"
    onnx.save(build(network, filterbank, ["probs"]), onnx_path)
    keys_path = args.out / "madmom-key-keys.json"
    keys_path.write_text(json.dumps(KEY_LABELS, indent=1) + "\n", encoding="utf-8", newline="\n")
    license_out = args.out / "madmom-LICENSE"
    shutil.copyfile(license_path, license_out)

    manifest = {
        "model": "madmom 2018 key CNN (Korzeniowski and Widmer, ISMIR 2018)",
        "source": {"madmom": MADMOM_COMMIT, "madmom_models": MODELS_COMMIT, "file": "key/2018/key_cnn.pkl",
                   "sha256": MODEL_SHA256},
        "licence": "CC BY-NC-SA 4.0 (madmom-LICENSE); changed: converted to ONNX, front end at 22,050 Hz",
        "input": "audio [1, samples], 22,050 Hz mono float, not normalised",
        "output": "probs [1, 24] in madmom-key-keys.json's order",
        "opset": OPSET,
        "checks": {"network_max_probability_difference": network_error,
                   "frontend_max_log_magnitude_difference": frontend_error},
        "versions": {"numpy": np.__version__, "onnx": onnx.__version__, "onnxruntime": ort.__version__},
        "files": {p.name: sha256(p) for p in (onnx_path, keys_path, license_out)},
    }
    (args.out / "madmom-key-export-manifest.json").write_text(json.dumps(manifest, indent=1) + "\n", encoding="utf-8",
                                                               newline="\n")
    print(f"wrote {onnx_path} ({onnx_path.stat().st_size:,} bytes), sha256 {manifest['files'][onnx_path.name]}")


if __name__ == "__main__":
    main()
