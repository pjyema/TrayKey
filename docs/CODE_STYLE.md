# Code style

What the code looks like, and what CI refuses. The analyzers (`latest-recommended` plus the rules `.editorconfig` promotes) are errors, so most of
this is enforced by the build; `tools/check-style.ps1` enforces the rest (it runs in the `Repository guards` workflow and in the standard check).

## Layout

- **File-scoped namespaces that follow folders.** A file in `src/TrayKey.Tray/Flyout/` is in `TrayKey.Tray.Flyout` (IDE0130 is an error). A
  new folder in the tray needs a `global using` in `tests/TrayKey.Tray.Tests/GlobalUsings.cs`; a new Core folder needs a `Using` item in the
  projects that use it and a `global using` in the tests.
- **One type per file**, named after the type (`check-style.ps1` checks `src/`; a test's small helper types may sit beside it). A partial class's files share its name
  (`WelcomeWindow.cs`, `WelcomeWindow.Pages.cs`).
- **At most 150 characters a line and 800 lines a file** (`check-style.ps1`). Wrap a long line; split a file that does two jobs.
- **LF line endings** (`.gitattributes`). A working copy made before that file may still be CRLF: `dotnet format` fails on a stray CR.
- **P/Invoke only in `Platform/`**, one `internal static partial class` per DLL with `[LibraryImport]`; the app loads every DLL by its full System32 path
  through the resolver set first thing in `Main`.

## Comments say why, never what

A comment is kept only if it records something the code cannot: a constraint, a measured reason, a Windows quirk, a non-obvious invariant. If it was
a measurement, say it in one sentence with its number.

```csharp
// Good: the reason, and the number it came from.
// 30 ms gives frames about 32 ms apart: WM_TIMER ticks on the 15.6 ms system grid.

// Good: a Windows quirk that someone who did not know it would "simplify" away.
// DwmFlush has no time limit and does not return while nothing is composed, so it waits on another thread.

// Bad: says what the next line says.
// Set the width to 600.
settings.Width = 600;

// Bad: narrates, or is a banner.
// ---- hotkeys ----
// Now we loop over the notes.
```

- **No internal references**: no plan or gate codes, ticket numbers, version history ("since 1.2", "before the rewrite"), names of people or machines.
  `check-style.ps1` fails on the patterns it knows.
- **Doc comments** (`///`): one sentence in `<summary>`; `<remarks>` only for a non-obvious why. No essays: the numbers behind a constant go in one
  sentence on it, or in [`ARCHITECTURE.md`](ARCHITECTURE.md).
- Every public and internal member that a reader could misuse says its unit (`seconds`, `dBFS`, logical or device pixels) in its name or its summary.

## Naming and shape

- Names say what a thing is for in the domain's words (`ListeningBuffer`, `NextAnalysisDelay`, `RoomFloor`), not how it is built.
- **Sizes are in logical (96 dpi) pixels** and converted to device pixels once, where a control lays out or paints (`LogicalUnits`); never store a
  scaled size.
- **Colours come from the palette tokens** (`ThemePalette`), never literals; `Color.FromArgb(` is allowed only in `Styling/`, `TileLight` and `Tools/`.
- **Every word a person reads is a resource** (`Strings.resx`, then `Strings.es.resx`, then `pwsh tools/l10n/make-pseudo.ps1`). A sentence with a
  value in it is one entry with a placeholder (`Words.Format`), never pieces joined in code. A name that must stay untranslated, a glyph included, is a
  `static readonly` field, not a `const` (CA1303 takes each copy of a constant for a word).
- **Post to the UI thread with `UiThread.Post`**, never a bare `BeginInvoke`: the UI culture is async-local, and `BeginInvoke` would run a reading in the
  language the app started in.
- **Idle means idle**: nothing may run while the panel and the welcome are hidden and nothing moves; anything that moves obeys the *Animate* setting
  and Windows' *Animation effects* (`MotionPreference`), and takes its motion from elapsed time.
- **Pin NuGet versions exactly** in `Directory.Packages.props`; no `PublishAot` or `PublishTrimmed`; no network calls in application code.

## Tests

- xUnit v3 on Microsoft.Testing.Platform (`dotnet test`; VSTest-era flags such as `--nologo` fail). A test name says the behaviour:
  `ARoomWithOnlyItsOwnSound_ComesOutAsZeros_AfterItsFirstFiveSeconds`.
- A new behaviour starts with a test that fails without it. Fixtures are synthesised at test time; nothing binary is committed.
- A test that builds a window goes in the `Windows` collection, shows it off screen and invisible, and gives the frame clock a stepped time if it
  expects motion. New tests do not sleep on the wall clock when a clock can be stepped.
- `dotnet test` must pass with no audio device and with no model, and once with `MotionPreference.WindowsAnimates()` forced false (CI's session has
  Windows' animation off).

## What CI runs

`dotnet build` (warnings are errors), `dotnet test` with the models and again without them, `dotnet format --verify-no-changes`, `tools/check-style.ps1`,
`tools/check-tracked-files.ps1` (no model weights or audio in git), `tools/check-notices.ps1` (every shipped package and model is named in
`THIRD-PARTY-NOTICES.txt`) and `tools/check-links.ps1` (every relative link in the Markdown files resolves).
