# TrayKey.TempoDetection

Our own tempo estimator, `SpectralFluxTempoDetector`, implementing `ITempoDetector`.

aubio and Essentia were considered and not used: both are native copyleft libraries
(GPL-3.0 / AGPL-3.0), for the *easier* of the two detection problems. See
`docs/research/tempo-and-beat.md`.

Per analysis window (the same 15 s the key detector sees), following Ellis 2007:

- **Onset envelope:** 1024-point FFT frames every 256 samples (86 fps at 22.05 kHz) via
  `NAudio.Dsp.FftProcessor`, 40 mel bands, mild log compression, positive differences summed
  across bands, local mean subtracted.
- **Periodicity:** autocorrelation of the *mean-removed* envelope; each candidate tempo on a
  0.25 BPM grid (40-240) scores the average autocorrelation at its first eight beat multiples.
- **Preference:** log-Gaussian weighting around 120 BPM (1 octave wide) to settle octaves.
- **No pulse:** two gates, an onset-strength floor and a periodicity floor, so sustained
  tones, pads and noise report no tempo rather than an invented one.

The whole salience curve is returned; `TempoTracker` in Core accumulates curves over time, so
octave candidates compete on evidence rather than on one window's maximum.

It is recomputed from the window each time (~20 ms) instead of maintained incrementally: that
keeps it stateless, so a pause or track change resets it for free.

Known limitation (pinned in `TempoDetectorTests`): with straight eighth-note hats, slow grooves
can read at double time and 160+ BPM at half. Real-music evaluation (`traykey --eval`) decides
whether that needs more than the 120 BPM preference.

Optional later upgrade behind the same interface: `beat_this` (CPJKU, ISMIR 2024) - MIT for
both code and weights, but a 78 MB ONNX export and a mel front-end to reproduce exactly.

## The beat

The key tile's light follows the beat, the energy and the peaks. Beside the tempo estimator this project holds what finds them, behind `IBeatFollower` (Core):

- `LiveOnsets` and `OnsetBands`: the tempo's own frames and bands (1,024 samples every 256, 40 mel bands), heard a frame at a time, whose onsets the peaks are picked from. `OnsetFollower` is the follower of a
  copy without the beat model: onsets and no beat.
- `MadmomBeatFollower`: madmom's online beat tracker (Böck, Krebs and Widmer, ISMIR 2016) in C#, from `madmom-beats.json` (`BeatModel`): `BeatFrontEnd` (madmom's front end at 22,050 Hz, 100 frames a second),
  `BeatNetworks` (eight LSTMs, averaged, a frame at a time), `BeatDbn` (the online DBN tracker, 55-215 BPM or a range narrowed while it runs) and `BeatTracker` (the last two beats and the next two expected a period
  apart, and how steady the intervals were). Chosen over a PLP on the app's flux (`docs/research/tempo-and-beat.md`, "The beat light": 67 % CMLt on GTZAN, 84 % on Ballroom, against 23 % and 25 %). The weights are
  CC BY-NC-SA 4.0 and are not in git (`models/fetch-models.ps1`).

Each stage is held to madmom's on fixtures (`tools/models/make-beat-fixtures.py`), and the whole chain on real tracks by `tools/models/verify-madmom-beats-export.py`.

