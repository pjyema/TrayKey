# CLAUDE.md — TrayKey.KeyDetection

Module notes for `TrayKey.KeyDetection`. The [root CLAUDE.md](../../CLAUDE.md) has the architecture rules, commands and conventions.

## Gotchas

- **S-KEY's ONNX graph already contains the VQT/CQT preprocessing,** peak normalisation and frequency cropping. Feed it **raw float32 mono PCM at exactly 22,050 Hz**, shape `[1, N]`.
  Do not implement a constant-Q transform and do not pre-normalise. It needs at least 3 seconds and rejects silence.
- **`traykey-key.onnx` takes the same input,** normalises inside, and answers in the app's own key order, so it has no label file. Its fusion weights are inside the graph:
  changing them means a new export (`tools/models/train-key/README.md`) and a new pin, not a constant in C#. `MadmomOnnxKeyDetector` is what runs without it.
- **S-KEY's softmax is not calibrated confidence;** its model card says so. Displayed confidence is `KeyTracker`'s share of time-weighted evidence (in `TrayKey.Core`), never a raw score.
- **The 24 output classes are not ordered the way you would guess.** In the real `skey-keys.json` indices 0-11 are majors starting at **A** (A, Bb, B, C, C#, D, D#, E, F, F#, G, G#) and
  12-23 are minors starting at **B** (B, C, C#, D, D#, E, F, F#, G, G#, A, Bb): a two-semitone offset, not relative-minor pairing. Always read the label file
  (`SKeyLabelMap`); never hardcode the mapping or assume `index + 12` is the relative minor.
- **The model emits one global key per window.** It is rolling-buffer batch analysis, not streaming inference: no model state persists between calls.
- **Real music makes S-KEY wander between related keys** (relative, IV, V, ii) from one window to the next, and the right key is nearly always in the top three. That is what
  `KeyTracker`'s accumulation and hysteresis exist to smooth out, not a sign the detector is broken.
- **Detectors are not thread-safe, and that is load-bearing.** The ONNX detectors reuse one input buffer between calls, in the `OnnxKeyScorer` they
  share (a new 1.3 MB array per analysis cost a gen-2 collection every four), and `ChromaProfiler` owns its FFT buffers. To run an evaluation in parallel, give each worker its own
  detector, never a shared one.
- **An ONNX session is opened through `OnnxRuntimeSetup` and nowhere else.** It switches the runtime's own telemetry off before the first session and gives every session
  one thread each way; a test fails on any other `new InferenceSession(`. Moving to ONNX Runtime 1.31 or later needs `ORT_DISABLE_TELEMETRY=1` set before the library
  loads and a `--self-test` that still finds no socket (Dependabot is told to leave it at 1.30).
- **ONNX Runtime's native library may not load** (it needs the Visual C++ runtime, which a release carries beside the app and a clean Windows lacks).
  It then fails inside a type initializer, for good, so `ModelLocator` asks `OnnxRuntimeSetup.TryLoadRuntime` before making any ONNX detector or chord
  model, and the app falls back to the basic detector with the reason instead of crashing. Touch no ONNX Runtime type before that question.
- **Model files are checked before they are used.** `ModelLocator` finds the `models/` directory (an environment override, beside the executable, or the `models/` of the
  source checkout the build came from, the nearest parent that holds `TrayKey.slnx`; no other parent is searched), and `KnownModels` hashes each file against the
  pin in `models/fetch-models.ps1` (a test reads the script, so the two cannot drift). A swapped file is an "unexpected file" and the app goes on as if it were missing,
  which is an expected state reported as a reason, not an exception. A new model file means a pin in both places. **A file is read once:** `KnownModels.TryRead` returns the bytes it hashed,
  and the detectors (`new SKeyOnnxKeyDetector(byte[], byte[])`), their label maps and the beat model (`ModelLocator.TryReadBeatModel`, then `BeatModel.TryParse`) and the chord model (`ModelLocator.TryReadChordModel`, which hands `TrayKey.ChordDetection` its bytes) are made from those bytes, never
  from the path again: a file swapped between a check and a second opening would otherwise be parsed unchecked. `TryFindBeatModel` and `Check` only say a file is there and pinned.
