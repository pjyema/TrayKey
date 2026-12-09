# TrayKey.Evaluation

What it takes to judge the program rather than run it, kept out of `TrayKey.Core` so that Core holds only what the app needs:
replaying a file through the live analysis on a simulated clock (`AudioReplay`, which can first pass the audio through the microphone's level stage; `ReplayStatistics`), reading labelled tracks and
manifests (`TrackLabel`, `ReferenceManifest`, `ExternalPredictions`), scoring keys, tempos, transitions and beats (`BeatScoring`,
`TransitionScoring`, `BeatStability`, `CalibrationTable`), scoring a song's chords (`ChordScoring`, `HarteLabel`, `LabFile`, and `ChordConfusion` and
`ChordSteadiness` for where the errors are and how steady the chords are), and comparing two runs (`PairedBootstrap`, `SignTest`).

Every manifest the tools read has one grammar, `ReferenceManifest.Lines`: fields split at `|`, a tab or `;`, `#` lines and blank lines skipped, a
path taken from the manifest's own folder.

Only the console harness (`TrayKey.Cli`, the `--eval` and `--beats` modes) and the tests use it. It references Core and nothing
else; `ArchitectureTests` keep it that way and keep the program's projects from referencing it.

## Gotchas

- `ChordScoring` equals `mir_eval.chord` to 1e-9 (`tests/TrayKey.Tests/Fixtures/chord-scoring.json` holds mir_eval's own answers); its quirks are mir_eval's, so do not "improve" it. A reference's
  suspended, diminished, augmented and power chords are left out of the major-minor score, not counted wrong.
- `BeatScoring` copies `mir_eval.beat` (`tests/TrayKey.Tests/Fixtures/beat-scoring.json`, 160 cases, to 1e-9): beats before 5 s are not scored, the F-measure matches within
  70 ms, and the continuity scores keep mir_eval's quirks (arrays sized by the longer list, so a short estimate is divided by the reference's length; a one-beat half-time
  reference; the first of equal nearest beats). The median signed error (estimate minus reference, positive is late) and the most beats in any second of the untrimmed
  estimate are our own and tested by hand.
- `BeatStability` counts how often a beat was right by the stability it was told with; the light's fade is the top of the highest bin of at least 30 beats in which under
  half were.
