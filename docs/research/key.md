# Key detection: what was tried, and what ships

The key on the panel comes from TrayKey's own networks, two of them fused in one model file (`TrayKeyOnnxKeyDetector`). They read a 15 s
window every 2.5 to 5 s, and `KeyTracker` smooths the readings. Without that file the app listens with madmom's key network alone, and
without that too with a chroma-template fallback, shown as "basic". Before it had networks of its own it fused S-KEY and madmom's
(`FusedKeyDetector.Default`), which stays in the source to compare against: Deezer's terms for S-KEY's weights ([LICENSES.md](../LICENSES.md),
section 3) keep them out of the releases. The scores below use our MIREX scorer (a fifth above only; see [Measuring](measuring.md)).

## Where it stands

| Live, mean MIREX (exact) | GiantSteps+ (544) | GTZAN (837) | FMAKv2-test (640) | GiantSteps Key (604) |
|---|---|---|---|---|
| **TrayKey's own networks (ships)** | **0.845** (81.1 %) | **0.767** (71.9 %) | **0.795** (75.5 %) | **0.752** (70.7 %) |
| S-KEY and madmom, fused | 0.812 (77.2 %) | 0.716 (65.8 %) | 0.757 (71.1 %) | 0.730 (68.0 %) |
| madmom alone (the fallback) | 0.798 (75.6 %) | 0.670 (61.1 %) | 0.726 (66.6 %) | 0.712 (66.4 %) |
| S-KEY alone | 0.779 (72.6 %) | 0.652 (58.8 %) | 0.732 (68.9 %) | 0.694 (63.6 %) |
| Chroma fallback | 0.605 | 0.573 | 0.654 | 0.529 |

The first row, and the fallback's GTZAN and GiantSteps Key, are with the switching rule that ships ([Track changes](#track-changes)). Everything else on
this page that does not say so was measured with the rule before it, which moves the scores of this table by less than 0.02 wherever both were run.

Other corpora:

- **BPSD, solo piano:** 0.895, against 0.884 fused and 0.898 for S-KEY alone.
- **Winterreise, voice and piano:** 0.938, against 0.887 and 0.867.
- **Isophonics, 223 pop and rock songs:** fused 0.760 against S-KEY's 0.686, +0.074 (+0.038 to +0.113). The own networks were not run on it.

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
- **The weights:** S-KEY 0.387, madmom 0.445, and +0.202 on the twelve minor keys. These weights were fitted on FMAKv2's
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

## Training networks of our own

