# TrayKey.ChordDetection

The chord models, `IChordDetector` over ONNX Runtime.

- **`TrayKeyOnnxChordDetector`** - what the app reads chords with: one ONNX session, one thread, made from the files `ModelLocator.TryReadChordModel` reads beside the key's
  (`traykey-chords.onnx`; the CRF's `traykey-chords-crf.json` is `ChordCrf`'s, for `ChordOffline.Decode`). Audio at exactly 22,050 Hz in, `[1, samples]`, 30 s at a time or a shorter file whole; for each
  tenth of a second, the log-probability of 25 chords (the majors from A, the minors from A, then no chord) and of 24 keys out (`KeySections` reads those).

- **`MadmomOnnxChordDetector`** - madmom's network, for comparing only (`--chord-model madmom`; no release carries it): two ONNX sessions, one thread each way, made from the files `ModelLocator.TryReadMadmomChordModel` reads
  (`madmom-chords-frontend.onnx`, `madmom-chords.onnx`; the CRF's `madmom-chords-crf.json` is `ChordCrf`'s, for `ChordOffline.Decode`). The front end takes audio at exactly 22,050 Hz,
  `[1, samples]`, and gives frames of 113 bands (4,096 samples every 2,205); the network takes 23 frames and gives a score for each of 25 chords
  in the same order. `ChordOffline` (Core) cuts a whole file into windows for either.

It is a module of its own, as tempo is: it references Core and ONNX Runtime, and `TrayKey.KeyDetection` only for the one place a session is opened. The model is optional:
without its files the app shows no chords for a song, and finds its changes of key from the key's readings alone.
