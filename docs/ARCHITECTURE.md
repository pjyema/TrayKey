# Architecture

How TrayKey is put together, and why. It is a Windows 11 tray app (C# on .NET 10, WinForms) that listens to what the PC plays, or to the
microphone, and shows the musical key and the BPM. Everything runs on the machine: no network, no telemetry, no account (one optional part, the update checker, is the exception and is described below).

[`CLAUDE.md`](../CLAUDE.md) has the rules and the commands; each project's own `CLAUDE.md` holds the gotchas that will bite you there, and its
`README.md` says what is in it. This file is the map.

## The projects

```mermaid
graph TD
    Tray[TrayKey.Tray<br/>WinForms UI, the app]
    Cli[TrayKey.Cli<br/>console harness]
    Audio[TrayKey.Audio<br/>WASAPI capture, media sessions]
    Key[TrayKey.KeyDetection<br/>own networks, S-KEY, madmom, chroma]
    Tempo[TrayKey.TempoDetection<br/>pulse, beat networks]
    Chord[TrayKey.ChordDetection<br/>madmom chord network]
    Eval[TrayKey.Evaluation<br/>replay and scoring]
    Updates[TrayKey.Updates<br/>optional: asks GitHub for the latest release<br/>and, when asked, downloads it]
    Core[TrayKey.Core<br/>depends on nothing]
    Tray --> Audio
    Tray --> Key
    Tray --> Tempo
    Tray --> Chord
    Tray --> Core
    Cli --> Audio
    Cli --> Key
    Cli --> Tempo
    Cli --> Chord
    Cli --> Eval
    Cli --> Core
    Audio --> Core
    Key --> Core
    Tempo --> Core
    Chord --> Core
    Chord --> Key
    Eval --> Core
    Updates --> Core
    Tray -. "loads by path, if the file is there" .-> Updates
```

`tests/TrayKey.Tests` covers the pipeline and references everything but the tray; `tests/TrayKey.Tray.Tests` covers the tray. These rules are
tests (`ArchitectureTests`), so they cannot rot:

- **`TrayKey.Core` depends on nothing**: no NAudio, no ONNX Runtime, no WinForms. It holds the interfaces (`IKeyDetector`, `ITempoDetector`), the
  value types, the buffers, the smoothing and the listening loop. Because it is pure logic over value types it is the most tested project and needs
  neither a sound card nor a model.
- **Only the tray draws windows.** The console harness running the whole pipeline with no UI assembly loaded is the standing proof.
- **The code that judges the program is not part of it.** `TrayKey.Evaluation` (scoring keys, tempos and
  beats, comparing runs) is used by the console harness and the tests only, and references Core and nothing else. The replay itself (`AudioReplay`, files on a simulated clock) lives
  in Core, beside `LiveAnalyzer`, so the song analysis can use it.
- **Detectors are swappable by construction.** TrayKey's own networks, S-KEY, madmom's network, the fusion of the last two and the chroma-template detector all sit behind
  `IKeyDetector`; tests use a fake. Everything downstream of capture takes `float[]`, so only audio capture needs hardware.

- **The only code that may reach the network is `TrayKey.Updates`, and it is optional.** Its checker makes one HTTPS GET to GitHub's "latest release" endpoint; its
  downloader, only when the person clicks *Install update* in the update window, fetches that release's `SHA256SUMS.txt` and setup program and keeps the setup only if the
  hashes agree. Nothing else in the solution may name a networking API (`NetworkIsolationTests`). Its contract (`IUpdateChecker`, `IUpdateDownloader`, the SemVer comparison,
  the release links and how they are checked) is in Core so the tray never references it: the tray loads `TrayKey.Updates.dll` by full path from its own folder, if the installer's unticked box put it there, and
  otherwise has no update menu item, setting or network code. The release workflow stages the DLL outside the app folder, so the portable ZIP never has it.

## The listening loop

One loop, in Core, minus the clock. Every host (the tray, the console tool, the file replay, the tests) drives that one class and never forks it.

```text
capture ──► ListeningBuffer ──► LiveAnalyzer.Analyze(now) ──► KeyTracker / TempoTracker ──► reading ──► host
(device)    (rolling window,     (reads the window, runs       (smoothing: evidence decays    (a panel,
             segments)            the detectors)                with time, hysteresis)          a console line)
```

- **Capture** (`TrayKey.Audio`) appends mono float at 22,050 Hz, with the time each block was recorded, to a `ListeningBuffer`.
- **The buffer** keeps the last seconds of audio. At a pause, a gap, or sound after more than a second of silence it empties itself and starts a new
  *segment*, because audio on either side of one is not one piece of music, unless a media session says the track carries on. While nothing plays,
  loopback delivers no packets at all, so a host sleeps on the buffer and no timer runs.
- **`LiveAnalyzer`** is called by the host whenever the previous reading's `NextAnalysisDelay` says to: on a timer while music plays, on the buffer
  alone while it does not. It reads a window of *music* (the audible blocks, joined, for the key; the window of time for the tempo, since a beat needs
  real time), runs the detectors, and feeds the trackers.
- **The trackers** (`KeyTracker`, `TempoTracker`) turn many detector readings into what is shown: confidence is agreement across readings, never a
  detector's own score, and a settled answer is held steady rather than flickering between related keys. A settled key gives way to another
  the sooner the less the latest reading resembles the evidence, so a new song nobody announced shows without waiting for the old one to fade.
- **Media sessions** (`MediaSessionWatcher` in Audio, `TrackFollower` in Core) tell the loop when a player moves to a different track, so the old key
  leaves at once and the new one starts from nothing, even with no gap. `TrackHistory` joins what was announced to what was heard, and files each
  track with the key it was in longest (`DisplayTally`, the same definition the evaluation scores).

### Two sources

The loop listens to this PC's sound (WASAPI loopback, shared mode, the default output, followed across device changes by `CaptureSupervisor`), or,
while the person has the switch on, to the default microphone. Either can be a device the person chose in the tray menu instead of Windows' default
(`CaptureSupervisor.ChooseDeviceAsync`, by endpoint ID); a chosen device that is unplugged is replaced by the default until it is back. The microphone's audio goes through `MicrophoneLevel` before it reaches the buffer: a
gate and `RoomFloor` (which learns what a room sounds like, frequency by frequency, so a fan or a hiss reads as silence) and a slow gain that brings
music to a level the key models read well. Nothing after the buffer changes. Media sessions describe the PC's player, so they are followed only for
the PC's sound. The microphone is open only while the switch is on, what it hears is analysed in memory, and it is never recorded, stored or sent.

## Detection

- **Key:** TrayKey's own networks, one ONNX model that holds two networks, their front ends and their fusion (`TrayKeyOnnxKeyDetector`; trained by
  `tools/models/train-key`). Without that file, S-KEY (an ONNX model, MIT) fused with madmom's key network (also ONNX, non-commercial licence) by
  `FusedKeyDetector.Default`; without madmom's file too, S-KEY alone; without S-KEY, a chroma-template detector (shown as "basic"). `KeyDetectorFactory` chooses, and the tray
  and the console tool both call it.
