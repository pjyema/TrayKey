The key networks TrayKey listens with, trained for it: not a version of the app. `models/fetch-models.ps1` downloads these files and checks them by hash.

| File | Bytes | SHA-256 |
|---|---|---|
| `traykey-key.onnx` | 2,969,160 | `00ce3de1184c0bf350694ca3a174dc0dfcf25fc86506091b9bfb427d4756e908` |
| `traykey-key-LICENSE` | 4011 | `d66a802d915747196d12cdaaa5e6a27222f4533e5511ad934bf938ac9f76557d` |

One graph, audio in (`[1, samples]`, 22,050 Hz mono) and 24 probabilities out, holding two networks and their front ends:

- TrayKey's own, trained from nothing;
- S-KEY's ChromaNet, by Deezer (MIT; <https://github.com/deezer/skey> at `918b83d273568d5041569bb8068843d19a335726`), trained further.

Trained on the key labels of FMAKv2's training songs and Beatport EDM Key, and on FMA large's clips, which the networks labelled themselves. No audio and no
other model's output is in them. How: `tools/models/train-key`. Licence: `traykey-key-LICENSE`.
