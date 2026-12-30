The key networks TrayKey listens with, trained for it: not a version of the app. `models/fetch-models.ps1` downloads these files and checks them by hash.

| File | Bytes | SHA-256 |
|---|---|---|
| `traykey-key.onnx` | 3,830,791 | `05af047c9a2f2304a83dc960f9812f04a84551b4cf5e483a6bbb3f992a83c510` |
| `traykey-key-LICENSE` | 1605 | `709d811a2761f8309b25600515df00572a6ee82f5d0794dfc75102ce415dd3c2` |

One graph, audio in (`[1, samples]`, 22,050 Hz mono) and 24 probabilities out, holding two networks and their front ends:

- PitchNet, which hears pitch finely (36 bins an octave, five frames a second);
- FineNet, which hears time finely (semitones, 43 frames a second; the spectrogram is nnAudio's, MIT).

Both are TrayKey's own, trained from random weights. Nothing of S-KEY's or madmom's weights is in them.

Trained on the key labels of FMAKv2's training songs and Beatport EDM Key, and on FMA large's clips, which networks trained on those labels
labelled. No audio and no other project's model output is in them. How: `tools/models/train-key`. Licence: `traykey-key-LICENSE`.
