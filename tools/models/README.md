# tools/models

Development-only Python. It exports S-KEY from Deezer's own checkpoint and madmom's key, chord and beat networks from their pickles, and
checks the exports. The app never
runs it, and nothing here ships. `train-key/` and `train-chords/` train TrayKey's own key and chord networks, which do
([train-key](train-key/README.md), [train-chords](train-chords/README.md)). The export was made for an experiment in transposition averaging, which was
not adopted; the app ships the community export, which gives the same key on every track checked
(`docs/research/key.md`). The tooling stays for later work on S-KEY's front end.

## Why our own export

The community export (`models/skey.onnx`, fetched by `models/fetch-models.ps1`) is one graph: waveform in,
softmax out, the VQT crop fixed at offset 0. Deezer's code has the crop as an argument, and the network was
trained with offsets 1-12. Splitting the model where Deezer's code splits it gives the caller the crop offset
and the logits:

| File | Input | Output |
|---|---|---|
| `skey-vqt.onnx` | `audio` `[1, samples]`, 22.05 kHz mono, peak-normalised | `vqt` `[1, 1, 99, frames]` |
| `skey-chroma.onnx` | `crops` `[batch, 1, 84, frames]` | `logits` and `probs`, each `[batch, 24]` |

A crop is `vqt[:, :, offset:offset + 84, :]`. The class order is Deezer's (majors A..G#, minors B..Bb),
the same as `models/skey-keys.json`.

Two things in ChromaNet are rewritten for the exporter, and `export-skey.py` refuses to write anything unless
the rewrite matches the original network to 1e-5 on a stand-in input: its **layer norms** normalise over
channels, frequency *and time*, so the output depends on how long the excerpt is (a shape the exporter cannot
see), and its **octave pool** and **average pool** use einops and an adaptive pool.

## Use

`<work>` is any scratch folder outside the repository.

```powershell
git clone https://github.com/deezer/skey.git <work>\skey-src       # then: git -C ... checkout 918b83d273568d5041569bb8068843d19a335726
winget install --id astral-sh.uv --exact                                     # once
uv venv <work>\venv --python 3.12
uv pip install --python <work>\venv\Scripts\python.exe -r tools/models/requirements.txt

$py = '<work>\venv\Scripts\python.exe'
& $py tools/models/export-skey.py --source <work>\skey-src --out models
& $py tools/models/verify-skey-export.py --source <work>\skey-src --export models `
      --community models/skey.onnx  <a few tracks>
