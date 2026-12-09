# CLAUDE.md — TrayKey.TempoDetection

Module notes for `TrayKey.TempoDetection`. The [root CLAUDE.md](../../CLAUDE.md) has the architecture rules, commands and conventions.

## Gotchas

- **The onset frames and bands are shared.** `OnsetBands` and the flux step on them, `SpectralFlux` (magnitudes, compression and the sum of the rises, in one order of operations), are read by
  `SpectralFluxTempoDetector` (a whole window: the gain and the local mean taken over it) and `LiveOnsets` (a frame at a time, for the peaks and a beat follower), so they cannot drift apart.
  The tempo baselines are pinned to it: change it and `--eval --compare` on GiantSteps Tempo, Ballroom and GTZAN must say so. `LiveOnsets` cannot have the window's two non-causal things, so its
  gain is the RMS of the last six seconds up to the frame's end and its local mean the real-time PLP's own (0.107 s, looking back).
- **The beat follower is madmom's, not ours, and held to it.** `BeatFrontEnd` makes frame `n` end at sample `441 n / 2`, takes the 2,048-point `np.hanning` at every second sample from offset 1 for
  even frames and 0 for odd ones (a half-sample shift: one window for every frame raises the largest feature difference from madmom's from 4.9e-3 to 8.4e-3), doubles the magnitude and undoes the
  NAudio FFT's `1/N`; the bands above 11 kHz are zeros, as madmom's are for audio resampled up from 22,050 Hz. `BeatDbn` reproduces `DBNBeatTrackingProcessor(online=True)` to the beat, numerics
  included (numpy's round half to even for the intervals, `linspace`'s positions, `spacing(1)` as the threshold): change an operation and `BeatDbnTests` says so.
- **The follower is given no range from the tempo shown.** A range round the app's tempo costs 3 to 18 points of CMLt, because that tempo is an octave out or worse on 8 % of tracks, so the BPM range
  does not touch the light, and neither does `BeatReplay`. `SetRange` rebuilds the state space and keeps the probability of the tempos
  the two ranges share. At the full range synthetic four-on-the-floor drums with open hats read as double time at 90 BPM.
- **The stability is the steadiness of the last four intervals,** which includes the 10 ms frames' own quantisation (0.78 at 174 BPM); the fade's threshold, 0.1, is far below that.
- **One second of audio costs about 7 ms** (networks 3.5, DBN 1.5, front end 1.0, onsets 0.8; the networks' dot products are blocked four rows at a time, which took them from 5.6), so `LivePulse` can limit
  what one call reads (`MaxSecondsPerAdvance`): six seconds at once is 55 ms.
- **Tempo is recomputed from the whole analysis window each time** (about 20 ms), not maintained incrementally; the detector stays stateless, like the key detectors, so segment resets are free.
- **Tempo octave errors are a known, pinned limitation.** With dense subdivisions (straight eighth-note hats) slow grooves can read double and 160+ BPM can read half; the 120 BPM preference
  decides. `TempoDetectorTests` pins this so changes are deliberate. Decide any fix with `--eval` on real music, not on the synthetic `DrumFixtures`.
- **"No pulse" is two gates:** the envelope must contain a real onset (`MinimumOnsetStrength`) and repeat (`MinimumPulseClarity`, on the *mean-removed* autocorrelation). A plain autocorrelation of the
  never-negative envelope rated a pure sine 77 % periodic: do not remove the mean removal. The clarity gate was retuned on real music (`docs/research/tempo-and-beat.md`): 0.15 turned away one Ballroom or GTZAN
  track in eight, 0.05 does not, and below 0.05 noise, rain and speech (clarity 0.02-0.045) start getting a tempo. The onset gate is calibrated on synthetic signals only; it changes nothing on real
  corpora between 0.10 and 0.40.
