# TROUBLESHOOTING.md - when something is off, and what it cannot do

The [README](../README.md) has the short version; everything the app does is in [USAGE.md](USAGE.md).

- **No key ever appears.** Run `TrayKey.exe --self-test` from a terminal in its folder: it checks the
  key models, the detectors and the panel, and says which step fails.
- **Are the app's own key networks there?** The self-test's "TrayKey's own key model" line says. Without
  `models\traykey-key.onnx` the app runs S-KEY and madmom's network, and is right a little less often.
- **"Basic key detection".** The key model file is missing from `models\` beside the app. Reinstall, or
  extract the ZIP again, and start the app again.
- **"Can't hear" a player.** Set the player to play through the default output, or choose the output it plays through
  under *Output device* in the tray menu, or turn its exclusive mode off.
- **The microphone does not start.** If the panel says Windows is blocking it, turn on *Let desktop apps access your
  microphone* in Settings > Privacy & security > Microphone (the notice's link opens the page), then open the panel
  again and the app tries once more. "The microphone is silent" means it delivers nothing at all: check that it is not
  muted in Windows' sound settings.
- **The microphone hears a call-quality sound.** A Bluetooth headset made the default input drops to a narrow
  hands-free sound that no key can be read from; choose the laptop's or a plugged-in microphone under *Input device* in
  the tray menu (or as the default input in Windows).
- **Something else.** Open an [issue](../../../issues) with the text from *Copy diagnostics*.

## What it cannot do

- Windows only, and it listens to the whole system output, not to one app (or, with the switch on, to the microphone,
  whose answers are rougher: see [USAGE.md](USAGE.md#listening-through-the-microphone)).
- Exclusive-mode and protected audio cannot be heard through loopback; that is how Windows works, and
  any app that listens through loopback has the same limit. The app says when it happens.
- A player that does not tell Windows what it is playing (no media session) gives the app only the sound. There a
  silence of a second or more still starts a new analysis, so a piece with long rests shows "listening" again
  after each one, and a slow piece may take longer to settle. Spotify, browsers and most players do announce
  their tracks, and then the key holds through rests.
- The key tile's light follows the beat the model hears at its own level, which is not always the BPM shown: on about one track in six it pulses at double or half the annotated tempo, or on the off-beat. It does not know where
  a bar begins (no accent on the first beat), and it cannot know how late your headphones play the sound: Bluetooth adds 0.1-0.3 s, so *Light delay*'s *Automatic* waits 0.2 s for a Bluetooth output (and never while you listen through the microphone), and you can set it by eye. With no steady beat (speech, a pad) it fades and only the
  loudness moves the light. The BPM range changes the BPM shown, not the light.
- It is not a library tagger or a DJ suite: for tagging files, [OpenKeyScan](https://www.openkeyscan.com/)
  and [Mixxx](https://mixxx.org/) do that well.
