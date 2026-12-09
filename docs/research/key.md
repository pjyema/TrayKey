# Key detection: what was tried, and what ships

The key on the panel comes from S-KEY and madmom's key network fused into one detector (`FusedKeyDetector.Default`). It reads a 15 s
window every 2.5 to 5 s, and `KeyTracker` smooths the readings. Without madmom's file the app runs S-KEY alone. Without S-KEY it runs a
chroma-template fallback, shown as "basic". The scores below use our MIREX scorer (a fifth above only; see [Measuring](measuring.md)).

## Where it stands

| Live, mean MIREX (exact) | GiantSteps+ (544) | GTZAN (837) | FMAKv2-test (640) | GiantSteps Key (604) |
|---|---|---|---|---|
| **Fused (ships)** | **0.812** (77.2 %) | **0.716** (65.8 %) | **0.757** (71.1 %) | **0.730** (68.0 %) |
| madmom alone | 0.798 (75.6 %) | 0.670 (61.1 %) | 0.726 (66.6 %) | 0.712 (66.4 %) |
| S-KEY alone | 0.779 (72.6 %) | 0.652 (58.8 %) | 0.732 (68.9 %) | 0.694 (63.6 %) |
| Chroma fallback | 0.605 | 0.558 | 0.654 | 0.539 |

Other corpora, fused against S-KEY alone:

- **Isophonics, 223 pop and rock songs:** 0.760 against 0.686, +0.074 (+0.038 to +0.113).
- **BPSD, solo piano:** 0.884 against 0.898, an interval holding zero.
- **Winterreise, voice and piano:** 0.887 against 0.867, an interval holding zero.

## Choosing the first model: S-KEY

S-KEY (Deezer Research, ICASSP 2025) is a self-supervised ChromaNet. The community ONNX export (`aaatmy/skey-onnx`, 0.31 MB) takes raw 22,050 Hz
mono audio and returns 24 probabilities. Its constant-Q front end is inside the graph, so the app never had to write one in C#. The checkpoint
is the one trained on a million songs: Deezer's own pipeline reproduces the paper's 1M row to the decimal.

It was chosen over the alternatives available when the app was designed:

- **Template detectors are far behind.** Krumhansl on FMAKv2 scores 53 where S-KEY scores 72-73 (the S-KEY paper). libKeyFinder, QM and
  Essentia score 45-59 on GiantSteps.
- **libKeyFinder and Essentia were also ruled out on licence and fit:** GPL-3.0 and stale, and AGPL-3.0 with a C++ build. At the time the app
  was MIT; it is GPL-3.0-or-later now.
- **The models ahead of S-KEY on GiantSteps were not usable for a tray app.** They were supervised on EDM and tested on EDM (madmom's AllConv,
  KeyNet, OpenKeyScan), or research pipelines a hundred times its size with no licence (KeyMyna, MERT).
- **Size is not the lever.** Foundation models of 95-330 M parameters land at 0.66-0.72 on GiantSteps, below a 0.3 MB S-KEY.

**Our pipeline is S-KEY exactly.** One pass of our C# over each file gives Deezer's prediction on all 837 GTZAN tracks and on 98 % of
GiantSteps. The rest are decoder and resampler differences that score the same (0.700 against 0.699). An export of our own from Deezer's
checkpoint gave the same key on every track checked. It is not shipped: it adds nothing but hosting.

**Why S-KEY is weak on the tonic.** It learns the key signature from an equivariant objective, which is robust. It learns major against minor
from a pseudo-label: whichever of the two candidate tonics has more energy. The paper puts that heuristic at 79 % right. On diatonic
GiantSteps+ tracks, S-KEY has the key signature right as often as Mixed In Key (84 % against 87 %) but the exact key less often (74 % against
79 %).

## The streaming cost, and what did not close it

| GiantSteps Key / GTZAN, S-KEY alone | Mean MIREX |
|---|---|
| Live (15 s window, 15 s memory) | 0.692 / 0.650 |
| One pass over the whole track | 0.700 / 0.711 |
| One pass, averaged over transpositions | 0.707 / 0.711 |
| Mixed In Key 10.3 (whole files) | 0.742 / - |

- **Being live costs about 0.01 on two-minute EDM previews and 0.06 on 30 s mixed-genre clips.** On whole songs (FMAKv2-test) live beats one
  pass by 0.013: the rolling window follows the body of the song, where one look also hears the intro and the outro. Confidence: **High**.
- **A longer memory is worse.** Any memory over 22 s scores lower on GTZAN (0.632-0.633 against 0.650) and the same on GiantSteps. It only
  makes the key "settle" sooner. Confidence: **High**.
- **A longer window helps only when the clip is the window.** On GTZAN, 30 s clips, a 30 s window is the one-pass protocol (+0.039). On
  GiantSteps it gains nothing, and the median settle goes from 18 s to 28 and 43 s. A 30 or 45 s look once the key has settled left GTZAN
  unchanged and doubled or quadrupled the model's time.
