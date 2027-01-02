# Chords

The song window names the chords of a whole file with TrayKey's own network (`tools/models/train-chords`) and a one-number CRF, decoded over the whole
file (`SongAnalyzer`, `ChordOffline`). It knows major and minor chords on twelve roots, and none. It is marked experimental. The panel shows no chord.

Five sets judge it, none of which taught it: GuitarSet (180 comping excerpts of one acoustic guitar, scored against the lead sheet), AAM (300 synthetic
pieces with exact triads), the Schubert Winterreise Dataset (voice and piano), BPSD (Beethoven's piano sonatas) and 400 tracks we composed. **None is a
pop, rock or electronic mix**, so the chords are the part of the app measured least on the music people play. RWC-Pop is the one legal set of real pop
mixes found, and madmom's network learned from it, so it says how ours does and not which is better. GuitarSet's own played chords agree with its lead
sheet only 0.677 of the time on major-minor, so no model can score far above that there.

## Which model

| Whole file, major-minor | GuitarSet | AAM | Winterreise | BPSD | Composed | RWC-Pop | One thread, a second of audio | Licence |
|---|---|---|---|---|---|---|---|---|
| **TrayKey's own (ships)** | **82.6** | **97.9** | **84.3** | **81.9** | **95.2** | 85.5 | 3.5 ms | GPL-3.0-or-later |
| madmom's CNN with its CRF, its rules | 78.1 | 88.7 | 65.6 | 61.7 | 82.2 | 86.2 (learned from it) | 20.5 ms | weights CC BY-NC-SA 4.0 |
| Change, in points (95 % interval by piece) | +4.4 (1.9, 7.3) | +9.2 (8.3, 10.3) | +18.8 (15.7, 22.8) | +20.2 (18.6, 21.9) | +12.9 (11.2, 14.7) | -0.7 (-2.5, +0.6) | | |

The recipe and the rules were chosen on pieces kept out of training. These sets were scored once for this network, and once for the one before it, which was
level with it on all of them. Against the chords GuitarSet's players really played, the score is 91.2 (madmom's 86.3). On RWC-Pop the root alone is a little
behind madmom's, 86.0 against 87.0.

On five full songs whose chord charts we have, the time on chords outside the chart went from 15.2 s to 7.6 s: two songs better, one
worse by 1.5 s, in chords of about a second, and two with none before or now.

Earlier, on GuitarSet and AAM together: madmom's deep chroma with its CRF scored 0.051 under its CNN; BTC (MIT, but its weights learned from
recordings we cannot check) was 0.039 over it at ten times the cost; triad templates on a chroma were 0.28 under it. Without the chord model the song
window shows no chords rather than a weak guess.

## What it learned from

Labels decide more than size: a network twice as wide gained nothing, and audited labels did. In order of what each step brought, on pieces held out by
work, artist or title (the mean of five such sets, each worth the same):

| Step | Score |
|---|---|
| Synthetic pieces alone (our composed tracks and AAM) | already 0.085 over madmom on real classical recordings |
| + MusicNet, its chords worked out from its notes | +0.021 |
| + RUBATO's chords and keys, and the keys of FMAKv2's and Beatport's songs | +0.039 on RUBATO's held-out works |
| + Slakh2100 and single guitar chords, every label audited, a network of 1.2 million numbers | +0.013 |
| + songs written for the two weak spots, chords over their third and four chords a bar | +0.015 on those spots in real recordings, nothing overall |
| + drums over half of the training windows | +0.015 on music with loud drums, nothing overall |
| + the same songs with better sound and truer labels | nothing more |
| - a first network's chords as labels for Beatport's dance tracks | 0.028 more of the time on chords of the song's key there, nothing overall |

**Every label was checked against the notes and the sound** (`tools/models/train-chords/corrections.csv`): silence named as a chord, a major or a minor
where nobody plays the third, slips repeated in every recording of a work, sound that runs late against its labels, recordings off pitch.

| Also tried | Result |
|---|---|
| A network four times as large, or this one twice as wide | +0.002 at most: rejected |
| Two or three networks averaged | +0.001 to +0.003 for two or three times the cost: rejected |
| Its own answers on 96,597 clips of the Free Music Archive as labels for a second network | -0.002, and no better on real songs: rejected. On the 4,249 songs of FMAKv2, whose key people have labelled, they give 0.006 more time on chords of the key: kept |
| The pieces held out taught too, for the network that ships | chords over their third 0.02 worse: rejected |
| A third of the training heard through simulated rooms | -0.002: rejected |
| The song's key as a hint for its chords | +0.0001: it uses the key already |
| The bass and the pitch classes it hears added to its chords; likely chord moves learned from the labels; the same passage later in the song helping | none over +0.0001: rejected |
| Averaging over small shifts of pitch | -0.001: rejected |
| Tuning measured once a file and corrected | +0.007 on recordings 20 cents off or more, +0.001 over all: not worth a second input |
| Analysed scores of classical music as more labels | not used: most have non-commercial sources, and they hold pieces that judge |

## A live chord, built and taken out

A chord row on the panel was built with madmom's network, measured and later removed, so that the panel shows only the key and the BPM. The measurements are
worth keeping for anyone who brings it back.

