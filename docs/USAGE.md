# USAGE.md - everything the panel, the menu and the song window do

Everything the panel, the tray menu, Settings, the song window and the folder window do, in full. The [README](../README.md) has the short version;
how often it is right is in [ACCURACY.md](ACCURACY.md), and what to do when something is off in [TROUBLESHOOTING.md](TROUBLESHOOTING.md).

## What it shows

- **The key**, large, written the way you choose: musical names such as `Am`, `F♯` or `B♭m` (the default),
  the Camelot wheel (`8A`) or Open Key (`1m`) (Settings > *Sharps and flats* writes every black key with sharps or with flats, instead of each key's usual spelling),
  and an honest word for how sure it is. "Confident" means right about four times in five,
  measured on 2,000 tracks.
- **In your language**: English or Spanish. The app follows Windows' display language unless you choose one in Settings > *Language* (or in the box on the welcome's first page), and changes
  at once, with nothing to restart. Keys are named the way musicians who speak it name them (`Sol mayor`, `Si♭ menor`); the codes on the tile, the chips and the tray icon, the wheel's colours and the letters under the notes stay as they are.
- **A whole song, when you ask**: *Analyse a song…* in the tray menu opens a window for an audio file (WAV, MP3, M4A, FLAC, Ogg Vorbis, Opus and the like, up to 30 minutes) and shows its key, BPM, how sure, the keys that mix with it, where the key changes, the notes, the tempo through the song and the chord in every part, as blocks along a timeline and a list (the chords are experimental). It works on the machine, like everything else, and keeps no copy of the audio.
  - **Playing it.** Click or drag on the outline or on the tempo chart to move the song to that time, playing or stopped. You can play the song there, with a volume slider and a mute button (the keyboard works it: Space, the arrows, Up and Down for the volume, M to mute, Home and End, and Ctrl+O to open another song; the song has its own line in Windows' volume mixer, named TrayKey, and the slider is remembered).
  - **Chords (experimental).** Chords are an early feature and may be wrong: the card says so. Click a chord, or press Enter on the selected one, to hear the song from where it starts (Shift+Enter plays from the selected one), with the chord that sounds marked as the song plays and named beside the card's title ("Now Am, then F"; with the song stopped, the chords it mostly plays). Each chord is spelled by the key the song is in where it starts. The outline above it has a box, with a light tint, round the part of the song the chords show (all of the outline when they show the whole song), which follows every scroll and zoom; Ctrl with + or − zooms the chords from the keyboard and Ctrl+0 shows the whole song. The selected chord has one border, the text colour, whether the song plays or the chord is unsure. A chord the app is unsure of has a dashed frame (and is read as "unsure"), with a line under the timeline saying so; Choose how many beats make a bar, which the timeline's ruler shows (the first bar starts at the first beat the analysis found).
  - **Opening a song.** Besides the menu, a song opens from the command line (`TrayKey.exe "song.flac"`, or a second copy of the app with a file: the running one opens it), by dropping it on the open window or on the panel (while it is pinned, or opened with its shortcut during the drag: an unpinned panel hides when Explorer takes the focus; a ring and the words *Drop to analyse* show while a song is over either), or from Explorer's *Open with*, which the installer offers for the same file types (it is never made the default).
- **The BPM**, and an optional range such as 70-140 that folds every tempo the way DJ software does (useful when it
  picked the wrong octave, 87 against 174).
- **The key tile** comes alive while music plays: a soft light turns across it, livelier while the key is being found and
  calm once it is settled. The tile keeps its shape and the code never moves.
  Its light also **follows the music**: a soft glow swells on every beat, stronger in louder passages and calmer in a breakdown, or, if you choose, jumps with the loud hits.
  It never pulses more than three times a second, the code never moves, and *Light follows the music* and *Light delay* in Settings turn it off or set its delay (*Automatic*, the default, waits for Bluetooth headphones and speakers and not for wired ones).
- **The keys that mix with it**, as tiles in the Camelot wheel's colours.
- **The notes it hears**, twelve bars with the key's scale in colour, so you can see *why* it says what
  it says. While the panel is open and music plays the bars follow the last three seconds, so they move with the
  chords (Settings turns the motion off, and so does Windows' *Animation effects*).
- **What is playing and the last 20 tracks**, from Windows' media controls, each with its key and BPM: the key the
  song was in for the longest, so an outro in another key does not rename it. The panel shows the latest two and
  scrolls for the rest. Click one to copy it:
  `Strobe - deadmau5: E minor, 128.0 BPM` (with Camelot: `E minor (9A), 128.0 BPM`).
- The tray icon itself is the key's code on its wheel colour, so a glance is enough.
- **Settings, one click away**: the gear at the bottom right of the panel, or the tray menu. It is laid out in cards like Windows 11's own (*General*, *Panel*, *Shortcuts*, *About*), with *Language* first. *Show the welcome*, in *About*, brings the first-run welcome back, and on a small screen the cards scroll under a foot with the Close button that stays in view.

<p align="center">
  <img src="images/menu-dark.png" width="300" alt="The tray menu: the current key and BPM, now playing, show panel with its hotkey, keep on top, copy, recent tracks, BPM range, pause, start with Windows, settings, log folder, copy diagnostics, quit">
  <img src="images/settings-dark.png" width="360" alt="The settings window: language, key notation, sharps and flats, BPM range, start with Windows and the sound devices, with the version and licence at the foot">
</p>

<details>
<summary>More screenshots: the welcome, the song window, and high contrast</summary>
<p align="center">
  <img src="images/welcome-light.png" width="340" alt="The welcome on the first run: a window that says what the app does and shows the key it hears as it plays, with the notes moving under it, then where its icon is, its shortcuts, and how keys are written">
  <img src="images/analysis-window-dark.png" width="700" alt="The song window for an analysed file: the key tile, the key and BPM, the keys that mix with it and the notes at the top; then a Song card with the outline and a band for each key, a Chords card with the chords as coloured blocks under a bar ruler with Beats per bar (two of the blocks, F and G, have a dashed frame: chords the app is unsure of, with a line under the timeline saying so), a thin frame on the outline showing the part of the song the chords show, and a Tempo card; play and skip buttons, and Open another file at the foot">
  <img src="images/panel-high-contrast.png" width="340" alt="The panel in a Windows high-contrast theme, drawn in the system's own colours">
</p>
</details>

## Using it

- **Click** the tray icon for the panel; click elsewhere or press **Esc** to close it. **Right-click**
  for the menu. With setup's *Show the TrayKey icon on the taskbar* box ticked (the default) the icon sits by the clock; otherwise,
  and with the portable ZIP, Windows 11 puts a new icon in the **^** overflow: drag it onto the taskbar to keep it in sight. Windows'
  own switch for it is in Settings > Personalization > Taskbar > *Other system tray icons*.
- **Win+Shift+K** shows or hides the panel from any program (change it in Settings, where a second hotkey copies
  the key and BPM, off until you choose one).
- The **pin** at the panel's top right (or **Keep panel on top** in the menu) keeps it on screen while you
  work, and you can drag a pinned panel wherever you want it; the tray icon hides it again. The panel starts unpinned each time the app starts.
- It follows the output it listens to (Windows' default unless you chose one), sleep and wake, and light, dark and high-contrast themes on
  its own.

If a player says it is playing but nothing reaches the app, the panel says so and names the player:
it may be playing through another output device, in *exclusive mode*, or protected (DRM) audio. The
app listens to Windows' default output, or the one you chose in the tray menu.

<p align="center">
  <img src="images/cant-hear-dark.png" width="340" alt="The panel saying: Can't hear Spotify. Spotify says it is playing, but no sound is reaching Speakers, the output TrayKey listens to. The player may be using another output, exclusive mode, or protected audio.">
</p>

## Analysing a folder and writing tags

*Analyse a folder…* in the tray menu (under *Analyse a song…*, and greyed with it if setup left the song analyser out) asks for a
folder and lists every song in it and in its subfolders: the same file types as the song window, up to 30 minutes each. Hidden files,
and folders that are only links to other folders, are left out.

- **The key and BPM are the ones the song window would show** for the same file, several files at a time, in the background. *Cancel*
  stops; what was analysed stays in the list. A file that cannot be read, is too long or is silent says so in its row and the rest go on.
- **Each row** has the file, the key, how sure (if Settings shows that), the BPM, the key and BPM the file is **already tagged** with,
  and a status. A `?` after a key or BPM means too little was heard for it to mean much: it is shown but never written.
- **Nothing is written until you press *Write tags*.** The key is written the way you chose to see keys (`Am`, `8A` or `1m`, with your
  sharps and flats) and the BPM as a whole number. Only empty tags are filled, unless you tick *Replace existing tags* (off every time
  you open a folder). The fields are the ones DJ software reads:

  | Files | Key | BPM |
  |---|---|---|
  | MP3 | `TKEY` | `TBPM` |
  | FLAC, Ogg Vorbis, Opus | `INITIALKEY` | `BPM` |
  | M4A | `initialkey` (freeform atom) | `tmpo` |

  WAV and every other type (`.mp4`, `.aac`, `.wma`, `.aiff`) are analysed and listed, but never written to.
- **Your files are protected.** A file is never edited where it lies: it is copied beside itself, the copy is tagged, then checked
  (the audio and every other tag and picture must be unchanged) and only then takes the original's place. A copy that fails the check is
  thrown away. Read-only files and files another program has open are skipped and say so.
- If the PC or the app stops in the middle of a write, the song is still whole. A leftover `~traykey-….tmp` beside it is an unfinished
  copy and can be deleted. A leftover `….traykey-backup` is the song as it was before: if the song itself is missing, rename it back.

## Listening through the microphone

For music that is not on this PC: a phone, a record player, a band, a speaker across the room. Switch on the
microphone at the panel's foot (or *Listen through the microphone* in the tray menu) and the app listens to
Windows' default input (or the one you chose under *Input device* in the tray menu or in Settings) instead of this PC's sound, and
shows the same key, BPM and notes. Switch it off, or restart the app, and it is back on the PC's sound: the switch is
never remembered, though the microphone you chose is.

<p align="center">
  <img src="images/panel-microphone-dark.png" width="340" alt="The panel with the microphone switched on: it listens to the room instead of this PC, and shows the same key, BPM and notes">
</p>

- **It is rough.** A room, a speaker and a microphone blur the music, so expect fewer right keys than from the PC's
  own sound. Measured on GTZAN clips processed to imitate a speaker heard in a room, about 56 % of the keys were exactly
  right (mean MIREX 0.63, against 0.72 for the same clips from the PC's sound); music only a little louder than a busy
  room does worse, about 0.54 to 0.59. Hold the microphone nearer the music, and give it a few seconds more: sound has to
  last about two seconds before it counts as music, so the first key comes that much later than from the PC's sound.
- **A quiet room reads as nothing heard.** The app learns the room's own sound (a fan, a street, a refrigerator) and
  ignores it, and a passing noise (a dish, a door) is over before it counts, so the panel says *Nothing heard*, with flat
  notes and no key. Measured on recordings of real rooms (a kitchen, a living room, a washing room, a hallway, an office),
  most clips stayed silent, but a living room with a steady hum, and talk that goes on, can still show a key.
- **The light does not wait.** *Light delay* applies to the PC's sound only; the microphone's light is never held
  back.
- **Private.** The microphone is opened only while the switch is on, never when the app starts. What it hears is
  analysed in memory and never recorded, stored, logged or sent, and Windows shows its own microphone icon while it
  is open.

## Choosing the output or the microphone

By default the app follows Windows: the default output for this PC's sound, the default input for the microphone. When
that is not the device you mean (a microphone you never use that Windows made the default, an output other than the
one a player is set to), open the tray menu and choose under *Output device* or *Input device* (Settings has the same two boxes, under *Sound*). The lists show what is
plugged in now, with *Windows default* first; the choice is remembered. If the device you chose is unplugged, Windows'
default stands in until it is back (the menu shows it as *not connected*), and the app moves back to it by itself.
While a device is chosen, Windows changing its default does not move the app.
