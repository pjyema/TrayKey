---
name: healthcheck
description: Use on a new machine, or when the setup is in doubt. Verifies this machine can build, test and run TrayKey end to end (docs/SETUP.md section 8)
---

Run these in order. After each step, report pass or fail before the next, and stop to explain if one
fails rather than continuing past it.

1. `dotnet --version`: expect `10.0.4xx`.
2. `pwsh models/fetch-models.ps1`: expect `OK - all six files verified` (S-KEY's), then `OK - TrayKey's own key networks verified.`, `OK - madmom's key network verified.`,
   `OK - TrayKey's own chord network verified.`, `OK - madmom's chord network verified.` and `OK - madmom's beat networks verified.`. A warning that one of those networks is not available is a failure here:
   the app would run without them.
3. `dotnet build`: expect 0 warnings, 0 errors.
4. `dotnet test` with `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` and `DOTNET_CLI_TELEMETRY_OPTOUT=1` set:
   expect every test to pass. With all the models present, one test is skipped (the one for a copy without the beat model);
   more skips mean S-KEY, madmom's key network or a chord network is missing (step 2 is what checks the beat networks). Do not pass `--nologo` or other VSTest-era flags (see
   `tests/TrayKey.Tests/CLAUDE.md`).
5. `pwsh tools/check-tracked-files.ps1`: expect `ok`, with no model weights and no audio tracked.
6. `dotnet run --project src/TrayKey.Cli -- --duration 20`: expect it to open a real capture device.
   If music is playing, a key and BPM line should appear; if nothing is playing, `(no audio playing)` is
   the correct result, not a failure.

Finish with one line: which of the six steps passed, and anything that differed from `docs/SETUP.md`
section 8.
