# Measuring: scores, corpora and intervals

Every accuracy figure in this repository comes from replaying labelled audio through the same live path the tray runs (`LiveAnalyzer` on a
simulated clock), so a number is what the tray would have shown, warm-up and smoothing included. The CLI does it:
`traykey --eval <folder|manifest> --jobs N --cache <dir> --out run.json --compare docs/eval/<baseline>.json`. The report is the same for any
number of jobs.

## The scores

**Key.** The MIREX score: 1 for the right key, 0.5 for a fifth *above*, 0.3 for the relative, 0.2 for the parallel, 0 otherwise.
This follows `mir_eval`'s default (`KeyComparison.MirexScore`). Some papers, the S-KEY paper among them, also give 0.5 for a fifth *below*.
That rule scores about 0.02 higher on GiantSteps Key and 0.03 higher on GTZAN. Run through Deezer's own pipeline, S-KEY gives 0.721 on
GiantSteps Key with that rule and 0.699 with ours, and 0.744 against 0.711 on GTZAN. So a paper's figure compares with ours only once it
has been rescored. Reports also give the share exactly right, the score with a fifth below counted, and the share with the right key
signature (Camelot number).

**Key over time.** For songs that change key, `--local-keys <dir>` scores the settled display time against a timeline of local keys, as the
share of time on the key of that moment.

**Tempo.** Accuracy 1 is within 4 % of the label. Accuracy 2 also allows double, half, triple and a third.

**Beats.** `mir_eval`'s scores after its 5 s trim:

- **F-measure:** a beat counts within 70 ms of an annotated one.
- **CMLt:** continuity at the annotated tempo, 17.5 % tolerance.
- **AMLt:** the same, allowing double, half and off-beat.
- **Median signed error:** positive means late.

**Chords.** `mir_eval`'s major-minor score (`majmin`: a chord up to its fifth, major, minor or no chord, weighted by time), the root score, and
over- and under-segmentation. The C# scorer equals `mir_eval` to 1e-9 on keys, beats and chords.

**Certainty.** Every report carries calibration tables. For each band of the confidence on display, it gives how often the key on display
was right, counted in settled display seconds. The tray shows a key at a moment, so the hit rate per moment is what its words promise.

**Steadiness.** Key changes per minute of display time, the median time to settle, and for track changes (`--transitions`) the time until
the new key first shows and until it settles.

## Intervals

A difference between two runs is reported with a 95 % paired bootstrap interval over tracks (5,000 resamples), and the tracks that moved
a whole error class up or down. The classes run right, fifth, relative, parallel, other. `--pool a.json=A.json b.json=B.json` gives one
interval over several corpora, each corpus weighing the same.

- **The deciding pool is GiantSteps+ and GTZAN.** A detection change is read from that pool's interval.
- **FMAKv2-test and GiantSteps Key are the held-out pool.** They are used to check that a candidate chosen by looking at the deciding pool
  still holds.
- **Resample by piece, not by recording, when a corpus repeats pieces.** BPSD's 128 recordings are four performances of 32 movements, so its
  interval comes from the 32.

## The corpora

None of the audio is in the repository. `tools/datasets/` fetches each corpus outside it, pinned by hash, and writes a manifest of
`<audio> | <key> | <bpm>` lines.

