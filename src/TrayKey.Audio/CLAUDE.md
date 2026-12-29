# CLAUDE.md — TrayKey.Audio

Module notes for `TrayKey.Audio`. The [root CLAUDE.md](../../CLAUDE.md) has the architecture rules, commands and conventions.

## Gotchas

- **WASAPI's `DataDiscontinuity` flag is deliberately ignored.** It marks millisecond glitches; clearing 15 s of context over one made the display reset under load.
- **`WithDefaultDeviceStreamRouting()` cannot be used with loopback.** It follows the default *capture* device and NAudio throws if you combine the two. Following the default *render*
  device across a change is done by hand (MMDevice notifications, rebuild the recorder, `ListeningBuffer.StartNewSegment()`): that is `CaptureSupervisor`.
- **A loopback packet's QPC position is the render position:** the time the sound will leave the device, not the moment the packet reached us. `WasapiCaptureSession` passes it to
  `ListeningBuffer.Append` beside the arrival time, in 100 ns units on the `Stopwatch` clock (`LoopbackCaptureTimingTests` plays a quiet tone and checks, and skips with no device).
  On a wired output the newest sample is stamped about 42 ms *ahead* of the moment the packet reached us, which is what a light timed with the sound wants; a Bluetooth headset adds its
  own delay on top, which no API reports (hence the *Light delay* setting; `CaptureStatus.Output` says whether the output is Bluetooth: its endpoint's container ID holds a `BTHENUM` or `BTHLE` device,
  which the endpoint's own enumerator would miss on a laptop whose Bluetooth audio goes through the sound chip). The resampler (WDL, sinc 64) delays the samples by well under a millisecond: not corrected.
- **A device the person chose is captured by its endpoint ID** (`WasapiCaptureSession`'s `deviceId`: loopback with `WithLoopbackCapture().WithDevice(endpoint)`, the microphone with `WithDevice` as before), and
  Windows' default stands in, with a log line, while it is unplugged. `AudioDevices.FindActive` checks the data flow too, so a microphone's ID is never an output. A chosen device is a different
  rule for the watcher (`DeviceRelevance`): on the chosen device a new default is *not* news (restarting would cut the analysis for nothing); with it away the default is, and so is the chosen device
  coming back. It is decided from the notification's arguments alone, since the notification thread must not call into the audio stack; whether the device is plugged in is read once, when the watcher
  is made. `ChooseDeviceAsync` lets the watcher go even while capture is stopped, as `SwitchSourceAsync` does, or the next start would watch the old choice. Switching between two real devices has no
  automated test (`docs/TESTING.md` 137-142).
- **WASAPI exclusive-mode apps yield no loopback audio at all.** Not fixable here; the tray says a player plays unheard when a media session says it plays and nothing arrives.
- **A microphone packet's QPC position is the capture time**, not 42 ms ahead as loopback's is. The microphone is the default *capture* device, console role (`GetDefaultAudioEndpoint(DataFlow.Capture,
  Role.Console)`), shared mode, event sync, and raw (`WithRawMode()`) when `System.Devices.AudioDevice.RawProcessingSupported` says so; a raw start that fails for any reason but "blocked" or "not
  found" is tried once more without raw (`MicrophoneStart`). Never `WithCommunicationsMode()`. A refusal (`0x80070005`) is not retried by the supervisor; `RequestRestart()` tries again.
- **Exact zeros from a microphone mean muted or blocked** (a working one always delivers its own noise): `SilenceWatch` says so after 3 s, as `CaptureProblem.MicrophoneSilent`. On this PC's sound silence is
  normal, so loopback has no such watch. Opening a Bluetooth hands-free input switches that headset to call quality while it is open.
- **The microphone's audio goes through `MicrophoneLevel` (Core) before the buffer; `InputLevel` and `SilenceWatch` read it as captured.** Below the gate (-72 dBFS until it is measured in a room) or not
  standing 10 dB above the room's own sound (`RoomFloor`) for 2 s, a 10 ms frame is not sound and comes out as zeros, which the buffer's silence rule turns into "nothing heard"; sound is brought towards -18 dBFS by at most 40 dB, 3 dB a second. The stage holds
  back less than 10 ms, so what it returns is stamped with the earlier QPC time of its first sample. `traykey --eval ... --as-microphone` measures it on files without a microphone.
- **`CaptureSupervisor` starts a session on the thread pool and hooks its events first.** A host calls `StartAsync` and `SwitchSourceAsync` from the UI thread, and opening a device and asking Windows how an output is connected
  (`OutputConnections.FindFor`, up to 2 s, never throws) would otherwise run there; a device lost as the start finishes raises `CaptureStopped` while the supervisor is still starting, and it must already be listening.
  What a lookup of the connection may fail with is `OutputConnections.IsLookupFailure`, one list for every catch: a cosmetic lookup must never fail a capture.
- **Never call `GetPlaybackInfo` or `GetTimelineProperties` outside that session's `PlaybackInfoChanged` handler** (`SessionPlayback`; a test reads the sources for the calls). In
  `Windows.Media.MediaControl.dll` (10.0.26100) both read the session's cached object with no lock and no reference of their own, while the update releases it on another thread. A call that meets
  the update gets a freed object, and the finalizer releases it a second time, minutes later: the tray died with `0xc0000374` (heap, "block not busy", on the finalizer thread, releasing a
  `...SessionPlaybackInfo`) and, most likely from the same cause, with access violations in that DLL and the null reference below. No `[crash]` line: nothing managed is raised. Read from the DLL's code
  and a minidump; not reproduced. Windows queues every update of a session under one task-pool context, which runs them one at a time, and raises the event from inside the update: that is why
  the handler is safe. The one call outside it, for a session that has said nothing 250 ms after it was subscribed to, is not protected.
- **The media-session projections (`MediaSessionWatcher`) cannot be disposed: the garbage collector finalizes them, and an exception thrown there ends the process** (the tray crashed so once, a
  null reference in `WinRT.IObjectReference.Finalize`). So handlers are removed session by session and a dead session is tolerated, and the watcher keeps no WinRT object longer than it
  needs. `StartAsync` asks Windows for the manager up to three times, a second apart, before it reports that there are no media sessions (it once failed and then answered). `MediaSessionWatcherTests` forces collections after each start and dispose; `TRAYKEY_WINRT_STRESS=1` makes it 3,000 rounds.
- **A session is subscribed to once, kept while it stays listed, and a player in the list that is not subscribed to is watched on the next refresh.** `RefreshAsync` takes `sessionsChanged` *before* it reads the list (taken after, a
  change that arrives during the read is cleared and a player that appeared meanwhile is never watched: the tray then heard nothing from Spotify for a whole run, with no log line); it
  also watches whenever a listed app is not in `subscribed`, and a subscribe that throws is tried again (`RetryLimit` times, `retryDelay` apart). Only the last of the three causes seen is covered: a player that
  *replaces* its session under the same app id without the list changing is not noticed. No test has a fake session (the projections are sealed): `AllSubscribed` and `SessionPlayback` are the parts that are tested.
- **`FilePlayback`'s output is bound to the device it was made on.** When the default output changes (a headset leaves or comes back) or the output stops with an error, an output kept asks a device that is
  gone, and a Play ended at once: the log showed ten presses in a row, each a `stopped on request` and a `started` 50 ms apart, right after a headset came back (the cause is read from that log, not reproduced: no test can pull a device). `Play` asks Windows for the default
  output's ID (`NeedsNewOutput`, tested as a function) and makes a new output from the same place in the song when it differs or the old one faulted; it logs why (`playback`, an exception's type and HRESULT, never a path),
  and a Play that cannot start ends like any stop, so the window never says "playing" over silence. No test plays sound; a device change is a hand check (`docs/TESTING.md`).
- **An output can stall without saying so, and `FilePlayback` watches for it (`Play` arms a 1.5 s wait; `HasStalled`, tested as a function).** Seen once, with the same speakers still the default: the button said *Pause*, Windows had an active
  session for the app, the song's position never moved and nothing was read from the file, while a new player in another process played the same file on the same device (so it is not the file, the codec, the speakers' mute or a seek). If the song has not
  moved 1.5 s after a Play, the song and the output are opened again from the same place (the old ones let go on a pool thread: stopping an output joins its thread, which is the thing that may be stuck), once; if that does not move it either the song ends
  like any stop and the log says what the default output looked like (name, muted, volume). A seek re-arms the wait. Not reproduced: the stall was seen only in the long-running copy and simulated here with an output over a silent provider.
- **A tag is never written into the file itself** (`Tags/TagWriter`): a copy beside it is tagged, checked and swapped in with `File.Replace`. The check
  (`TagSnapshot`) reads both files with its own parsers, not TagLib's, so it can catch TagLib dropping a frame, a picture or a byte of audio; a format or
  a change TagLib makes that it does not allow comes out as `NotSafe` and the original stays. Do not loosen it to make a file pass. TagLib also adds or
  rewrites an ID3v1 tag on MP3 unless told otherwise, which is why the 128 bytes at the end are put back.
- **No test opens a microphone** but `MicrophoneCaptureTests`, which is off unless `TRAYKEY_MICROPHONE_TESTS=1` and someone agrees to it; the rest use fakes (`CaptureSupervisor`'s factories).
