Model files for TrayKey's second key model. **This is not an app release.** `models/fetch-models.ps1` downloads these files and checks each against a pinned SHA-256; the release ZIP and installer carry them with their licence.

**What it is:** madmom's 2018 key network (Filip Korzeniowski and Gerhard Widmer, "Genre-Agnostic Key Classification with Convolutional Neural Networks", ISMIR 2018) from `CPJKU/madmom_models` at `7e3dc1b0cad499792767074d03c38b194b9b0a79`: `key/2018/key_cnn.pkl` (2,670,279 bytes, SHA-256 `c58ba553be1048877662a663a2670c0051b3c2c66d109b6042ba722ed0bfc7a6`), with the front end of madmom `27f032e8947204902c675e5e341a3faf5dc86dae`.

**What was changed:** we converted it to one ONNX graph (opset 17) with madmom's own front end at 22,050 Hz inside it: raw audio in, 24 key probabilities out, in the order of `madmom-key-keys.json` (the majors from A, then the minors from A). `tools/models/export-madmom-key.py` in this repository made it: the network matches madmom's to 1.2e-7 and the front end to 8.4e-4, and two exports give the same bytes. `tools/models/verify-madmom-export.py` found the same key as madmom's own code on 100 of 100 GiantSteps and GTZAN tracks, with probabilities within 0.003.

| File | Size | SHA-256 |
|---|---|---|
| `madmom-key.onnx` | 2,840,485 bytes | `ec341eeaa4b87e81393f3b9522ea4ef322643c780b1937fb721b4fe81cf8face` |
| `madmom-key-keys.json` | 301 bytes | `d0c57e81de7b2e61563caa4fac56579a534f662d114dadf0e458e7fe1e98eafb` |
| `madmom-LICENSE` | 1,065 bytes | `fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8` |
| `madmom-key-export-manifest.json` | 1,083 bytes | `4cb7af60452cbdc9f291160cee860ec371cba5f486acbd4ddc90a0375ba68a14` |

**Licence:** the weights, and so this conversion of them, are **Creative Commons Attribution-NonCommercial-ShareAlike 4.0** (`madmom-LICENSE`, from madmom_models). They may not be used commercially. For commercial use, madmom's authors ask that you contact Gerhard Widmer (CP JKU). The TrayKey code is GPL-3.0-or-later; `docs/LICENSES.md` sections 2 and 3a have the details.
