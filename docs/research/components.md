# Components: what was chosen, and what was rejected

The pieces the app is built from, and the alternatives each was chosen over. The versions pinned today are in `Directory.Packages.props`,
and their licences in [`LICENSES.md`](../LICENSES.md).

## Capturing the PC's sound: NAudio

**Chosen: NAudio 3.x's `WasapiRecorderBuilder` with loopback capture** (MIT). Its older `WasapiLoopbackCapture` is kept upstream only for
backwards compatibility. NAudio.Core also carries the FFT, the WDL resampler and stereo-to-mono, so the whole chain from 48 kHz stereo to
22.05 kHz mono needs no further dependency.

| Rejected | Why |
|---|---|
| Raw WASAPI through P/Invoke | What NAudio wraps: COM lifetimes and activation callbacks by hand. Kept as an escape hatch |
| CSCore | MS-PL and long dormant, with a fraction of NAudio's community |
| AudioGraph (WinRT) | No supported system-loopback node |
| miniaudio, PortAudio | A native dependency and a second interop surface for a stream managed code already gets |

Facts that shaped the design:

- **Following the default output is not free.** The builder's automatic stream routing follows the default *capture* device and refuses
  loopback, so a change of output is handled by hand: device notifications, then a rebuilt recorder.
- **Loopback exists only for shared-mode streams.** A player in exclusive mode cannot be heard at all, and a trusted driver will not loop back
  DRM-protected audio. That is a limit of WASAPI, not of the library, and the README says so.
- **No low-latency mode.** The app buffers seconds of audio, so a minimum period would buy nothing and cost wake-ups.
- **NuGet carries a junk `NAudio.Wasapi 22.0.0`** with the description "Package Description"; the real line is 3.x. That is one reason
  every version is pinned exactly.

## Track changes: Windows' media sessions

`GlobalSystemMediaTransportControlsSessionManager` (WinRT) lists the system's media sessions, with title, artist, playback state and an event
when the track changes. It works from an ordinary desktop app, and Spotify, browsers and most players report to it. It is a local, precise
"new song" signal exactly where audio alone is blind: gapless albums, crossfades and autoplay. It is also how "a player says it is playing"
is told apart from "nothing is heard".

## Running the models: ONNX Runtime

**Chosen: `Microsoft.ML.OnnxRuntime`** (MIT), on the CPU, one thread per session. Its native DLL, about 16 MB, is most of the app's size;
the models are small beside it.

| Rejected | Why |
|---|---|
| TorchSharp / libtorch | Hundreds of MB |
| ML.NET | Wraps ONNX Runtime anyway |
| Inference written by hand | Every operator ours to get right |

Facts that shaped the design:

- **A front end can live inside the graph.** S-KEY's constant-Q transform is in its ONNX file, and ONNX Runtime's `STFT` operator runs madmom's
  front end in the graph too. The app hands each detector raw audio.
- **No copy per analysis.** `OrtValue.CreateTensorValueFromMemory` pins a managed array and passes it without copying. One reused buffer
  replaced a 1.3 MB allocation per analysis on the large-object heap. That took gen-2 collections in 200 analyses from 49 to 0.

## The UI: WinForms on .NET 10

**Chosen: WinForms**, with `NotifyIcon` built in, on .NET 10 LTS. .NET 10's dark mode (`Application.SetColorMode`) and three DWM calls
(rounded corners, a hairline border, the system shadow) give the panel the Windows 11 flyout look without changing toolkit. The tray menu
needs `DWMWA_WINDOW_CORNER_PREFERENCE` set in `Opened`, because set at handle creation it does not stick. It also needs WinForms' own
rectangular shadow switched off.

| Rejected | Why |
|---|---|
| WPF with WPF-UI and H.NotifyIcon | Fluent controls and Mica for free, at the cost of two more dependencies and rewriting the UI. Nothing in the WinForms spike needed it |
| WinUI 3 | No tray icon API, and packaging that leans towards MSIX |
| Avalonia | The right choice the day the app goes cross-platform. All UI stays in `TrayKey.Tray` so that move stays possible |

Facts that shaped the design:

- **No Native AOT and no trimming.** The SDK disables trimming for WinForms, WinForms relies on COM marshalling that Native AOT lacks, and ONNX
  Runtime's managed layer is not AOT-ready. A small idle cost has to come from being event-driven, not from a small binary.
- **The versioned Windows target copies the WinRT projection into every build**, about 25 MB on disk. It costs disk, not memory: it is loaded
  only when a WinRT type is used, and the media-session API is one.

## Packaging: a portable ZIP and a per-user installer

- **A self-contained x64 build**, so nobody needs .NET installed.
- **A portable ZIP**, and an **Inno Setup installer** that installs for one user without administrator rights.
- **MSIX was ruled out.** It cannot be installed unsigned.
- **ClickOnce was ruled out**: dated, and its updater means network access.

**Signing.** The release is unsigned, with SHA-256 sums and a build-provenance attestation published beside it. Windows SmartScreen warns
on first run ("More info", "Run anyway"), and on a PC where Smart App Control is on, an unsigned app is blocked outright. The options looked
at all had a catch:

- EV certificates stopped bypassing SmartScreen in 2024.
- Azure Artifact Signing takes individuals only in the USA and Canada.
- OV certificates need the key on a hardware token.
- SignPath Foundation is free for open-source projects already released.
- A Store build would need the weights bundled or downloaded in the app.

**Updates.** The app itself makes no network call. The one exception is an optional update checker that the installer can add (unticked by
default). It makes one HTTPS request to GitHub's latest release, from the separate `TrayKey.Updates` assembly.

## Dependencies left out

- **NWaves** (MIT) was not needed, and its last commit was in 2022.
- **Essentia, aubio, libKeyFinder** are copyleft native libraries, each for a problem solved better or more simply here
  ([Key](key.md), [Tempo and beat](tempo-and-beat.md)).
- **beat_this** (MIT, 78 MB) is a strong offline beat tracker, but it reads whole files, needs a front end reproduced exactly, and no small
  ONNX export exists.
- **Basic Pitch** (Apache-2.0) is a note transcriber worth considering for a richer notes view. The notes view reads the app's own chroma.

## Prior art

- **Mixed In Key Live** is the commercial reference. It shows key, scale, BPM and the notes present, and publishes no accuracy figure.
- **OpenKeyScan** is a free, MIT key and BPM tagger for whole libraries, not a live listener.
- **Mixxx** is GPL DJ software, home of libKeyFinder.
- **Key & Tempo** runs S-KEY in a browser through ONNX Runtime Web, which showed early that the model is fast enough on a CPU.