- **Look-ahead costs more than it buys.** Each 0.1 s frame of look-ahead adds about 2.4 points of accuracy at the frame's own time, but adds
  0.1 s of delay. That delay takes 2-3 points off what is actually shown, because a late chord is wrong for as long as it is late. The best
  shown score was with no look-ahead.
- **Repeat the last heard frame to fill the window, rather than zeros.** It is worth +7.7 points at no look-ahead.
- **Decoding forward only costs about 4 points** against madmom's whole-file CRF. That is the price of a chord shown as it sounds.
- **Cost:** about 2 % of one core while the panel was open, at one measurement per 0.1 s frame. A slower loop is itself a delay, and saved no
  work: each frame is scored once whatever the period.

## Where a change is drawn, and the shortest chord

Fitted again for this network, in the app, on 259 pieces it never heard (RUBATO, AAM, composed); 95 % intervals by piece.

| Change | Major-minor, change (interval) | Verdict |
|---|---|---|
| **Every boundary 0.05 s earlier** (frame `k` is centred on `k × 0.1` s, so the path's change lies half a frame before) | none: -0.0001 (-0.0005, +0.0003); 0.1 s: -0.0075 (-0.0085, -0.0066) | stays: the geometry's value |
| **Shortest chord kept: 0.3 s** (a shorter stretch goes to its longer neighbour) | 0.5 s: -0.0014 (-0.0019, -0.0009); 0.2 s: +0.0003 | **0.3**, was 0.5 with madmom's network |
| **Snap each change to the nearest beat or half beat within 0.12 s** | without: -0.0019 (-0.0024, -0.0014) | stays |
| Another cost for a change in the Viterbi, one for each kind of move, or costs learned from the labels | at best +0.0005 | rejected: one cost of 1 nat |
| Allow changes only on beats or half beats (tried with madmom's network) | no better than the snap on half beats, -0.0110 on whole beats | rejected: a wrong beat would bind it |

A change can only be held to a beat it really fell near, so it is never pushed to one it did not happen on.

## Level and tuning

- **Level does not matter.** 24 dB quieter costs 0.002, 40 dB 0.005, on held-out recordings.
- **Rough sound costs little**, on 40 songs written for the purpose, where every chord and change is known: 98.5 clean, 98.3 in a simulated room, 98.4
  over noise 6 dB under the music, 96.3 over people talking at that level. madmom's network goes from 93.9 to 90.8, 84.8 and 85.1.
- **Tuning matters past a quarter of a semitone.** Training centres every recording on its score and moves it up to 45 cents; 15 cents off still costs
  about 0.02 on real recordings, 30 cents 0.03 to 0.07. At 50 cents the music is as near one key as the next.

## How sure each chord is

A chord's certainty is the CRF's own probability. A forward-backward pass gives each class's probability per frame, and a segment's
certainty is the mean probability of its chord over its frames (`ChordOffline.Posteriors`). The level under which a chord is marked unsure
comes from a rule decided before any run: the top of the highest bin, among bins holding at least 1 % of the time, in which the chord was
right less than half the time.

| Certainty, pieces that taught nothing | Share of the time shown | Right |
|---|---|---|
| 0.5 to 0.6 | 0.4 % | 33 % |
| 0.6 to 0.7 | 1 % | 43 % |
| 0.7 to 0.8 | 3 % | 49.5 % |
| 0.8 to 0.9 | 7 % | 61 % |
| 0.9 to 1.0 | 88 % | 91 % |

**The level is 0.8** (`ChordSegments.UnsureBelow`; madmom's network had 0.5, in its own scale). The mark catches a part of the mistakes, not most of
them: a chord at 0.9 or more is still wrong 9 % of the time.

## Chords split in two modes

Two rules took back madmom's commonest slip, a chord read as its relative or parallel for a second: `ChordModePairs` and `ChordRareFold`. They gained
0.005 on GuitarSet with that network. With ours they lose 0.0009 (0.0001 to 0.0018), since a short relative is more often a chord that was played, so they are off;
`--chord-shortest 0.5 --chord-fold 1.5` turns them on to compare the two networks by madmom's own best rules.

## Where the wrong time goes

| Kind of mistake, share of the wrong time | GuitarSet | Winterreise | BPSD | RWC-Pop | AAM |
|---|---|---|---|---|---|
| a fifth away | 31 % | 49 % | 59 % | 31 % | 20 % |
| the relative | 20 % | 7 % | 9 % | 15 % | 14 % |
| the parallel mode | 15 % | 9 % | 4 % | 15 % | 6 % |
| a missed chord | 12 % | 6 % | 3 % | 4 % | 2 % |
| a chord where there is none | 0 % | 0 % | 0 % | 3 % | 33 % |
| a semitone | 3 % | 4 % | 3 % | 2 % | 3 % |
| other | 19 % | 25 % | 20 % | 30 % | 23 % |

On classical music most of what is left is a fifth away: a passing harmony heard as part of the chord around it, or the other way round, where two
people would not always agree either. madmom's network missed chords there (28 to 31 % of its wrong time); this one seldom does.

The weak spots, from songs where one thing was changed at a time: a bass and a melody with nobody playing the chord (0.89 of the time right),
four chords a bar (0.89), and a bass on the chord's third (0.93), where C over E is a note away from E minor. A major sixth chord has the same notes as
the minor seventh chord a third below, and which it is called is a matter of taste.
