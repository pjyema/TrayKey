# CLAUDE.md — TrayKey.Core

Module notes for `TrayKey.Core`. The [root CLAUDE.md](../../CLAUDE.md) has the architecture rules, commands and conventions.

## Gotchas

- **Loopback emits no callbacks while nothing plays,** so a pause looks like audio not arriving. `ListeningBuffer` turns that (and sound after more than a second of silence)
  into a new *segment*: it empties itself, bumps `Segment`, and the analyzer resets the smoothing. Do not add a polling loop: while nothing plays a host sleeps on
  `WaitForAudioAsync` (via `LiveAnalyzer.WaitUntilDueAsync`), and only *audible* sound wakes it, because a player that holds its stream open sends silent blocks every few
  milliseconds.
- **A media session outranks the audio for track changes.** `TrackFollower` starts a segment when a session starts *playing* a different track, the only way to hear a change
  with no gap. It never resets on a pause, a seek or repeated metadata (`TrackChangeDetector`), and it tells the buffer what the session says (`Continuity`): *paused*
  on the track, or *playing* it (a silence is a rest in it and the session will announce the next track). With either, a gap or silence is not a boundary; with `None`
  the silence and gap rules are all there is, so a rest inside a slow piece starts the analysis over. While a session says *playing*, sound from an app with no session is
  taken as that track.
- **Silence inside a track a session plays is neither time nor evidence.** The key detector reads a window of *music* (`ReadMostRecent`'s second span: only the audible blocks,
  joined) because S-KEY misreads a window that is mostly zeros; the trackers' clock is the music heard (`WindowRead.AudibleSamples`), which stands still through a rest, so
  a rest neither decays the chords before it nor counts as new audio. Tempo keeps the window of time, since a beat needs real time.
- **A rest is `Quiet`, not `Idle`.** With a session playing the track, a silent moment while a key or tempo is held is `ListeningState.Quiet`: shown as listening, nothing added.
  With nothing held, no session or a paused one, it is `Idle`. The wait during a rest sleeps on the audio with no timer, and ends at a restart.
- **A restart someone asked for ends the analyzer's wait; one the audio shows does not.** `StartNewSegment` (a track announced, another device) completes `WaitForRestartAsync`,
  so the old key leaves the screen at once. The restart counts as answered when the window is next read, so `LiveAnalyzer` must stay the only caller of `ReadMostRecent`;
  everything else reads through `CopyRecentMusic` or `CopySince`, which answer no restart (`ReadingTheNotes_NeverAnswersARestart` protects this). `AudioReplay`
  (in Core, beside `LiveAnalyzer`) copies the rule by hand: change both together.
- **"Is anything heard?" is `WaitForSoundAsync(since)`, not `IsIdle`.** A new segment resets the trailing-silence count, so right after a track change the buffer is briefly
  "not idle" with nothing heard. `InaudiblePlaybackWatch` asks for sound after the moment the player said it plays, and never runs its continuation inline: it holds its own
  lock while it asks, and `Append` holds the buffer's.
- **Every sample has a number and a time, on two clocks that are not interchangeable.** `SamplesAppended` counts every sample given, silence included, across segments;
  `CopySince` returns the samples after a number and `TimeOf(number)` its time on the capture's QPC clock (100 ns units; `null` for a block with no time or one forgotten).
  The arrival time (`Environment.TickCount64`, steps of 15.6 ms) is what the gap and silence rules read; the QPC time is what a light is timed by.
- **The pulse is read by sample number and drawn on the capture's clock.** `LivePulse` runs on the panel's frame clock, with no thread or timer of its own, and answers
  `PulseState` with QPC times. It starts over on a new segment and on a hole (`CopySince`'s `First` after the sample asked for), and never answers a restart. A follower's
  `BeatSamples` count from the first sample it was given since its last reset; `LivePulse` adds where that was. Samples with no QPC time (a file) give no pulse.
- **`BeatReplay` stamps its samples with a clock that does not start at 0** and reads the beats back off it. The follower is given no range from the tempo shown: a range round
  the app's tempo costs 3 to 18 points of CMLt, since that tempo is an octave out or worse on 8 % of tracks.
- **A key's name is a language's convention, so it is Core's table and not a resource.** `KeyNames.Name(key, KeyNameLanguage)` gives a `KeyName` in parts and in the forms a person
  meets it in (`Display`, `Plain` for the clipboard, `Spoken` for a screen reader, `InSentence`). The spelling is `KeyNames`' in every language and follows the `Accidentals` setting (Automatic: F♯ major is "Fa♯ mayor", never
  "Sol♭ mayor"; Flats writes "Sol♭ mayor"; Sharps writes every black key with a sharp). Codes (the tile, Camelot, Open Key) are not names. `KeyNames.Musical` is English, byte for byte what the app always wrote.
