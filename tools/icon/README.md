# The logo and its icon pipeline

The logo is a leaning block of two triangles: a major chord (the deep half) and its relative minor (the light half), the two neighbouring
cells of the Tonnetz that share an edge, as the two chords share two notes. It is the picture of the exe, Start, the taskbar button, the
title bars, Alt+Tab, the installer and Explorer, and it stands in for the app on the website and on GitHub.

## What is here

| File | What it is |
|---|---|
| `logo.svg` | The master, drawn on a 256 grid with softly rounded corners. Serves every size above 24 px. |
| `logo-24.svg` | The 24 grid drawing, its long edges on whole pixels, no rounding. Serves 20 and 24 px. |
| `logo-16.svg` | The 16 grid drawing, hand-simplified the same way. Serves 16 px. |
| `render-pngs.mjs` | Renders the SVGs to `png/logo-<size>.png` (16, 20, 24, 32, 40, 48, 64 and 256 px). |
| `png/` | The rendered PNGs, committed. The installer art uses them, and the website keeps copies (`npm run sync-app` there). |
| `make-icon.ps1` | Packs the eight PNGs into `src/TrayKey.Tray/TrayKey.ico`. |
| `check-icon.ps1` | Fails unless the `.ico` holds those eight sizes, each a 32-bit PNG equal to its file in `png/`. |
| `social.html`, `avatar.html`, `make-social.mjs` | The pictures GitHub shows: `node tools/icon/make-social.mjs` photographs the two pages into `docs/images/social-preview.png` (1280 by 640) and `docs/images/avatar.png` (500 by 500), with the Playwright and fonts of the website's repository (the checkout beside this one, `Key-find-tray-website`, after `npm ci` there). Uploading them is by hand: Settings > General > Social preview of the repository, and Settings > Public profile > Profile picture of the account. |

## Why it is made this way

- **Colours.** Major `#8C29AD`, minor `#B85AD8`: Camelot number 5 from the tray badge's own formula (`CamelotBadge.ColourOf`, hue 285,
  saturation 0.62, lightness 0.42 and 0.60), so the logo belongs to the app's colour system. The light half clears 3:1 on both a dark and a
  light taskbar; the deep half alone does not on dark, which is why the mark is two-tone. They live only in these files: no C# literal.
- **Sizes.** Windows draws title bars, menus and the tray at 16, 20, 24, 32, 40, 48 and 64 px depending on the display scale, and the
  taskbar and Explorer from larger images. Windows scales down from the next larger image, so every one of those sizes is stored.
- **Which drawing serves which size.** A 16 grid drawing scaled to 24 puts its edges on half pixels, which draw as soft grey lines, and the
  master at 16 px loses its shape. So 16 px comes from `logo-16.svg`, 20 and 24 px from `logo-24.svg`, and the rest from the master. (20 px
  is the 24 drawing scaled by a sixth, so its top and bottom rows are a little soft.)
- **Why SVG, PNG and a script that packs.** The SVGs are the one source. GDI+ cannot read SVG, and redrawing the art in it would leave two
  drawings to keep equal, so `render-pngs.mjs` uses the sharp library that the website's repository installs (the checkout beside this one, `Key-find-tray-website`; nothing new is installed) and
  `make-icon.ps1` only packs. The results are committed, so a build needs no Node.

## To change the logo

1. Edit the SVGs. Keep the long edges of `logo-16.svg` and `logo-24.svg` on whole pixel rows.
2. `node tools/icon/render-pngs.mjs` (run `npm ci` in `Key-find-tray-website`, beside this repository, first if its `node_modules` is missing).
3. `pwsh tools/icon/make-icon.ps1`
4. `pwsh tools/icon/check-icon.ps1`
5. In the website's repository, `npm run sync-app` copies the new PNGs and `.ico` there.

`render-pngs.mjs` also takes `--out <dir>`, `--sizes <list>` and `--prefix <name>` for pictures of the logo at other sizes.

## The tray icon is not this icon

The icon in the notification area is the live key badge (`CamelotBadge`, `TrayIconPresenter`): the key's code on its colour, and a grey
note when idle. The logo is for everything else.
