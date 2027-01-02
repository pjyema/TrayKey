# tools/models/train-chords

Trains the network in `models/traykey-chords.onnx`, which names the chords in the song window and helps to find where a song changes key.
Development-only Python: the app never runs it. What it gains over madmom's network, and what was tried and dropped, is in
[`docs/research/chords.md`](../../../docs/research/chords.md); the licences are in [`docs/LICENSES.md`](../../../docs/LICENSES.md), section 3c.

`Harmony` (`network.py`) hears ten frames a second of a spectrogram of three bins a semitone (`frontend.py`), and answers four questions about each
frame: its chord (major or minor on twelve roots, or none), its key, its bass and the pitch classes that sound. The app reads the first two; the
other two are there because a score can teach them. It is equivariant to transposition: the music a semitone up gives the same answer a semitone up.
It starts from random weights.

## What it learns from

| Set (`features.py`) | What of it | What it teaches |
|---|---|---|
| `composed` | 3,000 tracks composed by a program of ours and rendered with free soundfonts. The program is not in the repository | chords, keys, notes |
| `made` | 2,993 songs whose every chord and change was set beforehand: 34 styles, inversions, four chords a bar, sounds of free soundfonts and of the Surge XT synthesizer, half of them made worse (rooms, noise, telephone, MP3). Their program writes the set's files itself and is not in the repository either | chords, keys, notes |
| `aam` | the 700 pieces of AAM's first part outside the sample that judges | chords, keys, notes |
| `rubato` | the 309 recordings of RUBATO that are free themselves and have chord labels | chords, keys, notes |
| `musicnet` | 237 recordings of MusicNet, without Beethoven's piano sonatas | notes |
| `slakh` | 1,633 mixes of Slakh2100, without the songs of GTZAN (`slakh-split.txt`) | notes |
| `guitar` | the two players of single chords of Guitar-TECHS | chords, notes |
| `fmaktrain`, `beatport` | FMAKv2's training songs and Beatport EDM Key's clips, as the key networks' | the song's key; for FMAKv2's songs also chords, as an earlier network of these scripts names them |

MusicNet and Slakh come with notes and no chords. `train.py --notes` learns chords from the scores of the sets that have both, and `labels.py
--notes` then names theirs, asking a first network that listens as well (`--sound`): the two together were nearer to people's chords than either
alone.

FMAKv2's and Beatport's songs have people's keys and no chords. `teacher.py` has a first network name the chords of FMAKv2's, as probabilities, and the
one that ships learned from those too. It must not name Beatport's: it is too often wrong on dance music, and a network taught so names fewer chords that
fit the song's key there. The same with 96,597 more clips of the Free Music Archive gained nothing.

`train.py --drums .5` adds a drum track of our own making (`drums.py`) to half of the windows, from 12 dB under the music to 8 over it. Where the drums
are as loud as the music, that gained 0.015 of the chord time; where there are none, it changed nothing.

`corrections.csv` is what an audit of every label against the notes and the sound found wrong, and `labels.py` applies it: silence named as a chord,
major or minor where nobody plays the third in the whole piece, slips repeated in every recording of a work, tracks whose sound is late, and the
tuning of recordings without notes.

`features.py` leaves out what may not teach: the pieces and works that judge the chords, FMAKv2's test artists under any name, and recordings whose
own licence does not let a model learn from them. `corpora.py` keeps a part of each set for validation, by work, artist or title, so that no other
recording of a piece that judges a choice is heard in training.

It never learns from another model's answers but those of the networks trained here, and never from GuitarSet, AAM's 300 sampled pieces, the
Schubert Winterreise Dataset, BPSD, RWC, GiantSteps, GTZAN or FMAKv2's test part, which judge it.

## Run it

