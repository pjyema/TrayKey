# TrayKey.Cli

The console harness (`traykey`). It began as milestone M1's vertical slice and stays as the
debugging and evaluation tool. It is also the standing proof that the pipeline is
UI-independent: it runs everything with no UI assembly loaded.

- Default: live loopback capture. Each line shows the smoothed key and BPM a user would see
  (a `?` marks "not settled yet") beside the raw detector readings behind them. It follows media
  sessions as the tray does: it prints each track the player announces, and says when a player
  plays while nothing is heard (`--no-media-sessions` turns this off).
- `--mic`: the same, from Windows' default microphone instead of the PC's sound (media sessions are off: they say
  nothing of the room). `--mic-processing raw|windows` chooses the device's own signal (the default, when it offers it) or
  Windows' processing of it, and `--levels` prints the input level once a second (RMS, the 10th and 90th percentile of its
  10 ms blocks, and the peak, in dBFS). Nothing of the audio is kept. Not with `--file`, `--eval` or `--beats`.
  The microphone's audio goes through a level stage (a gate and a slow gain); `--mic-gate <dBFS>` and `--mic-target <dBFS>` change its
  two constants for one run. A frame must also stand above the room's own sound (`RoomFloor`): `--mic-floor <dB|off>` is how far above it,
  `--mic-share <share>` the part of the band that must, and `--mic-sustain <seconds>` how long sound must last before it is music.
- `--as-microphone`: with `--file` or `--eval`, play every track through that same stage before it is analysed, to see what it costs
  and gains on files that imitate a microphone (`tools/datasets/make-mic-proxy.ps1`). Each track that restarted inside itself is named.
- `--file <audio>`: replays a file through the live pipeline on a simulated clock - exactly
  what the display would have shown while it played.
