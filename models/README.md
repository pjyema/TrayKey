# models/

Pretrained model weights live here at runtime. **Nothing in this directory is committed**
(see `.gitignore`). Release ZIPs carry the files with their licences; `docs/LICENSES.md`
section 3 has the why.

Populate it with:

```powershell
pwsh models/fetch-models.ps1
```

That downloads, from https://huggingface.co/aaatmy/skey-onnx, S-KEY, to compare detectors and for the tests (the app never listens with it, and no
release carries it: Deezer allows its weights for non-commercial research only):

| File | Size | Purpose |
|---|---|---|
| `skey.onnx` | 324,536 bytes | S-KEY key-detection model, FP32, opset 17 |
| `skey-keys.json` | small | index -> key-name mapping for the 24 output classes |
| `manifest.json` | small | model card metadata from the export |
| `LICENSE` | small | MIT, Copyright (c) 2019-present, Deezer SA |
| `ConvNeXt-LICENSE` | small | MIT - the architecture derives from ConvNeXt |
| `nnAudio-LICENSE` | small | MIT - the in-graph VQT front-end derives from nnAudio |

and, from this repository's release `models-traykey-key-1` (what the app listens with; `-SkipTrayKey` leaves it out, and the app then listens with
madmom's key network):

| File | Size | Purpose |
|---|---|---|
| `traykey-key.onnx` | 3,830,791 bytes | TrayKey's own two networks, with their front ends and their fusion, opset 17 |
| `traykey-key-LICENSE` | small | GPL-3.0-or-later, with nnAudio's MIT notice |

and, from this repository's release `models-traykey-chords-1` (the chords of the song analysis window, and half of where it finds a change of key;
`-SkipChords` leaves it out; if the release cannot be fetched the script warns and the window shows no chords):

| File | Size | Purpose |
|---|---|---|
| `traykey-chords.onnx` | 5,642,558 bytes | TrayKey's own chord network with its front end, opset 17: audio in, a score for each of 25 chords and 24 keys out for each frame of 0.1 s |
| `traykey-chords-crf.json` | small | what a change of chord costs, and the 25 classes' order (majors from A, minors from A, then no chord) |
| `traykey-chords-LICENSE` | small | GPL-3.0-or-later, with credits to the corpora it learned from |

and, from this repository's release `models-madmom-key-2018` (what the app listens with when its own networks are missing;
`-SkipMadmom` leaves it out):

| File | Size | Purpose |
|---|---|---|
| `madmom-key.onnx` | 2,840,485 bytes | madmom's 2018 key network with its front end, our ONNX export, opset 17 |
| `madmom-key-keys.json` | small | its 24 classes' order (majors from A, then minors from A) |
| `madmom-LICENSE` | small | CC BY-NC-SA 4.0, shared by madmom's key, chord and beat networks (`docs/LICENSES.md` section 3a) |
| `madmom-key-export-manifest.json` | small | where the export came from and the checks it passed |

and, from this repository's release `models-madmom-chords-2016` (only to compare TrayKey's own chord network with: the app never reads chords with it and
no release of the app carries it; `-SkipChords` leaves it out too):

| File | Size | Purpose |
|---|---|---|
| `madmom-chords-frontend.onnx` | 232,572 bytes | madmom's chord front end at 22,050 Hz: audio in, 113 spectrogram bands out for each frame of 0.1 s |
| `madmom-chords.onnx` | 3,888,069 bytes | madmom's 2016 chord CNN with its CRF's observation weights: 23 frames in, a score for each of 25 chords out |
| `madmom-chords-crf.json` | 17,606 bytes | the CRF's transition, start and final potentials, and the 25 classes' order (majors from A, minors from A, then no chord) |
| `madmom-LICENSE` | small | CC BY-NC-SA 4.0, shared by madmom's key, chord and beat networks (`docs/LICENSES.md` section 3a) |
| `madmom-chords-export-manifest.json` | small | where the export came from and the checks it passed |

and, from this repository's release `models-madmom-beats-2016` (the beat light; `-SkipBeats` leaves it out;
if the release cannot be fetched the script warns and the light has no beat):

| File | Size | Purpose |
|---|---|---|
| `madmom-beats.json` | 1,274,487 bytes | madmom's 2016 online beat networks (eight LSTMs, averaged) with the filterbank of their front end at 22,050 Hz and the tracker's tempo range, read by the app's own C# |
| `madmom-LICENSE` | small | CC BY-NC-SA 4.0, shared by madmom's key, chord and beat networks (`docs/LICENSES.md` section 3a) |
| `madmom-beats-export-manifest.json` | small | where the export came from and the checks it passed |

A public repository serves release assets to anyone, so the script needs no sign-in; if a plain download fails and the GitHub CLI is
installed, it tries that as a fallback.

Each file is checked against a pinned SHA-256 before it takes its name here, so a download cut
short, or a file that is not the pinned one, never sits where the app looks. A copy here that fails
its check is removed and fetched again. The app checks the key, chord and beat files against the same pins every time it loads them (the hashes are in
`KnownModels`), so a file swapped here afterwards is refused as an "unexpected file" and the app runs as if it were missing. It looks for
this folder in `TRAYKEY_MODELS`, beside the executable, and (in a source checkout) at the checkout's root, and nowhere else.

**The app still runs without this.** The tray falls back to a built-in chroma-template key
detector (no download, meaningfully less accurate, especially on electronic music; see
`docs/research/key.md`) and marks the key as basic. The console harness shows tempo only unless you
pass `--key-detector chroma`.
