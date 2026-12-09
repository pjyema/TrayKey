#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Checks export-skey.py's two graphs against Deezer's own PyTorch code and against the community ONNX export
(models/skey.onnx), on real audio at several lengths, since an exporter can bake the length it was traced at
into the graph without saying so. (Adopt only if the key is the same everywhere.)

    venv/Scripts/python.exe tools/models/verify-skey-export.py --source <deezer/skey checkout> \
        --export models/x11 --community models/skey.onnx  track1.mp3 track2.flac ...
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
import onnxruntime as ort
import soundfile
import torch
import torchaudio

LENGTHS_SECONDS = (3, 8, 15, 30, 61, None)  # None: the whole track


def session(path: Path) -> ort.InferenceSession:
    return ort.InferenceSession(str(path), providers=["CPUExecutionProvider"])


def load_audio(path: str, sample_rate: int) -> torch.Tensor:
    """Deezer's load_audio step for step (soundfile, torchaudio's resampler, the channels' mean, the peak to 1), without
    torchaudio.load, which since torchaudio 2.9 needs torchcodec and FFmpeg's shared libraries."""
    data, rate = soundfile.read(path, dtype="float32", always_2d=True)
    wave = torch.from_numpy(data.T.copy())
    if rate != sample_rate:
        wave = torchaudio.transforms.Resample(orig_freq=rate, new_freq=sample_rate)(wave)
    if wave.shape[0] > 1:
        wave = torch.mean(wave, dim=0, keepdim=True)
    peak = torch.max(torch.abs(wave))
    return wave / peak if peak > 0 else wave


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--source", required=True, type=Path)
    parser.add_argument("--export", required=True, type=Path)
    parser.add_argument("--community", required=True, type=Path)
    parser.add_argument("--tolerance", type=float, default=1e-4, help="largest probability difference allowed")
    parser.add_argument("tracks", nargs="+", type=Path)
    args = parser.parse_args()

    sys.path.insert(0, str(args.source))
    from skey.key_detection import load_checkpoint, load_model_components  # noqa: E402

    ckpt = load_checkpoint(None)
    sample_rate = ckpt["audio"]["sr"]
    hcqt, chromanet, _ = load_model_components(ckpt, torch.device("cpu"))
    vqt = session(args.export / "skey-vqt.onnx")
    chroma = session(args.export / "skey-chroma.onnx")
    community = session(args.community)

    worst = 0.0
    disagreements = 0
    print(f"{'track':28s} {'seconds':>8s} {'vs torch':>10s} {'vs community':>13s} {'offset 5 vs torch':>18s}  same key")
    for track in args.tracks:
        full = load_audio(str(track), sample_rate)  # [1, samples]: Deezer's loading, resampling and normalising
        for seconds in LENGTHS_SECONDS:
            wave = full if seconds is None else full[:, : seconds * sample_rate]
            if wave.shape[1] < 3 * sample_rate:
                continue
            audio = wave.numpy().astype(np.float32)

            with torch.no_grad():
                features = hcqt(wave.unsqueeze(0))
                torch_probs = chromanet(features[:, :, 0:84, :]).numpy()[0]
                torch_probs_5 = chromanet(features[:, :, 5:89, :]).numpy()[0]

            (features_onnx,) = vqt.run(None, {"audio": audio})
            logits, probs = chroma.run(None, {"crops": features_onnx[:, :, 0:84, :]})
            _, probs_5 = chroma.run(None, {"crops": features_onnx[:, :, 5:89, :]})
            (community_probs,) = community.run(None, {"audio": audio})

            vs_torch = float(np.abs(probs[0] - torch_probs).max())
            vs_community = float(np.abs(probs[0] - community_probs[0]).max())
            vs_torch_5 = float(np.abs(probs_5[0] - torch_probs_5).max())
            same = int(np.argmax(probs[0])) == int(np.argmax(torch_probs)) == int(np.argmax(community_probs[0]))
            disagreements += 0 if same else 1
            worst = max(worst, vs_torch, vs_community, vs_torch_5)
            label = "whole" if seconds is None else f"{seconds}"
            print(f"{track.name[:28]:28s} {label:>8s} {vs_torch:10.2e} {vs_community:13.2e} {vs_torch_5:18.2e}  {'yes' if same else 'NO'}")

    print(f"\nworst probability difference {worst:.2e} (allowed {args.tolerance:.0e}); tracks or lengths with a different key: {disagreements}")
    return 0 if worst <= args.tolerance and disagreements == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
