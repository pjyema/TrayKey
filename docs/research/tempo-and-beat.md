# Tempo and the beat light

The BPM comes from the app's own spectral-flux tempo detector (`SpectralFluxTempoDetector`). The key tile's light flashes on beats from
madmom's online beat networks, ported to C# (`MadmomBeatFollower`). These are two separate jobs, and different methods won each.

## The BPM

**The method.** It follows Ellis (2007). A perceptually weighted onset envelope (spectral flux over 40 mel bands, log-compressed) is
autocorrelated over a rolling window. The autocorrelation is weighted towards a preferred tempo, so the lag of strongest periodicity wins.

It was chosen over aubio (GPL), Essentia (AGPL), SoundTouch (LGPL, native) and a 78 MB neural tempo network. Tempo is the easier of the
two problems, the method is a few hundred lines with no dependency, and every stage can be dumped to disk and looked at.

| Within 4 % / allowing octaves | GiantSteps Tempo (664) | Ballroom (698) | GTZAN (999) |
|---|---|---|---|
| Live, as ships | 73 % / 86 % | 69 % / 92 % | 70 % / 91 % |

**Where it fails.** Music with a steady kick is easy: disco, hip-hop, cha-cha-cha and tango score 91-99 %. The misses are triple metre, swing
and rubato: waltz (17 % within 4 %), quickstep, jazz and classical. In those, the beat the detector finds is not the one the label counts.

### The clarity gate: 0.05

A window whose autocorrelation is not periodic enough gets no tempo (`MinimumPulseClarity`, on the *mean-removed* autocorrelation). At the
old 0.15 it mostly threw away right answers: about one Ballroom or GTZAN track in eight never showed a BPM.

| Gate | Ballroom | GTZAN | GiantSteps Tempo | Beatless test signals given a tempo |
|---|---|---|---|---|
| 0.15 | 62.2 / 79.8 | 62.8 / 79.5 | 74.1 / 86.7 | 3 of 43 |
| **0.05 (ships)** | **68.9 / 91.0** | **69.9 / 90.6** | 73.5 / 86.3 | **10 of 43** |
| 0.03 | 70.1 / 91.7 | 70.5 / 91.4 | 73.6 / 86.4 | 20 of 43 |
| off | 70.1 / 92.0 | 70.6 / 91.4 | 73.8 / 86.6 | 36 of 43 |

- **The gate is still needed.** The beatless set was 43 synthetic signals: noise, pads, rain-like impulses, a sweep and speech-like
  syllables. Noise, rain and speech sit at a clarity of 0.02-0.045. At 0.05 only signals with a real periodicity (slow chord changes,
  vibrato) get a tempo, and 85-95 % of 0.03's gain on real music is kept. Confidence: **Medium** (synthetic beatless audio).
- **The cost of the change is three to four tracks of 663** on GiantSteps Tempo, where every track has a strong beat and the gate never
  decided anything. Against that, it gains 70-80 tracks on each of the other two corpora.
- **Removing the mean matters.** An envelope that is never negative rated a pure sine 77 % periodic. Do not remove the mean removal.

### The other knobs stay

Each was swept alone over 1,697 tracks:

- **The onset gate** decides nothing on real music.
- **Moving the preferred tempo** from 120 BPM gains at most 0.7 points overall. At every setting it costs some genre 6-55 points (Viennese
  waltz, rumba, reggae, hip-hop).
- **A narrower or wider preference** loses overall.
- **Stronger compression** gains a point or two, inside what the clarity gate already took, so it was not stacked on it.

A retune that lifts the average by fixing waltz while costing the kick-driven genres is not an improvement.

## The beat light

**The tracker.** Five candidates were screened, each given only the past audio at 22,050 Hz, on GTZAN (998 clips) and Ballroom (685). The
bar, fixed beforehand: the simplest candidate not told apart from the best, and a model only if it beats the flux-based option on both
corpora.

