# tools/models/train-key

Trains the networks in `models/traykey-key.onnx`, which the app listens with, and puts them in one graph. Development-only Python: the app never runs
it. What it gains, and what was tried and dropped, is in [`docs/research/key.md`](../../../docs/research/key.md); the licences are in
[`docs/LICENSES.md`](../../../docs/LICENSES.md), section 3b.

Two networks answer for each window, and the graph adds their log-probabilities up:

- **our own** (`PitchNet`, 0.42 million parameters): 36 bins an octave, five frames a second, equivariant to transposition, trained from nothing;
- **S-KEY's ChromaNet** (47,000 parameters) from Deezer's checkpoint, trained further.

Both are trained twice. The first pair learns from labelled songs only. That pair then labels FMA large's 96,000 clips, and a second pair, the students,
learns from the songs and the clips together. Only the students ship. They hear windows of 3 to 15 s, because that is what the app reads while a song
starts.

## What it must never train on

GiantSteps+, GiantSteps Key, GTZAN and FMAKv2's test part judge the detector. `corpora.py` leaves out every song and clip by an artist of FMAKv2's test
part, under any name FMA credits them by, and no script here reads the other three.

## Run it

It needs an NVIDIA GPU with 8 GB, about 25 GB of disk for the features and 95 GB for FMA large's zip. One fold takes about 45 minutes on an RTX 3070.

```powershell
git clone https://github.com/deezer/skey.git <work>\skey          # then: git -C ... checkout 918b83d273568d5041569bb8068843d19a335726
uv venv <work>\venv --python 3.11
uv pip install --python <work>\venv\Scripts\python.exe -r tools/models/train-key/requirements.txt

$env:SKEY_SOURCE = '<work>\skey'; $env:TRAYKEY_FEATURES = '<work>\features'; $env:TRAYKEY_RUNS = '<work>\runs'
$py = '<work>\venv\Scripts\python.exe'; $here = 'tools/models/train-key'

# Once: the spectrograms. The songs come from tools/datasets/, the two FMA archives from https://github.com/mdeff/fma.
& $py $here/features.py meta <fma_metadata.zip> <fmakv2>\manifest-train.txt <fmakv2>\manifest-test.txt
& $py $here/features.py songs fmaktrain <fmakv2>\manifest-train.txt
& $py $here/features.py songs beatport <beatport-edm-key>\manifest-train.txt
& $py $here/features.py clips fmalarge <fma_large.zip>

# For each fold: 0 to 4 each leave a fifth of the artists out, 5 leaves nobody out and is the pair that ships.
foreach ($k in 0..5) {
    & $py $here/train.py own n0-f$k --fold $k
    & $py $here/train.py skey k0-f$k --fold $k
    & $py $here/teacher.py <work>\labels-f$k.npz n0-f$k k0-f$k
    & $py $here/train.py own n1-f$k --fold $k --teacher <work>\labels-f$k.npz
    & $py $here/train.py skey k1-f$k --fold $k --teacher <work>\labels-f$k.npz
}

# How much each network counts, fitted on the songs folds 0 to 4 did not hear; then the graph, checked against PyTorch on a few songs.
& $py $here/fit_weights.py --own (0..4 | % { "n1-f$_" }) --skey (0..4 | % { "k1-f$_" })
& $py $here/export.py models\traykey-key.onnx n1-f5 k1-f5 --weights <own,skey,minor> <a few songs>
```

A new export is a new file: pin its SHA-256 in `models/fetch-models.ps1` and `KnownModels`, copy `LICENSE-MODEL.txt` beside it as `traykey-key-LICENSE`,
judge it with `/eval`, and publish it under a new release name ([`../README.md`](../README.md)). A GPU does not repeat a training run to the last bit, so
training again gives a network as good, not the same file.