```

`export-skey.py` refuses to run unless the source's `skey/models/skey.pt` hashes to
`78dfd0ad4fa9434bf7cec70a25934b7c575bda9c80e994700140770ad3a5ead4` (Deezer's checkpoint at
`918b83d273568d5041569bb8068843d19a335726`). It writes `skey-export-manifest.json` beside the graphs with the
commit, that hash, the torch version and the SHA-256 of each file.

`verify-skey-export.py` runs real audio at 3, 8, 15, 30, 61 s and the whole track through Deezer's own PyTorch
code, the community graph and ours, and fails if any probability differs by more than 1e-4 or any key
differs. It has to test lengths, because an exporter can bake in the length it traced at without saying so.

Nothing written here goes in git: `models/*` is ignored, as the weights are (`docs/LICENSES.md`, section 3).

## madmom's key network

`export-madmom-key.py` converts madmom's 2018 key network (Korzeniowski and Widmer, ISMIR 2018) into
`madmom-key.onnx`, one graph with raw audio in and 24 probabilities out, like `skey.onnx`: what the app
listens with when its own networks are missing ([`docs/research/key.md`](../../docs/research/key.md)). Inside the graph is madmom's own
pipeline at 22,050 Hz:

- frames of 4,096 samples every 4,410, centred and zero-padded as madmom's `FramedSignal`;
- madmom's Hann window, the FFT's magnitude, doubled;
- its filterbank, taken from madmom itself;
- `log10(1 + x)`;
- the network, with batch norm folded into the convolutions and every kernel flipped (madmom convolves, ONNX
  correlates).

It is written with `onnx.helper`, with no PyTorch.

It refuses to run unless `key_cnn.pkl` hashes to `c58ba553...` (madmom_models `7e3dc1b`), and it refuses to write
anything unless both of these hold:

- the network matches madmom's on stand-in spectrograms (measured: 1.2e-7);
- the front end matches madmom's spectrogram on test tones synthesised at both rates (measured: 8.4e-4).

`verify-madmom-export.py` then runs madmom's `CNNKeyRecognitionProcessor` and the graph on real tracks and requires the
same key on 98 % and probabilities within 0.02. Measured: 100 of 100 GiantSteps and GTZAN tracks, within 0.003.

madmom does not install from PyPI on current Python; it builds from git (`tools/research/pilots/README.md`, "Two
environments"). In that environment:

```powershell
uv pip install --python menv\Scripts\python.exe onnx==1.23.0 onnxruntime==1.30.0
menv\Scripts\python.exe tools/models/export-madmom-key.py --out models
menv\Scripts\python.exe tools/models/verify-madmom-export.py --export models --manifest <giantsteps manifest> --manifest <gtzan manifest>
```

The export is reproducible: two runs give the same SHA-256 (`ec341eea...`). A new export is published as an asset of a
release of this repository and pinned in `models/fetch-models.ps1`; the current one is `models-madmom-key-2018`.
Its weights are CC BY-NC-SA 4.0, and so is the export (`docs/LICENSES.md`, section 3a).

## madmom's chord network

`export-madmom-chords.py` converts madmom's 2016 chord CNN (Korzeniowski and Widmer, MLSP 2016) and its CRF into the model TrayKey's own chord network is compared with (`--chord-model madmom`). Two graphs and a JSON file, since a caller
fills the unheard side of a window itself and so the network cannot sit inside one graph:

| File | Input | Output |
|---|---|---|
| `madmom-chords-frontend.onnx` | `audio` `[1, samples]`, 22,050 Hz mono float | `spectrogram` `[1, frames, 113]`: frames of 4,096 samples every 2,205 (0.1 s), not centred |
| `madmom-chords.onnx` | `windows` `[n, 23, 113]`: 11 spectrogram frames either side of the one labelled | `scores` `[n, 25]`: the network's 128 features times the CRF's observation weights, plus its bias |
| `madmom-chords-crf.json` | | the CRF's `pi`, `A` and `tau`, and the 25 labels (majors from A, minors from A, then no chord) |

It refuses to run unless `chords_cnnfeat.pkl` and `chords_cnncrf.pkl` hash to the pinned values (madmom_models `7e3dc1b`), and refuses to write anything unless the network matches madmom's on stand-in spectrograms of seven
lengths (3.8e-6 measured) and the front end matches madmom's spectrogram on test tones at both rates (8.4e-4 measured). It then writes everything twice and fails unless the two sets are the same bytes. The decoder
(the CRF's Viterbi over a whole file) is Core's `ChordOffline.Decode`, not the graph's.

```powershell
uv pip install --python menv\Scripts\python.exe onnx==1.23.0 onnxruntime==1.30.0
menv\Scripts\python.exe tools/models/export-madmom-chords.py --out models
```

The files are hosted as assets of the prerelease `models-madmom-chords-2016` (`madmom-chords-release-notes.md` has the notes), published by the maintainer, and `models/fetch-models.ps1` pins them by hash.

## madmom's online beat networks

`export-madmom-beats.py` lays out madmom's online beat networks (Böck, Krebs and Widmer, ISMIR 2016: eight LSTMs of three layers of 25 units, peepholes, whose outputs are averaged) as one file, for the beat light
(madmom's online tracker won the screen: [`docs/research/tempo-and-beat.md`](../../docs/research/tempo-and-beat.md), "The beat light"). The app runs the networks itself, in C# (`TrayKey.TempoDetection`'s
`BeatNetworks`), a frame at a time with their state kept, so there is no graph:

| File | Holds |
|---|---|
| `madmom-beats.json` | the eight networks' weights (float32, base64, `[gate][unit][input, then the previous output]`), the filterbank of madmom's front end cut at 22,050 Hz (81 bands, the ones above 11 kHz empty), and the DBN tracker's range (55-215 BPM) |

The front end is madmom's at half its rate, as the key's is: frames of 1,024 samples at 22,050 Hz where madmom's are 2,048 at 44,100, ending where madmom's end (every 441 samples at the higher rate:
220.5 at the lower, alternately the 2,048-point window's even and odd samples), the magnitude doubled, madmom's logarithmic filterbank (12 bands an octave, 30-17,000 Hz, unit area), `log10(1 + x)`, and the positive rise
since the frame before, stacked on it: 162 inputs, 100 frames a second.

It refuses to run unless the eight `.pkl` files hash to the pinned values (madmom_models `7e3dc1b`), and refuses to write anything unless both of these hold:

- its numpy re-implementation of the networks, from the JSON alone, matches madmom's ensemble on stand-in features of four lengths (measured: 8.5e-7 in the activation);
- the 22,050 Hz front end matches madmom's own on the same audio resampled up to 44,100 Hz (measured: 4.9e-3 at the most, in a feature that runs from 0 to 3).

It then writes everything twice and fails unless the two are the same bytes. `verify-madmom-beats-export.py` runs the whole chain (this front end, the networks from the JSON, madmom's online DBN) against madmom's
own on the same real audio, with `mir_eval`'s scores against the annotations. Measured on 40 tracks each of GTZAN and Ballroom: the activation differs from madmom's by 0.0003 and 0.0002 on average (0.07 and 0.10 at the
most, in a value from 0 to 1), **99.8 % and 100 % of the beats are within 70 ms of madmom's**, and the scores do not move (F-measure 88.4 and 94.1 for both; CMLt 77.6 against 77.8, and 88.9 for both).
`make-beat-fixtures.py` writes the numbers that hold the C# to madmom (`tests/TrayKey.Tests/Fixtures/beat-*.json`: no audio, none of the model's weights).

```powershell
menv\Scripts\python.exe tools/models/export-madmom-beats.py --out models
menv\Scripts\python.exe tools/models/verify-madmom-beats-export.py --export models `
    --manifest <gtzan>\manifest-beats.txt --manifest <ballroom>\manifest-beats.txt --tracks 40
menv\Scripts\python.exe tools/models/make-beat-fixtures.py --export models --out tests/TrayKey.Tests/Fixtures
```

### Publishing the model releases in a new repository

`models/fetch-models.ps1` downloads TrayKey's own networks and madmom's files from five prereleases of the repository named in its
`$ReleaseRepository` (`models-traykey-key-1`, `models-traykey-chords-1`, `models-madmom-key-2018`, `models-madmom-chords-2016` and `models-madmom-beats-2016`). A repository created anew has none of them, so
the maintainer creates all five **before the first push**, with byte-identical files (the script pins each by SHA-256 and the notes below list
them). Without them every clone has only the basic key detector, with no chords and no beat model, and warns. Run these from a checkout whose `models/` holds the files (made by the exports
above, or fetched from the old repository's releases):

```powershell
gh release create models-traykey-key-1 --repo pjyema/TrayKey --prerelease --title "Model files: TrayKey's own key networks" `
    --notes-file tools/models/traykey-key-release-notes.md models\traykey-key.onnx models\traykey-key-LICENSE

gh release create models-traykey-chords-1 --repo pjyema/TrayKey --prerelease --title "Model files: TrayKey's own chord network" `
    --notes-file tools/models/traykey-chords-release-notes.md `
    models\traykey-chords.onnx models\traykey-chords-crf.json models\traykey-chords-LICENSE

gh release create models-madmom-key-2018 --repo pjyema/TrayKey --prerelease --title "Model files: madmom's 2018 key network" `
    --notes-file tools/models/madmom-key-release-notes.md `
    models\madmom-key.onnx models\madmom-key-keys.json models\madmom-LICENSE models\madmom-key-export-manifest.json

gh release create models-madmom-chords-2016 --repo pjyema/TrayKey --prerelease --title "Model files: madmom's 2016 chord network" `
    --notes-file tools/models/madmom-chords-release-notes.md `
    models\madmom-chords-frontend.onnx models\madmom-chords.onnx models\madmom-chords-crf.json models\madmom-LICENSE models\madmom-chords-export-manifest.json

gh release create models-madmom-beats-2016 --repo pjyema/TrayKey --prerelease --title "Model files: madmom's 2016 online beat networks" `
    --notes-file tools/models/madmom-beats-release-notes.md `
    models\madmom-beats.json models\madmom-LICENSE models\madmom-beats-export-manifest.json

pwsh models/fetch-models.ps1      # now fetches and verifies all of them, from the new repository
```

Each set of notes carries the licence, the source commit and each file's size and SHA-256. A change to an exporter that changes a byte is a
new export, published under a new release name and pinned in `fetch-models.ps1`. Until a release exists `fetch-models.ps1` warns, and the app
runs without that model (no fallback for TrayKey's own key networks; no chords in the song analysis window without TrayKey's own chord network; a beat light that follows the energy and the peaks).
