# TrayKey.Core

**Depends on nothing.** No NAudio, no ONNX Runtime, no WinForms. This constraint is the
architecture; everything else follows from it.

- **Interfaces:** `IKeyDetector`, `ITempoDetector` - one window of mono audio in, a full score
  distribution out (`KeyScores` over 24 keys, `TempoScores` over a 40-240 BPM grid).
- **Listening:** `ListeningBuffer` (the rolling window; empties itself and starts a new
  *segment* at a pause, gap or silence, unless a media session says the track carries on) and
  `LiveAnalyzer` (reads the window, runs the detectors, feeds the trackers; the host supplies the
  clock). `AudioReplay` (in `TrayKey.Evaluation`) drives the same
  pair on a simulated clock for files and tests. A host sleeps with `LiveAnalyzer.WaitUntilDueAsync`:
  on a timer while music plays, and on the buffer alone, with no timer, while nothing plays.
- **Media sessions:** `TrackFollower` (a new track the player announces starts a new segment) and
  `InaudiblePlaybackWatch` (a player that says it plays while nothing is heard is reported by name,
  `PlayerNames`), both over `IMediaSessionSource`, so both are tested with a fake.
- **Smoothing:** `KeyTracker` and `TempoTracker`, over a shared `DecayingEvidence`
  accumulator - time-based decay, warm-up without hysteresis, hysteresis once settled (for the key,
  a lead that grows with how much the latest reading resembles the evidence).
  Confidence is agreement across readings, never a detector's raw score.
- **The microphone's stage:** `MicrophoneLevel` sits between a microphone and the buffer. It gates what is not sound and brings what is to a
  level the key models read well. A frame counts as sound only if it is above a fixed gate *and* something stands clearly above the room's own
  sound, which `RoomFloor` learns per frequency (the least power over the last few seconds, after R. Martin's minimum statistics): a fan or a
  room's hiss never does, so a quiet room reads as silence and the panel says nothing heard. `RealFft` is the small transform it needs.
  Its constants are `MicrophoneLevelOptions`, each with where its value came from.
- **A track's key and tempo:** `DisplayTally` keeps the key a track was shown in longest and the time-weighted median of its tempo; `TrackHistory`
  (the recent list) and `ReplayStatistics` (the evaluation's score) share it, so an outro in another key does not rename a song.
- **Comparing keys and tempos:** `KeyNotation` (parses keys the way people write them), `KeyComparison` / `TempoComparison`
  (MIREX scores). Reading labelled tracks, replaying files and scoring runs is `TrayKey.Evaluation`'s.

## Folders

The namespace of a file is `TrayKey.Core` and its folder (the build enforces it). The projects that use Core import the folders they
need with `Using` items in their project file; Core's own files import the folders they use.

| Folder | What is in it |
|---|---|
| `Music` | keys and their names and notation, the comparisons that score a key or a tempo, BPM ranges |
| `Analysis` | the detector interfaces and what they return, the live analyzer, the live notes and pulse, loudness, peaks, beat replay, statistics, timestamps |
| `Song` | the whole-song analysis (`SongAnalyzer`) and what it finds: key sections, chord segments, the waveform, the notes timeline |
| `Tracking` | the key and tempo trackers and the evidence they decay, certainty, tempo adjustment and display, following a track and the player |
| `Buffers` | the listening buffer and the sample ring buffer |
| `Media` | the now-playing description and the media-session source, player names |
| `Logging` | the diagnostics log interface, the report, the rolling file log |

Because it is pure logic over value types, it is the most heavily unit-tested project and
needs neither audio hardware nor a model file.