| Candidate, full tempo range | GTZAN F / CMLt | Ballroom F / CMLt |
|---|---|---|
| Predominant local pulse on the app's own flux | 45.1 / 23.4 | 45.6 / 24.6 |
| The same, bass weighted up | 45.5 / 24.1 | 46.4 / 25.3 |
| Predominant local pulse on madmom's online beat network | 70.6 / 53.9 | 73.4 / 59.0 |
| **madmom's online tracker (network and a forward-only DBN, 55-215 BPM)** | **82.2 / 67.0** | **92.5 / 84.3** |

madmom's online tracker won by 19 to 51 points of CMLt, with intervals nowhere near zero. **The app's flux is good enough for a tempo and
not for a pulse:** a light driven by it is on the beat a quarter of the time. The weakness is the novelty curve, not the tracker. The C#
port reproduces the Python screen within 0.2 points everywhere.

**No range from the tempo shown.** Giving the follower a range of ±15-40 % around the BPM on the panel costs 3-18 points of CMLt on both
corpora. When the panel's tempo is an octave out, the range holds no beat. This held even for a simulated person who corrects every octave
at once. The follower keeps its own range.

**No fade for the beats as told.** For each beat, its stability (how well the last four intervals agree) was compared with whether it fell
on an annotated beat. No stability bin was mostly wrong for the beats as the follower reports them. Beats *expected* a period ahead are
mostly wrong below a stability of 0.1. A light that flashes on told beats therefore stops when the follower stops telling: no beat for two
and a half periods means no pulse.

**Timing.** The light is told of a beat about 8 ms after its time (median; 2-17 ms between the 10th and 90th percentile). A loopback packet
is stamped with the time it will play, about 42 ms ahead, so on wired output the light is drawn slightly before the sound. The median signed
error differs between corpora (-2 ms GTZAN, +10 ms Ballroom) by annotation convention, so there is no constant offset to remove.

**Which level.** The pulse is right at another metrical level than the annotation's on 180 of GTZAN's 998 clips: AMLt 84.0 against CMLt
67.0. The light is on the music, but not always at the level of the panel's BPM. The tile never flashes more than three times a second.

**Cost.** The pulse costs about 0.8-1 % of one core while the panel is open, and nothing while it is hidden.

**What it cannot show.** Ballroom is very probably in madmom's training data, so GTZAN's 67 % is the number to believe. No beat-annotated
corpus we could get holds electronic dance music.

## The tempo through a whole song

The song window draws a tempo curve folded into the headline's octave and held through short wobbles (`TempoMap`). Folding and holding
turns most constant-tempo clips into one flat step: 51 of 60 GiantSteps Tempo clips and 33 of 40 Ballroom clips.

**The beat tempo against the headline.** The tempo implied by the beats (60 over the median interval between them) was compared with the
headline BPM, within 4 %:

| | Headline | Beat tempo | The better of the two, answer known |
|---|---|---|---|
| GTZAN (999) | 70.5 % | 71.1 % | 80.5 % |
| GiantSteps Tempo, v2 labels (661) | 83.4 % | 87.3 % | 90.9 % |

- **A rule that takes the beat tempo when the two differ by an octave gains nothing on GTZAN:** +0.5 points (-1.7 to +2.7). It is not built.
- **The beat tempo alone is better on clean EDM labels:** +3.9 points (+1.4, +6.5) against GiantSteps Tempo's v2 labels. It is not adopted
  either, because GTZAN shows no gain.
- **Where each one wins depends on the genre.** One of the two is right where the other is wrong on 194 of 999 GTZAN clips. Choosing
  between them could gain up to 10 points (+8.2 to +11.9), but jazz gains 23 points with the beat tempo while hip-hop loses 30. Nothing
  measured yet tells the two apart. Confidence: **High** for the ceiling, **Low** for any reading of one 100-clip genre.

The analysis window's headline BPM equals the live replay's typical BPM on all but 3 of 1,663 tracks.
