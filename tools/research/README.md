# tools/research

The research harness for the key work ([`docs/research/key.md`](../../docs/research/key.md)). Development only: the app
never runs it, and nothing here ships.

**It screens; it never decides.** It scores key models, and fusions of them, on what the C# pipeline recorded, fast
enough to try many ideas in an afternoon. Every idea it passes is then measured by `--eval`, the live replay, which is
what the app shows, and adopted only by a bar fixed before the run.

## What it reads: `--export-features`

The C# CLI writes the files, so what is fitted and screened here is exactly what C# computes, windows included
("train with the front end you ship", `docs/research/key.md`):

```powershell
traykey --eval <manifest> --key-detector skey --with madmom --jobs 16 --cache <dir> --export-features <datasets>\_features\<corpus>.2models.jsonl
traykey --eval <manifest> --key-detector skey --with madmom --one-shot --jobs 12 --export-features <datasets>\_features\<corpus>-oneshot.2models.jsonl
```

Name the key detector: the default is the fusion the tray runs, whose export would hold the fused scores, not each
model's. `--with madmom` runs madmom on exactly S-KEY's windows and records both.

One JSON line per key analysis, in manifest order:

```json
{"track": "1004923.LOFI", "truth": "C minor", "at": 18.0, "window": 15.0,
 "scores": {"skey": [24 probabilities], "madmom": [24 probabilities]}, "chroma": [12], "bass": [12], "tuning": -9.56}
```

- `scores`: every model the run recorded, in canonical key order: C major to B major, then C minor to B minor.
- `chroma`: the chroma fallback's 12-bin profile of the window (C first), 40-5000 Hz with subharmonics folded in;
  `bass`: the same over 30-250 Hz; `tuning`: the window's offset from A440 in cents (`ChromaProfiler.TryMeasure`).
- `at`: when the analysis ran, in seconds of the track; `window`: how much audio it was given. A live run's windows
  are the ones the tray would analyse (3 s at first, then up to 15 s, every 2.5-5 s); a `--one-shot` run has one line
  per track, its window the whole track.

The files live beside the corpora, never in the repository: `<datasets>\_features\`.

## `screen.py`: the one entry point

```powershell
python tools/research/screen.py <datasets>\_features\gtzan.jsonl
python tools/research/screen.py <datasets>\_features\giantsteps-key.jsonl --truth %USERPROFILE%\datasets\giantsteps-key\manifest-gsplus.txt
python tools/research/screen.py skey.jsonl madmom.jsonl --against skey    # two exports merged window by window
```

For each model, and for the plain fusion of every combination of models (the softmax of the summed
log-probabilities, window by window), it prints exact, MIREX (a fifth above only, as `--eval`), MIREX counting a
fifth below too, the right key signature, and the mean over single windows; then a paired 95 % interval against
`--against` over tracks and over windows, with the C# `PairedBootstrap`'s resamples and seed. A track's answer is its
windows' fused scores summed over the track, which is what `KeyTracker` accumulates: the live proxy. `--truth`
relabels by track name from a manifest.

`keyharness.py` holds what the scripts share: the file reader, key names, MIREX both ways, fusion and the bootstrap.

## `fit_fusion.py`: fitted fusions, judged where they were not fitted

```powershell
python tools/research/fit_fusion.py --train <datasets>\_features\fmakv2-train.2models.jsonl `
    --test "<datasets>\_features\giantsteps-key.2models.jsonl=%USERPROFILE%\datasets\giantsteps-key\manifest-gsplus.txt" `
           <datasets>\_features\gtzan.2models.jsonl <datasets>\_features\fmakv2-test.2models.jsonl
```

It fits the fusion's variants on the training exports only:

- (b) a weight per model;
- (c) plus a bias on the minor keys;
- (d) plus the window's own pitch evidence: a template correlation, and the chroma's and the bass's share on each tonic.

Each fit is a conditional logit over the windows, pulled towards the plain sum (a) by an L2 penalty chosen by
validation across the training corpora (one corpus is split into two halves). It prints each variant's live proxy on the
test exports, against (a), with paired intervals. Every window counts once, the same proxy as `screen.py`, which is the
one that follows the live display. Fit only on training data (rule 5): FMAKv2-train, **not** Beatport EDM Key when
madmom or KeyNet is involved, because both were trained on it.

## Setup

Python 3.11 through `uv`, as the pilots used; the harness needs NumPy, and `fit_fusion.py` SciPy's optimiser.

```powershell
uv venv .venv --python 3.11
uv pip install --python .venv\Scripts\python.exe -r tools/research/requirements.txt
```

## `pilots/`

The Python experiments the key fusion was planned from, kept as they ran (their own README says how to
reproduce them). They extract audio and run the models in Python themselves, which is why they need librosa, ONNX
Runtime and madmom; the harness above needs none of that, because the C# CLI does the listening.
