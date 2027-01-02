# SETUP.md - a development machine from scratch, and every dependency

Everything needed to build, test and run TrayKey on a fresh Windows 11 machine.
Licences for each dependency are audited in [`LICENSES.md`](LICENSES.md); this file is the
practical list: what to install, which versions, and what is deliberately *not* in the repo.
Only x64 Windows has been tried.

## 1. Quick start

```powershell
winget install Microsoft.DotNet.SDK.10     # .NET 10 SDK (global.json needs 10.0.404 or later)
winget install Microsoft.PowerShell        # pwsh 7, for the model download script and the checks
winget install Git.Git                     # if git is not installed yet

git clone https://github.com/pjyema/TrayKey.git
cd TrayKey

pwsh models/fetch-models.ps1               # once: TrayKey's own key and chord networks, S-KEY, and madmom's key, chord and beat networks, each hash-checked
dotnet build
dotnet test                                # passes with no audio device and even without the models
dotnet run --project src/TrayKey.Tray  # the tray app; needs a real audio output device
```

Notes:

- Open a **new** terminal after installing the SDK so `dotnet` is on `PATH`. In Git Bash it can
  still be missing: `export PATH="$PATH:/c/Program Files/dotnet"`.
- Visual Studio is **not** required; the SDK includes the Windows Desktop (WinForms) targets.
  Any editor works.
- `dotnet test` only works because `global.json` selects the Microsoft.Testing.Platform runner. Do not "fix"
  that section, and do not pass VSTest-era flags such as `--nologo` (`tests/TrayKey.Tests/CLAUDE.md` says why).
- Optional: `winget install GitHub.cli` then `gh auth login`, for pushing and pull requests.
- `dotnet run --project src/TrayKey.Tray` starts the real tray app, which also rewrites the *Start with Windows* entry of
  the current user to point at that build if the setting is on; use `-- --self-test` (see section 8) to check a build without that.

## 2. Tools

