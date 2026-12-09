# TrayKey.ChordDetection

The chord model, `IChordDetector` over ONNX Runtime.

- **`MadmomOnnxChordDetector`** - two ONNX sessions, one thread each way, made from the files `ModelLocator.TryReadChordModel` reads beside the key's
  (`madmom-chords-frontend.onnx`, `madmom-chords.onnx`; the CRF's `madmom-chords-crf.json` is `ChordCrf`'s, for `ChordOffline.Decode`). The front end takes audio at exactly 22,050 Hz,
  `[1, samples]`, and gives frames of 113 bands (4,096 samples every 2,205, not centred); the network takes windows of 23 frames and gives a score for each of 25 chords
  (madmom's order: the majors from A, the minors from A, then no chord). `ChordOffline` (Core) builds each window for a whole file.

It is a module of its own, as tempo is: it references Core and ONNX Runtime, and `TrayKey.KeyDetection` only for the one place a session is opened. The model is optional:
without its files the app shows no chords for a song.
