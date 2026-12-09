// Renders the logo's SVGs to PNGs, one per size. Run from the repository root:
//
//   node tools/icon/render-pngs.mjs [--out <dir>] [--sizes <list>] [--prefix <name>]
//
// Writes <out>/<prefix><size>.png; the defaults are tools/icon/png, the eight sizes of TrayKey.ico and the prefix "logo-".
// A size of 16 or less is drawn from logo-16.svg, 17 to 24 from logo-24.svg and anything larger from logo.svg: the small drawings are
// placed on whole pixels by hand, while the master scaled down would blur its edges and lose its shape.
//
// The SVGs are the one source and GDI+ cannot read SVG, so this renders with the sharp (librsvg) copy that the website's repository installs,
// the checkout beside this one (Key-find-tray-website, after `npm ci` there); nothing new is installed. The PNGs are committed, so a build needs no Node: run this again only when a drawing changes. The output is
// byte-identical from one run to the next.
import { createRequire } from 'node:module';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const root = resolve(import.meta.dirname, '..', '..');
const here = import.meta.dirname;

const options = { out: join(here, 'png'), sizes: [16, 20, 24, 32, 40, 48, 64, 256], prefix: 'logo-' };
const args = process.argv.slice(2);
for (let i = 0; i < args.length; i += 2) {
  const value = args[i + 1];
  if (value === undefined) {
    console.error(`${args[i]} needs a value`);
    process.exit(1);
  }
  if (args[i] === '--out') options.out = resolve(value);
  else if (args[i] === '--prefix') options.prefix = value;
  else if (args[i] === '--sizes') options.sizes = value.split(',').map((n) => Number.parseInt(n, 10));
  else {
    console.error(`Unknown option ${args[i]}. Options: --out <dir>, --sizes <list>, --prefix <name>`);
    process.exit(1);
  }
}
if (options.sizes.some((n) => !Number.isInteger(n) || n < 1)) {
  console.error('--sizes takes whole numbers such as 16,24,256');
  process.exit(1);
}

const website = join(root, '..', 'Key-find-tray-website');
if (!existsSync(join(website, 'node_modules', 'sharp'))) {
  console.error(`Needs sharp from the website's repository: run npm ci in ${website} (clone it there if it is missing)`);
  process.exit(1);
}
const sharp = createRequire(join(website, 'package.json'))('sharp');

const drawings = {
  small: readFileSync(join(here, 'logo-16.svg'), 'utf8'),
  mid: readFileSync(join(here, 'logo-24.svg'), 'utf8'),
  master: readFileSync(join(here, 'logo.svg'), 'utf8'),
};

mkdirSync(options.out, { recursive: true });
for (const size of options.sizes) {
  const art = size <= 16 ? drawings.small : size <= 24 ? drawings.mid : drawings.master;
  const sized = art.replace(/width="\d+" height="\d+"/, `width="${size}" height="${size}"`);
  const png = await sharp(Buffer.from(sized)).png().toBuffer();
  writeFileSync(join(options.out, `${options.prefix}${size}.png`), png);
}
console.log(`wrote ${options.sizes.length} PNGs to ${options.out}`);
