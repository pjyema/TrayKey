# Research: what was measured, and what it decided

TrayKey's defaults were measured, not picked by feel. These pages give what was tried for each part of the app, what was kept or
dropped, the numbers behind each choice, and how sure those numbers are. They are written for anyone who wants to change a default: read
the page for that part first, so the same experiment is not run again by accident.

| Page | What it covers |
|---|---|
| [Measuring](measuring.md) | The scores, the corpora and their label problems, the paired intervals, and how a run is reproduced |
| [Key](key.md) | S-KEY, madmom's key network and their fusion; the networks trained for the app; the chroma fallback; what was tried and dropped; the certainty words; key sections |
| [Tempo and beat](tempo-and-beat.md) | The spectral-flux tempo, its clarity gate, the beat light's tracker, and the tempo through a whole song |
| [Chords](chords.md) | The chord network and what it learned from, where a change is drawn, the unsure mark, and the rules that tidy the chords |
| [Choices made on purpose](on-purpose.md) | Behaviour that looks odd until you know why: silence, the microphone's room check, the light's delay, the first key at 3 s and more |
| [Components](components.md) | Why NAudio, ONNX Runtime, WinForms and a portable ZIP plus installer, and what was rejected |
| [Audits](audits.md) | What the code audits found and the lessons they left |
| [The tray icon by the clock](taskbar-icon.md) | How setup's box keeps the icon next to the clock, and its limits |

The headline accuracy figures, with their caveats, are in [`ACCURACY.md`](../ACCURACY.md). The committed baselines are the JSON reports in
[`docs/eval/`](../eval/README.md); every number here that comes from one of them names it.

## How sure each claim is

Each finding carries a confidence:

- **High:** read from a primary source (an API response, a licence file, a paper's table) or measured on at least two corpora with an
  interval that settles it.
- **Medium:** stated consistently by documentation, or measured on one corpus, or a reading of a measurement rather than the measurement.
- **Low:** an inference, a single secondary source, or engineering judgement.

## Rules every experiment here followed

- **The bar is written before the run.** Each experiment fixed what would count as a win before any number existed, and is judged against
  that bar, in words. A result that misses its bar is not adopted because it looks close.
- **Two corpora or it did not happen.** A detection change must hold on at least two independent corpora (for key, GiantSteps+ and GTZAN; for
  tempo, GTZAN and Ballroom or GiantSteps Tempo). A small private set of songs is a veto and a smoke test, never the only basis.
- **Like for like.** A comparison runs the same settings on the same build; `--compare` warns when a report's settings differ from its
  baseline's. Changing one setting changes when the key is analysed, which can move a borderline track.
- **Detection must not move unless the change is about detection.** A change to the panel, the chords or the beat is checked to leave every
  key and tempo reading of GiantSteps+ and GTZAN identical, field by field.
- **What it cannot show** is written beside every result: the corpus's genre, its clip length, whether a model may have trained on it.
