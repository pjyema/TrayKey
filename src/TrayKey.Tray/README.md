# TrayKey.Tray

The tray app (`TrayKey.exe`) - the only project that knows a user exists. WinForms,
`net10.0-windows10.0.19041.0`.

If UI types ever leak out of this project and into the pipeline, both the CLI and any future
Avalonia port become impossible. That is the rule this project exists to keep.

- **Icon:** the current key's code (Camelot, Open Key or musical) on its wheel colour; translucent while
  provisional; a grey note while nothing plays. Drawn for the taskbar's DPI and redrawn when it changes.
  Tooltip: "A minor · 8A · 124 BPM", or what is wrong ("can't hear Spotify").
- **Panel** (left-click; `InfoPanel`, drawn from one `PanelState`): the key, large, with its certainty in
  words; the BPM; the keys it mixes with as tiles; the notes heard (measured only while the
  panel is open); now playing and the last 20 tracks, click to copy; a notice at the top for
  a player that plays unheard, a missing key model or a microphone Windows will not give (`PanelNotices`, some with a link
  to the Windows settings page that fixes it). Opens from the taskbar's edge, hides
  on focus loss or Esc unless pinned on top (the pin at its top right, or the menu's *Keep panel on top*). Its footer has
  the microphone switch before the gear: on, the app listens to the room instead of this PC's sound (the same switch is
  the menu's *Listen through the microphone*); never remembered, so the app starts on this PC.
- **Menu** (`TrayMenu`, Windows 11's look): the reading and now playing, show panel, keep on top, copy key and
  BPM, recent tracks, BPM range, pause (stops capture entirely), listen through the microphone, output device and input device (submenus,
  `DeviceMenu`: *Windows default* first, then the devices plugged in, read from Windows each time the menu opens; a choice is kept in the
  settings file by endpoint ID and name, and one that is unplugged is listed as *not connected*, `DeviceEntry`), start with Windows (the current user's Run
  entry, honouring Task Manager's switch), settings, open log folder, copy diagnostics, quit.
- **Welcome** (`WelcomeWindow`, opened by `WelcomeHost`): on the first run, instead of the panel, a window of four short
  pages (what it is doing, with a language box at the top and the key it hears live under its words: tile, name, tempo and the moving notes; where its icon is;
  the shortcuts; how keys are written); once, and never by itself again (`LaunchRules`). The first page runs a frame clock of its own, and only while it is showing.
- **Settings window:** cards under *General*, *Panel*, *Shortcuts* and *About* that scroll on a small screen: language (English, Spanish or Windows'), notation,
  BPM range, what the panel shows, the light and its delay (*Automatic* by default: Bluetooth waits, wired does not, the microphone never), start with Windows, two global hotkeys
  (`HotkeyManager`, tried against Windows before they are kept; the panel's is Win+Shift+K until the person changes it,
  `TraySettings.DefaultPanelHotkey`), and the version with a link to the notices.
- `ListenerHost` runs `LiveAnalyzer` on a background loop over `CaptureSupervisor`, which follows
  default-device changes; power resume triggers a capture rebuild; media sessions (this PC's sound only, never the
  microphone's) start a new analysis on a new track and report a player that plays unheard (`InaudiblePlaybackWatch`).
  `SourceSwitch` is what the microphone switch does to the track history on the way.
- Light, dark and high contrast follow Windows live (`WindowsTheme`); the accent is the person's own.
- Single instance per user (named mutex, which the installer also checks). Settings in
  `%LOCALAPPDATA%\TrayKey\settings.json`; a small rolling log, crash traces included, in
  `%LOCALAPPDATA%\TrayKey\logs\`. Nothing leaves the machine.
- `TrayKey.exe --self-test` checks a copy as unpacked (the key model, the detectors, the panel) and exits
  0 when all is well; `--snapshots <folder> --theme light|dark|high-contrast` photographs every state, and
  `--opening <folder> --theme light|dark|high-contrast` films how the panel, Settings and the welcome open and reports any picture that
  shows something that is not the window.

## Folders

The namespace of a file is `TrayKey.Tray` and its folder (the build enforces it, IDE0130):

| Folder | What is in it |
|---|---|
| `App` | the tray application context and the parts it is made of (the icon, the hotkeys, the diagnostics report, power events), the listening loop (`ListenerHost`), settings and their store, start-up rules |
| `Shell` | the tray menu, the toast, notification policy, display metrics |
| `Flyout` | the panel (`InfoPanel`, with `PanelContent` for what a state shows and `PanelMove` for dragging it) and what it is made of: the key tile, the notes, the track list |
| `Analysis` | the window a song is analysed in, the host that keeps it, and its loading view (the tile, the stage chips) |
| `Preferences` | the settings window |
| `Onboarding` | the welcome window and its pages |
| `Updating` | the optional update check and install: loading the checker and downloader by path, the schedule, the one-shot timer, the controller, the update window and its host, the hand-off to Setup, and the beta-only folder a whole update can be read from (nothing here touches the network) |
| `Hotkeys` | the global hotkeys: parsing, registering, the box that records one |
| `Localization` | the words (`DisplayText`, `Words`), the language, key notation choices |
| `Styling` | colours and themes, type, shapes, glyphs, the Camelot badge, the DWM frame |
| `Animation` | the frame clock, easing, the tile's light, the pulse driver, the motion preference |
| `Widgets` | the back-buffered surface and the own-drawn buttons |
| `Platform` | every native call, one class per DLL |
| `Tools` | the developer tools inside the exe: `--self-test`, `--snapshots`, `--motion`, `--opening`, and their measuring helpers |
| `Resources` | `Strings.resx` and its translations |

Do **not** add `PublishAot` or `PublishTrimmed`: WinForms cannot be Native-AOT compiled and
trimming is disabled for it at the SDK level (COM marshalling). Low idle cost comes from being
event-driven - loopback delivers no callbacks while nothing plays.
