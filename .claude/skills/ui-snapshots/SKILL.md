---
name: ui-snapshots
description: Use after any UI change, before calling it done. Renders the panel in every state, the settings window, the welcome, the toast, the menu and the tray icon in light, dark and high contrast, in English and Spanish, as PNGs, and checks them
argument-hint: [folder, default TestResults/shots]
disable-model-invocation: true
---

A UI change is not done until it has been *seen*. `TrayKey.exe --snapshots <folder> --theme light|dark|high-contrast
[--language en|es]` shows each panel state, the settings window, the toast and the tray menu on a plain backdrop, saves the
screen as PNGs, and draws the icon sheet. The panel is captured from the screen, not painted to a bitmap, because rounded
corners, shadow and border are the window manager's. `$ARGUMENTS` is the folder; default `TestResults/shots`
(git-ignored), with a subfolder per language and theme. `high-contrast` shows the palette of Windows' black high-contrast
theme: a session must not switch the person's own high contrast on to look at it.

## 1. Warn, then run

Windows flash up on the real screen for about 25 seconds per run (six runs: three themes, two languages), over whatever the
person is doing. Say so before starting, and do not run it while a timed measurement is going. Do not cut its output short
with `| Select-Object -First n`: the tool keeps running and holds `TrayKey.exe` open, which fails the next build.

```powershell
dotnet build -c Release src/TrayKey.Tray
$exe = (Resolve-Path 'src/TrayKey.Tray/bin/Release/net10.0-windows10.0.19041.0/TrayKey.exe').Path
$out = 'TestResults/shots'   # or $ARGUMENTS
foreach ($t in 'dark','light','high-contrast') { foreach ($l in 'en','es') {
    Start-Process $exe -ArgumentList '--snapshots', "$out/$l/$t", '--theme', $t, '--language', $l -Wait -WindowStyle Hidden } }
```

`TrayKey.exe` is a GUI program: `& $exe ...` returns at once, so a loop started that way runs all six at the same time and the windows
cover each other. Run one at a time (`Start-Process -Wait`). **Ask the person when to start**: they use the PC meanwhile, and stop
at once when told to (kill only the `--snapshots` processes, never the installed tray). **For a change to the analysis window only, add
`--only analysis`** (`--only welcome` for the welcome only): it photographs just its states (a few seconds a run instead of about a minute), and
look only at those pictures, one at a time, saying what each shows. The whole sheet is for a change to the panel, Settings, the welcome or the shared widgets.

A `WARNING: ... shows another window, or not the subject` line means another window covered the stage on all four
tries (the margin round the subject is checked along all four edges, not just the corners), or the subject did not
appear: that shot is not clean, and may hold part of the person's screen, so delete it and run again. Look at each
image for anything that is not the tool's own backdrop before keeping or describing it. A window of the person's own over the
backdrop spoils a shot, and the settings window's title bar varies with the active window: compare two runs pixel by pixel and
judge a difference by where it is. The moving parts have their own tool, `TrayKey.exe --motion <folder> --theme dark|light` (see `docs/TESTING.md`), and
`TrayKey.exe --opening <folder> --theme dark|light|high-contrast` films how the windows open (it flashes windows too; screen unlocked). The tool photographs the scale the
display is at; for a layout change, run it at 100, 150 and 200 % where the machine allows.

## 2. Look at all of them

Read the PNGs, not just the code. `panel-<state>-<theme>.png` is idle, buffering, provisional, settled,
settled-full (now playing and recents), doubled, camelot, musical-flat (B♭ minor, the flat-and-minor case), openkey, no-notes, last-heard, basic,
problem and cant-hear, with `pinned` (the pin on), `pinned-pointer` (the pin on, the pointer over it: shown, not the real pointer) and
`notes-live` (motion on, the live notes posed, the tile mid-turn, so its light differs from run to run). `settings-*`, `settings-hotkey-problem-*`, `settings-hotkey-recording-*`, `toast-*`, `menu-*` and `icons-*` complete the set, and `welcome-1..4-<theme>` (the welcome's pages) with `welcome-1-playing`, `welcome-1-no-key-model`, `welcome-3-no-shortcut` and `welcome-3-tried`. The song analysis window
is `analysis-<state>-<theme>.png` (`--only analysis` makes just these): analysing, analysing-late, done, three-per-bar, long, long-title, short, edited, playing (the
tile's light is off: the tool has animation off), chord-editor, error, tempo-change, one-section and no-chords. Check, in
every theme:

- nothing cropped, overlapping or running off an edge (a status line and a banner must wrap);
- text is readable against its surface (`ReadabilityTests` checks the contrast numbers, not the look);
- corners are rounded, the border is a hairline, and the light theme has its shadow;
- the notes bars, the tiles and the buttons agree with the theme, and in high contrast use the system highlight;
- `menu-*` has rounded corners and a soft shadow, plain check marks and no gutter down the left;
- `icons-<theme>.png` is legible at 16, 24 and 32 px, including a three-character code like `12B`.

Sizes here are physical pixels: on a 200 % display a 360-pixel-wide panel is 720 pixels in the image.

## 3. Say what you saw

Report what looks wrong in plain words, or that nothing does, and where the PNGs are. Look at the Spanish set too: longer
words are where wrapping and clipping show first.

## 4. For the analysis window

The window is the panel's sibling, so put `panel-settled-<theme>.png` beside `analysis-done-<theme>.png` and judge both together. For each picture, in each
theme and in Spanish, say pass or fail for these, with where a fail is:

1. **Alignment.** The header, every module and the foot's first control share one left edge (24 lp in); every module's right edge is one line.
2. **Rhythm.** Module padding 16 lp, modules 12 lp apart, title to content 8 lp: measure in the PNG (pixels over the scale).
3. **Hierarchy.** Three title sizes only: the key name, then the song title and module titles (equal), then body. No body text as large as a title.
4. **Nothing clipped.** Descenders whole ("p", "g", "y"), no ellipsis where the text would fit, nothing off an edge, also at the smallest size.
5. **Grounds.** No rectangle of another grey behind the tile, notes, chips, waveform, timeline or tempo lane (`SiblingTests` checks the palettes, not the look).
6. **The sibling test.** The tile, notes and chips look like the panel's: colours, corner radius, bar widths, label style.
7. **Accent discipline.** The accent is on the primary button, focus rings, the tempo steps and the chips' checks and outline, and nowhere else.
8. **Honest loading.** The loading picture has no bar, no percentage, nothing that hints at a share done.
9. **High contrast.** Every module outlined, every text white or the system highlight, no colour that is not a system colour.
10. **Calm.** No shadow, gradient or glow except the tile's own light, and no icon that is not a control.

Report, per picture, the items that failed or "all pass"; one you cannot judge goes to the maintainer with the picture.
