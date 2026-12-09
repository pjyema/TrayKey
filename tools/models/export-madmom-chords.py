#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Exports madmom's 2016 chord CNN (Korzeniowski and Widmer, "A Fully Convolutional Deep Auditory Model for Musical Chord Recognition", MLSP 2016) as two ONNX
graphs and one JSON file, for the chords of the song analysis window (whole files).

    madmom-chords-frontend.onnx   audio [1, samples], 22,050 Hz mono float  ->  spectrogram [1, frames, 113]
    madmom-chords.onnx            windows [n, 23, 113]                       ->  scores [n, 25]
    madmom-chords-crf.json        the CRF's transitions and start potential, and the class order: the majors from A, the minors from A, then no chord

Inside the front end is madmom's own pipeline at half its sample rate, as madmom-key.onnx's is: frames of 4,096 samples (the 185.8 ms of madmom's 8,192 at 44.1 kHz) every
2,205 (0.1 s), madmom's Hann window sampled at the lower rate, the FFT's magnitude doubled (the same sound in half the samples has half the magnitude, and the bins stay 5.38 Hz
apart), madmom's logarithmic filterbank (24 bands per octave, 60-2,600 Hz, unique: 113 bands), log10(1 + x). The frames are not centred: the first one starts at sample 0, so
the caller puts the audio where it wants a frame to be centred (a frame centred on sample c needs samples c - 2,048 up to c + 2,048, zeros outside the audio).

The network reads 23 frames, 11 either side of the one it labels (madmom pads 11 frames of zeros at each end of a file), valid convolutions with batch norm folded in and ReLU,
two max pools over frequency, the mean over the last three frames and over frequency (128 features), and the CRF's observation weights and bias: x W + c. A caller that has
heard fewer than 11 frames after the one it labels fills the rest of its window as it chooses: the graph stays the same. madmom
convolves (scipy flips the kernel) where ONNX correlates, so every kernel is flipped.

The CRF's decoding is the caller's (Core's ChordOffline.Decode): its transitions A and start potential pi are in the JSON, and the frame scores are the graph's.

Dev-only: never shipped by the app's code, never run by the app; the files it writes are release assets. It refuses to run unless madmom's model files are the pinned ones, and
refuses to write anything unless the network matches madmom's on stand-in spectrograms and the front end matches madmom's on test tones (TOLERANCES), and two runs give one SHA-256.

    uv pip install --python menv\\Scripts\\python.exe onnx==1.23.0 onnxruntime==1.30.0
    menv\\Scripts\\python.exe tools/models/export-madmom-chords.py --out models
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import sys
import tempfile
from pathlib import Path

import numpy as np
import onnx
import onnxruntime as ort
from onnx import TensorProto, helper, numpy_helper

MADMOM_COMMIT = "27f032e8947204902c675e5e341a3faf5dc86dae"          # CPJKU/madmom, built from git
MODELS_COMMIT = "7e3dc1b0cad499792767074d03c38b194b9b0a79"          # CPJKU/madmom_models, madmom's submodule there
FEATURES_SHA256 = "59ac731a514880d7ec22ed9ee33935fc1683d2a03d8a7b4b81d26a3da944ce7d"   # chords/2016/chords_cnnfeat.pkl, 3,880,804 bytes
CRF_SHA256 = "4b8a63b4bb5bea076cf1babc76d5cb0a3618e6125d9a3a998f441d61308676af"        # chords/2016/chords_cnncrf.pkl, 15,981 bytes
LICENSE_SHA256 = "fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8"    # madmom_models' LICENSE (CC BY-NC-SA 4.0)
OPSET = 17
IR_VERSION = 8  # opset 17's own; onnx 1.23 would write 14, which ONNX Runtime 1.30 cannot read

RATE = 22050
FRAME = 4096
HOP = 2205
MADMOM_RATE = 44100
MADMOM_FRAME = 8192
MADMOM_HOP = 4410
MAGNITUDE_SCALE = 2.0
BANDS = 113
FIELD = 23
SIDE = 11
CLASSES = 25

# Network: float32 arithmetic both sides, compared in the CRF's scores (a few units). Front end: test tones synthesised at both rates, so the only differences are the window's
# sampling and float32, in log10(1 + x) units (the key's front end measured 8.4e-4).
TOLERANCES = {"network": 1e-3, "frontend": 5e-3}

CHORD_LABELS = [f"{root}:maj" for root in ("A", "A#", "B", "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#")] + \
               [f"{root}:min" for root in ("A", "A#", "B", "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#")] + ["N"]


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def fail(message: str) -> None:
    print(f"export-madmom-chords: {message}", file=sys.stderr)
    sys.exit(1)


def load_models():
    """madmom's chord network and CRF, after checking their files are the pinned ones."""
    from madmom.features.chords import majmin_targets_to_chord_labels
    from madmom.ml.crf import ConditionalRandomField
    from madmom.ml.nn import NeuralNetwork
    from madmom.models import CHORDS_CFCRF, CHORDS_CNN_FEAT

    if len(CHORDS_CNN_FEAT) != 1 or len(CHORDS_CFCRF) != 1:
        fail(f"expected one chord network and one CRF, madmom lists {len(CHORDS_CNN_FEAT)} and {len(CHORDS_CFCRF)}")
    features_path, crf_path = Path(CHORDS_CNN_FEAT[0]), Path(CHORDS_CFCRF[0])
    if sha256(features_path) != FEATURES_SHA256:
        fail(f"{features_path} is not the pinned chords_cnnfeat.pkl (madmom_models {MODELS_COMMIT})")
    if sha256(crf_path) != CRF_SHA256:
        fail(f"{crf_path} is not the pinned chords_cnncrf.pkl (madmom_models {MODELS_COMMIT})")
    license_path = features_path.parents[2] / "LICENSE"
    if not license_path.exists() or sha256(license_path) != LICENSE_SHA256:
        fail(f"{license_path} is not madmom_models' pinned licence")

    # The class order this file writes is madmom's: ask madmom for the label of each class.
    labels = [str(label) for label in majmin_targets_to_chord_labels(np.arange(CLASSES), 1)["label"]]
    if labels != CHORD_LABELS:
        fail(f"madmom's chord labels are not the ones this script writes: {labels}")
    return NeuralNetwork.load(str(features_path)), ConditionalRandomField.load(str(crf_path)), license_path


def madmom_filterbank() -> np.ndarray:
    """The filterbank madmom's chord CNN builds, taken from a spectrogram it computes: [4096 bins, 113 bands]."""
    from madmom.audio.signal import FramedSignal, Signal
    from madmom.audio.spectrogram import LogarithmicFilteredSpectrogram
    from madmom.audio.stft import ShortTimeFourierTransform

    frames = FramedSignal(Signal(np.zeros(MADMOM_RATE * 2, dtype=np.float32), sample_rate=MADMOM_RATE), frame_size=MADMOM_FRAME, fps=10)
    spec = LogarithmicFilteredSpectrogram(ShortTimeFourierTransform(frames), num_bands=24, fmin=60, fmax=2600, unique_filters=True)
    return np.asarray(spec.filterbank, dtype=np.float64)


def madmom_spectrogram(audio_44k: np.ndarray) -> np.ndarray:
    """madmom's chord front end on float audio at 44.1 kHz: [frames, 113]."""
    from madmom.audio.signal import FramedSignal, Signal
    from madmom.audio.spectrogram import LogarithmicFilteredSpectrogram
    from madmom.audio.stft import ShortTimeFourierTransform

    frames = FramedSignal(Signal(audio_44k.astype(np.float32), sample_rate=MADMOM_RATE), frame_size=MADMOM_FRAME, fps=10)
    spec = LogarithmicFilteredSpectrogram(ShortTimeFourierTransform(frames), num_bands=24, fmin=60, fmax=2600, unique_filters=True)
    return np.asarray(spec, dtype=np.float64)


def network_nodes(network, crf) -> tuple[list, list]:
    """madmom's layers as ONNX nodes from 'windows' [n, 23, 113] to 'scores' [n, 25]."""
    nodes = [helper.make_node("Unsqueeze", ["windows", "one"], ["input"])]
    initializers = [numpy_helper.from_array(np.array([1], dtype=np.int64), "one")]
    layers = network.layers
    x, k, conv, pool = "input", 0, 0, 0
    while k < len(layers):
        layer = layers[k]
        kind = type(layer).__name__
        if kind == "ConvolutionalLayer":
            if layer.stride != 1 or layer.pad != "valid" or layer.activation_fn.__name__ != "linear":
                fail(f"unexpected convolution: stride {layer.stride}, pad {layer.pad}, activation {layer.activation_fn.__name__}")
            following = layers[k + 1] if k + 1 < len(layers) else None
            if type(following).__name__ != "BatchNormLayer" or following.activation_fn.__name__ != "relu":
                fail("a convolution is expected to be followed by batch norm and ReLU")
            weights = np.asarray(layer.weights, dtype=np.float64)                  # [in, out, time, bands]
            bias = np.broadcast_to(np.asarray(layer.bias, dtype=np.float64), (weights.shape[1],)).copy()
            weights = weights.transpose(1, 0, 2, 3)[:, :, ::-1, ::-1].copy()       # [out, in, ...], flipped
            scale = np.asarray(following.gamma, np.float64) * np.asarray(following.inv_std, np.float64)
            shift = np.asarray(following.beta, np.float64) - np.asarray(following.mean, np.float64) * scale
            weights = weights * scale[:, None, None, None]
            bias = bias * scale + shift
            name = f"conv{conv}"
            initializers += [numpy_helper.from_array(weights.astype(np.float32), f"{name}.weight"),
                             numpy_helper.from_array(bias.astype(np.float32), f"{name}.bias")]
            nodes.append(helper.make_node("Conv", [x, f"{name}.weight", f"{name}.bias"], [name], kernel_shape=list(weights.shape[2:])))
            nodes.append(helper.make_node("Relu", [name], [f"{name}.relu"]))
            x = f"{name}.relu"
            conv += 1
            k += 2
        elif kind == "MaxPoolLayer":
            if tuple(layer.size) != (1, 2) or tuple(layer.stride) != (1, 2):
                fail(f"unexpected pooling: {vars(layer)}")
            nodes.append(helper.make_node("MaxPool", [x], [f"pool{pool}"], kernel_shape=[1, 2], strides=[1, 2]))
            x = f"pool{pool}"
            pool += 1
            k += 1
        else:
            fail(f"unexpected layer {kind}")
    # The last convolution leaves [n, 128, 3, 13]: madmom's superframes of three and its global average pool are the mean over both.
    nodes.append(helper.make_node("ReduceMean", [x], ["features"], axes=[2, 3], keepdims=0))
    initializers += [numpy_helper.from_array(np.asarray(crf.W, dtype=np.float32), "crf.W"),
                     numpy_helper.from_array(np.asarray(crf.c, dtype=np.float32), "crf.c")]
    nodes.append(helper.make_node("MatMul", ["features", "crf.W"], ["observation"]))
    nodes.append(helper.make_node("Add", ["observation", "crf.c"], ["scores"]))
    return nodes, initializers


def network_model(network, crf) -> onnx.ModelProto:
    nodes, initializers = network_nodes(network, crf)
    graph = helper.make_graph(
        nodes, "madmom_chords_cnn",
        [helper.make_tensor_value_info("windows", TensorProto.FLOAT, ["n", FIELD, BANDS])],
        [helper.make_tensor_value_info("scores", TensorProto.FLOAT, ["n", CLASSES])],
        initializers)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", OPSET)], producer_name="TrayKey", ir_version=IR_VERSION)
    model.doc_string = ("madmom 2016 chord CNN (Korzeniowski and Widmer, MLSP 2016) with its CRF's observation weights, madmom_models "
                        f"{MODELS_COMMIT}, weights CC BY-NC-SA 4.0; converted to ONNX")
    onnx.checker.check_model(model)
    return model


def frontend_model(filterbank: np.ndarray) -> onnx.ModelProto:
    """audio [1, samples] -> 'spectrogram' [1, frames, 113]: madmom's front end at 22,050 Hz, frames not centred."""
    rows = int(np.nonzero(filterbank.any(axis=1))[0].max()) + 1            # the bins any band uses
    window = np.hanning(MADMOM_FRAME)[::2]                                   # madmom's window, sampled at half the rate
    initializers = [
        numpy_helper.from_array(np.array(HOP, dtype=np.int64), "hop"),
        numpy_helper.from_array(window.astype(np.float32), "window"),
        numpy_helper.from_array(np.array(FRAME, dtype=np.int64), "frame_length"),
        numpy_helper.from_array(np.array([0], dtype=np.int64), "zero"),
        numpy_helper.from_array(np.array([2], dtype=np.int64), "two"),
        numpy_helper.from_array(np.array([3], dtype=np.int64), "three"),
        numpy_helper.from_array(np.array([rows], dtype=np.int64), "rows"),
        numpy_helper.from_array(np.array(MAGNITUDE_SCALE, dtype=np.float32), "scale"),
        numpy_helper.from_array(filterbank[:rows].astype(np.float32), "filterbank"),
        numpy_helper.from_array(np.array(1.0, dtype=np.float32), "one_float"),
        numpy_helper.from_array(np.array(1.0 / np.log(10.0), dtype=np.float32), "inverse_ln10"),
    ]
    nodes = [
        helper.make_node("Unsqueeze", ["audio", "two"], ["signal"]),
        helper.make_node("STFT", ["signal", "hop", "window", "frame_length"], ["stft"], onesided=1),
        helper.make_node("Slice", ["stft", "zero", "rows", "two"], ["stft_bins"]),
        helper.make_node("Mul", ["stft_bins", "stft_bins"], ["squares"]),
        helper.make_node("ReduceSum", ["squares", "three"], ["power"], keepdims=0),
        helper.make_node("Sqrt", ["power"], ["magnitude"]),
        helper.make_node("Mul", ["magnitude", "scale"], ["magnitude_44k"]),
        helper.make_node("MatMul", ["magnitude_44k", "filterbank"], ["filtered"]),
        helper.make_node("Add", ["filtered", "one_float"], ["filtered_plus_one"]),
        helper.make_node("Log", ["filtered_plus_one"], ["ln"]),
        helper.make_node("Mul", ["ln", "inverse_ln10"], ["spectrogram"]),
    ]
    graph = helper.make_graph(
        nodes, "madmom_chords_frontend",
        [helper.make_tensor_value_info("audio", TensorProto.FLOAT, [1, "samples"])],
        [helper.make_tensor_value_info("spectrogram", TensorProto.FLOAT, [1, "frames", BANDS])],
        initializers)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", OPSET)], producer_name="TrayKey", ir_version=IR_VERSION)
    model.doc_string = ("madmom 2016 chord CNN's front end at 22,050 Hz: frames of 4,096 every 2,205 samples, Hann window, magnitude doubled, "
                        "madmom's logarithmic filterbank (24 bands per octave, 60-2,600 Hz, unique), log10(1 + x)")
    onnx.checker.check_model(model)
    return model


def session(model: onnx.ModelProto) -> ort.InferenceSession:
    options = ort.SessionOptions()
    options.intra_op_num_threads = 1
    options.inter_op_num_threads = 1
    return ort.InferenceSession(model.SerializeToString(), options, providers=["CPUExecutionProvider"])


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
    # Faded in and out over 50 ms: a tone that starts at full level is a step, which has no bandwidth limit and aliases differently at the two rates (real audio has been through a
    # resampler's low-pass filter). Scaled by the partials' total amplitude, not the sampled peak, which also differs between the two rates.
    fade = np.minimum(1.0, np.minimum(t, t[-1] - t) / 0.05)
    return (signal * (0.5 - 0.5 * np.cos(np.pi * fade)) * (0.8 / total)).astype(np.float32)


def centred(audio: np.ndarray) -> np.ndarray:
    """The audio padded so the front end's frames are madmom's: frame k centred on sample k * 2,205, ceil(samples / 2,205) of them."""
    frames = -(-len(audio) // HOP)
    total = HOP * (frames - 1) + FRAME
    padded = np.zeros(total, dtype=np.float32)
    kept = min(len(audio), total - FRAME // 2)                               # samples after the last frame's window are in no frame
    padded[FRAME // 2:FRAME // 2 + kept] = audio[:kept]
    return padded


def windows_of(spectrogram: np.ndarray) -> np.ndarray:
    """The 23-frame windows of a spectrogram padded with 11 zero frames each side, as madmom's `_cnncfp_pad`: [frames, 23, 113]."""
    padded = np.zeros((len(spectrogram) + 2 * SIDE, BANDS), dtype=np.float32)
    padded[SIDE:SIDE + len(spectrogram)] = spectrogram
    index = np.arange(len(spectrogram))[:, None] + np.arange(FIELD)[None, :]
    return padded[index]


def check_network(network, crf) -> float:
    """The graph's network against madmom's feature network and CRF weights, on stand-in spectrograms of several lengths."""
    ours = session(network_model(network, crf))
    worst = 0.0
    rng = np.random.default_rng(2016)
    for frames in (1, 5, 23, 24, 40, 101, 301):
        spec = rng.uniform(0.0, 3.0, size=(frames, BANDS)).astype(np.float32)
        padded = np.vstack([np.zeros((SIDE, BANDS)), spec, np.zeros((SIDE, BANDS))])
        from madmom.features.chords import _cnncfp_avg, _cnncfp_superframes
        theirs_features = _cnncfp_avg(_cnncfp_superframes(network.process(padded.astype(np.float32))))
        theirs = theirs_features @ crf.W + crf.c
        mine = ours.run(None, {"windows": windows_of(spec)})[0]
        worst = max(worst, float(np.abs(mine - theirs).max()))
    return worst


def check_frontend(filterbank: np.ndarray) -> float:
    """The graph's spectrogram at 22,050 Hz against madmom's at 44,100 Hz, on the same test tones, frames centred as madmom's are."""
    ours = session(frontend_model(filterbank))
    worst = 0.0
    for seconds, seed in ((3.0, 1), (15.0, 2), (7.3, 3), (0.35, 4)):
        theirs = madmom_spectrogram(tones(MADMOM_RATE, seconds, seed))
        mine = ours.run(None, {"audio": centred(tones(RATE, seconds, seed))[None, :]})[0][0]
        if mine.shape != theirs.shape:
            fail(f"front end: {mine.shape} frames x bands here, madmom {theirs.shape} ({seconds} s)")
        worst = max(worst, float(np.abs(mine - theirs).max()))
    return worst


def crf_json(crf) -> str:
    """The CRF the decoder reads: pi (the start potential), A (the transition potentials, row = from, column = to) and tau (the final potential), in the class order of CHORD_LABELS."""
    document = {
        "model": "madmom 2016 chord CRF on the CNN's features (chords_cnncrf.pkl)",
        "labels": CHORD_LABELS,
        "pi": [float(v) for v in crf.pi],
        "A": [[float(v) for v in row] for row in crf.A],
        "tau": [float(v) for v in crf.tau],
        "decoding": ("best[t][y] = score[t][y] + max over y' of (best[t-1][y'] + A[y'][y]), best[-1] = pi, scores the network graph's; madmom's whole-file Viterbi "
                     "adds tau (the final potential) at the last frame and traces back; a live decoder takes the largest best[t] and leaves tau out"),
    }
    return json.dumps(document, indent=1) + "\n"


def write_all(out: Path, network, crf, filterbank: np.ndarray, license_path: Path) -> dict[str, str]:
    out.mkdir(parents=True, exist_ok=True)
    onnx.save(frontend_model(filterbank), out / "madmom-chords-frontend.onnx")
    onnx.save(network_model(network, crf), out / "madmom-chords.onnx")
    (out / "madmom-chords-crf.json").write_text(crf_json(crf), encoding="utf-8", newline="\n")
    shutil.copyfile(license_path, out / "madmom-LICENSE")
    return {p.name: sha256(p) for p in sorted(out.glob("madmom-chords*")) if p.suffix in (".onnx", ".json") and "manifest" not in p.name} | {"madmom-LICENSE": sha256(out / "madmom-LICENSE")}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", required=True, type=Path, help="where to write the files")
    args = parser.parse_args()

    network, crf, license_path = load_models()
    filterbank = madmom_filterbank()
    if filterbank.shape[1] != BANDS:
        fail(f"madmom's filterbank has {filterbank.shape[1]} bands, not {BANDS}")

    network_error = check_network(network, crf)
    print(f"network against madmom's: largest score difference {network_error:.2e}")
    if network_error > TOLERANCES["network"]:
        fail(f"the network differs from madmom's by {network_error:.2e} (limit {TOLERANCES['network']})")

    frontend_error = check_frontend(filterbank)
    print(f"front end against madmom's: largest log-magnitude difference {frontend_error:.2e}")
    if frontend_error > TOLERANCES["frontend"]:
        fail(f"the front end differs from madmom's by {frontend_error:.2e} (limit {TOLERANCES['frontend']})")

    errors = {"network_max_score_difference": network_error, "frontend_max_log_magnitude_difference": frontend_error}
    hashes = write_all(args.out, network, crf, filterbank, license_path)
    with tempfile.TemporaryDirectory() as scratch:
        again = write_all(Path(scratch), network, crf, filterbank, license_path)
    if again != hashes:
        fail(f"two exports differ: {hashes} against {again}")
    print("two exports give the same files")

    manifest = {
        "model": "madmom 2016 chord CNN with its CRF (Korzeniowski and Widmer, MLSP 2016)",
        "source": {"madmom": MADMOM_COMMIT, "madmom_models": MODELS_COMMIT,
                   "files": {"chords/2016/chords_cnnfeat.pkl": FEATURES_SHA256, "chords/2016/chords_cnncrf.pkl": CRF_SHA256}},
        "licence": "CC BY-NC-SA 4.0 (madmom-LICENSE); changed: converted to ONNX, front end at 22,050 Hz, the CRF's observation weights folded into the network's last step",
        "input": {"madmom-chords-frontend.onnx": "audio [1, samples], 22,050 Hz mono float, not normalised; frames of 4,096 every 2,205, not centred",
                  "madmom-chords.onnx": "windows [n, 23, 113]: 11 spectrogram frames either side of the one labelled"},
        "output": {"madmom-chords-frontend.onnx": "spectrogram [1, frames, 113]", "madmom-chords.onnx": "scores [n, 25] in madmom-chords-crf.json's order"},
        "opset": OPSET,
        "checks": errors,
        "versions": {"numpy": np.__version__, "onnx": onnx.__version__, "onnxruntime": ort.__version__},
        "files": hashes,
    }
    (args.out / "madmom-chords-export-manifest.json").write_text(json.dumps(manifest, indent=1) + "\n", encoding="utf-8", newline="\n")
    for name, digest in hashes.items():
        print(f"wrote {name} sha256 {digest}")


if __name__ == "__main__":
    main()
