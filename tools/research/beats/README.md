# tools/research/beats

The beat screen behind the beat light and the scorer's reference. Development only: the app never runs it
and nothing here ships. The results are in [`docs/research/tempo-and-beat.md`](../../../docs/research/tempo-and-beat.md), "The beat light". It **screens**; the C# replay (`--eval --beats`) decides.

| Script | What it does |
|---|---|
| `mireval_fixtures.py` | Fixtures for `BeatScoring`: cases scored by `mir_eval` (beat times only), which the C# scorer must equal to 1e-9 |
| `plp.py` | The real-time predominant local pulse (Meier, Chiu and Müller, TISMIR 2024), one value a frame, as the reference code does it (below) |
| `check_plp.py` | `plp.py` against the reference code on the same activations, frame for frame: the beats, the tempo, the stability and the pulse buffer to 1e-9 |
| `flux.py` | The app's own onset flux, live: 1,024/256 frames, 40 mel bands, log compression, with a causal gain and a causal local mean. `bass_weight` weights the bands under 150 Hz up |
| `beatlib.py` | Manifests and `.beats` files, the score of a track as `mir_eval` gives it (F-measure, CMLc/t, AMLc/t, median signed error, the trim of 5 s), the pooled mean and the paired bootstrap |
| `run_screen.py` | Every candidate, range, look-ahead and beat rule over a corpus, in parallel; writes per-track scores, the beat times issued and (with `--stability`) each pulse's stability |
| `research_tables.py` | The tables of the beat screen from those files |

## Candidates

| Name | A beat follower made of |
|---|---|
| `flux` | the real-time PLP on the app's own flux |
| `flux-bass` | the same, the bands under 150 Hz weighted twice |
| `net-plp` | the PLP on madmom's online beat network (`RNNBeatProcessor(online=True, origin="online")`: the frame's window ends at the frame, as live) |
| `madmom-dbn` | madmom's own online tracker: that network and a forward-only DBN (`-pred` rows: the next beat a period after each one it issued) |

Each track is read at 22,050 Hz mono, as the app hears it; each tracker is given only the past. The network's activations are cached per track (`--cache`).

## Running it

madmom does not install from PyPI on current Python, so this runs in the pilots' madmom environment (`tools/research/pilots/README.md`: `menv`), with the pins below.

```powershell
uv pip install --python menv\Scripts\python.exe -r tools\research\beats\requirements.txt
menv\Scripts\python.exe -X utf8 tools\research\beats\run_screen.py --candidates flux,flux-bass,net-plp,madmom-dbn --ranges full,40,15 --rules crossing --stability `
    --corpus gtzan=<gtzan>\manifest-beats.txt --corpus ballroom=<ballroom>\manifest-beats.txt `
    --cache <cache> --out <out> --jobs 12
menv\Scripts\python.exe -X utf8 tools\research\beats\research_tables.py --out <out>
```

The manifests come from `tools/datasets/fetch-beat-annotations.ps1`. Twelve jobs use about 10 GB: do not run tests or an `--eval` beside it.

## The reference code

`plp.py` is `groupmm/real_time_plp`'s `realtimeplp.py` (MIT, Fraunhofer IIS), commit `27a27f82cf748b7335c2d71d45b75785cba6c4fd` (2024-10-16), file SHA-256
`4a6711e2dacad63aee4e7674547d4516d411e4fb854df7293e87161218e1650b`: the same arithmetic frame for frame, but the tempogram's complex exponentials are made once for the range
(in the reference's own order of operations, so that ties break the same way) instead of for every tempo at every frame. `check_plp.py` shows they agree: clone the repository and point
`PLP_DIR` at it.

Pins: `numpy 2.2.6`, `scipy 1.17.1` (in `../requirements.txt`), `soundfile 0.14.0`, `mir_eval 0.8.2`, madmom built from git at `27f032e8947204902c675e5e341a3faf5dc86dae`.
