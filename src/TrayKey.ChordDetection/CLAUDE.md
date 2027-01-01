# CLAUDE.md — TrayKey.ChordDetection

Module notes for `TrayKey.ChordDetection`. The [root CLAUDE.md](../../CLAUDE.md) has the architecture rules, commands and conventions.

## Gotchas

- **A window of audio in, scores out.** `ChordOffline.Scores` (Core) cuts a file into windows of `WindowFrames` frames that overlap, puts silence before the first and after the last, and takes
  each frame from a window where it is at least `EdgeFrames` from the ends, unless the file ends there. A detector only ever sees whole windows. Frame `i` of a window spans samples `i * 2,205` to
  `i * 2,205 + FrameSamples`, and stands for the middle one.
- **madmom's model is two graphs, and the frames it lacks are filled between them.** Its front end turns audio into spectrogram frames and its network reads 23 of them for each; beyond a window
  the detector puts frames of zeros, which is also what its front end makes of silence, so a file reads as madmom reads it.
- **A detector is not thread-safe** (it reuses its input buffers between calls and owns two sessions): one analysis, one detector.
- **The scores are CRF potentials, not probabilities.** `x W + c` from madmom's CRF, in the network's own scale: only `ChordOffline.Decode` turns them into a chord path, and only `ChordOffline.Posteriors` into probabilities.
- **Sessions are opened through `KeyDetection`'s `OnnxRuntimeSetup`,** the one place the runtime's own telemetry is switched off first (this project sees it through
  `InternalsVisibleTo`); a test fails on any other `new InferenceSession(`. The detector is made from the bytes `ModelLocator.TryReadChordModel` read and hashed, never from a path.
- **The export is checked, not trusted.** `tools/models/export-madmom-chords.py` refuses to write unless the graphs match madmom's (the network within 1e-3, the front end within 5e-3)
  and two runs give the same bytes. Run it again when either side changes.
