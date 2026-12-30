# TrayKey.KeyDetection

Implementations of `IKeyDetector`.

- **`TrayKeyOnnxKeyDetector`** - what the app listens with: one ONNX Runtime session over `models/traykey-key.onnx`, which holds our own two
  networks, their front ends and their fusion. The same input as S-KEY's; output `probs[1, 24]`, already in the app's key order.
- **`MadmomOnnxKeyDetector`** - madmom's key network (`models/madmom-key.onnx`): what the app listens with when its own file is missing.
- **`SKeyOnnxKeyDetector`** - one ONNX Runtime session over `models/skey.onnx`, for comparing (alone, or with madmom's in `FusedKeyDetector`): the
  app never runs it and no release carries it.
  Input `float32[1, N]`, raw mono PCM at exactly 22,050 Hz; output `scores[1, 24]`.
  The VQT/CQT preprocessing, peak normalisation and frequency cropping are **inside the
  graph** - do not implement a constant-Q transform, and do not pre-normalise.
  Needs >= 3 s of audio; rejects silence. `ModelLocator` finds the model directory.
- **`ChromaTemplateKeyDetector`** - our own chroma extraction plus Temperley key-profile
  matching. No download required. It is the fallback when the model is missing (the tray
  marks the key as basic) and the sanity oracle `--eval` runs beside S-KEY to catch
  preprocessing bugs. Accuracy is in `docs/research/key.md`: solid on many genres, weak on EDM.
- **`KeyDetectorFactory`** - which detector runs by default: TrayKey's own networks when their file is here; else madmom's
  network; and without either, none or the chroma detector, as the caller asks.
  The tray and the console harness both call it.

Never hardcode S-KEY's 24-class ordering - `SKeyLabelMap` reads `skey-keys.json`. It is not the
ordering you would guess (majors start at A, minors start at B).
