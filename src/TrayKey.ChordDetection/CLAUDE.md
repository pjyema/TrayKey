# CLAUDE.md — TrayKey.ChordDetection

Module notes for `TrayKey.ChordDetection`. The [root CLAUDE.md](../../CLAUDE.md) has the architecture rules, commands and conventions.

## Gotchas

- **Two graphs, not one, and the caller fills the window.** The front end turns audio into spectrogram frames and the network turns 23 of them into scores; what a window lacks
  at the ends of a file is filled *between* the two, by `ChordOffline.Scores`, because a fill of frames cannot be made by a graph that takes audio. Do not fold them into one.
- **Frames are not centred.** Frame `i` of `Frames(audio)` spans samples `i * 2,205` to `i * 2,205 + 4,096`: the caller puts the audio where it wants a frame centred (a frame
  centred on sample `c` needs `c - 2,048` to `c + 2,048`, zeros outside the audio), as `ChordOffline.Scores` does. madmom's own frames are centred and padded.
- **A detector is not thread-safe** (it reuses its input buffers between calls and owns two sessions): one analysis, one detector.
- **The scores are CRF potentials, not probabilities.** `x W + c` from madmom's CRF, in the network's own scale: only `ChordOffline.Decode` turns them into a chord path, and only `ChordOffline.Posteriors` into probabilities.
- **Sessions are opened through `KeyDetection`'s `OnnxRuntimeSetup`,** the one place the runtime's own telemetry is switched off first (this project sees it through
  `InternalsVisibleTo`); a test fails on any other `new InferenceSession(`. The detector is made from the bytes `ModelLocator.TryReadChordModel` read and hashed, never from a path.
- **The export is checked, not trusted.** `tools/models/export-madmom-chords.py` refuses to write unless the graphs match madmom's (the network within 1e-3, the front end within 5e-3)
  and two runs give the same bytes. Run it again when either side changes.
