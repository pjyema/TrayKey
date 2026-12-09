# TrayKey.Audio

Everything that turns device or file audio into the exact buffer the detectors want.

- `WasapiCaptureSession` - NAudio 3 `WasapiRecorderBuilder().WithLoopbackCapture()
  .WithSharedMode().WithEventSync()` for this PC's sound, or, for the microphone (`AudioSource.Microphone`),
  the default capture device, raw when it offers it, appending into a `ListeningBuffer` with arrival
  timestamps. (`WithDefaultDeviceStreamRouting()` cannot be combined with loopback; following
  a default-device change is `CaptureSupervisor`'s job - it rebuilds this on a device-change
  notification, and `SwitchSourceAsync` moves it between the two sources.) A microphone that delivers
  only zeros is reported (`SilenceWatch`), one that Windows refuses is not retried (`CaptureErrors`),
  and what it hears is measured, never kept (`InputLevel`). Its audio reaches the buffer through
  `MicrophoneLevel` (Core): a gate that makes a quiet room silence and a slow gain that brings music to a level
  the key models read well.
- `AudioDevices` and `AudioDevice` - the outputs and microphones that are plugged in, by Windows' endpoint ID and name, for the tray's device
  menus. `CaptureSupervisor.ChooseDeviceAsync` gives a source the device the person chose (`WasapiCaptureSession` captures it with
  `WithDevice`, in loopback for an output), or Windows' default when none is chosen or the chosen one is unplugged. `SystemDeviceWatcher` tells
  the supervisor what moves the device; `DeviceRelevance` is its pure rule for which notifications count.
- `OutputConnections` - whether the output being heard is Bluetooth or wired, for *Light delay*'s *Automatic* choice. No Windows API reports
  how late a Bluetooth output plays, but its endpoint belongs to a physical device (its container ID), and a Bluetooth device has,
  in that container, a device of the `BTHENUM` or `BTHLE` enumerators; the endpoint's own enumerator would miss a laptop whose Bluetooth
  audio goes through the sound chip. The answer reaches the tray in `CaptureStatus.Output`, and the microphone has none.
- `MediaSessionWatcher` - Windows' media sessions (the transport controls behind the volume flyout),
  reported as a `MediaSessionState`: the session's title, artist and player, and whether it plays. It
  is event-driven, keeps titles in memory only, and follows one session (the one already playing, so
  two players do not swap the track back and forth). What a change means is decided in Core, by
  `TrackChangeDetector`, and applied to the buffer by `TrackFollower`.
- `MonoResampler` - any mix format (44.1/48/96 kHz; float32 or 16/24/32-bit PCM; any channel
  count) to mono at exactly 22,050 Hz, via NAudio's WDL resampler.
- `AudioFileMonoSource` - WAV directly, everything else (MP3, M4A/AAC, FLAC, WMA) through
  Windows Media Foundation, through the same `MonoResampler` the live path uses.

Deliberately **not** using `.WithLowLatency()`: we buffer seconds of audio, so minimum-period
wake-ups would cost CPU for no benefit. Loopback delivers nothing while nothing plays, which
is what makes idle free - and why a pause arrives as a gap, not as silence.
