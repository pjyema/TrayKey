# tools/datasets

Scripts that download public research datasets for `--eval`.

Each script downloads to a `-Destination` folder **you choose, outside this repository** and
writes a `manifest.txt` there in the format `--eval` already reads (`<path> | <key> | <bpm>`,
either field may be `-` for "no ground truth"). None of it touches the network unless you run it,
and nothing it downloads is ever committed - see `docs/LICENSES.md` section 6.

| Script | Dataset | Size | Ground truth | Compares against |
|---|---|---|---|---|
| `fetch-giantsteps-key.ps1` | GiantSteps Key, 604 EDM previews | ~850 MB | key | S-KEY paper: 71.7-72.1 mean MIREX |
| `fetch-giantsteps-tempo.ps1` | GiantSteps Tempo, 664 EDM previews | ~1 GB | BPM only | tempo accuracy (EDM) |
| `fetch-ballroom.ps1` | Ballroom, 698 excerpts, 8 dance genres | ~1.5 GB | BPM only | tempo accuracy (non-EDM) |
| `fetch-gtzan.ps1` | GTZAN, 1,000 thirty-second excerpts, 10 genres | ~1.3 GB | key (837 tracks) and BPM (all 1,000) | S-KEY paper: 70.9-74.4 mean MIREX on the 837 keyed tracks |
| `fetch-giantsteps-plus.ps1` | GiantSteps+, an expert re-annotation of GiantSteps Key (no audio of its own) | 0.4 MB | key: 544 single-key tracks, 389 of them at confidence 2 | the EDM truth for key decisions (`docs/research/measuring.md`) |
| `fetch-beatport-edm-key.ps1` | Beatport EDM Key (GiantSteps-MTG), 1,486 two-minute previews | 2.1 GB | key with a confidence: 1,344 at 1 or 2 | the EDM **training** corpus for the key fusion: nothing is judged on it |
| `fetch-fmakv2.ps1` | FMAKv2, full songs from the Free Music Archive, 17 genres | 5 GB (the test split) | key: 640 songs in the test split | full songs, the live condition; the S-KEY paper's third corpus |
| `fetch-beat-annotations.ps1` | The Beat This! beat annotations (v1.1), over GTZAN's and Ballroom's audio already here | 7 MB | beats and downbeats: 999 GTZAN tracks, 685 Ballroom | the beat scorer (v1.3, Part C): CMLt, AMLt, F-measure |
| `fetch-guitarset.ps1` | GuitarSet, 360 acoustic guitar excerpts (30 s), the 180 comping ones used | 0.7 GB | chords, twice: the lead sheet (the reference) and as played | the chord scorer: majmin, root, segmentation |
| `fetch-aam.ps1` | AAM, 3,000 algorithmic pieces made from real instrument samples (the first 1,000 by default), a seeded sample of 300 | 14.7 GB (one part) | chords exact by construction: major, minor and none, one for each quarter note | the chord model's ceiling over many keys |

Four more, for music the corpora above lack. BPSD, Winterreise and Isophonics have been scored (`docs/research/key.md`); Harmonix has not:

| Script | Dataset | Size | Ground truth |
|---|---|---|---|
| `fetch-bpsd.ps1` | Beethoven Piano Sonata Dataset: 32 first movements, four public-domain performances (128 recordings), CC BY 3.0 | 2.1 GB | global key (32 distinct keys: resample by piece) |
| `fetch-winterreise.ps1` | Schubert Winterreise: 24 songs, two performances (48 recordings), voice and piano, CC BY 3.0 | 517 MB | global key |
| `fetch-isophonics-keys.ps1` | Isophonics key files: 224 Beatles, Queen, Carole King and Zweieck songs; **the audio is yours** (`-AudioRoot`) | 3.4 MB | main key per song, and `localkey` (the key of each moment) |
| `fetch-harmonixset.ps1` | Harmonix Set metadata: 912 songs; **the audio is yours** (`-AudioRoot`; the set links YouTube) | 0.2 MB | BPM only |