- **Tempo:** spectral-flux pulse analysis over a 40-240 BPM grid. madmom's online beat networks, ported to C#, drive the key tile's beat light.
- **Models** come from `models/fetch-models.ps1` (each file pinned by SHA-256) or ship inside the release. `ModelLocator` looks in
  `TRAYKEY_MODELS`, then beside the executable, then in a source checkout's `models` folder, and `KnownModels` refuses any file whose hash is not the
  expected one: a planted model is never loaded. ONNX Runtime's own telemetry is switched off before the first session is made.
- A change to detection is never made blind: it is run on two public corpora against the committed baselines in `docs/eval/` (the `eval` skill).

## A whole song

Besides listening, the app can analyse one file from start to end. `traykey --analyse` and the tray's `AnalysisHost` (the *Analyse a song…*
window) both call `SongAnalyzer.Analyze` in Core, so the two show the same numbers.

- **One decode**, at 22,050 Hz, mono, into one `float[]`; nothing else reads the file.
- **Stages in parallel**, each with its own detectors from the `parts` factory (detectors keep state, so none is shared):
  - `AudioReplay` with `TrackContinuity.Playing`, so a rest inside the song is a rest and not the end of the music; `DisplayTally` summarises its
    readings into the key, the BPM and the `KeySections`;
  - `BeatReplay`, for the beats;
  - `ChordOffline`, madmom's chord network over the whole file (the live panel never runs it);
  - `Waveform` and `NotesTimeline`, for the overview and the notes.

  The chords are the one exception to "independent": the network runs beside the rest, but the chords are cut into segments after the beats are known, so each change can be put on a beat (a change within 0.12 s of a beat or half beat moves onto it), a change is placed 0.05 s earlier and a chord must last 0.5 s. The model's probability for each chord is kept, and a chord under half of it is marked unsure; the model knows only major and minor, and its input is neither lifted in level nor corrected for tuning.