- **`MicrophoneLevel` sits between a microphone and the buffer and nowhere else.** It works in fixed 10 ms frames, so its output does not depend on the block sizes it is given, and it returns only
  whole frames: the samples it holds back are stamped with the earlier time they were recorded at. Its gate, target and rates are `MicrophoneLevelOptions`, each with where its value came from. A sample that is not a number (a driver glitch) leaves it as 0, in the hangover too.
- **A room is silence because of its floor, not the gate.** `RoomFloor` learns each frequency's least power over 5 s (minimum statistics) and a frame counts as sound only if
  something stands 10 dB above it over 5 % of the band and has done so for 2 s (`SustainSeconds`, not asked of sound that follows music): a fixed gate cannot tell a fan from quiet music, steady
  sound at any level never exceeds its own floor, and a room's passing events (a dish, a door) are over before the wait. Talk that goes on, or a room with a steady tonal hum, still passes (a limit):
  real rooms (DEMAND) settle a key in 14 of 60 cuts, from 51 with 1 % and no wait, and every stricter setting measured cost music accuracy (the options' comments have the numbers).
- **A track keeps what the evaluation scores: the key shown longest and the typical tempo (the time-weighted median), through `DisplayTally`.** `ReplayStatistics` and `TrackHistory` share it, so
  change one and you change both. `TrackHistory` counts the time between readings (at most 10 s, so a sleep is not music) and keeps the latest provisional estimate only while nothing is settled.
- **`SongAnalyzer` is the same loop, not a second one.** Its key and BPM come from `AudioReplay` with `TrackContinuity.Playing`, tallied as `ReplayStatistics` tallies a
  replay, so `--analyse` must equal `--file --session` on any song. Its stages (key and tempo, beats, chords, waveform and notes) run on the thread pool, each with the detectors of its own
  from one call of the `parts` factory; nothing runs before or after the call. One linked token stops them: the replays and `ChordOffline.Scores` look at it every second of audio (or
  every batch of windows), and a stage that fails cancels the others and its exception is the one thrown. Progress is `SongProgress(Stage, Finished)`: every stage that will run is reported started up front (the notes last, so a host that sees them has seen them all), each reported finished from its own thread (one report at a time, under a lock), then `Done`; what a stage computes never depends on it.
- **A chord's boundaries come from `ChordOptions`, measured on GuitarSet (`docs/research/chords.md`, "Where a change is drawn, and the shortest chord").** Frame `k` is centred on `k * 0.1` s, so the path's change at frame `k`
  lies half a frame earlier than `k * 0.1`: `ChordSegments.FromPath` draws it at `k * 0.1 - 0.05` (held between 0 and the song's length; the song's own start and end stay put), and a stretch under 0.5 s is
  given to its longer neighbour. Both raised the major-minor score with an interval that excludes zero, and together 0.772 to 0.775. A cost on changing chord in the CRF's Viterbi (`-1` to `4`) was tried
  and dropped: none had an interval that excluded zero in its favour. `FromPath`'s own defaults are the raw geometry (no shift); `ChordOptions.Default` is what the analysis uses, so a test of `FromPath` that wants the app's
  behaviour must pass it.
- **A chord change is put on the beat by snapping, after the beats are known (`ChordOptions.Beats`, `ChordBeats`; `docs/research/chords.md`, "Where a change is drawn, and the shortest chord").** `SongAnalyzer`'s chord stage
  runs the network beside the other stages and `Chords(...)` decodes and cuts segments only after `Wait(stages)`, so the chord stage is the one stage that reads another's result (the beats); it is
  still reported finished when its scores are done, which keeps the window's chips as they were. Each boundary within 0.12 s of a beat or half beat moves onto it (`ChordSegments.FromPath`'s `snapTo`),
  a segment left with no length is dropped and equal neighbours are joined; with fewer than 8 beats, or no follower, nothing moves. Constraining the Viterbi to half beats or whole beats was measured
  and dropped (whole beats lowered majmin by 0.011), so `ChordOffline.Decode` knows nothing of beats; do not add it back without a new measurement.