`fetch-demand.ps1` downloads the DEMAND recordings of real rooms (Thiemann, Ito and Vincent, 2013; seven environments, about 650 MB, each archive checked
against the MD5 Zenodo lists), which `make-mic-proxy.ps1 -Rooms` turns into the sets that measure the microphone's room floor. Development data only: never committed or shipped.

`make-mic-proxy.ps1` is not a download: it degrades a corpus you already have into the sets `--eval ... --as-microphone` measures the microphone's level stage on
(`speaker`, `phone`, `quiet`, `far` and `room`; needs ffmpeg, about 0.9 GB for each set of 334 tracks, and `-Out` belongs outside the repository):

```powershell
pwsh tools/datasets/make-mic-proxy.ps1 -Manifest %USERPROFILE%\datasets\gtzan\manifest.txt -Out %USERPROFILE%\datasets\gtzan-mic -Every 3
dotnet run -c Release --project src/TrayKey.Cli -- --eval %USERPROFILE%\datasets\gtzan-mic\manifest-quiet.txt --as-microphone --jobs 8
```

```powershell
pwsh tools/datasets/fetch-giantsteps-key.ps1 -Destination %USERPROFILE%\datasets\giantsteps-key
dotnet run --project src/TrayKey.Cli -- --eval %USERPROFILE%\datasets\giantsteps-key\manifest.txt --out docs/eval/giantsteps-key.json
```

`-Limit N` (GiantSteps scripts only) fetches just the first `N` tracks - useful to check
everything works before committing to the full download. `-Force` re-downloads/re-extracts.
`fetch-gtzan.ps1` takes `-PerGenre N` instead, which keeps only the first `N` excerpts of each genre
in the manifest (the whole archive is downloaded either way). Interrupted downloads resume: run the
script again.

`fetch-giantsteps-plus.ps1` takes the GiantSteps Key folder as its `-Destination` and writes
`manifest-gsplus.txt` and `manifest-gsplus-sure.txt` there, beside that corpus's own manifest and over
the same audio.

