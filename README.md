<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/hero-dark.svg">
  <img src="docs/images/readme/hero-light.svg" width="880" alt="TrayKey: the purple leaning-block logo and the name, A minor at 128 BPM, and a taskbar corner whose tray icon is the orange Am tile, with the twelve note bars it hears rising above it">
</picture>

**The musical key and BPM of whatever your PC is playing, live, in the Windows 11 tray.**<br>
Spotify, YouTube, a DJ app, anything. Free and open source. No account, no cloud, nothing leaves your PC (bar the optional update check, below).

**[Download the latest release](../../releases/latest)** &nbsp;·&nbsp; 64-bit Windows 11 &nbsp;·&nbsp; nothing else to install
&nbsp;·&nbsp; [traykey.pabloyema.com](https://traykey.pabloyema.com)

<p align="center">
  <img src="docs/images/panel-demo.gif" width="366" alt="A screen recording of the panel while Spotify plays. In My Life by the Beatles: the panel says A major, settling, then 103 BPM and Confident. The next track, Every Breath You Take by the Police: Listening, a first guess of G sharp minor, then A flat major at 117 BPM. The waiting parts run at four times speed and are marked so">
</p>
<p align="center"><sub>A real recording: two songs in Spotify, the waiting parts at 4× speed.</sub></p>

It listens to what Windows is playing, through the same loopback any recorder uses, so it needs no library of files:

- A first guess within about three seconds, a settled answer within about twenty, held steady instead of flickering between related keys.
- "Confident" means right about four times in five, measured on 2,000 tracks. When it is wrong it is usually a neighbour on the Camelot wheel, which still mixes.
- With a player that uses Windows' media controls (Spotify, browsers, most players) it knows when the next song starts, even with no gap
  between them, and keeps the last 20 tracks with the key each was in longest.
- Keys as `Am`, `8A` or `1m`, in English or Spanish. One switch listens to the microphone instead, for music playing in the room.
- *Analyse a song…* reads a whole file: its key and where it changes, the tempo through the song, and the chords (experimental).

## Download

1. From [**Releases**](../../releases), take `TrayKey-<version>-setup.exe` (it installs for you alone, with no administrator rights) or the
   portable `TrayKey-<version>-win-x64.zip`.
2. Run it. Neither needs .NET installed: everything the app needs is inside, the models (the key, the chords and the beat) included.
3. Click the key in the tray. With setup's *Show the TrayKey icon on the taskbar* box (ticked unless you untick it) it sits by the clock; otherwise, and with the portable ZIP, Windows 11 puts a new icon in the **^** overflow: drag it onto the taskbar to keep it in sight.

> [!WARNING]
> **Windows will warn you first.** The app is not signed with a paid certificate, so SmartScreen says
> *"Windows protected your PC"*: choose **More info**, then **Run anyway**. On a PC with *Smart App
> Control* turned on, Windows does not run unsigned apps at all.
> In place of a signature, each file has a checksum and a build attestation from GitHub (below), and the
> source is all here to read or [build yourself](#building-from-source).

<details>
<summary>Which file to take, and how to check a download</summary>

| File | What it is |
|---|---|
| `TrayKey-<version>-setup.exe` | **Installer.** Installs for you alone, with no administrator rights, adds a Start menu entry, and can start the app when you sign in. Its options page lets you leave out the song analyser (the experimental chord model, about 6 MB, and Explorer's *Open with* entries), which is ticked by default, and the update checker (see *Privacy*), which is not; running setup again adds or removes either. It speaks English or Spanish, by Windows' display language. Uninstall it from the app's own Settings (*Uninstall…*) or from Windows' Settings > Apps. |
| `TrayKey-<version>-win-x64.zip` | **Portable.** Unzip it into a folder of its own (not loose in Downloads) and run `TrayKey.exe`. It never has the update checker. |
| `SHA256SUMS.txt` | The checksums of both. |

**Checking a download.** `SHA256SUMS.txt` lists the checksum of each file (`Get-FileHash <file>` in PowerShell
prints yours). Each release's ZIP and installer also carry a signed statement from GitHub that this project's
release workflow built them from that commit; check one with `gh attestation verify <file> -R pjyema/TrayKey`.

Made and tested for 64-bit Windows 11. Windows 10 version 2004 or later should work, but has not been tested.

</details>

## What you see

What the panel says, label by label:

| On the panel | What it tells you |
|---|---|
| **A minor**, `Am` | The key, as a musical name (`Am`, `F♯`, `B♭m`), a Camelot code (`8A`) or Open Key (`1m`). |
| *Settling…*, *Confident*, *Fairly sure*, *Unsure* | How sure it is. *Confident* is right about four times in five, *Fairly sure* about two in three. |
| **128 BPM** | The tempo. A range such as 70-140 folds every tempo the way DJ software does (87 against 174). |
| *Mixes with* | The keys that mix with it, as tiles in the Camelot wheel's colours: for A minor, E minor, D minor and C. |
| *Notes* | Twelve bars with the key's scale in colour, so you can see *why* it says what it says. |
| *Recent tracks* | The last 20, from Windows' media controls, each with its key and BPM. Click one to copy it. |

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/wheel-dark.svg">
  <img src="docs/images/readme/wheel-light.svg" width="880" alt="The Camelot wheel with A minor, 8A, outlined, and the keys that mix with it lit beside their names: E minor (9A), one step round; D minor (7A), one step back; C major (8B), its relative major; the rest dimmed">
</picture>

The tray icon itself is the key's code on its wheel colour, so a glance is enough. **Win+Shift+K** shows the panel from any program.
Every setting, shortcut and key of the song window is in [docs/USAGE.md](docs/USAGE.md).

**A whole folder for your DJ library:** *Analyse a folder…* in the tray menu finds the key and BPM of every song in a folder and its
subfolders, lists them beside what each file is already tagged with, and **Write tags** saves them into MP3, FLAC, Ogg, Opus and M4A
files. Nothing is written until you press it, tags that are there stay unless you tick *Replace existing tags*, and each file is
tagged as a copy that is checked before it takes the original's place ([how](docs/USAGE.md#analysing-a-folder-and-writing-tags)).

<details>
<summary>The tray menu, Settings, the song window, the microphone, and high contrast</summary>

<p align="center">
  <img src="docs/images/menu-dark.png" width="300" alt="The tray menu: the current key and BPM, now playing, show panel with its hotkey, keep on top, copy, recent tracks, BPM range, pause, start with Windows, settings, log folder, copy diagnostics, quit">
  <img src="docs/images/settings-dark.png" width="360" alt="The settings window: language, key notation, sharps and flats, BPM range, start with Windows and the sound devices, with the version and licence at the foot">
</p>

*Analyse a song…* opens a window for an audio file (WAV, MP3, M4A, FLAC, Ogg Vorbis, Opus and the like, up to 30 minutes). It works
on the machine, like everything else, and keeps no copy of the audio.

<img src="docs/images/analysis-window-dark.png" width="880" alt="The song window for an analysed file: the key tile, the key and BPM, the keys that mix with it and the notes at the top; then a Song card with the outline and a band for each key, a Chords card with the chords as coloured blocks under a bar ruler with Beats per bar (two of the blocks, F and G, have a dashed frame: chords the app is unsure of, with a line under the timeline saying so), a thin frame on the outline showing the part of the song the chords show, and a Tempo card; play and skip buttons, and Open another file at the foot">

The microphone switch, for music that is not on this PC; when a player plays but nothing reaches the app, the panel says so and names it;
and the panel in a Windows high-contrast theme, drawn in the system's own colours.

<p align="center">
  <img src="docs/images/panel-microphone-dark.png" width="260" alt="The panel with the microphone switched on: it listens to the room instead of this PC, and shows the same key, BPM and notes">
  <img src="docs/images/cant-hear-dark.png" width="260" alt="The panel saying: Can't hear Spotify. Spotify says it is playing, but no sound is reaching Speakers, the output TrayKey listens to. The player may be using another output, exclusive mode, or protected audio.">
  <img src="docs/images/panel-high-contrast.png" width="260" alt="The panel in a Windows high-contrast theme, drawn in the system's own colours">
</p>
</details>

## How fast, how right

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/timing-dark.svg">
  <img src="docs/images/readme/timing-light.svg" width="880" alt="From the first sound: a faded first guess at about 3 seconds, a new reading every 2.5 to 5 seconds, a settled key at about 20 seconds">
</picture>

Measured by replaying labelled music through the live path, so each number is what the tray would have
shown. Key, as the mean MIREX score (1 for the right key, partial credit for a fifth, the relative or the parallel key), with the
share exactly right:

| | GiantSteps+ (544 EDM tracks) | GTZAN (837 clips, 9 genres) | FMAKv2 (640 songs, 17 genres) |
|---|---|---|---|
| **TrayKey, live** | **0.85** (81 %) | **0.77** (72 %) | **0.80** (75 %) |
| Mixed In Key 10.3, whole files | 0.83 (79 %) | - | - |
| rekordbox 7.12, whole files | 0.72 (65 %) | - | - |

Mixed In Key and rekordbox read each whole file; TrayKey's figure is what the tray showed, live. It and Mixed In Key
cannot be told apart on these 544 tracks. Mixed In Key Live, which also listens live, was not measured.

Tempo is within 4 % of the true BPM on 69 to 73 % of tracks, and on 86 to 92 % once the octave error a BPM range folds away is allowed.
With a player that uses Windows' media controls, a new song's key shows about 3 to 4 seconds after it starts. Every corpus, the beat light and the caveats are in
[docs/ACCURACY.md](docs/ACCURACY.md).

## Privacy

- It makes **no network calls**. No account, no telemetry, no updates checked. ONNX Runtime's own telemetry is switched off at start,
  and `TrayKey.exe --self-test` checks that the process holds no socket.
- The one exception is a part you choose: the installer's
  **Update checker** box (not ticked by default, and not in the portable ZIP) adds `TrayKey.Updates.dll`, the only code in the app that can
  reach the network. With it, the app asks GitHub for the latest release of this project (about a minute after it starts, then at most once a day, or
  when you choose *Check for updates…* in the menu) and tells you if a newer version exists; *Check for updates automatically* in Settings turns the
  daily look off. That look sends one HTTPS request that carries the app's name and version and nothing else. The window that tells you of a newer
  version has *Install update*, and only that button downloads anything: the release's checksum list and its setup program, from GitHub, checked against
  each other before the app closes, lets Setup update it in place and starts it again, with your settings as they were. *Skip this version* and *Later*
  download nothing. A copy that Setup did not install (the unpacked ZIP never has the checker) cannot update itself.
  Without the file the app has no update menu item or setting and no network code at all; `--self-test` shows no socket either way.
- Settings and a small log live in `%LOCALAPPDATA%\TrayKey`. The log records what the app did
  (capture started, a track changed, a failure), never a song title or any audio; the titles your player
  reports stay in memory. *Copy diagnostics* in the menu puts what a bug report needs on the clipboard.
- The microphone is opened only while its switch is on, never at start. What it hears is analysed in memory and never
  recorded, stored, logged or sent (only levels, never audio, reach the diagnostics), and Windows shows its own
  microphone icon while it is open.

## When something is off

Run `TrayKey.exe --self-test` from a terminal in its folder: it checks the key models, the detectors and the panel, and says which step
fails. If a player plays but the panel says *Can't hear*, the player is on another output, in exclusive mode, or playing protected audio.
The rest, and what the app cannot do, is in [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md); for anything else, open an
[issue](../../issues) with the text from *Copy diagnostics*.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/rule-dark.svg">
  <img src="docs/images/readme/rule-light.svg" width="880" alt="">
</picture>

## Building from source

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.

```powershell
git clone https://github.com/pjyema/TrayKey.git
cd TrayKey
pwsh models/fetch-models.ps1                  # once: the models, checked against pinned hashes
dotnet build
dotnet test                                   # passes with no audio device and without the model
dotnet run --project src/TrayKey.Tray     # the tray app
dotnet run --project src/TrayKey.Cli      # a console that prints every reading
pwsh tools/release/build-release.ps1          # the ZIP and the installer (needs Inno Setup 7)
```

The console harness also replays files (`--file song.mp3`) and scores labelled folders
(`--eval <folder>`, keys read from names like `"Title [Abm].mp3"` or `"8A - 128 - Title.mp3"`).
[`docs/SETUP.md`](docs/SETUP.md) has the full setup, [`CONTRIBUTING.md`](CONTRIBUTING.md) the rules for a pull request,
[`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) how the code is put together, [`CLAUDE.md`](CLAUDE.md) the commands and
conventions, and [`docs/research/`](docs/research/README.md) what was measured behind each default.

<details>
<summary>How it works</summary>

**How it works.** WASAPI loopback capture (NAudio), or the microphone through a level stage that treats a quiet room as
silence → mono at 22,050 Hz → a rolling 15 s window, started
over at an announced track change (or, without a media session, after a silence) → two key networks through ONNX
Runtime, both our own, with their answers fused, and our own spectral-flux detector for the tempo; the first
reading at 3 s and then every 2.5-5 s → smoothing that weighs evidence over time and holds a settled answer → a
WinForms panel drawn to look like Windows 11's own flyouts. While nothing plays, it runs no timers at all: the next
sound wakes it.
</details>

## Credits

Key detection fuses two small networks of our own, and a third names a song's chords; **madmom**'s key network stands in
for the first two in a copy without their file, and its beat networks time the key tile's light. Audio capture is [NAudio](https://github.com/naudio/NAudio), inference [ONNX Runtime](https://github.com/microsoft/onnxruntime).

<details>
<summary>Every component, its authors, its paper and its licence</summary>

**Key detection** fuses two small networks in one file, both of our own and trained from nothing
([`tools/models/train-key`](tools/models/train-key/README.md)). They learned from the key labels of FMAKv2 (Kong), FMAK (Wong and Hernandez) and Beatport EDM Key
(Faraldo), and from clips of the [Free Music Archive](https://github.com/mdeff/fma) (Defferrard et al.). A copy without that file listens with madmom's key network, as below.

**The chords** in the song window (an experimental feature) come from a network of our own too, trained from nothing ([`tools/models/train-chords`](tools/models/train-chords/README.md)).
It learned from the chords, keys or notes of AAM (Ostermann et al.), RUBATO (Venohr et al.), MusicNet (Thickstun et al.), Slakh2100 (Manilow et al.) and Guitar-TECHS (Pedroza et al.),
from FMAKv2 and Beatport EDM Key above, and from tracks composed for it. A copy without that file shows no chords.

**S-KEY** by Deezer Research was the app's first key network, up to version 1.1.0. No release carries it now; the source can still fetch it to compare against, as a pinned ONNX export
([`aaatmy/skey-onnx`](https://huggingface.co/aaatmy/skey-onnx)) of
[`deezer/skey`](https://github.com/deezer/skey) (code MIT, Copyright (c) 2019-present, Deezer SA; weights for non-commercial research only). Its
architecture derives from ConvNeXt and its front end from nnAudio, both MIT.

> Kong, Q., Meseguer-Brocal, G., Lostanlen, V., Lagrange, M., Peeters, G. *S-KEY: Self-supervised
> Learning of Major and Minor Keys from Audio.* ICASSP 2025. [arXiv:2501.12907](https://arxiv.org/abs/2501.12907)

**madmom's key network** comes from the Institute of Computational Perception, Johannes Kepler University Linz. This
project converted it to ONNX from [`CPJKU/madmom_models`](https://github.com/CPJKU/madmom_models); its weights are
licensed CC BY-NC-SA 4.0, for non-commercial use.

> Korzeniowski, F., Widmer, G. *Genre-Agnostic Key Classification with Convolutional Neural Networks.* ISMIR 2018.

**madmom's chord network** named the chords in the song window up to version 1.1.0. No release carries it now; the source can still fetch it to compare against.

> Korzeniowski, F., Widmer, G. *A Fully Convolutional Deep Auditory Model for Musical Chord Recognition.* MLSP 2016.

**madmom's beat networks**, which time the key tile's light, are converted to a JSON file the same way and under the same licence. The C# that runs them follows madmom's
source code (BSD, 2 clauses; its notice is in [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt)).

> Böck, S., Krebs, F., Widmer, G. *Joint Beat and Downbeat Tracking with Recurrent Neural Networks.* ISMIR 2016.

**Tempo detection** is our own implementation of the approach in Ellis, D. P. W., *Beat Tracking by
Dynamic Programming*, Journal of New Music Research 36(1), 2007.

**The microphone's room check** (it learns a room's own sound, by the minimum-statistics method of R. Martin, 2001)
was tested on recordings of real rooms from the DEMAND database (Thiemann, Ito and Vincent, ICA 2013;
[zenodo.org/records/1227121](https://zenodo.org/records/1227121)), used for development only: none of it is in the repository or the release.

**Audio capture** uses [NAudio](https://github.com/naudio/NAudio) (MIT) by Mark Heath and contributors,
and **inference** [ONNX Runtime](https://github.com/microsoft/onnxruntime) (MIT) by Microsoft. Every
component and its licence is listed in [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt) and audited
in [`docs/LICENSES.md`](docs/LICENSES.md).
</details>

## Licence

| Part | Licence |
|---|---|
| The code | GPL-3.0-or-later |
| TrayKey's own key networks | GPL-3.0-or-later; one of their spectrograms is nnAudio's, MIT |
| TrayKey's own chord network | GPL-3.0-or-later |
| madmom's key and beat networks | CC BY-NC-SA 4.0: non-commercial; separate files the app can run without |

The code is [GPL-3.0-or-later](LICENSE), with the additional permissions in [`LICENSE-EXCEPTION.txt`](LICENSE-EXCEPTION.txt); it comes with
no warranty. Each release has its source beside it (`TrayKey-<version>-source.zip`). The licence covers the
code, not the name: if you change TrayKey and pass it on, please give your copy another name.

The release also carries madmom's key and beat networks, which are separate files under their own licence: their weights may be used for
non-commercial purposes only (CC BY-NC-SA 4.0), so those files may not be used commercially. Built
without the key file (`pwsh models/fetch-models.ps1 -SkipMadmom`) nothing changes while the app's own key networks are there, and without the beat files (`-SkipBeats`) the light has no beat; a copy without them has no such limit.

A personal project, given away free; each release's page says what it changed.