- **The result is a `SongReport`**, which keeps no samples: the window holds the report, never the audio.

The window then works on that report, never on the samples:

- **`AnalysisLayout`** works every rectangle of the window out from its client size, the DPI and the sizes text decides (pure, tested at three scales); a layout runs on a new state, a resize or a DPI change, never on a frame.
- **`TempoMap`** (Core) turns the tempo curve into what is shown: folded into the headline's octave, held until a change lasts, a stretch the beats disagree with marked unsure. It changes what is shown, never what is detected.
- **`SongPulse`** (Core) is the live pulse made from a finished analysis: the beats and outline a report keeps, timed on the caller's clock for the key tile's light while the song plays.
- **`BarGrid`** (Core) is the one rule for where bars fall (beats per bar, counted from the first beat); the timeline's ruler reads it.

- **`TimelineGeometry`** is the chord timeline's arithmetic (time to pixel, hit-test, zoom about the pointer); the views paint only what is in view, so a 30-minute song is never a wide bitmap.
- **Playback** is `IFilePlayback` (Core), played by `FilePlayback` (Audio, NAudio's `WasapiPlayer`) and driven from the UI thread. The window raises `PlayingChanged`; the tray's `PlaybackHold` holds listening while a song plays,
  apart from the person's own Pause.
- **Opening a file** has four ways in (menu, command line, a second copy through a message-only window, a drop) and one door, `AnalysisHost.Open`; Explorer's *Open with* is the installer's registry entries.

The live loop is not changed by any of this: `LiveAnalyzer` gives the same readings it always did.

## A folder of songs, and their tags

*Analyse a folder…* finds the key and BPM of every song in a folder and can write them into the files' tags. Two parts, neither
knowing the other's work:

- **Finding them** is the song window's first stage and nothing more: `BatchRunner` (Tray) reads each file through the same `AnalysisEngine` and calls
  `SongAnalyzer.AnalyzeKeyAndTempo`, which `Analyze` runs first too, so the two windows cannot disagree about a file. Several files run at once on
  pool threads; `BatchHost` keeps the one window and the one job, and results reach the window by posts to the UI thread.
- **Writing them** is `TagWriter` (Audio, `Tags/`, with TagLibSharp behind it), called only by the window's *Write tags* button and only with values
  shown without a `?` (`BatchTags`). It never edits a song: it copies it beside itself, tags the copy, flushes it, and swaps it in (`File.Replace`,
  with a backup until the swap is done) only if `TagSnapshot`, which reads both files' structure without the tag library, finds nothing
  changed but the two tags. Every failure is an outcome of that one file (`TagWriteOutcome`), and the original stays byte for byte.

## The tray

| Folder | What is in it |
|---|---|
| `App` | the application context, the listener host (the capture and analysis loops, media sessions), settings and their store, startup registration, the icon |
| `Flyout` | the panel: the key tile, the notes view, the track list, the notices, the pinned-panel move |
| `Widgets` | the shared controls of the design system (buttons, switches, choice boxes, cards, rows, the thin scroll bar and viewport) |
| `Styling` | the palette tokens, spacing, radii, type, colour maths, window-manager settings, and `Reveal` (windows are shown cloaked and uncloaked once painted) |
| `Animation` | the frame clock, easing, the tile's light, the pulse driver, the panel's rise |
| `Preferences` | the Settings window |
| `Analysis` | the song analysis window and `AnalysisHost`, which keeps the one window and the one analysis running behind it |
| `Batch` | the folder window and `BatchHost`, which keeps it and the one job behind it: finding the songs, analysing them, writing their tags |
| `Onboarding` | the welcome window and its first page's live hero |
| `Shell` | the tray menu, the toast, notifications, shell launches |
| `Updating` | the optional update check and install: loads `TrayKey.Updates.dll` by path when it is there, schedules the look on a one-shot timer, tells the menu and the toast, asks in its own window (`UpdateWindow`, kept by `UpdateHost`) and starts Setup once the download is checked |
| `Hotkeys` | global hotkeys |
| `Localization` | display text, the app's languages, notices, notation and language choices |
| `Platform` | every native call, one class per DLL |
| `Tools` | the developer tools inside the exe (see below) |

### Threads, and what runs while nothing moves

- **The UI thread** owns every control. Readings from other threads reach it only through `UiThread.Post` (which keeps the UI culture).
- **The capture thread** is NAudio's: it appends to the buffer and does nothing else.
- **The analysis loop and the live-notes loop** run on thread-pool threads (`ListenerHost`), the second only while the panel or the welcome wants
  the notes. The pulse is read on the frame clock, with no thread of its own.
- **The frame thread** exists only while something moves: it waits on the display's compositor clock and posts one coalesced frame to a
  message-only window that steps the views on the UI thread. A hidden panel, or one where nothing moves, has no thread and no timer. Motion obeys
  the person's *Animate* setting and Windows' *Animation effects*, and comes from elapsed time, never from counting ticks, so the display's rate
  (120 a second on a 120 Hz screen; 60 on Windows' energy saver) changes smoothness and nothing else.
- Idle means idle: while the panel and the welcome are hidden, listening itself continues and nothing else does.

### The design system

Colours are tokens of `ThemePalette` (dark, light and high contrast, from Windows' own settings and system colours), never literals; sizes are in
logical pixels, converted to the screen's DPI once, where a control lays out or paints; type has five roles. Controls paint from the palette they are
handed. `check-style.ps1` fails a colour made outside `Styling`, `TileLight` and `Tools`.

### Words

Every word a person reads is a resource (`Resources/Strings.resx`, English; `Strings.es.resx`, Spanish; `Strings.qps-ploc.resx`, a generated
pseudo-locale that makes layout bugs visible). A window sets all its words in `ApplyText()`, again on a language change, so a language switches at once
with nothing to restart. A language is a neutral tag (`es`, never `es-ES`). Key names are Core's table (`KeyNames`), because they are a convention of
the language, not a string. The log, `--self-test`, the diagnostics, the settings file, the README and the release notes stay English.

### Settings

`%LOCALAPPDATA%\TrayKey\settings.json`, one JSON object read field by field (a bad value costs that setting and nothing else), saved by writing
a temporary file and moving it over the real one. A change is a function of the latest settings, never a whole new set, so the menu, Settings and the
welcome cannot undo each other. The microphone switch is never stored: the app always starts on this PC's sound. The devices chosen for the two
sources are (`OutputDevice`, `InputDevice`: endpoint ID and name, `null` for Windows' default).

## Developer tools inside the exe

They need the real executable's manifest and DPI mode, so they are modes of `TrayKey.exe` and are documented in `SECURITY.md`:

| Flag | What it does |
|---|---|
| `--self-test` | proves a copy works as unpacked: models load, the detectors run on synthesised music, the panel builds off screen, and the process holds no socket |
| `--snapshots <dir> --theme ...` | the UI as PNGs on a plain backdrop; flashes windows |
| `--motion <dir> --theme ...` | frames a second, CPU and where a frame's time goes, with the beat light on and off |
| `--update-from <folder>` | beta builds only: reads updates from a folder of release files instead of GitHub, to try a whole update in Windows Sandbox |
| `--opening <dir> --theme ...` | films how the panel, Settings and the welcome open, and reports any picture that shows something that is not the window |

`TrayKey.Cli` (`traykey`) is the console harness: live key and BPM, `--file` to replay a file, `--eval` to score a labelled folder or a manifest
against ground truth, `--pool` to pool intervals over several corpora, and the microphone's flags (`--mic`, `--levels`, `--as-microphone`).

## Testing

- `dotnet test` passes with no audio device and with no model: tests that need `skey.onnx` skip themselves. The Windows forms the tray tests create
  are meant to be shown off screen and invisible, but a run on a machine in use has flashed the screen and frozen input: that suite runs on a machine nobody is using
  (`check-all.ps1 -SkipTray` leaves it out elsewhere). They are in the `Windows` collection (the forced theme is process-wide), and a test that expects motion gives the frame
  clock a time it steps by hand.
- Fixtures are synthesised at test time (chord progressions in known keys, click tracks at exact tempos); the only recorded data are labels and numbers
  (`ListeningLogFixtures`, `Fixtures/*.json`), never audio.
- No test opens a microphone (the one hardware test needs `TRAYKEY_MICROPHONE_TESTS=1`), registers the real hotkey, or sleeps on the wall clock
  when it can step a clock instead.
- What only a real machine can check (sleep, devices, players, Windows' settings) is the list in [`TESTING.md`](TESTING.md).

## Releasing

`tools/release/build-release.ps1` publishes a self-contained build, runs `--self-test` on it, and makes the portable ZIP and the installer with
`SHA256SUMS.txt`. The procedure is in [`RELEASING.md`](RELEASING.md). No code signing and no Store: the SmartScreen prompt is expected.