It needs an NVIDIA GPU with 8 GB, 16 GB of memory, and disk for the corpora (some 250 GB, 104 of them Slakh's archive) and their features (10 GB).

`composed` and `made` are not published: leave both names out of every command below. The other corpora go in one folder, each under its own name
([`docs/LICENSES.md`](../../../docs/LICENSES.md), section 3c, has their addresses):

| Under `<corpora>` | What is there |
|---|---|
| `aam\` | `0001-1000-audio-mixes.zip` and the annotations' archive as published, and `manifest-sample.txt`, which `tools/datasets/fetch-aam.ps1` writes |
| `rubato\` | the archive's own folders: `01_RawData`, `02_Annotations` and the two `metadata_*.csv` |
| `musicnet\` | every recording as `<id>.flac` and its notes as `<id>.csv`, in one folder, and `metadata.csv` |
| `slakh\` | the archive's `train`, `validation` and `test`, of which `mix.flac`, `metadata.yaml` and the `MIDI` files (beside them, named `MIDI-S00.mid` and so on) are read, and the Million Song Dataset's `unique_tracks.txt` |
| `guitar-techs\` | `P1_chords.zip` and `P2_chords.zip` |
| `fmakv2\`, `beatport-edm-key\` | what `tools/datasets/fetch-fmakv2.ps1` and `fetch-beatport-edm-key.ps1` leave, with `manifest-train.txt` |
| `fma\` | `fma_metadata.zip`; `fma_large.zip` only for `features.py fma` |

`<work>\features` also needs `fma-meta.json`, which names FMA's artists and FMAKv2's two parts: [`../train-key`](../train-key/README.md)'s `features.py meta`
makes it, in that folder's own environment.

```powershell
uv venv <work>\venv --python 3.12
uv pip install --python <work>\venv\Scripts\python.exe -r tools/models/train-chords/requirements.txt

$env:TRAYKEY_DATASETS = '<corpora>'; $env:TRAYKEY_FEATURES = '<work>\features'; $env:TRAYKEY_RUNS = '<work>\runs'
$py = '<work>\venv\Scripts\python.exe'; $here = 'tools/models/train-chords'

# Once: spectrograms, piano rolls and labels
& $py $here/features.py composed aam rubato musicnet slakh guitar fmaktrain beatport
& $py $here/notes.py composed aam rubato musicnet slakh guitar
& $py $here/labels.py composed aam rubato guitar fmaktrain beatport
& $py $here/drums.py

# MusicNet and Slakh have notes and no chords: two networks that read scores, and a first one that listens, name theirs
& $py $here/train.py scores1 --notes --sets composed=.5,aam=.5 --key .2 --steps 2500
& $py $here/labels.py musicnet --notes scores1
& $py $here/train.py sound1 --sets composed=.15,aam=.25,musicnet=.15,rubato=.15,fmaktrain=.2,beatport=.1
& $py $here/train.py scores2 --notes --sets composed=.3,aam=.35,rubato=.35 --key .2 --steps 4000
& $py $here/labels.py musicnet slakh --notes scores2 --sound sound1

# A first network, which names the chords of FMAKv2's songs: 45 minutes on a GeForce RTX 3070
& $py $here/train.py sound2 --steps 10000 --net '{"c": 48, "d": 160}' `
    --sets composed=.13,aam=.21,musicnet=.1,rubato=.13,guitar=.03,slakh=.18,fmaktrain=.15,beatport=.07
& $py $here/teacher.py fmaktrain sound2

# The network that ships: as long again
& $py $here/train.py chords --seed 1 --steps 10000 --drums .5 --net '{"c": 48, "d": 160}' `
    --sets composed=.11,aam=.18,musicnet=.1,rubato=.13,guitar=.02,slakh=.16,fmaktrain=.13,beatport=.05,made=.12

# The graph the app runs, and its CRF: checked against PyTorch on a few songs, and timed
& $py $here/export.py <work>\traykey-chords.onnx chords <a song> <another>
```

Each script says at its top what it reads and writes.

A new export is a new file: pin its SHA-256 and the CRF's in `models/fetch-models.ps1` and `KnownModels`, copy `LICENSE-MODEL.txt` beside it as
`traykey-chords-LICENSE`, judge it with `--eval --chords`, and publish it under a new release name ([`../README.md`](../README.md)). A GPU does not
repeat a training run to the last bit, so training again gives a network as good, not the same file.
