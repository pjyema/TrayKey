# docs/images

Pictures of the app that the README and the other documents show.

| File | Where it is used |
|---|---|
| `analysis-window-dark.png` | `README.md`, `docs/USAGE.md` |
| `avatar.png` | GitHub account settings, uploaded by hand; made by `tools/icon/make-social.mjs` (500 by 500) |
| `cant-hear-dark.png` | `README.md` |
| `installer-dark.png` | Not shown at present; the installer's welcome page, made by `tools/installer/run-installer.ps1` (not `--snapshots`) |
| `icon.png` | A copy of `tools/icon/png/logo-256.png` (the README draws the logo in `readme/hero-*.svg` instead) |
| `menu-dark.png` | `README.md`, `docs/USAGE.md` |
| `panel-microphone-dark.png` | `README.md` |
| `panel-demo.gif` | `README.md`: a screen recording of the panel on two songs, cropped to the panel, the waiting parts at 4× speed and marked (366 by 496, 15 frames a second) |
| `panel-dark.png` | The website |
| `panel-dark-es.png` | The website only: `panel-dark.png` in Spanish (`--snapshots <folder> --theme dark --language es`, the settled-full state) |
| `panel-high-contrast.png` | `README.md`, `docs/USAGE.md` |
| `panel-light.png` | The website |
| `panel-light-es.png` | The website only: `panel-light.png` in Spanish (`--theme light --language es`, the settled-full state) |
| `social-preview.png` | GitHub repository settings, uploaded by hand; made by `tools/icon/make-social.mjs` (1280 by 640) |
| `settings-dark.png` | `README.md`, `docs/USAGE.md` |
| `welcome-light.png` | `docs/USAGE.md` |

## `readme/`

The README's drawn pictures, hand-written SVG in the app's own colours (the palette in `src/TrayKey.Tray/Styling/WindowsTheme.cs`, the Camelot
colours of `CamelotBadge.ColourOf`, the logo of `tools/icon/logo.svg`). Each comes as `-dark` and `-light`, chosen by GitHub's `<picture>`
with `prefers-color-scheme`. The key in all of them is A minor (8A, `#D8795A`), the key every screenshot shows.

| File | What it is |
|---|---|
| `hero-*.svg` | The README's header: the logo and the name, and a taskbar corner whose tray icon is the key tile, with the twelve note bars above it |
| `wheel-*.svg` | The Camelot wheel with A minor and the keys that mix with it lit (7A, 9A, 8B), and beside it each of them named and why it mixes |
| `timing-*.svg` | The first guess at about 3 s (the tile faded, as the tray draws a provisional key) and the settled key at about 20 s |
| `rule-*.svg` | The divider between the half for people who use the app and the half for people who build it: twelve small note bars and a line |

The website (its own repository) keeps copies of `panel-light.png`, `panel-dark.png`, `panel-high-contrast.png`, `panel-light-es.png` and `panel-dark-es.png` (its Spanish pages show the last two); when these change, run `npm run sync-app` there.
