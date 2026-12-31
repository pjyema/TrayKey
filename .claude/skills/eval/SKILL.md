---
name: eval
description: Use to judge a change to key detection, smoothing or tempo. Runs the key and BPM accuracy eval on a labelled folder or a corpus manifest, compares it with the committed baseline, and records the verdict in docs/research/
argument-hint: <folder or manifest.txt> [extra flags]
---

`--eval` is the way to judge any change to detection, smoothing or tempo: run it before and after, on two corpora.
Audio never goes into the repo; only numbers and track names do.

## 1. Pick the baseline

The corpora live outside the repository. Their root is `TRAYKEY_DATASETS`, default `%USERPROFILE%\datasets`:

```powershell
$datasets = if ($env:TRAYKEY_DATASETS) { $env:TRAYKEY_DATASETS } else { "$env:USERPROFILE\datasets" }
```

| Target | Baseline in `docs/eval/` |
|---|---|
| A maintainer's own labelled folder, if there is one (never committed) | its own baseline, kept beside it: `song-examples.json`; `chroma-song-examples.json` for `--key-detector chroma`, `gapped-song-examples.json` for the gapped run |
| `$datasets\giantsteps-key\manifest.txt` | `giantsteps-key.json`, `chroma-giantsteps-key.json`, `gapped-giantsteps-key.json` |
| `$datasets\giantsteps-key\manifest-gsplus.txt` (GiantSteps+, the expert re-annotation) | `giantsteps-plus.json` |
| `$datasets\gtzan\manifest.txt` | `gtzan.json`, `chroma-gtzan.json`, `gapped-gtzan.json` |
| `$datasets\fmakv2\manifest-test.txt` (640 full songs) | `fmakv2-test.json` |
| `$datasets\beatport-edm-key\manifest-train.txt` (training only: fit on it, never judge on it) | none |
| `$datasets\ballroom\manifest.txt` | `ballroom.json` |
| `$datasets\giantsteps-tempo\manifest.txt` | `giantsteps-tempo.json` |
| `$datasets\guitarset\manifest-comp.txt` with `--chords` (a change to the song analysis's chords runs this, not the key corpora) | `chords-guitarset.json` |
| `$datasets\aam\manifest-sample.txt` with `--chords`, only where there is room for it (14.7 GB) | `chords-aam.json` |

A folder outside the table has no baseline: run it without `--compare`. A corpus kept in another root is addressed by
its own path. A missing corpus is refetched or resumed with `tools/datasets/` (`pwsh tools/datasets/fetch-<name>.ps1
-Destination <dir>`); never put corpora on a removable drive. GiantSteps+ is two manifests that
`fetch-giantsteps-plus.ps1` writes over GiantSteps Key's audio. The `gapped-` baselines are `--key-only --gaps 3:6
--session` runs.

**Compare like with like.** A baseline is only a fair A for a run with the same settings: `--key-only`, `--gaps`,
`--session`, `--window` and the tracker flags each move borderline tracks by themselves. Each report records its settings
and its machine (`Settings`, `Machine` in the JSON), and `--compare` warns when either differs. On a machine never checked,
run the unchanged code first (A), then the change (B), and compare B with A.

## 2. Run it

Write to a scratch file and compare with the committed baseline:

```powershell
dotnet run -c Release --project src/TrayKey.Cli -- --eval <target> --jobs 8 --out <scratch>\<name>.json --compare docs/eval/<name>.json
```

- `--eval` reads the true key (and BPM) from file names (`"Title [Abm].mp3"`, `"8A - 128 - Title.mp3"`) or a `path | key`
  manifest.
- Quote any path with a space. Add `--transitions` on the key corpora (it needs a key model; GTZAN's rows are capped by its 30 s
  clips, so use the full-song corpora for the number).
- Set `TRAYKEY_MODELS` if `models/` is not next to the build (a worktree, say).
- `--jobs` is how many tracks run at once; the report is the same for any number. About 8 on a 14-thread laptop runs GTZAN in
  5 minutes and GiantSteps+ in 10; two runs at once slow each other badly. Start it in the background and wait for it; do not
  poll. Accuracy does not depend on machine load, but check for background load before quoting any timing.
- `--cache <dir>` (outside the repo, for example `$datasets\_cache\<corpus>`) keeps the detectors' answers, so a second run
  that changes only what comes after the model costs minutes.
- `--compare` prints the change in mean MIREX over the tracks both runs scored, with its 95 % interval, and the tracks that
  moved a whole error class each way, with a sign test. Exit code 4 means mean MIREX fell past `--threshold` (0.02) or the
  whole interval lies below -0.005. Report that plainly, with the `--compare` output; never write the new numbers over the
  baseline.
- For a verdict over several corpora, pool them: `traykey --pool <scratch>\gsplus.json=docs/eval/giantsteps-plus.json
  --pool <scratch>\gtzan.json=docs/eval/gtzan.json` prints each corpus's interval and one over both, each corpus weighing the
  same. GiantSteps+ and GTZAN decide.

## 3. Keep the baseline honest

Replace a committed baseline only for a first baseline, or when the change that moved the numbers was adopted. Otherwise
leave it: it is what the last adopted code produced, and the next `--compare` measures from it.

## 4. Log it

Add the result to the page of `docs/research/` for the part you measured (`key.md`, `tempo-and-beat.md`, `chords.md`), in that page's
style (read it first): the table for this run, then bullets each graded High, Medium or Low on the scale in `docs/research/README.md`. No
dates, pull request numbers or plan codes: say what was tried, the numbers, and what was adopted or not. Say what the numbers show and
what they cannot show, and what the sample size supports.

If accuracy looks poor, name the likely knob (`KeyTracker` memory or likeness constants, `MinimumOnsetStrength`,
`MinimumPulseClarity`, the 120 BPM preference). Do not change it here: tuning is its own change, measured before and after,
and a decision for the maintainer.

Finish with `git status`: nothing under `Song examples/`, no audio, and no `docs/eval` change you did not mean to make.
