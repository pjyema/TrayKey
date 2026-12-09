# CLAUDE.md — TrayKey.Tests

Module-specific notes for `TrayKey.Tests`. See the [root CLAUDE.md](../../CLAUDE.md) for
architecture rules, build/test commands, and project-wide conventions.

## Testing on .NET 10 (this bit is fiddly)

- `dotnet test` only works because **`global.json` has a `"test": { "runner": "Microsoft.Testing.Platform" }`
  section**. The .NET 10 SDK dropped the VSTest path for MTP projects; without that section you
  get a flat "Testing with VSTest target is no longer supported" error.
- Do **not** also set `TestingPlatformDotnetTestSupport` - that is the older VSTest-bridge opt-in
  and it conflicts.
- **Do not pass `--nologo` (or other VSTest-era flags) to `dotnet test`.** In MTP mode they are
  forwarded to the test app, which rejects them and exits 5 with a confusing "Zero tests ran".
- The test project is an `Exe` (xunit.v3 hosts the platform itself) and needs no
  `Microsoft.NET.Test.Sdk` or VSTest adapter. Running
  `tests/TrayKey.Tests/bin/Debug/<tfm>/TrayKey.Tests.exe` directly also works and is the
  quickest way to see per-test output.
- xunit analyzers are errors here because `TreatWarningsAsErrors` is on. In particular every
  `Task.Run` in a test wants `TestContext.Current.CancellationToken`.

## Conventions

- Fixtures are **synthesised at test time** (chord progressions in known keys, click tracks
  at known BPM) — deterministic, licence-free, and nothing binary gets committed. The one
  exception is `ListeningLogFixtures`: real S-KEY readings transcribed from listening logs,
  which `TrayKey.Core`'s `KeyTracker`/`TempoTracker` defaults are fitted against.
- **The tests of Core's types sit in the folder of the type** (`Music`, `Analysis`, `Tracking`, `Buffers`, `Logging`); the tests of the other projects stay at the root. The product's namespaces
  reach the tests through `GlobalUsings.cs`: a new Core folder needs one `global using` there.
- **Fakes both test projects use live in `tests/Shared`** (the beat followers, the two clocks) and are compiled into each project by a linked `Compile` item, under the namespace
  `TrayKey.TestSupport` (a `Using` item imports it). Put a fake there when the other project could use it; do not copy it.
- `dotnet test` must pass **with no audio device and with no downloaded model.** Tests that
  need `skey.onnx` call `Assert.SkipWhen` when `ModelLocator` cannot find it.
- Golden-file tests cover the resampler across 44.1/48/96 kHz and int16/int24/float32 —
  format variability is a real source of bugs here.
- Run with `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` and `DOTNET_CLI_TELEMETRY_OPTOUT=1` set
  (`docs/SETUP.md` section 6) to keep the test loop as offline as the app itself.
- **Fixtures that pin us to a reference implementation are made by a script and committed as labels and numbers only** (`Fixtures/*.json`, copied to
  the output by the csproj, made by `tools/research/<topic>/mireval_fixtures.py` with a pinned `requirements.txt` and one seed). They hold no audio.
  The tests read them from `AppContext.BaseDirectory`, so a missing fixture fails loudly (a count check) instead of passing on nothing.
  The test host runs in globalization-invariant mode: a culture such as de-DE does not exist, so clone `InvariantCulture` and change what you need.