The fusion above stopped improving because its two models were fixed, as they came. What moved the score was labels: the key labels of FMAKv2's training
songs and Beatport EDM Key (5,600 songs, those of FMAKv2-test's artists left out), and then FMA large's 96,000 clips labelled by the networks themselves.
`tools/models/train-key` is the recipe.

**What ships** is two small networks in one graph, their log-probabilities added up. Both start from random weights:

- **PitchNet**, 0.42 million parameters: 36 bins an octave, five frames a second, equivariant to transposition, octaves folded by learned weights so the
  bass keeps its say.
- **FineNet**, 0.23 million: the same shape on a semitone spectrogram of 43 frames a second, for where the chords change.

They were trained on 3-15 s windows with the song's key as the answer, the condition the app reads in, and three windows in ten as a microphone across a
room would hear them. Choices were made on songs by artists the networks had not heard (FMAKv2's training songs in five folds; Beatport's folds are by file):
most ideas were tried on one fold, and what ships was confirmed on all five.

**There were two pairs.** In the first, the second network was S-KEY's, trained further from Deezer's weights. Since October 2026 Deezer allows those
weights for non-commercial research only ([LICENSES.md](../LICENSES.md), section 3), so FineNet took its place, and the clips were labelled again by
networks that never saw Deezer's or madmom's. It was meant to cost nothing; it gained a little:

| On held-out training songs, five folds, against the first pair | 4,271 FMAKv2 songs | 1,344 Beatport tracks |
|---|---|---|
| The pair without S-KEY's network | +0.007 ± 0.004 | +0.027 ± 0.012 |
| **The same, taught with rooms (ships)** | **+0.013 ± 0.005** | **+0.032 ± 0.012** |

(Log loss of a reading, allowing for one wrong label in eight; + is better, and 0.01 is worth about 0.002 of mean MIREX.)

**What it scores**, through the app itself:

| | S-KEY and madmom | The first pair | Ships | Against S-KEY and madmom (95 % interval) | Against the first pair |
|---|---|---|---|---|---|
| GiantSteps+ (544) | 0.812 | 0.833 | **0.845** | +0.033 (+0.012, +0.054) | +0.012 (-0.005, +0.030) |
| GTZAN (837) | 0.716 | 0.757 | **0.761** | +0.045 (+0.022, +0.068) | +0.004 (-0.010, +0.018) |
| **Deciding pool** | | | | **+0.039 (+0.024, +0.054)** | +0.008 (-0.003, +0.019) |
| FMAKv2-test (640) | 0.757 | 0.782 | **0.793** | +0.035 (+0.015, +0.056) | +0.010 (-0.002, +0.023) |
| GiantSteps Key (604) | 0.730 | 0.747 | **0.754** | +0.024 (+0.005, +0.044) | +0.007 (-0.008, +0.022) |
| **The last two pooled** | | | | **+0.030 (+0.016, +0.044)** | +0.009 (-0.001, +0.019) |

GiantSteps Key is GiantSteps+'s 544 recordings and 60 more under older labels, so it repeats that result more than it adds to it. FMAKv2-test is the one
separate check. Against the first pair no corpus is told apart from no change: on GTZAN the exact keys are 595 for 597, and the gain is partial credit.

- **It is right sooner than the old fusion because its early readings are better.** The first right key comes after 12.8 s on GiantSteps+ (15.5 s before) and
  16.5 s on GTZAN (19.1 s), a key that never comes counting as 60 s; the first pair took as long. The key still settles at 18.5 s.
- **Fewer relative and fifth errors, as many parallel ones:** on GTZAN relative 52 to 37, fifths 83 to 64, parallel 59 to 56 tracks.
- **Silences cost nothing:** with 6 s of silence after every 3 s of music GTZAN scores 0.763, against 0.708 for the old fusion.
- **Through a microphone it is probably better where rooms are real.** On 313 training clips one fold had not heard, played through measured rooms
  (OpenSLR 28), the live score rose by 0.033 ± 0.031 over the first pair: one fold, and an interval that barely clears zero. On the three milder
  imitations made from GTZAN it rose by 0.004 to 0.010, every interval holding zero.
- **Solo piano lost what the first pair had won:** BPSD 0.884 for the old fusion, 0.912, then 0.883 (-0.029, -0.060 to 0.000 by
  recording, -0.063 to -0.002 by movement). Winterreise stays at 0.904.
- **Track changes are as before:** announced, the first key shows at a median 3 s and settles at 18 s; unannounced, the new key took 23-26 s until the switching
  rule changed ([Track changes](#track-changes)).
- **The cost:** 25 ms of one core for a reading, against 53 ms for the old fusion and 91 ms for the first pair (i7-12700F), so about 0.5 % of one core
  once the key has settled. The networks were never the slow part: ONNX Runtime's Fourier transform was, and the export now does it as matrix products over
  the bins the filters read. The file is 3.8 MB.

**What moved the score, and what did not.** On one fold's 1,131 held-out songs:

| | Log loss | Mean MIREX, live | Windows under 7 s |
|---|---|---|---|
| S-KEY and madmom, weights fitted again | 1.658 | 0.713 | 0.649 |
| S-KEY's network trained further, alone | 1.510 | 0.727 | 0.66 |
| PitchNet, alone | 1.495 | 0.743 | 0.66 |
| The two together | 1.457 | 0.741 | 0.692 |
| The two together, taught with FMA large's clips (the first pair) | 1.438 | 0.750 | 0.701 |
| The same with madmom and a bigger network of our own | 1.434 | 0.755 | 0.701 |

- **Two networks are enough.** A pair does nearly as well as five networks of the two kinds, and three PitchNets beside FineNet gain nothing. Their mistakes
  are shared: where one is wrong, another picks the same wrong key 85-92 % of the time.
- **madmom has nothing left to add.** Beside the first pair it lowers the held-out log loss by 0.003, where 0.01 was the bar set beforehand.
- **The clips help most where the app is weakest,** in the first seconds. On one fold half or a quarter of them does as well, so more are unlikely to help.
- **Realistic rooms help clean songs too.** `rooms.py` gives a window a loudspeaker's bass, a jagged response from reflections, an echo and a room's noise.
  Beside making the microphone better, it gained +0.006 ± 0.003 on clean held-out songs. A milder distortion had done nothing: what costs keys in a room
  is the reflections' jagged response, not the echo.
- **FineNet is read in the middle of the range it was trained on,** seven rows up. At the edge, where it was read at first, it loses 0.004.

**Tried on the way, and dropped:**

| Idea | Result |
|---|---|
| Tracks composed for this, their key certain (2,346 of them in the training) | not told from nothing on real songs: +0.003 ± 0.004. As a *test* they are useful; see below |
| Both networks joined and trained further as one | worse: -0.012 ± 0.007 |
| Detuned songs brought to concert pitch before listening | worse: -0.023 ± 0.010; the tuning estimate adds errors of its own |
| FineNet hearing 7 s at once, not 3 | nothing: 0.000 ± 0.003 in the pair, +0.001 ± 0.002 as a third network |
| Six windows in ten through a room, not three | nothing on clean songs: -0.003 ± 0.005 |
| A second round of teaching, by the students | +0.005 ± 0.004, worth 0.001 of MIREX |
| Our own network with twice the parameters | no better: log loss 1.531 against 1.511, and 1.475 against 1.458 with the clips |
| More training steps on the labelled songs | worse: 6,000 steps 1.511, 3,000 steps 1.477, 1,500 steps 1.470. Labels are the limit, not the network |
| No random equaliser, detuning or masks | worse: 1.545 against 1.511 |
| No credit for neighbouring keys in the labels | worse: 1.523 against 1.511 |
| Suspect labels corrected or left out | better on trusted labels, worse on the others; it would have brought other models' answers in |
| Chords from an open chord model beside the two answers | nothing: -0.002 ± 0.014 |
| Eight recipes averaged | 1.460, the same as the best of them: their mistakes are shared |
| A bias on the minor keys fitted on the songs as they come | follows the mix of modes: -0.08 on one fold, +0.25 on another. The major and the minor songs now count half each |
| A key reading every 1 or 1.5 s, and settling on less evidence | no setting has the right key sooner on both training corpora without losing score |
| A longer memory, two memories, evidence softened or tempered | gains on whole songs only because the labels fit the openings; on 30 s and 120 s excerpts nothing |
| A switching margin that follows how far the readings agree | finds an unannounced track change 10 s sooner (18.5 s for 28.5), and costs a song nothing. Adopted: see [Track changes](#track-changes) |

**What is left to win.** With these labels a perfect listener would be right about 88 % of the time, against 72 % on the held-out songs. Of the songs it gets
wrong, a quarter have a label that does not fit, and in 42 % the key shown has the label's notes or all but one of them: the networks hear the notes and miss
which one is home. On 360 composed tracks whose key is certain the app is right 80 % of the time: 92 % where the music states its key, and 50 % where its notes
fit two keys as well; modes and songs that never play their home chord are the weak spots. Nothing tried moves that.

**What it cannot show.** The networks learned from FMA and Beatport's previews. FMAKv2-test comes from the same archive as FMAKv2's training songs, by other
artists, so its gain is the most flattering of the four. The four test sets were first scored for the first pair, so for the second they are weaker evidence than a
set never seen. The Beatport tracks cannot judge either pair against the old fusion, because madmom's network was trained on them.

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

| Confidence on display | How often the key shown was right: own networks | S-KEY and madmom | Word |
|---|---|---|---|
| 0.6 and up | 87 % (52 % of the time) | 83 % | Confident |
| 0.4 to 0.6 | 64 % | 64-67 % | Fairly sure |
| below 0.4, and the Camelot confidence 0.4 or more | key or relative right 70 % | 73 % | Could also be the relative |
| below that | key or relative right 53 % | | Unsure |

Both share one scale (`KeyCertaintyScale.Fused`), since the words stay as true. madmom's network alone, the fallback, shares it too: over GiantSteps+
and GTZAN it is right 82 %, 61 % and 72 % of the time in the first three rows. "Confident" means more than four times in
five, not "nearly always". The relative grade needs its own table: it is shown only when the key's own confidence is low, where the relative is right
less often than the unconditional table says.

With S-KEY and madmom on solo piano the bands are looser (below 0.4 the key is right 33-48 % of the time), because a sonata movement visits several keys.

## Track changes

| | First right key shown (median) | Settled | Settled wrong key on screen |
|---|---|---|---|
| Announced by the player, hard cut | 3-4 s | about 18 s | 0-3 s per change |
| Announced, 6 s crossfade | 5-10 s | about 18 s | |
| Not announced, gapless | 16-19 s | | most of that time |

- **An announcement from Windows' media session restarts the analysis at once**, so the old key leaves the screen before the next reading.
  The first key needs 3 s of audio.
- **Hearing a change without an announcement was built and dropped.** It compared the chroma of the window's oldest and newest 5 s and
  restarted when they differed. On 640 full songs, where every restart is false, it restarted 45 times an hour and cost 0.012 MIREX. It
  cleared the old key sooner, but did not show the new one sooner, since a restart takes 18 s to settle again.
- **Why no threshold can work:** within a song, 5 s of music differ from the 5 s ten seconds earlier as much as two songs do. That held for
  chroma (cosine distance) and for the fused key distributions (Jensen-Shannon divergence), over thousands of windows. A breakdown, a
  bass-only intro or a bridge in the relative sounds as new as another song.
- **What works instead is a softer response,** below: nothing is thrown away, and the key on show gives way sooner.

**How soon a settled key gives way.** Another key used to need a lead of 0.10 of the evidence for 4 s. Now the lead it needs follows how much the
latest reading resembles the evidence, `L` = the sum over the keys of sqrt(evidence share x reading), and there is no wait: the evidence's leader (or, if
that is the key on show, the reading's own top key) takes over when its lead is more than 1.30 L - 1.05. While the music stays the same that asks for up
to 0.25, more than before; when it changes, for less than nothing.

Measured on 4,271 FMAKv2 training songs in five folds, each read by networks that never heard it, with 95 % intervals over artists. Folds 0-2 chose the
constants; folds 3-4 alone say the same. Everything a pass needed was written down before the run.

| | Before | Now | Difference |
|---|---|---|---|
| Unannounced cut, new key shown after (median; 9,067 cuts to a song the app hears right) | 28.5 s | **18.5 s** | mean -5.4 s (-5.7 to -5.1) |
| The same, never within 75 s | 0.7 % | 1.7 % | 60 cuts, now 154 |
| Time on the right key, over both songs of a cut | 56.0 % | 58.9 % | +2.9 points (+2.6 to +3.1) |
| Time on the right key, 120 s excerpts / whole songs | 63.9 / 67.4 % | 64.1 / 68.1 % | +0.2 ± 0.2 / +0.7 ± 0.3 points |
| Key changes a minute, 120 s excerpts / whole songs | 0.61 / 0.53 | 0.55 / 0.47 | -0.06 ± 0.01 / -0.06 ± 0.01 |
| Mean MIREX in the app, GiantSteps+ and GTZAN pooled | | | +0.003 (-0.003 to +0.010) |

- **Two small costs.** On 120 s excerpts the key shown longest scores 0.003 ± 0.003 less, and in the first 30 s the key changes 3 % more often.
- **The cuts that never change** are mostly to a song that is hard to read: it names its own key in 53 % of its readings, against 87 % in the other cuts.
  The key left on screen is then mostly the new one's fifth, relative or parallel (111 of 154). The old rule got there in 110 of the 154, though late.
- **On whole tracks spliced in the app** (100 pairs of GiantSteps+, the same for both), a hard cut went from a median 23 s to 18 s, a 6 s crossfade from
  26 s to 16 s. A change the player announces is as before.
- **The fallbacks lose nothing by it:** pooled over GiantSteps+ and GTZAN, madmom alone gained 0.008 (-0.001 to +0.017) and the chroma fallback 0.008
  (-0.002 to +0.019), and the time on the right key rose for both. Their key changes 2 to 9 % more often.
  After a hard cut madmom alone shows the new key in a median 18 s (23 s before) and the chroma fallback in 17 s (27 s); as many of the 100 pairs get
  there as before, but each run picks its own pairs.
- **No committed baseline fell clearly.** The largest falls are on GiantSteps Key: -0.003 (-0.012 to +0.007), -0.006 (-0.019 to +0.006) with silences and
  -0.009 (-0.024 to +0.005) for the chroma fallback. GTZAN with silences, the chroma fallback on GTZAN and Winterreise rose.
- **Not shown:** how it does in a real DJ mix, where the songs overlap for longer and are matched in tempo and key.

## Key sections in the song window

The sections are read from two kinds of evidence, half each (`KeySections`): the replay's own readings, and the chord network's answer for the key of
each tenth of a second. Two questions are asked apart. **Does the song change key at all?** Only if the likeliest path through the 24 keys explains it
**20 nats** better than the best single key does. **Where?** Along that path, where a change costs **5 nats** and the shortest section is **15 s**.
Relative keys are different keys. Before, one switch of 20 nats answered both questions, sections under 30 s were folded away and relatives were joined.

| Right local key, share of the time | RUBATO (113) | AAM (72) | Composed (79) | False changes a single-key clip | Cuts found within 30 s |
|---|---|---|---|---|---|
| the rule before, readings alone | 0.734 | 0.492 | 0.776 | 0.033 | 66 of 75 |
| the two questions apart, readings alone | 0.785 | 0.557 | 0.794 | 0.020 | 68 of 75 |
| **and the chord network's half (ships)** | **0.814** | **0.831** | **0.899** | **0.026** | **67 of 75** |

These are pieces no network of ours heard: recordings of works kept out of training, and Beatport clips. The sets that judge it were read once:

| | Before | Now | Change (95 % interval by piece) |
|---|---|---|---|
| Winterreise, right local key | 0.664 | **0.723** | +0.058 (+0.017 to +0.112) |
| BPSD, right local key | 0.571 | **0.785** | +0.214 (+0.175 to +0.256) |
| GiantSteps+, false changes in 544 single-key clips | 7 | 7 | |
| GiantSteps+, spliced cuts found within 30 s | 46 of 50 | 46 of 50 | within 5 s: 38, now 39 |

- **Songs that change key now show more changes.** On FMAKv2's 640 test songs, which have one label each, 103 show a change (92 before), with 299 changes
  between them (107 before). Nobody has labelled where those songs change, so how many are real is not known.
- **The constants** were searched over together on those pieces. More of the network than half helps the synthetic sets and adds false changes; less
  than half loses on all of them. A margin of 16 nats brings back the false changes of the rule before.
- **Silence is no evidence.** The network names a key for silence too, so its frames are left out where the replay rested, and a reading counts for less
  the more of its window was rest.
- **Without the chord network** the readings answer alone, by the same rule.

**Where a boundary is drawn.** A reading is stamped with the end of its 15 s window, so a section used to start 9-15 s late. `KeyBoundaryFit`
moves each decided boundary to the time that makes the readings within 40 s of it, and what the network heard there, likeliest. A change is placed
0.3 s early on the median, 3.6 s off on average, and 58 of the 67 cuts found lie within 5 s.

| Also tried | Result |
|---|---|
| The chords themselves as evidence for the key (how often each chord comes in each key) | AAM +0.045, but seven times the false changes: rejected |
| The margin asked of the sections left after folding, not of the path | the same or lower at all 12 settings |
| One key for the whole file from sums over it, not the display's tally | on FMAKv2 sums that trust the start gain 0.051, since its labels were made by people who heard the start; lower on RUBATO and on Beatport: rejected |
| The same with the network's half | synthetic sets up, Beatport 0.02 to 0.05 down: rejected |

**Not found, by design.** A key change shorter than 15 s, or one that the evidence does not favour by 20 nats over the whole song.

**The display does not chase modulations.** On BPSD, Winterreise and Isophonics songs with several key regions, the share of time on the key
of that moment is lower than the share on the main key: 42 % against 49 % on 44 modulating pop songs. The detector settles on one key
the music really visits and mostly holds it, which is what a smoothed tray display is for.
