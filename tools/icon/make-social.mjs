// Photographs the two pictures GitHub shows for the project: docs/images/social-preview.png (1280 by 640, the repository's social preview)
// and docs/images/avatar.png (500 by 500, an account's picture). Run from the repository root:
//
//   node tools/icon/make-social.mjs
//
// Each picture is a small HTML page beside this file, opened as a file:// URL at its own size in the Chromium that the website repository's
// Playwright already installed (the checkout beside this one, Key-find-tray-website, after `npm ci` there), the way its scripts/make-og.mjs
// photographs the share card; nothing new is installed and nothing is fetched (the pages read the logo from this repository and the site's two
// fonts from that checkout). Uploading them to GitHub is by hand: see tools/icon/README.md.
import { createRequire } from 'node:module';
import { writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const here = import.meta.dirname;
const root = resolve(here, '..', '..');
const website = join(root, '..', 'Key-find-tray-website');
const { chromium } = createRequire(join(website, 'package.json'))('@playwright/test');

const pictures = [
  { page: 'social.html', width: 1280, height: 640, out: join(root, 'docs', 'images', 'social-preview.png') },
  { page: 'avatar.html', width: 500, height: 500, out: join(root, 'docs', 'images', 'avatar.png') },
];

const browser = await chromium.launch();
try {
  for (const picture of pictures) {
    const page = await browser.newPage({
      viewport: { width: picture.width, height: picture.height },
      colorScheme: 'light',
      reducedMotion: 'reduce',
      deviceScaleFactor: 1,
    });
    await page.goto(pathToFileURL(join(here, picture.page)).href);
    await page.evaluate(() => document.fonts.ready);
    writeFileSync(picture.out, await page.screenshot({ type: 'png' }));
    await page.close();
    console.log(`${picture.out} written (${String(picture.width)} x ${String(picture.height)}).`);
  }
} finally {
  await browser.close();
}
