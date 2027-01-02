The chord network of TrayKey's song window, trained for it: not a version of the app. `models/fetch-models.ps1` downloads these files and checks them by hash.

| File | Bytes | SHA-256 |
|---|---|---|
| `traykey-chords.onnx` | 5,642,558 | `9e6fae0faae14bc1cef5bd67c829f41840f41843f009844a1fd51644445d4358` |
| `traykey-chords-crf.json` | 4,292 | `e20ef070507f9fed88f78b62501c9d5838e71019dad8e622b9e518b4dc8fb16f` |
| `traykey-chords-LICENSE` | 1,798 | `b03803d3fb86ba3f4d8e94e284e2161f029c62de60a29d3080a8c6d9069ecb40` |

One graph, audio in (`[1, samples]`, 22,050 Hz mono, the first frame's middle 8,192 samples in) and, for each tenth of a second, the log-probabilities of 25 chords (major
and minor on A to G♯, and none) and of 24 keys out. `traykey-chords-crf.json` names the chords and holds the one number the decoder needs: what a change of chord costs.

The network is TrayKey's own, trained from random weights. Nothing of madmom's or S-KEY's weights is in it, and it never learned from their answers.

Trained on the chords, keys and notes of AAM, RUBATO, MusicNet, Slakh2100, Guitar-TECHS, FMAKv2 and Beatport EDM Key, and of tracks composed by program for it. No audio is in it. How: `tools/models/train-chords`. Licence: `traykey-chords-LICENSE`.