| Corpus | Tracks | Music | Labels | Used for |
|---|---|---|---|---|
| **GiantSteps+** | 544 single-key tracks of GiantSteps Key's audio | EDM, 2 min previews | expert re-annotation by ear (Faraldo and Camhi), with a confidence per track | **deciding** key changes |
| **GTZAN** | 837 keyed of 1,000 | 30 s clips, nine genres keyed (classical is unkeyed) | key by Lerch; tempo; beats from the Beat This! annotations | **deciding** key, tempo and beat changes |
| FMAKv2-test | 640 | full songs, 17 genres | expert | held out; the closest to live listening |
| GiantSteps Key | 604 | EDM previews | Beatport forum corrections | held out; continuity with older numbers and published tools |
| FMAKv2-train, Beatport EDM Key | 4,849 and 1,486 | | | fitting only, never judged on |
| GiantSteps Tempo | 664 | EDM previews | tempo | tempo |
| Ballroom | 698 | eight dance styles, 30 s | tempo, beats | tempo and beat, **reported, not judged** (see below) |
| GuitarSet | 180 comping excerpts | one acoustic guitar | the lead sheet's chords | chords |
| AAM | 300 seeded pieces | synthetic, rendered from samples | exact chords | chords |
| RWC-Pop | 100 songs | pop recorded for research, sung | chords | chords, **reported beside**: madmom's network learned from these songs |
| Our own songs | 40 written for it, 34 styles, each also as heard in a room, over noise and over people talking | synthetic | every chord and change set beforehand | chords in rough sound |
| BPSD, Schubert Winterreise | 128 and 48 recordings | solo piano; voice and piano | global and local keys, chords | classical, modulation, chords |
| Isophonics | 223 songs, with the listener's own audio | 1960s-1970s pop and rock | main key, local keys | full-length pop and rock |
| A private set | 28 full songs | mixed genres | key by ear | veto and smoke test |

## What the labels get wrong

- **GiantSteps Key's labels disagree with the expert re-annotation on 18 % of the tracks both describe** (100 of 566). 388 of its 604 tracks
  were chosen *because* Beatport's own detector got them wrong. Against GiantSteps+, every system gains 0.06-0.09 and the ranking holds. Since
  then, key decisions are taken on GiantSteps+, and the original set is kept only for continuity. On the original labels, a change that
  fixes a track can be scored as breaking it.
- **Some tracks cannot be decided from pitch alone.** 83 GiantSteps+ tracks use five or fewer pitch classes; a pentatonic riff is the same
  notes in both relative keys.
- **GiantSteps Tempo's labels hold about ten points of noise.** The tempo is within 4 % on 73 % of the tracks against the original labels and
  on 83 % against Schreiber and Müller's later v2 labels (86 % and 93 % allowing octaves). Which set is right was not measured.
- **GTZAN's tempo is soft for classical and jazz.** 198 of the 1,000 clips vary by more than 4 % within their 30 s.
- **A global key is a poor reference for music that modulates.** A sonata exposition spends a quarter to a half of its time in the dominant
  or the relative major. On BPSD the key the detector settles on is, in 127 of 128 recordings, either the global key or a key the movement
  spends at least 20 % of its time in.
- **Ballroom is very probably in the training data of madmom's beat networks**, so its beat and beat-tempo numbers are an upper bound. GTZAN's
  are the ones to believe.
- **Beatport EDM Key is madmom's key-network training data.** madmom scores 0.780 on its windows where S-KEY scores 0.631, so nothing that
  includes madmom is fitted there. The fusion was fitted on FMAKv2-train instead.

## Baselines and machines

The baselines in `docs/eval/` reproduce exactly across machines with different CPUs (ONNX Runtime 1.30's arithmetic is the same). One early
"difference" turned out to be a settings mismatch: `--key-only` drops the tempo detector, and with it one analysis moment, so two
borderline tracks in thirty settled elsewhere. So a baseline carries its settings, and a comparison must match them.

Check for background load before any timing. An orphaned search process once used a whole core for hours and made a build take 44
minutes instead of one.

## The reference programs

Per-track predictions of Mixed In Key 10.3 and rekordbox 7.12 on GiantSteps Key are published in `a1ex90/MusicalKeyCNN`. Scored with our
scorer:

| On GiantSteps Key (604) | Exact | Mean MIREX | On GiantSteps+ (544) |
|---|---|---|---|
| Mixed In Key 10.3 (whole files) | 69 % | 0.742 | 0.833 |
| **TrayKey, live, its own networks** | 71 % | **0.752** | **0.845** |
| TrayKey, live, S-KEY and madmom fused | 68 % | 0.730 | 0.812 |
| TrayKey, live, S-KEY alone | 63 % | 0.694 | 0.779 |
| rekordbox 7.12 | 57 % | 0.641 | 0.722 |

On both sets of labels the own networks and Mixed In Key cannot be told apart: +0.012 (-0.011, +0.035) on GiantSteps+, +0.012 (-0.010, +0.034) on
GiantSteps Key. Mixed In Key reads whole files; the tray reads 15 s windows of a stream.
