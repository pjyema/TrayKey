Model file for TrayKey's beat light (`docs/research/tempo-and-beat.md`). **This is not an app release.** `models/fetch-models.ps1` downloads these files and checks each against a pinned SHA-256; the release ZIP and installer carry them with their licence.

**What it is:** madmom's online beat networks (Sebastian Böck, Florian Krebs and Gerhard Widmer, "Joint Beat and Downbeat Tracking with Recurrent Neural Networks", ISMIR 2016; `RNNBeatProcessor(online=True)`): eight LSTM networks, three layers of 25 units with peephole connections, whose outputs are averaged into a beat activation, from `CPJKU/madmom_models` at `7e3dc1b0cad499792767074d03c38b194b9b0a79`: `beats/2016/beats_lstm_1.pkl` to `beats_lstm_8.pkl` (SHA-256 sums in `madmom-beats-export-manifest.json`).

**What was changed:** we laid the networks' weights out in one JSON file (float32, base64) with the filterbank of madmom's front end cut at 22,050 Hz (the app hears 22,050 Hz audio) and the tracker's tempo range. The app runs the networks, the front end and madmom's online DBN tracker itself, in C#. `tools/models/export-madmom-beats.py` in this repository made the file: its re-implementation of the networks matches madmom's to 8.5e-7 in the activation, its front end matches madmom's on audio resampled up from 22,050 Hz to 4.9e-3 in a feature (log10 units, over features of 0 to 3), and two exports give the same bytes. On real tracks the whole chain (`tools/models/verify-madmom-beats-export.py`) gives madmom's own beats on the same audio: see `docs/research/tempo-and-beat.md`, "The beat light", and the numbers in `tools/models/README.md`.

| File | Size | SHA-256 |
|---|---|---|
| `madmom-beats.json` | 1,274,487 bytes | `cbd0482103fd37d7cf6ec846abba71361079321d551cfefc7805816300ca1acb` |
| `madmom-LICENSE` | 1,065 bytes | `fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8` |
| `madmom-beats-export-manifest.json` | 1,832 bytes | `bfc60deba3a8018fffb3374489307b92ea99fad3861b3daecec2669195eba1a0` |

**Licence:** the weights, and so this re-layout of them, are **Creative Commons Attribution-NonCommercial-ShareAlike 4.0** (`madmom-LICENSE`, from madmom_models). They may not be used commercially. For commercial use, madmom's authors ask that you contact Gerhard Widmer (CP JKU). The TrayKey code is GPL-3.0-or-later; `docs/LICENSES.md` sections 2 and 3a have the details.