The two large corpora go to `<datasets>\`:

```powershell
pwsh tools/datasets/fetch-beatport-edm-key.ps1 -Destination <datasets>\beatport-edm-key   # manifest(-train, -sure).txt
pwsh tools/datasets/fetch-fmakv2.ps1 -Destination <datasets>\fmakv2                       # manifest-test.txt: 640 songs
pwsh tools/datasets/fetch-fmakv2.ps1 -Destination <datasets>\fmakv2 -Parts 000-019,020-039 # training parts, when needed
```

`fetch-beat-annotations.ps1` (CPJKU/beat_this_annotations v1.1, MIT, pinned by the archive's SHA-256) takes an annotations folder and the two roots:

```powershell
pwsh tools/datasets/fetch-beat-annotations.ps1 -Destination %USERPROFILE%\datasets\_annotations\beats -GtzanRoot %USERPROFILE%\datasets\gtzan -BallroomRoot %USERPROFILE%\datasets\ballroom   # manifest-beats.txt in each
dotnet run --project src/TrayKey.Cli -- --eval %USERPROFILE%\datasets\gtzan\manifest-beats.txt --beats --score <folder of beat files>
```

Each `manifest-beats.txt` line is `audio | beat file`, the paths relative to the manifest; 999 of GTZAN's 1,000 tracks (the corrupted `jazz.00054` has none) and 685 of Ballroom's 698 have beats; the committed report `docs/eval/beats-gtzan.json` scores 998 GTZAN tracks. There is no corpus of electronic dance music with beats: the maintainer's own music is the veto.

The two chord corpora (`traykey --eval <manifest> --chords`) go to `%USERPROFILE%\datasets` (AAM, 14.7 GB a part, wherever there is room for it). Each script writes one `.lab` file for each audio file beside its manifest:

```powershell
pwsh tools/datasets/fetch-guitarset.ps1 -Destination $env:USERPROFILE\datasets\guitarset   # manifest-comp.txt (the lead sheet), manifest-comp-played.txt; lab\, lab-played\
pwsh tools/datasets/fetch-aam.ps1 -Destination $env:USERPROFILE\datasets\aam                # manifest-sample.txt: 300 pieces; lab\
dotnet run -c Release --project src/TrayKey.Cli -- --eval $env:USERPROFILE\datasets\guitarset\manifest-comp.txt --chords --jobs 4
```

`fetch-aam.ps1 -Parts 0001-1000,1001-2000` fetches more (each part is 14.7 GB, and the sample is then drawn from all of them, so the 300 change). Only the sampled mixes are unpacked.

## Why these

- **GiantSteps Key** is the direct comparison point for this project's own key accuracy: it is
  the exact set the S-KEY paper reports 71.7-72.1 MIREX on.
- **GiantSteps Tempo** (EDM) and **Ballroom** (eight non-EDM dance genres) together give tempo
  real accuracy numbers. Hand-labelling BPMs was declined, so these are what a tempo change (the 120 BPM preference,
  the onset and pulse-clarity gates) is judged on.
- **GiantSteps+** (Faraldo and Camhi, Zenodo 4153506, CC BY-SA 4.0) is an expert re-annotation of 600
  of the GiantSteps Key tracks, with the mode and a confidence. It disagrees with 18 % of the original labels, mostly where the original's
  key is a fifth or the relative of what is played (`docs/research/measuring.md`, "What the labels get
  wrong"), so it is the EDM number a change is judged on. Its manifest keeps the tracks with
  one key segment whose key is major or minor, labelled by tonic and major-or-minor ("F minor aeolian"
  is F minor), and keeps the first where the annotators wrote alternatives ("F major | F minor", 94 of
  the 544): the rule every key number was made with (`tools/research/pilots/common.py`).
- **Beatport EDM Key** (Faraldo, Zenodo 1101082, annotations CC BY-SA 4.0) shares no track with GiantSteps Key or
  GiantSteps+, and each key has a confidence, so it is what the key fusion is fitted on. Its manifests keep
  the tracks whose main key is major or minor and never changes, by the GiantSteps+ rule: 1,360 in all,
  `manifest-train.txt` the 1,344 at confidence 1 or 2, `manifest-sure.txt` the 1,151 at 2. The labels come from
  the dataset's spreadsheet, which the script reads as the zip of XML an `.xlsx` is, so no module is needed.
- **FMAKv2** (Kong, Zenodo 12759100, over FMAK: Wong and Hernandez, Zenodo 10719860; labels CC BY 4.0) is the only
  corpus of **full songs**, which is what the tray hears: intros, breakdowns and bridges, not two-minute previews.
  Its audio comes as ten zips of FMA's folders. `040-049` and `110-124`, the smallest pair, were fixed as the test
  split before any result was seen (640 songs, 5 GB); the other eight (4,849 songs, 34 GB) are training data,
  fetched only when a fit needs them. The two test zips are pinned by SHA-256, the others by Zenodo's MD5.
- **GTZAN** is the one large key corpus that is not electronic music: ten genres, of which the S-KEY
  paper scores nine (no classical, where Lerch marks every excerpt as modulating or unknown), so
  our number compares directly with its 70.9-74.4. Its excerpts are 30 s long, and the same files
  carry hand-annotated tempos, so it is also a tempo corpus. It is also where the per-genre
  breakdown and the calibration table matter most, since genres differ a lot in how ambiguous
  their keys are.
- **The Beat This! annotations** (CPJKU/beat_this_annotations v1.1, MIT) give GTZAN's and Ballroom's audio, already fetched for key and tempo, their beats and downbeats
  too: GTZAN for the range of genres and Ballroom for the clear, steady beats of dance music. Nothing in either is electronic dance music, and no
  corpus of EDM with beats was found, so the maintainer's own music is the veto for the beat.

- **GuitarSet** (Xi, Bittner, Pauwels, Ye and Bello, ISMIR 2018, Zenodo 3371780 v1.1.0, CC BY 4.0) is the one corpus of **real playing** with chords that is
  free to download with its audio. Six players, one acoustic guitar, a close microphone; the comping excerpts are strummed or picked
  chords and nothing else. Each excerpt carries two chord annotations: the lead sheet's (what the player was asked to play: the reference)
  and the chords as played (semi-automatic, checked by hand: sevenths, power chords, inversions). They agree on the root everywhere and on
  major or minor 0.68 of the time (`mir_eval`'s majmin, the played chords scored against the lead sheet): a transcription of what was played is
  itself only about that close to the chart, which is why the lead sheet is the reference and the played chords a second view. There is no
  electronic music in it.
- **AAM** (Ostermann, Vatolkin and Ebeling, EURASIP JASMP 2023, Zenodo 5794629 v1.1.0, CC BY 4.0) is 3,000 pieces composed by an algorithm and rendered from
  real instrument samples, so its chords are exact: major, minor and no chord, one for each quarter note, in the `<id>_beatinfo.arff` of
  each piece. It stands in for the many keys, instruments and 2-3 minute lengths the guitar lacks. It is synthetic: it says how well a model and a
  decoder follow exact triads over a full mix, never that the chord is right on a recording. The sample is 300 of the first 1,000 pieces, chosen by hashing each
  piece's number with a fixed salt and keeping the first 300, so no random generator or version decides it. Each mix runs about 2.7 s past its last chord (its
  rendered decay): the reference ends there, so the tail is not scored.

## Notes for whoever runs these next

- Both GiantSteps scripts fetch audio from the CP-JKU mirror the datasets' own `audio_dl.sh`
  scripts try first (`cp.jku.at/datasets/giantsteps/backup/`) - the original 2015 Beatport preview
  links have since rotted - and verify each file's MD5 against the annotation the same repository
  ships.
- Ballroom's two archives (`mtg.upf.edu`) 403 a request with no User-Agent; both scripts already
  set one. The audio archive's internal naming does not match the tempo ground truth's naming
  (two different sub-collections merged into one corpus), so tracks are matched by basename after
  extraction, not by a predictable path.
- All three scripts have been run end to end, and the full-corpus results are committed as
  baselines: `docs/eval/giantsteps-key.json`, `giantsteps-tempo.json` and `ballroom.json`
  (`docs/research/measuring.md`). Compare a new run against one with
  `--compare docs/eval/<name>.json`.
- GTZAN's three sources are each pinned: the audio (Hugging Face `marsyas/gtzan`, whose original host no
  longer answers) and the tempo archive (IRCAM's GTZAN-Rhythm v2) by SHA-256, Lerch's key annotations
  (`audiocontentanalysis/dataset-gtzan-key`, MIT) by commit. Key labels run 0-11 for the majors and
  12-23 for the minors, both starting at A, and -1 for "modulation or unknown" (163 excerpts, which
  the manifest leaves as `-`, so they still count for tempo). Tempo is the "tempo mean" of the
  annotated beats; 198 of the 1,000 excerpts vary by more than 4 % (one standard deviation) within their
  30 s, so a single BPM label is soft for them.
- **GTZAN's known faults** (Sturm 2013, arXiv:1306.1461): 50 exact repeats, 21 more from the same
  recording and 13 versions of the same song, so some excerpts count twice; some excerpts are
  distorted; and some genre labels are wrong. Genre labels do not enter key or tempo scoring, but the
  repeats do weight some songs double. One file, `jazz.00054.wav`, is not a valid WAV (it has no header
  and is 10 % short); `--eval` reports it as unreadable and carries on.
- A full `--eval` over a corpus takes hours, so use `-Limit N` while iterating.
