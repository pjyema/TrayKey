# docs/eval

What the program scored on public datasets, one JSON file for each run: per-track file names, the labels the dataset supplies (key and BPM),
what the program settled on, and the scores. **No audio and no dataset file is committed**; the audio stays where
`tools/datasets/` fetched it, outside the repository. `--compare` and `--pool` of `traykey` read these files (`dotnet run --project src/TrayKey.Cli -- --help`).

The labels are factual numbers about tracks and appear here only beside our results. Each dataset's terms, and the credit it asks for:

| File | Scores | Labels in it, and their terms |
|---|---|---|
| `gtzan.json`, `chroma-gtzan.json`, `gapped-gtzan.json` | GTZAN (Tzanetakis and Cook, "Musical genre classification of audio signals", 2002), 999 tracks | Key: Alexander Lerch's labels (`audiocontentanalysis/dataset-gtzan-key`), MIT. BPM: GTZAN-Rhythm v2 (Marchand and Peeters, "Swing Ratio Estimation", DAFx-15, 2015), **no licence stated**: numbers only, credit asked |
| `ballroom.json` | Ballroom (Gouyon et al., ISMIR 2004 tempo contest), 698 excerpts, tempo only | BPM: the contest's ground truth, **no licence stated**: numbers only |
| `giantsteps-key.json`, `chroma-giantsteps-key.json`, `gapped-giantsteps-key.json` | GiantSteps Key (Knees et al., ISMIR 2015), 604 previews | Key: the dataset's annotations (`GiantSteps/giantsteps-key-dataset`), **no licence stated**: numbers only, credit asked |
| `giantsteps-plus.json` | GiantSteps+ (Faraldo and Camhi, Zenodo 4153506), 544 of those previews with one major or minor key | Key: the expert re-annotation, **CC BY-SA 4.0**. The labels in this file stay under that licence, credited to Faraldo and Camhi; the scores are ours |
| `giantsteps-tempo.json` | GiantSteps Tempo (Knees et al., ISMIR 2015), 663 previews, tempo only | BPM: the dataset's annotations (`GiantSteps/giantsteps-tempo-dataset`), **no licence stated**: numbers only, credit asked |
| `fmakv2-test.json` | FMAKv2 (Kong, Zenodo 12759100; from FMAK, Wong and Hernandez, Zenodo 10719860), the 640 songs of its test split | Key: expert labels, **CC BY 4.0**, credited to the authors. The audio is each artist's Creative Commons licence and stays local |
| `beats-gtzan.json`, `beats-ballroom.json` | The beat light's pulse on GTZAN and Ballroom | Scores only. The beat annotations are the Beat This! repository's (`CPJKU/beat_this_annotations`, MIT; Foscarin, Schlüter and Widmer, ISMIR 2024, from Sebastian Böck's collection) and are not committed; `ReferenceBpm` is the median interval of an annotation |
| `chords-guitarset.json` | The chords the song analysis finds (`--eval --chords`) in GuitarSet's 180 comping excerpts (Xi, Bittner, Pauwels, Ye and Bello, ISMIR 2018; Zenodo 3371780, v1.1.0), scored against the lead sheet, with how often a chord of each certainty was right (`Certainty`, in bins of a tenth) | Scores and file names only. The chord annotations are **CC BY 4.0**, credited to the authors; none are in this file |
| `ref-giantsteps-key-mixed-in-key-10.3.json`, `ref-giantsteps-key-rekordbox-7.12.json` | Another program's key for each GiantSteps Key preview, scored against the same labels | What Mixed In Key 10.3 and rekordbox 7.12 showed for those previews, set beside the GiantSteps labels: for comparison only |
| `bpsd.json` | The Beethoven Piano Sonata Dataset (Zeitler, Weiß, Konz and Müller, ISMIR 2024; Zenodo 12783403 v2), 128 recordings of 32 first movements, key only (`--key-only`) | Key: the dataset's global key per piece, **CC BY 3.0**, credited to the authors; the labels in this file stay under that licence, the scores are ours |
| `winterreise.json` | The Schubert Winterreise Dataset (Weiß et al., ACM JOCCH 2021; Zenodo 10839767 v2.1), 48 recordings of 24 songs, key only | Key: the dataset's global key per recording, **CC BY 3.0**, credited to the authors; the scores are ours |

In the files made since 2026-09-28, the key detector (`KeyDetector`), the flags that changed what it measured (`Settings`) and the machine it ran on (`Machine`) are in the file; `--compare` warns when two files differ in
them. `chroma-*` is the model-less fallback detector; `gapped-*` plays every track with silence inserted (`--gaps 3:6 --session`).

Terms in full, and the other datasets used while building (not committed here): [`../LICENSES.md`](../LICENSES.md), section 6.
