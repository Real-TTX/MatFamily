// Several pictures side by side in one: node sheet.mjs <folder> <out.png> <height> <name-390-light> …
import fs from 'node:fs';
import path from 'node:path';
import { launch } from './browser.mjs';

const [dir, out, height, ...names] = process.argv.slice(2);
const browser = await launch();
const page = await browser.newPage({ viewport: { width: 400, height: Number(height) + 24 } });
const images = names.map(n => `<figure><figcaption>${n}</figcaption><img src="data:image/png;base64,${fs.readFileSync(path.join(dir, n + '.png')).toString('base64')}"></figure>`);
await page.setContent(`<style>body{margin:0;display:inline-flex;gap:10px;background:#777;font:12px sans-serif;color:#fff}figure{margin:0}figcaption{height:20px;line-height:20px}img{height:${height}px;display:block}</style>${images.join('')}`);
const width = await page.evaluate(() => document.body.scrollWidth);
await page.setViewportSize({ width, height: Number(height) + 24 });
await page.screenshot({ path: out });
await browser.close();
