Model files for TrayKey's chords in the song analysis window. **This is not an app release.** `models/fetch-models.ps1` downloads these files and checks each against a pinned SHA-256; the release ZIP and installer carry them with their licence.

**What it is:** madmom's 2016 chord network (Filip Korzeniowski and Gerhard Widmer, "A Fully Convolutional Deep Auditory Model for Musical Chord Recognition", MLSP 2016) with its CRF, from `CPJKU/madmom_models` at `7e3dc1b0cad499792767074d03c38b194b9b0a79`: `chords/2016/chords_cnnfeat.pkl` (SHA-256 `59ac731a514880d7ec22ed9ee33935fc1683d2a03d8a7b4b81d26a3da944ce7d`) and `chords_cnncrf.pkl` (SHA-256 `4b8a63b4bb5bea076cf1babc76d5cb0a3618e6125d9a3a998f441d61308676af`).

**What was changed:** we converted it to two ONNX graphs and one JSON file. `madmom-chords-frontend.onnx` is madmom's own front end at 22,050 Hz (audio in, 113 spectrogram bands out for each frame of 0.1 s); `madmom-chords.onnx` is the network with the CRF's observation weights folded into its last step (23 spectrogram frames in, a score for each of the 25 chords out); `madmom-chords-crf.json` holds the CRF's transition, start and final potentials and the class order (the majors from A, the minors from A, then no chord). `tools/models/export-madmom-chords.py` in this repository made them: the network matches madmom's to 3.8e-6 and the front end to 8.4e-4, and two exports give the same bytes.

| File | Size | SHA-256 |
|---|---|---|
| `madmom-chords-frontend.onnx` | 232,572 bytes | `b491da4f6a9b3bc702a73a12cc9f55b5f64df0d96ddc3ba6790189119ff19948` |
| `madmom-chords.onnx` | 3,888,069 bytes | `4d63b8a339c7b5b23c3605b02f6cd3cd6df9caf56ed97ac0412098819918ab49` |
| `madmom-chords-crf.json` | 17,606 bytes | `d6d6364e52d260341c6e89408df5a776f11a28c27e93417c1b99926230aace37` |
| `madmom-LICENSE` | 1,065 bytes | `fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8` |
| `madmom-chords-export-manifest.json` | 1,653 bytes | `de644dcc5fb480d9565b398f398ccac34fd6e65e6f16d4c0f6e709de6da56996` |

**Licence:** the weights, and so this conversion of them, are **Creative Commons Attribution-NonCommercial-ShareAlike 4.0** (`madmom-LICENSE`, from madmom_models). They may not be used commercially. For commercial use, madmom's authors ask that you contact Gerhard Widmer (CP JKU). The TrayKey code is GPL-3.0-or-later; `docs/LICENSES.md` sections 2 and 3a have the details.
