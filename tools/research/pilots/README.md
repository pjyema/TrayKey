# tools/research/pilots

The Python pilots behind the key fusion, exactly as they ran (a snapshot: the maintained harness is in
`tools/research/`). Development only: the app never runs them and nothing here ships. The results are in
[`docs/research/key.md`](../../../docs/research/key.md).

**They screen, they do not decide.** They score one pass per track (the paper's protocol) or a proxy of the live
windows. Every idea they pass is then measured by the C# `--eval` replay, which is what the app shows.

| Script | What it computes, per track |
|---|---|
| `extract.py` | S-KEY one pass on the raw audio, tuning-corrected (librosa's estimate), detuned by +25, -25 and +50 cents, on the harmonic part of an HPSS split (margins 1 and 3); S-KEY on the live windows (15 s, the tray's warm-up and 5 s steps); the tuning estimate; full-band and bass chroma |
| `detune_sweep.py` | S-KEY one pass detuned by -10, +10 and +15 cents |
| `madmom_keys.py` | madmom's 2018 key CNN, one pass at 44.1 kHz |
| `madmom_windows.py` | the same on non-overlapping 15 s windows (the live proxy) |
| `keynet_keys.py` | KeyNet (`a1ex90/MusicalKeyCNN`), one pass |
| `keynet_windows.py` | KeyNet on the exact live windows of an `--export-features` file (the screen that dropped it) |
| `heard_change.cs` | C#, not Python: can a track change be heard inside the key window? The chroma and the fused key distance between its oldest and newest 5 s, within songs and across spliced cuts. A .NET 10 file-based program: `dotnet run tools/research/pilots/heard_change.cs -- <manifest> 80 chroma` (or `key`) from the repository root |
| `analyze.py` | tuning, HPSS, top-k, window accumulation rules, a relative-key judge and a conditional logit, within and across corpora |
| `analyze2.py` | the sub-semitone views, madmom solo and fused, the learned second stage, GiantSteps+ labels |
| `fractional.py` | picking or averaging the ±25-cent views |
| `window_fusion.py` | window-level fusion of S-KEY and madmom, and the per-track sum of fused windows |
| `common.py` | label parsing, MIREX scoring, the S-KEY session, the paired bootstrap |

Each extractor caches one `.npz` per track in the folder it is given, so an interrupted run resumes.

## Two environments

madmom does not install from PyPI on current Python (its last release is 2018); it builds from git with Cython and
Visual Studio Build Tools. It gets its own environment so the other one stays plain.

```powershell
winget install --id astral-sh.uv --exact                        # once
uv venv xenv --python 3.11
uv pip install --python xenv\Scripts\python.exe -r requirements.txt
uv pip install --python xenv\Scripts\python.exe torch==2.14.0 --index-url https://download.pytorch.org/whl/cpu   # KeyNet only
uv venv menv --python 3.11
uv pip install --python menv\Scripts\python.exe -r requirements-madmom.txt
uv pip install --python menv\Scripts\python.exe --no-build-isolation "git+https://github.com/CPJKU/madmom.git@27f032e8947204902c675e5e341a3faf5dc86dae"
```

KeyNet's code and checkpoint are not vendored here. Fetch `model.py` and `checkpoints/keynet.pt` from
`a1ex90/MusicalKeyCNN` at `61d8fc170f262410f66a12057adffc5aceea0b2c` into a `keynet` folder beside the scripts (or
point `KEYNET_DIR` at one); `keynet.pt` must be 1,874,533 bytes with SHA-256
`fc92072f1b9b19552ce3b74a9c8ce0cecb97633a12ae524ac0d93c05800e354e`.

## Paths

- The S-KEY model is read from the repository's `models/` (`pwsh models/fetch-models.ps1`), or `TRAYKEY_MODELS`.
- The corpora come from `tools/datasets/` (`fetch-giantsteps-key.ps1`, `fetch-gtzan.ps1`); their `manifest.txt` is
  what every extractor takes.
- `analyze2.py` and `window_fusion.py` take the caches' folder as their first argument (it holds the sub-folders `gs`,
  `gtzan`, `gs-madmom`, `gtzan-madmom`, `gs-mmwin`, `gtzan-mmwin`), and `analyze2.py` the GiantSteps+ labels as its
  second (the `new_annotations` folder of Zenodo record 4153506's `annotations.zip`).