| Tool | Version | Needed for |
|---|---|---|
| Windows 11 (x64) | tested on 10.0.26200; Windows 10 version 2004 or later should work but has not been tested | Everything; loopback capture needs a real audio endpoint |
| .NET SDK | `global.json`: `10.0.404`, `rollForward: latestFeature` | Build, test, run |
| PowerShell 7 (`pwsh`) | 7.4 or later | `models/fetch-models.ps1`, the guards in `tools/`, the dataset scripts |
| Git | any recent | Source control. `.gitattributes` keeps working files LF whatever `core.autocrlf` says; a working copy made before it may still be CRLF |
| Inno Setup | 7.1.1 | Only for building the installer (`tools/release/build-release.ps1`). Per user, no admin: `innosetup-7.1.1-x64.exe /VERYSILENT /CURRENTUSER` from [its GitHub release](https://github.com/jrsoftware/issrc/releases/tag/is-7_1_1) (signed by Pyrsys B.V.); `-SkipInstaller` builds the ZIP without it |
| ffmpeg | any recent | Only the dataset tools that make audio (`tools/datasets/make-mic-proxy.ps1`) |
| Python with `uv` | 3.11 | Only `tools/models/`, which re-exports the models; nothing in a build needs it |

No Node, Visual Studio, Docker or native toolchain is used or needed to build, test or ship the app. The project's website is a
separate repository (`Key-find-tray-website`, a Node project with its own gate); it is not needed for anything here.

### Windows' Smart App Control

Smart App Control blocks files it has no reputation for, now and then including a freshly built test executable or the
console tool. The symptom is `An Application Control policy has blocked this file` (0x800711C7); the event is in
`Microsoft-Windows-CodeIntegrity/Operational` (id 3077). A Release build usually loads when a Debug one does not, and CI,
which builds in Release, is not affected. Building again in Release is the way round it; do not turn the policy off for this.

### Building and testing without Windows (a Linux machine, a cloud session)

The Windows target frameworks compile anywhere; only Windows runs everything. With a .NET 10 SDK on Linux:

- Set `EnableWindowsTargeting=true`, as a `-p:` property or an environment variable (MSBuild reads both).
  Without it, restore fails with `NETSDK1100`.
- Build, `dotnet format` and `TrayKey.Tests` then work, with the S-KEY and Media Foundation tests
  skipped. `TrayKey.Tray.Tests` builds but cannot start, since WinForms needs the Windows Desktop
  runtime; CI runs it.
- A distribution's own SDK feed can be older than `global.json`'s version. Point `global.json` at the SDK you
  have for the command, put it back afterwards, and never commit that. That SDK also wants
  `dotnet test --solution TrayKey.slnx`, not the solution as a bare argument.

## 3. NuGet packages

All versions are pinned **exactly** in [`Directory.Packages.props`](../Directory.Packages.props)
(Central Package Management). Do not use floating versions: there is a junk `NAudio.Wasapi
22.0.0` on NuGet (the props file explains).

### Direct references

| Package | Version | Used by | Purpose |
|---|---|---|---|
| `NAudio.Core` | 3.3.0 | Audio, TempoDetection | Resampling, format conversion, FFT (`FftProcessor`) |
| `NAudio.Wasapi` | 3.3.0 | Audio | WASAPI loopback and microphone capture, device notifications, `MediaFoundationReader` for MP3/M4A/FLAC |
| `Microsoft.ML.OnnxRuntime` | 1.30.0 | KeyDetection, ChordDetection | Runs the key and chord models (native `onnxruntime.dll`, about 15.7 MB) |
| `xunit.v3` | 4.0.2 | Tests only | Test framework (hosts Microsoft.Testing.Platform itself) |

`TrayKey.Core` references **no packages at all**, by design.

### Transitive, restored automatically

| Package | Version | Brought in by |
|---|---|---|
| `Microsoft.ML.OnnxRuntime.Managed` | 1.30.0 | OnnxRuntime |
| `System.Numerics.Tensors` | 9.0.0 | OnnxRuntime.Managed |
| `xunit.v3.assert`, `.common`, `.core.mtp-v2`, `.extensibility.core`, `.mtp-v2`, `.runner.common`, `.runner.inproc.console` | 4.0.2 | xunit.v3 (tests only) |
| `xunit.analyzers` | 2.1.0 | xunit.v3 (tests only) |
| `Microsoft.Testing.Platform`, `.Platform.MSBuild`, `.Extensions.Telemetry`, `.Extensions.TrxReport.Abstractions` | 2.4.0 | xunit.v3 (tests only) |
| `Microsoft.ApplicationInsights` | 2.23.0 | Testing.Extensions.Telemetry (tests only) |
| `Microsoft.Bcl.AsyncInterfaces`, `Microsoft.Win32.Registry`, `System.Security.AccessControl` | 6.0.0, 5.0.0, 6.0.1 | test project only |

Regenerate this list with `dotnet list package --include-transitive`.

Every restore also audits all packages, transitive ones included, against the GitHub advisory
database, and a known vulnerability at any severity fails it (`NU1901`-`NU1904`, set in
`Directory.Build.props`).

## 4. The models (not in the repo)

`models/fetch-models.ps1` fetches them, each file checked against a SHA-256 pinned in the script:

TrayKey's own key networks (`traykey-key.onnx`) are what the app listens with. They are trained by `tools/models/train-key` and fetched from the
prerelease `models-traykey-key-1`; without them the app listens with madmom's key network.

TrayKey's own chord network (`traykey-chords.onnx`, with its CRF in `traykey-chords-crf.json`) names the chords of the song analysis window and helps to
find where a song changes key. It is trained by `tools/models/train-chords` and fetched from the prerelease `models-traykey-chords-1`; without it the
window shows no chords.

S-KEY (Deezer Research, ICASSP 2025) comes from a community ONNX export, [`aaatmy/skey-onnx`](https://huggingface.co/aaatmy/skey-onnx),
pinned to a commit (not `main`). It is there to compare detectors and for the tests: the app never listens with it and no release carries it,
since Deezer allows the weights for non-commercial research only ([`LICENSES.md`](LICENSES.md), section 3). Madmom's key, chord and beat networks are this project's own exports, fetched
from three prereleases of the repository (`models-madmom-key-2018`, `models-madmom-chords-2016`, `models-madmom-beats-2016`) under
CC BY-NC-SA 4.0 (non-commercial). Each is optional: without TrayKey's own key networks and madmom's key network the tray falls back to the basic chroma-template detector; madmom's chord network is there only to compare TrayKey's own with (`--chord-model madmom`), and no release carries it; without the beat networks the key's light follows
the energy and the peaks and finds no beat. [`models/README.md`](../models/README.md) lists every file, its size and its purpose, and
the script's `-SkipTrayKey`, `-SkipMadmom`, `-SkipChords` and `-SkipBeats` leave each set out on purpose.

The input of both key models, S-KEY's and TrayKey's own, is raw mono float32 PCM at exactly 22,050 Hz, shape `[1, N]`, at least 3 s. S-KEY's chain is: upstream
checkpoint (`deezer/skey`, file `skey/models/skey.pt`, pinned by commit and SHA-256 in the export's `manifest.json`),
then the community export, then our pinned files. Each link is pinned by a commit or a hash, so a change anywhere
fails the fetch instead of passing silently. `tools/models/README.md` says how the exports are made and checked.

A public repository serves release assets to anyone; if a plain download fails, the script falls back to the
GitHub CLI (`gh release download`), so run `gh auth login` once. `-Force` downloads again what is already there.

`models/` is gitignored on purpose: weights never live in git. Release ZIPs carry them beside the
exe with their licence files (`LICENSES.md` section 3). The application never uses the
network. A build needs it only for `models/fetch-models.ps1`, and only when you run it (the dataset scripts in `tools/datasets/` are
developer tools, run by hand). Without any key model the tray
falls back to the basic chroma-template detector, and the console harness shows tempo only unless
run with `--key-detector chroma`.

## 5. Runtime requirements of a build

- The **.NET 10 Desktop Runtime** (Microsoft.WindowsDesktop.App) unless published self-contained.
- ONNX Runtime's native `onnxruntime.dll` for win-x64 (arrives with the NuGet package).
- A Windows audio output device. A microphone only for the app's microphone switch. No network, no account, no admin rights.

## 6. Keep the test loop offline too

The app makes no network calls. The *test host* is another matter: `xunit.v3` pulls in
`Microsoft.Testing.Extensions.Telemetry`, which lets Microsoft.Testing.Platform report usage
data. It exists only in the test project and never reaches the app or a release, but the
project's no-telemetry rule is worth keeping in the dev loop as well. Before running tests:

```powershell
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT = "1"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"      # also silences the .NET SDK's own CLI telemetry
```

(Set them permanently with `setx` if you like.) CI sets both.

## 7. What is not in the repo

| Missing thing | What to do on the new machine |
|---|---|
| `models/traykey-key.onnx`, `models/skey.onnx`, `models/madmom-key.onnx` and friends | `pwsh models/fetch-models.ps1` |
| The research corpora (GiantSteps, GTZAN, FMAKv2, Ballroom and others) and DEMAND, for the microphone's room check | `tools/datasets/README.md`: one script each, to a folder outside the repo (a folder of your own, `%USERPROFILE%\datasets` say). Only `--eval` and the baselines in `docs/eval/` need them; a build, the tests and the app do not |
| Your music library for `--eval` | Keep it outside the repo (never commit audio); point `--eval` at a folder of files whose names carry the true key, see the README |
| `bin/`, `obj/`, `TestResults/`, `artifacts/` | Regenerated by `dotnet build`, `dotnet test` and the release script |

## 8. Checking a new machine is healthy

```powershell
dotnet --version                                         # 10.0.4xx
pwsh models/fetch-models.ps1                             # "OK - all six files verified", then one "OK - ... verified." line each for TrayKey's own key and chord networks and madmom's key, chord and beat networks
dotnet build                                             # 0 warnings, 0 errors
dotnet test                                              # all pass; the model-dependent tests are skipped only without models/
pwsh tools/check-tracked-files.ps1                       # "ok N tracked files: no model weights, no audio."
dotnet run --project src/TrayKey.Cli -- --duration 20  # play any music: key + BPM lines appear
```

If the last step prints `(no audio playing)` while music is audible, check that the music is going
to the *default* output device and is not in WASAPI exclusive mode. To check a built copy of the tray without starting it,
run `TrayKey.exe --self-test` from its folder (a ZIP unpacked, or `src/TrayKey.Tray/bin/<configuration>/net10.0-windows`):
it checks the key models, the detectors and the panel, and exits 0 when this copy works.