- `--eval <folder|manifest>`: replays every labelled track and scores the display (MIREX key
  score, time on the right key, time on a mixable key, tempo accuracy). It also prints a
  per-folder table when the corpus is split into folders (the genres of GTZAN and Ballroom), and a
  calibration table: how sure the display said it was against how often it was right. Beside the MIREX score
  it prints the same score counting a fifth below as well (the S-KEY paper's rule) and the share of tracks
  with the right key signature (Camelot number), which separates mode errors from tonic errors.
  `--out` writes the result as JSON, naming the machine it ran on (CPU, OS, .NET and ONNX Runtime), and
  `--compare` diffs against an earlier one: the change in mean MIREX over the tracks both scored, with its
  95 % paired bootstrap interval, and the tracks that moved a whole error class up and down, with a sign
  test. It fails (exit 4) when mean MIREX drops by more than `--threshold` (0.02) or the whole interval
  lies below -0.005; single tracks moving are reported, not failed on. Per-track answers differ between
  machines, so it warns when the two runs were made on different ones: decide on runs from one machine.
- `--analyse <file> [--json]`: analyses one song whole with the engine the analysis window runs (`SongAnalyzer`, in Core) and prints
  its length, key, BPM (the same the live path settles on, replayed as a media session playing the track: the summary of `--file <file> --session`),
  where the key changes, the beat count, the chords as `0:12.3  Am` lines (an experimental feature, when the chord model is here) and the time taken. `--json` writes the
  report without the waveform and the notes. Over 30 minutes it refuses. `--lab <out.lab>` writes the chords as a `.lab` file (`start<TAB>end<TAB>label`, labels such as `A:min` and `N`),
  which is what `--eval --chords` reads as a reference once it has been corrected by ear.
- `--eval <manifest or folder> --chords [--jobs n] [--out f.json] [--compare f.json]`: runs the whole-song analysis (`SongAnalyzer.Analyze`, the engine of the analysis window) on every track and
  scores its chords. A manifest's lines are `audio | reference.lab` (a line with only the audio, or a folder, has no reference). With a reference: the major-minor and root scores and both segmentation
  scores as `mir_eval.chord` gives them (`ChordScoring`), and where the wrong time went (`ChordConfusion`: parallel, relative, fifth, semitone, missed, false, other). With or without one: how steady the
  chords are (`ChordSteadiness`: changes a minute, short chords, flicker, changes on the beat, no chord, share on the key's own triads). `--compare` reads a baseline (`docs/eval/chords-*.json`) and gives the
  change in time-weighted major-minor score and in segmentation with their 95 % intervals over tracks; it exits 4 when the whole major-minor interval lies below -0.005. Reports hold file names, never paths.
  Needs the chord model (`models/traykey-chords*`; `--chord-model madmom` reads with madmom's, `models/madmom-chords*`, instead); without the beat model the beat-based measures are left out.
- `--sections-eval <manifest> [--splices <n>]`: research. Replays each labelled track as a session plays it and counts the key changes
  `KeySections` finds (a clip of one key should have none); with `--splices` it also joins pairs of tracks in unrelated keys with a hard cut and
  reports how many cuts are found within 30 s. `--jobs` and `--cache` work as for `--eval`.
- `--jobs <n>`: with `--eval`, `--sections-eval` or `--one-shot`, analyses `n` tracks at once, each worker with its own
  detectors. The report is identical for any `n` (tracks are added up in the manifest's order), so
  `--jobs 16` on a 20-thread desktop runs a corpus in minutes; only the detector times include the
  contention.
- `--pool <run.json>=<baseline.json>`, repeated: compares several finished runs with their baselines at
  once, each corpus on its own line, then one interval pooled over all of them in which every corpus
  weighs the same. It reads JSON only.
- `--export-features <file.jsonl>`: with `--eval` (or `--one-shot`), one JSON line per key analysis, in
  manifest order: the track, when, the window's length, the truth, the model's 24 scores, and the
  window's chroma, bass chroma (30-250 Hz) and tuning in cents. It changes nothing the run measures; it is
  what `tools/research/` screens and fits on, so the research sees exactly what C# computes.
- `--key-detector fused`: S-KEY and madmom on every window, fused (`FusedKeyDetector`, what the tray ran before
  TrayKey had networks of its own): the softmax of their weighted log-probabilities plus a bias on the minor keys.
  `--fusion-weights s,m[,minor]` sets them; 1,1 with no bias is the plain product. With `--cache` each model keeps
  its own readings, so a sweep of the weights runs neither network again.
- `--key-detector madmom`: madmom's key network alone (`models/madmom-key.onnx`, what the tray runs without TrayKey's own), for
  its solo scores; `--with madmom` (or `--with skey` beside madmom) runs it on every window the key detector
  analyses and adds its scores to `--export-features`, which is what a fusion is fitted and screened on. With
  `--cache`, each model keeps its own readings file, so a second export costs neither model.
- `--labels tags`: with `--eval` on a folder, each file's key comes from its "initial key" tag (MP3's ID3
  `TKEY` through Windows, FLAC's `INITIALKEY` read directly) instead of its name. A folder Mixed In Key has
  tagged becomes a measure of agreement with it: not truth, but distance from the target.
- `--eval ... --transitions [--pairs N]`: also splices pairs of tracks back to back, as a hard cut
  and as a 6 s crossfade, and reports how long the display takes to show the new key and how long
  the old one lingers: once with the audio alone, and once with a media session announcing the new
  track at the change (what the app does with most players), where the first key shown counts.
- `--eval ... --score <file>`: scores another tool's key predictions (a tab-separated name and
  key, such as a Mixed In Key export) with the same scorer and labels. No audio, no model needed.
- `--eval <manifest> --beats --score <folder> [--out f.json]`: the same for beats. The manifest's lines are `audio | beats`, the folder holds one
  `.beats` or `.txt` for each track (named like the audio; the time first on each line, anything after it ignored). Scored as `mir_eval.beat` does,
  after its trim of the first 5 s: the F-measure (70 ms), CMLc, CMLt, AMLc and AMLt (17.5 %), plus the median signed error (positive: late) and the
  most beats in any second, per track and pooled. Equal to `mir_eval` to 1e-9 on `Fixtures/beat-scoring.json` (`tools/research/beats/mireval_fixtures.py`).
- `--eval <manifest> --beats [--jobs n] [--out f.json] [--compare f.json] [--beats-out <folder>]`: replays every track through the live pulse (`BeatReplay`: the buffer stamped with the capture's clock, the app's own tempo detector,
  `LivePulse` at 60 frames a second, madmom's online beat tracker) and scores, as above, the beats the light was told of and the beats it expected a period ahead of each, with the tempo shown against the annotation,
  how often a beat was right by the stability the pulse had (and the stability under which a beat was more often wrong than right: the fade) and the pulse's own time per second of audio. The follower has its own range, as in the app.
  `--beats-out <folder>` writes `told/` and `expected/`, a `.beats` for each track. `--compare` reads a baseline (`docs/eval/beats-*.json`) and gives the change in CMLt with its 95 % interval over tracks;
  `--beats --pool run.json=baseline.json` pools corpora. Needs the beat model (`models/madmom-beats.json`).
- `--beats [--file song.wav] [--beats-out song.beats] [--pulse-dump pulse.csv]`: the beats the light is told of, live from the system audio (each with the tempo shown, the pulse's stability, the energy, and how far
  ahead of the sound the beat is) or from a file replayed through the same path; `--pulse-dump` writes the pulse's state at every frame of the panel as CSV. Needs the beat model.
- `--memory`, `--settle`: override the key smoothing, for tuning with `--eval`.
- `--cache <dir>`: keeps the key model's answer for every window of audio in that directory and reuses it, so
  a sweep over `--memory` or `--settle` pays for the model once. Analyses fall on a 2.5 s grid, but a
  run visits only some of it, so one run at `--interval 2.5` fills the grid first; a different
  `--window` cuts different windows. The file is named for the model's hash and holds one run at a
  time; with `--jobs` each further worker writes its own file beside it (`.w1`, `.w2`...), and every
  later run reads them all. A change to a detector's own code needs a fresh directory: check that a run at the default
  settings still reproduces the committed baseline exactly.
- `--eval ... --key-only`: skips tempo and the chroma comparison, which a key smoothing sweep has no
  use for. Its `--out` is not a baseline.
- `--eval ... --one-shot`: gives the key detector each whole track in one call and scores its answer, with no windows and
  no smoothing, the way S-KEY's paper evaluates it. It says what the model does with all the audio at
  once, so the gap between it and a normal `--eval` is what the streaming pipeline costs.
- `--tempo-preferred`, `--tempo-width`, `--tempo-onset`, `--tempo-clarity`, `--tempo-compression`: override
  the tempo detector's settings, for tuning with `--eval`.
- `--dump <dir>`: with `--file` or `--eval`, writes each DSP stage (resampled PCM, onset envelope,
  autocorrelation, raw scores) to disk.

## Folders

`Commands` has one class for each mode (`KeyCommand` for the key and tempo run, which `LiveCommand`, `FileCommand` and `EvalCommand` carry out; `BeatCommand`, `PoolCommand`) and `KeyDetectors`, which
makes and disposes the detectors a run uses. `Scoring` holds what scores a run (`KeyEvaluation`, `LabelledTrack`, `ResultMeasures`, `TransitionEval`, `BeatEvaluation`, `FolderScoring` and the two
comparisons), `Reports` what prints or writes it (the report records, their file and `EvalReportBuilder`, `ReadingFormatter`, `ReadingPrinter`, `MachineDescription`, `Dump`,
`FeatureRecordingKeyDetector`). `Program` only chooses the command; the options are `CommandLineOptions`, read by `CommandLineParser`, judged by `CommandLineValidation` and explained by `CommandLineUsage`.
`AudioTags` and `Invariant` stay at the root too. A namespace is its folder, and the build enforces it.