- **Averaging over transpositions** (crop offsets of the VQT) gains at most 0.008, within noise, for 12-16 runs of the network. It was removed.
- **Smoothing knobs do nothing measurable.** A switch margin from 0.03 to 0.3 and a hold from 1 to 8 s leave the score within 0.005. Settling
  later helps only GTZAN's short clips, and settling sooner costs GTZAN 0.015-0.034. The defaults are the point that settles within 20 s on
  every corpus without losing accuracy on either.
- **Summing the windows' probabilities is the right rule.** It beats summing log-probabilities and a forward HMM on GiantSteps. Confidence:
  **Medium**.

## Inputs left alone

Each of these was screened one pass at a time on GiantSteps Key and GTZAN, and none gained:

- **Tuning correction.** S-KEY is sharply tuned: each 10 cents off costs about 0.03 on GTZAN, and half a semitone off makes it guess.
  Resampling each track by an estimated tuning still loses (-0.003 and -0.013): the estimator is wrong often enough to break what it fixes,
  and EDM's detuned synthesizer stacks fool it. A fixed pre-shift of ±10-15 cents loses too.
- **Several tunings averaged** (S-KEY at -25, 0 and +25 cents): +0.004 and -0.003. Picking the most confident of the three is worse.
- **Harmonic-percussive separation:** -0.005 to -0.036. It hurts.
- **A cheap judge of the tonic** (S-KEY's scores plus chroma and bass evidence, fitted on one corpus and tested on the other): +0.009 and
  -0.001. When the truth is S-KEY's first choice or its relative, S-KEY already picks right 92-94 % of the time. Its remaining errors are
  mostly fifths and unrelated keys.

## The fusion: a second model with a different front end

madmom's 2018 key network (Korzeniowski and Widmer, "genre-agnostic") hears 24 bins per octave where S-KEY hears 12. It was trained on more
than EDM. Exported to ONNX at 22,050 Hz, it matches madmom's network to 1.2e-7 and gives madmom's own key on every one of 100 tracks checked.

- **The plain sum of the two models' log-probabilities gains +0.033 one pass on both corpora, with nothing fitted.** That includes GTZAN,
  where madmom alone is worse than S-KEY. It fixes what S-KEY's front end breaks: fifth errors fall by a third, and detuned tracks gain most.
- **Live, the gain grows rather than shrinks:** +0.044 per 15 s window. Short noisy readings disagree more, and the fusion settles more of
  those disagreements right.
- **What ships** is S-KEY at weight 0.387, madmom at 0.445, and +0.202 on the twelve minor keys. These weights were fitted on FMAKv2's
  training songs only. The weights under one soften an overconfident product. The minor bias corrects both models' lean towards major.
- **Against S-KEY alone, pooled over three test corpora: +0.041 (+0.029, +0.053).** Every corpus's interval is clear of zero. It is the
  largest gain this project has measured. The display also changes key 20-25 % less often. The fitted weights beat the plain product by
  +0.0067, an interval that barely clears zero.
- **Cost:** 1.12 times S-KEY's CPU per analysis. madmom alone is a quarter of S-KEY's cost. Nothing runs while idle.

## Tried on top of the fusion, and dropped

| Idea | Result | Why it stays out |
|---|---|---|
| A third model (KeyNet, MIT) | +0.0018 (-0.0047, +0.0080) pooled | The fitted pair already takes most of what it adds |
| Five times the fitting data (4,849 songs) | refit weights within 0.025 of the shipped ones, -0.003 on the deciding pool | Three parameters had already found what three can |
| Each model's weight following its own certainty, the window's length and the models' agreement | -0.0076 (-0.0131, -0.0024) on the deciding pool, -0.015 on GTZAN | Where a model is sure is no guide to where it is right |
| A bias per key instead of per mode | -0.003, lower on every corpus | It learns the fitting corpus's mix of keys |
| A transposition-equivariant scorer (27 parameters) | +0.0021 (-0.0069, +0.0112); +0.015 only on FMAKv2-test, which shares a source with the training data | Its gain is that corpus's, not a transfer |
| Inside the "unsure and the models disagree" gate: trust madmom, trust S-KEY, other weights | every one -0.001 to -0.019 | The fusion beats each model alone inside the gate too |
| Inside the gate: a vote by the song's chords | -0.010 (-0.020, +0.000) | It changes half the gate's readings and loses on both corpora |
| Inside the gate: the key of the whole-song key sections | +0.005 on the deciding pool, **+0.000 on the held-out pool** | What looking at two corpora finds; closed |

**Where the room is.** An oracle that picks the better of the two models per track, knowing the answer, gains 0.06. No signal from a window
says which model to trust on corpora it was not fitted on: not the models' scores at the key and its neighbours, their entropy or agreement,
the window's length, or its chroma. A third of the tracks where they disagree and the fusion is unsure have the key in neither model.

**Isophonics, as a check of tuning on another corpus.** Thirteen variants of weights and smoothing were scored there, and the three best
were run on the deciding corpora. None is adopted: none is told apart from no change pooled, and two lose on GTZAN. A gain on one corpus
that costs GTZAN is a fit to that corpus.

## Training a model of our own

Not done. The literature's repeatable levers are ensembles and more labelled data, but no new labelled corpus is free of the ones we
evaluate on. Fine-tuning S-KEY would start from the export tooling in `tools/models/`.

## The chroma fallback

It runs only when the models are missing. It correlates a chroma profile with Temperley's key profiles; Temperley beat Krumhansl-Kessler,
Albrecht-Shanahan and Faraldo's EDM profile on a 28-song set. The softmax temperature is 0.08, in the middle of a flat plateau from 0.01 to
0.1.

A 28-song set flattered it: there it matched S-KEY (0.793 against 0.739), but over 837 GTZAN clips S-KEY leads 0.650 to 0.518. On EDM the
fallback lands on unrelated keys.

It also read minor for 41 % of GiantSteps+ (truth 83 %). One offset of 0.12 on the minor keys' correlations, fitted on training corpora in
the middle of a plateau from 0.10 to 0.13, gave its largest gain: +0.136 on GiantSteps+, +0.125 on GiantSteps Key, +0.037 on GTZAN.

Its confidence means little (right 37 % of the time on EDM when it claims 0.7 or more), so the basic mode shows no certainty words.

## The certainty words

Each word is a measured hit rate of the key on display, pooled by time over GiantSteps+, GTZAN and FMAKv2-test (`KeyCertaintyScale`):

| Confidence on display | How often the key shown was right | Word |
|---|---|---|
| 0.6 and up | 83 % | Confident |
| 0.4 to 0.6 | 64-67 % | Fairly sure |
| below 0.4, and the Camelot confidence 0.4 or more | key or relative right 73 % | Could also be the relative |
| below that | | Unsure |

S-KEY alone keeps its own scale (`KeyCertaintyScale.SKeyAlone`: Confident from 0.8, Fairly sure from 0.6). The fusion spreads its evidence,
so the same hit rates sit lower on its scale. "Confident" means about four times in five, not "nearly always". The relative grade needs its
own table: it is shown only when the key's own confidence is low, where the relative is right less often than the unconditional table says.

On solo piano the bands are looser (below 0.4 the key is right 33-48 % of the time), because a sonata movement visits several keys.

## Track changes

| | First right key shown (median) | Settled | Settled wrong key on screen |
|---|---|---|---|
| Announced by the player, hard cut | 3-4 s | about 18 s | 0-3 s per change |
| Announced, 6 s crossfade | 5-10 s | about 18 s | |
| Not announced, gapless | 23-28 s on full songs | | most of that time |

- **An announcement from Windows' media session restarts the analysis at once**, so the old key leaves the screen before the next reading.
  The first key needs 3 s of audio.
- **Hearing a change without an announcement was built and dropped.** It compared the chroma of the window's oldest and newest 5 s and
  restarted when they differed. On 640 full songs, where every restart is false, it restarted 45 times an hour and cost 0.012 MIREX. It
  cleared the old key sooner, but did not show the new one sooner, since a restart takes 18 s to settle again.
- **Why no threshold can work:** within a song, 5 s of music differ from the 5 s ten seconds earlier as much as two songs do. That held for
  chroma (cosine distance) and for the fused key distributions (Jensen-Shannon divergence), over thousands of windows. A breakdown, a
  bass-only intro or a bridge in the relative sounds as new as another song.
- **What could work instead:** a signal a song keeps and a new song changes (timbre and production as well as pitch), or a softer response
  that only speeds up forgetting for a while.

## Key sections in the song window

The song window decodes the replay's own fused readings, with no second pass of the model. It is a Viterbi over the 24 keys with no cost
to stay and **20 nats to switch**. Sections shorter than **30 s** are given to their longer neighbour, and neighbours in **relative keys are
joined** (`KeySections`).

| Setting | Changes per GiantSteps+ clip (single-key, so each is wrong) | Spliced cuts found within 25-30 s |
|---|---|---|
| 8 nats, 20 s minimum | 0.156 | 99 % |
| 20 nats, 30 s | 0.026 | 97 % |
| **20 nats, 30 s, relatives joined (ships)** | **0.022** | **84 % of 50 hard cuts in C#, median 11 s after the cut** |

**Where a boundary is drawn.** A reading is stamped with the end of its 15 s window, so a section used to start 9-15 s late. `KeyBoundaryFit`
moves each decided boundary to the time that makes the readings within 40 s of it likeliest, where a window holds a growing share of the new
key's music. On 190 spliced cuts the median error went from +8.7 s to -0.4 s. On six songs with a change heard by ear, it went from 6-16 s
late to within -1.6 to +6.2 s. Which keys a song is in, and how many changes it has, did not move.

**Not found, by design.** A key change shorter than 30 s, such as a 30 s stretch in the parallel major, is blurred by the 15 s window into a
reading weaker than the switch costs. Lowering the cost finds it, and also invents changes in single-key clips (0.156 per clip at 8 nats).

**The display does not chase modulations.** On BPSD, Winterreise and Isophonics songs with several key regions, the share of time on the key
of that moment is lower than the share on the main key: 42 % against 49 % on 44 modulating pop songs. The detector settles on one key
the music really visits and mostly holds it, which is what a smoothed tray display is for.
