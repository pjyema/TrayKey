# tests/

xUnit v3 on Microsoft.Testing.Platform. `dotnet test` must pass **with no audio device and
with no downloaded model** - tests needing `skey.onnx` skip themselves when `ModelLocator`
cannot find it.

- **Synthesised fixtures**, generated at test time rather than committed: chord progressions
  in known keys (`ToneFixtures`), drum grooves and metronomes at exact tempos
  (`DrumFixtures`). Nothing binary in git and exact ground truth.
- **Real listening logs** (`ListeningLogFixtures`): raw S-KEY readings transcribed from live
  sessions. The key smoothing's defaults were chosen against these; they are regression data.
- **`FakeKeyDetector`**: reads a key from coded sample values, so buffering, segmenting,
  scheduling and smoothing are tested exactly with no model.
- **End-to-end**: known-key audio through the real model, including a two-track replay with a
  gap; known-tempo grooves through the tempo detector; an AAC file through Media Foundation.
- **Format coverage** for the resampler across 44.1/48/96 kHz and int16/int24/int32/float32.

Evaluation against real music is `traykey --eval`, run by hand on a local folder. Audio used
for that - personal libraries or research datasets - must never be committed.

## Two test projects, on purpose

- **`TrayKey.Tests`** covers the pipeline (Core, Audio, KeyDetection, TempoDetection). It never
  references `TrayKey.Tray`: if UI types could leak into its tests they could leak into the pipeline.
- **`TrayKey.Tray.Tests`** covers the tray: its text and layout in English, Spanish and the pseudo-locale, the contrast of the
  palettes, the settings, the frame clock and the controls. It creates real windows, shown off screen and invisible, in the `Windows` collection
  (the forced theme is process-wide); a test that expects motion gives the frame clock a time it steps by hand. It sees `TrayKey.Tray`'s
  internals through `InternalsVisibleTo`. How the UI looks is checked with `TrayKey.exe --snapshots` and `--opening`.
- Shared fakes (the beat followers, the two clocks) live in `tests/Shared` and are compiled into both projects.
- **No test opens a microphone**: they use fakes. The one hardware test (`MicrophoneCaptureTests`) is skipped unless
  `TRAYKEY_MICROPHONE_TESTS=1`.
