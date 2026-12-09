#!/usr/bin/env python
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Exports S-KEY from Deezer's own checkpoint as two ONNX graphs, so the caller chooses the VQT crop offsets
and gets the logits as well as the probabilities. (docs/research/key.md.)

The community export (models/skey.onnx) bakes the crop at offset 0 and the softmax into one graph. This
one splits the model where its own code does:

    skey-vqt.onnx      audio [1, samples] (22.05 kHz mono, peak-normalised)  ->  vqt [1, 1, 99, frames]
    skey-chroma.onnx   crops [batch, 1, 84, frames]                          ->  logits [batch, 24], probs [batch, 24]

A crop is vqt[:, :, offset:offset + 84, :]. Offset 0 is what Deezer's inference uses; training used 1-12.

Dev-only. Never shipped, never run by the app. Provenance is checked, not assumed: the source must be
deezer/skey at the commit below and the checkpoint must hash to the value below, or this refuses to run.

    uv venv venv && uv pip install --python venv/Scripts/python.exe -r tools/models/requirements.txt
    venv/Scripts/python.exe tools/models/export-skey.py --source <deezer/skey checkout> --out models/x11
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
import torch

SOURCE_COMMIT = "918b83d273568d5041569bb8068843d19a335726"
CHECKPOINT_SHA256 = "78dfd0ad4fa9434bf7cec70a25934b7c575bda9c80e994700140770ad3a5ead4"
OPSET = 17  # what the community export uses


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


class VqtGraph(torch.nn.Module):
    """Waveform to the log-magnitude VQT, before any crop."""

    def __init__(self, hcqt: torch.nn.Module) -> None:
        super().__init__()
        self.hcqt = hcqt

    def forward(self, audio: torch.Tensor) -> torch.Tensor:  # audio: [1, samples]
        return self.hcqt(audio.unsqueeze(0))


def layer_norm(x: torch.Tensor) -> torch.Tensor:
    """
    What deezer/skey's F.layer_norm(x, x.shape[1:]) computes (no affine, eps 1e-5), written so the exporter
    can take a length it does not know. It normalises over channels, frequency AND TIME, so a network's
    output depends on how long the excerpt is.
    """
    mean = x.mean(dim=(1, 2, 3), keepdim=True)
    centred = x - mean
    variance = (centred * centred).mean(dim=(1, 2, 3), keepdim=True)
    return centred / torch.sqrt(variance + 1e-5)


class ChromaGraph(torch.nn.Module):
    """ChromaNet with its logits exposed. Temperature is 1, so probs = softmax(logits) is ChromaNet's own output."""

    def __init__(self, net: torch.nn.Module) -> None:
        super().__init__()
        self.net = net

    def forward(self, crops: torch.Tensor) -> tuple[torch.Tensor, torch.Tensor]:
        x = crops
        for block, down in zip(self.net.convnext_blocks, self.net.time_downsampling_blocks):
            # TimeDownsamplingBlock: layer norm, 1x2 strided conv, GELU.
            x = down.act(down.conv(layer_norm(x)))
            # ConvNeXtBlock, in eval mode (drop-path is the identity): depthwise conv, layer norm, two
            # pointwise layers over channels, layer scale, residual.
            y = layer_norm(block.dwconv(x)).permute(0, 2, 3, 1)
            y = block.pwconv2(block.act(block.pwconv1(y)))
            if block.gamma is not None:
                y = block.gamma * y
            x = x + y.permute(0, 3, 1, 2)
        # OctavePool (84 bins = 7 octaves x 12 semitones, averaged over octaves), then the global average
        # pool over time. Written out because einops and an adaptive pool both need a shape the exporter
        # does not have when the length is dynamic.
        x = x.reshape(x.shape[0], x.shape[1], 7, 12, x.shape[3]).mean(dim=2)
        x = x.mean(dim=3, keepdim=True)
        x = self.net.classifier(x)
        x = self.net.batch_norm(x)
        logits = self.net.flatten(x) / self.net.temperature
        return logits, torch.softmax(logits, dim=-1)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--source", required=True, type=Path, help="a checkout of github.com/deezer/skey")
    parser.add_argument("--out", required=True, type=Path, help="folder for the .onnx files and the manifest")
    args = parser.parse_args()

    checkpoint_path = args.source / "skey" / "models" / "skey.pt"
    actual = sha256(checkpoint_path)
    if actual != CHECKPOINT_SHA256:
        print(f"refusing: {checkpoint_path} hashes to {actual}, expected {CHECKPOINT_SHA256}", file=sys.stderr)
        return 2

    sys.path.insert(0, str(args.source))
    from skey.key_detection import load_checkpoint, load_model_components  # noqa: E402

    ckpt = load_checkpoint(checkpoint_path)
    sample_rate = ckpt["audio"]["sr"]
    hcqt, chromanet, _ = load_model_components(ckpt, torch.device("cpu"))

    args.out.mkdir(parents=True, exist_ok=True)
    vqt_path, chroma_path = args.out / "skey-vqt.onnx", args.out / "skey-chroma.onnx"

    # A dummy input is only traced through: every length that matters is a dynamic axis.
    audio = torch.randn(1, sample_rate * 15).clamp(-1, 1)
    with torch.no_grad():
        vqt_graph = VqtGraph(hcqt).eval()
        frames = vqt_graph(audio).shape[-1]
        torch.onnx.export(
            vqt_graph, (audio,), str(vqt_path), opset_version=OPSET, dynamo=False,
            input_names=["audio"], output_names=["vqt"],
            dynamic_axes={"audio": {1: "samples"}, "vqt": {3: "frames"}},
        )

        chroma_graph = ChromaGraph(chromanet).eval()
        crops = torch.randn(2, 1, 84, frames)

        # The rewritten network must be the original one: same probabilities on a stand-in for real input.
        expected = chromanet(crops)
        _, actual = chroma_graph(crops)
        difference = float((expected - actual).abs().max())
        print(f"rewritten ChromaNet vs the original: max probability difference {difference:.2e}")
        if difference > 1e-5:
            print("refusing: the rewritten network does not match the original", file=sys.stderr)
            return 3
        torch.onnx.export(
            chroma_graph, (crops,), str(chroma_path), opset_version=OPSET, dynamo=False,
            input_names=["crops"], output_names=["logits", "probs"],
            dynamic_axes={"crops": {0: "batch", 3: "frames"}, "logits": {0: "batch"}, "probs": {0: "batch"}},
        )

    manifest = {
        "source": "https://github.com/deezer/skey",
        "source_commit": SOURCE_COMMIT,
        "checkpoint_sha256": CHECKPOINT_SHA256,
        "sample_rate": sample_rate,
        "opset": OPSET,
        "torch": torch.__version__,
        "vqt_crop_bins": 84,
        "vqt_bins": 99,
        "files": {p.name: {"bytes": p.stat().st_size, "sha256": sha256(p)} for p in (vqt_path, chroma_path)},
        "class_order": "majors A..G# (0-11) then minors B..Bb (12-23), as deezer/skey key_map",
    }
    (args.out / "skey-export-manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(manifest, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
