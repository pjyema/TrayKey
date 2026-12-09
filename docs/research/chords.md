# Chords

The song window names the chords of a whole file with madmom's chord network (Korzeniowski and Widmer, MLSP 2016) and its CRF, decoded over
the whole file (`SongAnalyzer`, `ChordOffline`). It is marked experimental. The panel shows no chord.

The chord corpora are GuitarSet (180 comping excerpts of one acoustic guitar, scored against the lead sheet) and AAM (300 synthetic pieces
with exact triads). **Neither is a pop, rock or electronic mix**, so the chords are the part of the app measured least on the music people
play. GuitarSet's own played chords agree with its lead sheet only 0.677 of the time on major-minor, so no model can score far above that
there.

## Which model

| Whole file, major-minor | GuitarSet | AAM | Both, each second once | Per second of audio, one thread | Licence |
|---|---|---|---|---|---|
| **madmom CNN with its CRF (ships)** | **77.1** | 87.6 | 86.5 | 22 ms in ONNX Runtime | weights CC BY-NC-SA 4.0 |
| madmom deep chroma with its CRF | 75.7 | 82.1 | 81.4 | 0.1 ms | as above |
| BTC, major and minor | 76.0 | **92.1** | **90.4** | 219 ms | MIT |
| Triad templates on a chroma | 51.1 | 59.4 | 58.5 | trivial | ours |

- **BTC is better on a whole synthetic file and tied on real guitar** (-1.1, interval -3.1 to +0.9). Its lead comes from AAM's exact triads.
  It was not chosen for three reasons. It ties the CNN when it reads only the past. Its constant-Q front end reaches half a second into the
  future. And it costs ten times as much. If the chords prove poor on real mixes, BTC is the first alternative to try.
- **Templates are out**, 26-28 points behind. Without the chord model, the song window shows no chords rather than a weak guess.

## A live chord, built and taken out

A chord row on the panel was built, measured and later removed, so that the panel shows only the key and the BPM. The measurements are
worth keeping for anyone who brings it back.

- **Look-ahead costs more than it buys.** Each 0.1 s frame of look-ahead adds about 2.4 points of accuracy at the frame's own time, but adds
  0.1 s of delay. That delay takes 2-3 points off what is actually shown, because a late chord is wrong for as long as it is late. The best
  shown score was with no look-ahead.
- **Repeat the last heard frame to fill the window, rather than zeros.** It is worth +7.7 points at no look-ahead.
- **Decoding forward only costs about 4 points** against madmom's whole-file CRF. That is the price of a chord shown as it sounds.
- **Cost:** about 2 % of one core while the panel was open, at one measurement per 0.1 s frame. A slower loop is itself a delay, and saved no
  work: each frame is scored once whatever the period.

## Where a change is drawn, and the shortest chord

Each knob was run alone on GuitarSet against a bar fixed beforehand. The network and its CRF were not touched.

| Change | Major-minor, change (interval) | Verdict |
|---|---|---|
| **Every boundary 0.05 s earlier** (frame `k` is centred on `k × 0.1` s, so the path's change lies half a frame before where it was drawn) | +0.0014 (+0.0004, +0.0024) | **adopted**: the geometry's value; -0.1 s hurts |
| **Shortest chord kept: 0.5 s** (from 0.3; a shorter stretch goes to its longer neighbour) | +0.0013 (+0.0007, +0.0018) | **adopted**; 0.8 s scores a little higher but was not checked on other music |
| A cost on every change in the Viterbi | at best -0.0002 | rejected: steadier, not more right |
| **Snap each change to the nearest beat or half beat within 0.12 s** | +0.0014 (+0.0006, +0.0023) | **adopted** |
| Allow changes only on beats or half beats | +0.0005 (-0.0013, +0.0024) | rejected: no better than the snap, and its constraint can be wrong |
| Allow changes only on whole beats | -0.0110 (-0.0164, -0.0060); 20 tracks 5 points worse | rejected |

The snap moves 84 % of GuitarSet's changes, and 93 % of a set of full songs' changes, onto a beat or half beat. A change can only be held to
a beat it really fell near, so it is never pushed to one it did not happen on.

## Level and tuning

- **A quiet file is read as no chord.** At -24 dB the major-minor score falls by 0.153, mostly as missed chords. A lift to a fixed level
  recovered most of it but missed its bar at -24 dB, so it was removed. Real mixes sit far louder than GuitarSet's quiet excerpts.
- **Tuning matters.** At ±30 cents the score is 0.050 lower. A tuning compensation (estimate, resample to A440, read, map times back)
  recovered it at ±15 and ±30 cents. It failed at ±50 cents, because half a semitone is as near the semitone above as the one below.
  It missed its bar and was removed. Few real recordings are more than 15 cents off.

## How sure each chord is

A chord's certainty is the CRF's own probability. A forward-backward pass gives each class's probability per frame, and a segment's
certainty is the mean probability of its chord over its frames (`ChordOffline.Posteriors`). The level under which a chord is marked unsure
was fixed by a rule decided before the run: the top of the highest bin, among bins holding at least 1 % of the time, in which the chord was
right less than half the time.

| Certainty, GuitarSet | Share of the time shown | Right |
|---|---|---|
| 0.4 to 0.5 | 3 % | 39 % |
| 0.5 to 0.6 | 4 % | 52 % |
| 0.8 to 0.9 | 18 % | 73 % |
| 0.9 to 1.0 | 54 % | 91 % |

**The level is 0.5** (`ChordSegments.UnsureBelow`). Under it, a chord was right 31 % of the time; at or over it, 81 %.

The unsure mark catches a fifth of the mistakes, not most of them: a chord at 0.9 or more is still wrong 9 % of the time. On full songs the
model is surer (69 % of the time at 0.9 or more, against 54 % on GuitarSet). Whether its certainty means the same there cannot be measured
without chord labels for full mixes.

## Chords split in two modes

The network's commonest slip is a chord's relative or parallel: 35 % of the wrong time on GuitarSet. Two rules run on the finished
segments, after the shortest-chord fold, the shift and the snap.

1. **Pairs.** Two neighbours with the same root in two modes, together at most 4.5 s and one of them under 1.5 s, become one stretch of
   whichever mode the song has at least twice as much of.
2. **A rare relative.** A chord under 1.5 s beside its relative is folded into that neighbour, but only if it is at most 0.4 of the
   neighbour's own stretch and at most 0.35 of the neighbour's time in the file.

Together they gain +0.0052 (+0.0024, +0.0083) on GuitarSet, with 8 tracks up by 5 points and none down. Against the chord charts of eight
full songs, the time on chords outside the chart fell from 2.98 % to 2.16 %.

**Why the pairs come first.** A simpler fold, any short chord beside its relative, cut that time too, but took real chords back as well.
The network had split them into two modes (a minor bar read as 1.1 s major and 0.7 s minor), so each half looked rare. Nothing in one frame
tells a slip from a real short chord. What the song itself does (the handful of chords it repeats) can.

**What it leaves.** A wrong chord over 1.5 s, and a chord related to nothing beside it. A key-aware choice of mode was not built: it would
fix some songs and break those whose chromatic chords are their own.

## Where the wrong time goes

On GuitarSet, before the mode rules:

| Kind of mistake | Share of the wrong time |
|---|---|
| a fifth | 25 % |
| the parallel mode | 22 % |
| other | 22 % |
| a missed chord | 16 % |
| the relative | 13 % |
| a semitone | 2 % (so tuning is rarely the cause) |
