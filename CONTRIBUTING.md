# Contributing

Thanks for looking. TrayKey is a small project, so the process is light, but it has a few rules that keep it honest.

## Setup and the checks

- **Set up:** [`docs/SETUP.md`](docs/SETUP.md) lists what to install and every dependency. Then `pwsh models/fetch-models.ps1` (once), `dotnet build`,
  `dotnet test`.
- **Before a pull request:** `pwsh tools/check-all.ps1` is the gate. At low priority, in the order CI runs them, it builds in Release, runs the
  suite with the models and again with `TRAYKEY_MODELS` pointing at an empty folder (the suite must pass without them), then
  `dotnet format --verify-no-changes` and the four guards (`check-style`, `check-tracked-files`, `check-notices`, `check-links`). `-Quick` skips the
  repeat passes: for the loop while editing, not the gate. `-AnimationOff` adds the tray's suite with Windows' animation setting off, as a CI runner
  has it: for a change to the tray. `-SkipTray` leaves out the tray's window tests, which create windows and can disturb a machine in
  use: the tray's suite runs on a machine nobody is using, where a change to the tray is gated. CI runs the same on pull requests to `master`.
- **What the code looks like** is in [`docs/CODE_STYLE.md`](docs/CODE_STYLE.md); how it is put together, and why, in
  [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md). Each project's own `CLAUDE.md` holds what will bite you there.

## The rules

- **One logical change per pull request, merged once CI is green** (a merge commit). Small commits, each one logical change, subjects in the
  imperative and at most 72 characters, a body that says why.
- **Numbers, not opinions, for detection.** A change to key or tempo detection, or to the smoothing, is run through `--eval --compare` on two corpora
  (GiantSteps+ and GTZAN) against the baselines in `docs/eval/` before it is proposed, and the deltas go in the pull request. A change that is not
  about detection must give identical readings. The corpora are public research sets; `tools/datasets/` fetches them, outside the repository.
- **Look at UI changes.** `TrayKey.exe --snapshots <folder> --theme dark|light|high-contrast [--language en|es]` photographs every state of the
  panel, the menu, Settings, the welcome and the song analysis window (`--only analysis` takes just the window's); put the pictures in the
  pull request. It flashes windows for about half a minute, and needs the screen unlocked and awake (locked, it stops with exit code 3). What
  each developer flag does and writes is in `SECURITY.md`.
- **Adding a word or a language.** Every word a person reads is a resource: add the string to `Strings.resx`, the same key to `Strings.es.resx` (and
  any other language), then run `pwsh tools/l10n/make-pseudo.ps1`. A new language is a table in Core's `KeyNames`, a `Strings.<tag>.resx`, an
  entry in `UiLanguage.Supported`, and a reader of it.
- **The analyzers are gates:** the build runs the .NET analyzers at `latest-recommended` plus the rules `.editorconfig` promotes, all as errors, so
  a new warning fails the build.
- **Docs travel with the change:** a behaviour change updates the project `CLAUDE.md` gotcha it affects and the `README.md` where it describes that
  behaviour.
- **No network calls in the app, no telemetry, and no model weights or audio in git.** ONNX Runtime's own telemetry is switched off at start,
  `--self-test` checks that the process holds no socket, and CI checks that no weights or audio are tracked. Never commit copyrighted audio: point
  `--eval` at a folder outside the repository.
- **Contributions come in under the project's licence** (GPL-3.0-or-later, `LICENSE`): inbound = outbound, no CLA. A new source file starts with the SPDX header
  (`.editorconfig` has the C# one; `tools/check-style.ps1` checks the scripts).
- **Pin NuGet versions exactly** in `Directory.Packages.props`, and update `docs/LICENSES.md` and `THIRD-PARTY-NOTICES.txt` when a dependency changes.
