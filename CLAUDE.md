# CLAUDE.md

The rules and commands that hold for every change, for people and for coding assistants alike; procedures live in
`.claude/skills`. Keep this file under 120 lines. Gotchas that belong to one project live in that project's own `CLAUDE.md`;
notes that belong to one machine or one person go in an untracked `CLAUDE.local.md`.

## What this is

A Windows 11 system-tray app (C# on .NET 10, WinForms) that listens to system audio through WASAPI loopback and shows
the live musical key and BPM. The key comes from TrayKey's own networks (`TrayKeyOnnxKeyDetector`); without
their file the app runs madmom's key network, and without that a chroma-template fallback (shown as "basic"). S-KEY and madmom's chord network are only for comparing: no release carries them. BPM comes from
spectral-flux pulse analysis; madmom's online beat networks, ported to C#, drive the key tile's beat light. It also
follows media sessions (now playing, recent tracks), and a switch makes it listen to the microphone instead of the PC's sound.
Everything runs on the machine: no network, no telemetry, no account, bar one optional installer part that checks GitHub for a newer version and, only when asked, downloads it.

Projects (`src/`): `Core` (interfaces, value types, buffers, smoothing, the listening loop), `Audio` (WASAPI capture),
`KeyDetection`, `TempoDetection`, `ChordDetection` (TrayKey's own chord network, for whole files), `Evaluation` (replaying and scoring runs, used only by the CLI and the tests), `Tray` (the
WinForms UI), `Cli` (console harness), `Updates` (the optional update checker: the only code that may touch the network). Tests are in `tests/`. How they fit together: `docs/ARCHITECTURE.md`; how the code
is written: `docs/CODE_STYLE.md`; how a change is made: `CONTRIBUTING.md`.

## Where things live

- **Root:** the solution and build settings, `README`, `CONTRIBUTING`, `SECURITY`, licences. There is no changelog: release notes are
  written on the release page.
- **`docs/`:** how it works now (`ARCHITECTURE`, `CODE_STYLE`, `SETUP`, `TESTING` with the hand checks, `RELEASING`, `LICENSES`), the
  baselines in `eval/`, the README's pictures in `images/`. **`docs/research/`:** what was measured behind each default, by topic, with no dates or
  plan codes; a new verdict goes on its topic's page.
- **`tools/`:** the gate (`check-*.ps1`), `release/`, `datasets/` (corpora, outside the repo), `models/`, `research/` (Python), `l10n/`,
  `icon/`, `installer/`. **`installer/`:** the Inno Setup script.
- **Ignored output:** `artifacts/` (release builds), `TestResults/` (scratch). `models/` holds the fetched weights (only its script and
  README are tracked).

## Architecture rules

- **`TrayKey.Core` depends on nothing**: no NAudio, no ONNX Runtime, no WinForms. It holds the interfaces
  (`IKeyDetector`, `ITempoDetector`), the value types, the buffers and the smoothing layer.
- **The listening loop lives in Core, minus the clock.** Capture appends to a `ListeningBuffer`; a host calls
  `LiveAnalyzer.Analyze(now)` whenever the previous reading's `NextAnalysisDelay` says to. The CLI, the tray app, the file
  replay and the tests all drive that one class. Never fork the loop per host.
- **UI lives only in `TrayKey.Tray`.** The CLI running the whole pipeline with no UI assembly loaded is the standing
  proof that this holds.
- **Detectors are swappable by construction.** TrayKey's own, the S-KEY, madmom, fused and chroma detectors all sit behind
  `IKeyDetector`; tests use a fake.
- **Every module is testable alone.** Audio capture is the only part that needs hardware; everything downstream takes
  `float[]`.
- **Idle means idle.** The app is event-driven: while the panel and the welcome window are hidden, or nothing moves, no
  animation timer or frame thread runs (listening itself continues). Anything that moves obeys the *Animate* setting and
  Windows' animation setting.

## Prerequisites and commands

.NET SDK 10.0.404 or later (`global.json`) and Windows 11 (loopback capture needs a real audio endpoint). In Git Bash
`dotnet` may not be on `PATH`. Full setup and every dependency: `docs/SETUP.md`.

```powershell
pwsh models/fetch-models.ps1                  # once: TrayKey's own networks, madmom's and S-KEY, each pinned by SHA-256
dotnet build                                  # all projects; warnings are errors (analyzers at latest-recommended)
dotnet test                                   # must pass with no audio device; skips model-dependent tests without models/
dotnet format --verify-no-changes
dotnet run --project src/TrayKey.Tray     # the tray app
dotnet run --project src/TrayKey.Cli                       # live key + BPM in the console, until Ctrl+C
dotnet run --project src/TrayKey.Cli -- --file song.mp3    # replay a file (WAV/MP3/M4A/FLAC)
dotnet run -c Release --project src/TrayKey.Cli -- --eval <folder|manifest.txt> --jobs 8 --cache <dir> --out b.json --compare a.json
pwsh tools/check-links.ps1                    # each guard also runs alone: check-links, check-style (line length, comments),
                                              # check-tracked-files (no weights, audio or plans in git), check-notices
pwsh tools/check-all.ps1                      # everything a pull request is checked with (-AnimationOff for the tray); -Quick skips the repeat passes while editing; -SkipTray leaves out the tray's window tests (they run on a machine nobody is using)
pwsh tools/release/build-release.ps1          # installer + portable ZIP + SHA256SUMS in artifacts/release
TrayKey.exe --self-test                   # does this copy work as unpacked? model, detectors, panel; exit 0 = yes
TrayKey.exe --snapshots <dir> --theme dark|light|high-contrast [--language en|es] [--only analysis|updates|settings|welcome]   # the UI as PNGs; flashes windows; needs the screen unlocked; one run at a time
pwsh tools/l10n/make-pseudo.ps1               # after any change to Resources/Strings.resx: remakes the pseudo-locale
```

Tests run on Microsoft.Testing.Platform (xUnit v3): VSTest-era flags such as `--nologo` fail
(`tests/TrayKey.Tests/CLAUDE.md`). `docs/TESTING.md` lists what only a real machine can check (sleep, devices,
players). The tray keeps a small local log in `%LOCALAPPDATA%\TrayKey\logs\`, never with track titles; a beta build (`1.0.0-beta.N`) also logs what was chosen and shown (`IDiagnosticLog.Detail`).

## Hard constraints

- **No network calls in application code**, and a build needs none beyond `models/fetch-models.ps1` (user-invoked, each file
  pinned by hash; `tools/datasets/` is a by-hand developer tool: `SECURITY.md`). **No telemetry, no accounts, no cloud.**
  The one exception is `src/TrayKey.Updates`, the optional update checker and downloader (BCL only): it reads the latest release's JSON, and
  only when the person clicks *Install update* that release's `SHA256SUMS.txt` and setup, from github.com and its pinned asset hosts. The tray never
  references it, it is loaded by path only if the installer's unticked box put the DLL there, and the ZIP never has it. No other project may name a
  networking API (`NetworkIsolationTests`); a request carries the app's name and version and nothing else.
- **Never commit anything under `models/` (except the script and README), audio, `TestResults/` or `artifacts/`.**
  Model weights reach users only inside release artefacts, each with its licence file (`docs/LICENSES.md`).
- **Do not silently swap a component** the design chose (a detector, a model, a library). If something better turns up,
  stop and flag it for a decision.
- **Pin NuGet versions exactly** in `Directory.Packages.props`. A junk `NAudio.Wasapi 22.0.0` exists on NuGet; the real
  line is 3.x. Update `docs/LICENSES.md` and `THIRD-PARTY-NOTICES.txt` whenever a dependency changes.
- **No `PublishAot` or `PublishTrimmed`** anywhere: WinForms blocks Native AOT and ONNX Runtime is not AOT-ready. Low idle
  cost comes from being event-driven, not from a small binary (`src/TrayKey.Tray/CLAUDE.md`).
- **Every DSP stage should be dumpable to disk** behind a debug flag: audio bugs you cannot look at you cannot fix.

## Conventions

- Comments explain *why*, never what. No internal plan codes, ticket numbers or version history in code or comments.
- Lines at most 150 characters; one type per file; namespaces follow folders; sizes in logical pixels.
- Colours come from the palette tokens, not literals. Every word a person reads is a resource
  (`src/TrayKey.Tray/Resources/Strings.resx`, then `Strings.es.resx`, then `make-pseudo.ps1`); the log, `--self-test`,
  the settings file, README and release notes stay English.
- Line endings are LF (`.gitattributes`); a working copy made before that file may still be CRLF.
- Docs travel with the change: a behaviour change updates the project `CLAUDE.md` gotcha it affects and `README.md` where it describes it.

## Pull requests

- Every change goes through a pull request and is merged with a merge commit once CI is green. Branch from an up-to-date
  `master`; small commits, one logical change each, subjects in the imperative (at most 72 characters) and a body that says
  why. Stage files by path. Never force-push, never skip hooks, never `git clean`, and never `git stash` while a `git mv`
  is staged (the pop conflicts; use a throwaway `git worktree` to check that an intermediate commit builds).
- Before opening one: `pwsh tools/check-all.ps1` (what it runs, and when CI runs it: `CONTRIBUTING.md`).
- **Look at every UI change**: run `--snapshots` in light, dark and high contrast, in English and Spanish, and view the
  PNGs (`/ui-snapshots`). A UI change is not done until it has been seen.
- **Do not tune detection blind.** A change to detection, smoothing or tempo runs `--eval --compare` on two corpora
  against the baselines in `docs/eval/` (`/eval`). GiantSteps+ and GTZAN decide, read from `--pool`'s interval; settings
  and machine must match for a fair comparison. Detection must give identical readings unless the change is about detection.