- **A chord's certainty is the CRF's own probability, and `ChordSegments.UnsureBelow` (0.5) is measured (`docs/research/chords.md`, "How sure each chord is").** `ChordOffline.Posteriors` is the forward-backward
  pass over the potentials `Decode` reads, so the two must change together; it reads the scores and never moves the path. `ChordSegments.FromPath` gives a segment the mean, over the frames of its run, of the
  probability of the chord it ended up as (a fold's frames count with the taker's chord, two stretches a snap joined are averaged over both, and with no posteriors every segment has 1). `ChordSegment.Unsure` is `Confidence < UnsureBelow`: on GuitarSet a chord under 0.5 was right 31 % of the time and one at or over it 81 %, by a rule fixed before the run
  (`ChordCertainty.UnsureBelow` in Evaluation); 8 % of GuitarSet's time and 1.5 % of 28 full songs' is unsure. `ChordSegment` is a record, so two segments that differ only in certainty are not equal.
- **Two rules tidy the chords after the shortest-chord fold, the shift and the snap, on the finished segments (`SongAnalyzer.Chords`; `docs/research/chords.md`, "Chords split in two modes").**
  `ChordModePairs` first: neighbours of one root in two modes, together at most 4.5 s with one under 1.5 s, become one stretch of the mode the whole file has at least twice as much of (the network hears a chord's third late, so a
  minor chord comes out as its major and then itself; `--chord-pairs`, 0 is off). Then `ChordRareFold`: a chord of under 1.5 s, at most 0.4 of a longer neighbour's stretch and at most 0.35 of its time in the file, that is the neighbour's relative
  (major three semitones above the minor) or parallel, goes to that neighbour (`--chord-fold`, `--chord-fold-share`, `--chord-fold-length`). **The order matters:** a chord that was split looks rare, and the fold alone took real chords (a vi after a I) for
  slips. What the network says about one frame (confidence, margin, side) was right about as often as wrong; only the song's own chord totals separated them (+0.0052 on GuitarSet with the two together, eight tracks up, none down). The winner of a pair keeps
  its confidence, a fold's neighbour keeps its own, and two stretches of one chord that meet are one (averaged over their lengths). The 28-song and chart checks are measures of agreement with a simplified chart, not of truth.
- **`SongPulse` is the live pulse made from a finished analysis:** the beats and outline a report keeps, as the `PulseState` the tile's light reads while the song plays. It is made once per report (its loud level, the 90th percentile of the swing over each half second, is worked out then, not per frame), `At(position, nowTicks, segment)` times the last two beats and the next two on the caller's clock, and it gives `null` with fewer than two beats. It reads no samples.
- **`TempoMap` changes what is shown, never what is detected.** The curve's readings (every 2.5 s, then 5 s, from about 6 s) jump between octaves and wobble: `From` folds each into a window of ratio 1.41 either side of the headline, holds a tempo until a change stays 4 % away for 10 s (the step begins where the change did), merges neighbours within 2 %, leaves no step across a gap over 10 s, and marks a stretch unsure where the beats' own tempo (median gap of the beats within 4 s either side) is more than 10 % off for 20 s (shorter or closer is the beat tracker flickering: measured). `Steady` is one step, unsure stretches included, covering 90 % of the time with readings. The constants are in `TempoMap` with their reasons; measured on 60 GiantSteps Tempo clips and 28 whole songs, so change them only with a new measurement.
- **`KeySections` is fitted, not designed:** switch cost 20 nats, 30 s shortest, relative keys joined (`docs/research/key.md`, "Key sections in the song window"). It reads the replay's raw
  probabilities (`Reading.KeyRaw`), so it needs no second pass of the model; change the constants only with `--sections-eval --splices`.
  **A section starts where the readings say the key changed, not at the reading that first named it (`KeyBoundaryFit`):** a reading is stamped with the end of its 15 s window, so the
  first one to name the new key is 9 to 15 s late. After the sections are decided (keys and count untouched) each boundary is moved to the time that makes the readings within 40 s likeliest
  if a window ending at `t` holds `(t - c) / w` of new music, each key counted with its relative. 190 spliced songs: error 8.7 s late to 0.4 s early (mean absolute 3.2 s); six songs with
  a change heard by ear: within 0.4 to 6 s (`docs/research/key.md`, "Key sections in the song window"). `--sections-eval --splices` now scores the signed error.
- **`KeyTracker` and `TempoTracker` defaults are fitted to two logged sessions** (`ListeningLogFixtures.cs` in `tests/TrayKey.Tests`). A change to the accumulation or
  hysteresis defaults that makes those real-music sessions display worse is wrong, even if it looks fine on synthetic fixtures. The lead a settled key's challenger needs
  (`LikenessSlope`, `LikenessOffset`) was fitted on training songs and confirmed on others (`docs/research/key.md`, "Track changes"): change it only with the same measurement.
