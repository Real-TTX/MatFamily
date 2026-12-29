// Pictures of the pages of a seeded MatFamily (seed.mjs), to look at them: phone, tablet and desktop, light and dark.
//   node shots.mjs http://localhost:7140 <folder> [390,820,1280] [light,dark] [page,page …]
// --full: the window is as high as the page, so everything of it is on the picture.
import fs from 'node:fs';
import { CLOUD, PAGES, Person } from './web.mjs';
import { launch, windowOf } from './browser.mjs';

const args = process.argv.slice(2).filter(a => !a.startsWith('--'));
const [base = 'http://localhost:7140', out = 'shots', widths = '390,1280', schemes = 'light', only] = args;
const full = process.argv.includes('--full');
fs.mkdirSync(out, { recursive: true });

const person = await new Person(base).signIn();
const first = async (page, pattern) => (await (await person.request(PAGES + page)).text()).match(pattern)?.[0].replace(/&amp;/g, '&');
const pages = {
  home: '/Home', month: '/Calendar?view=month', week: '/Calendar?view=week', agenda: '/Calendar?view=agenda', eventnew: '/Calendar/Edit',
  event: await first('/Calendar?view=agenda', /\/Calendar\/Event\?[^"]+/), lists: '/Lists', shopping: await first('/Lists', /\/Lists\/View\?id=\d+/),
  item: null, listedit: '/Lists/Edit', meals: '/Meals', mealedit: '/Meals/Edit', shop: '/Meals/Shop', recipes: '/Recipes', recipe: await first('/Recipes', /\/Recipes\/View\?id=\d+/),
  recipeedit: '/Recipes/Edit', board: '/Board', post: await first('/Board', /\/Board\/Post\?id=\d+/), postnew: '/Board/New', circle: '/Circle', member: '/Circle/Member', invite: '/Circle/Invite',
  circlenew: '/Circle/New', profile: '/Account', notifications: '/Account/Notifications', feed: '/Account/Feed', apps: '/Account/Apps', data: '/Account/Data', users: '/Admin/Users', system: '/Admin/System',
};
if (CLOUD) {
  for (const own of ['profile', 'apps', 'users', 'system']) delete pages[own]; // MatCloud's
  pages.data = '/Data';
  pages.overview = '/'; pages.store = '/Apps/All'; pages.storage = '/Storage'; pages.detail = '/Apps/Detail?id=family';
}
const HOST = ['overview', 'store', 'storage', 'detail'];
pages.item = await first(pages.shopping, /\/Lists\/Item\?id=\d+[^"]*/);
const chosen = Object.entries(pages).filter(([n, p]) => p && (!only || only.split(',').includes(n)));

const browser = await launch();
const problems = [];
const jobs = [];
for (const width of widths.split(',').map(Number)) for (const colorScheme of schemes.split(',')) jobs.push({ width, colorScheme });
await Promise.all(jobs.map(async ({ width, colorScheme }) => {
  const phone = width < 600;
  const viewport = { width, height: phone ? 844 : width < 1000 ? 1180 : 860 };
  const context = await windowOf(browser, person, { viewport, colorScheme, hasTouch: width < 1000, isMobile: phone, deviceScaleFactor: 1 });
  const page = await context.newPage();
  page.on('pageerror', e => problems.push(`${width} ${page.url()}: ${e.message}`));
  page.on('console', m => { if (m.type() === 'error') problems.push(`${width} ${page.url()}: ${m.text()}`); });
  page.on('response', r => { if (r.status() >= 400) problems.push(`${width} ${r.status()} ${r.url()}`); });
  for (const [name, path] of chosen) {
    await page.goto(base + (HOST.includes(name) ? '' : PAGES) + path, { waitUntil: 'load' });
    await page.waitForTimeout(250);
    const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    if (wide > 0) problems.push(`${width} ${path}: ${wide} px wider than the window`);
    if (full) {
      const height = await page.evaluate(() => { const box = [...document.querySelectorAll('*')].find(e => e.contains(document.querySelector('.mat-main')) && e.scrollHeight > e.clientHeight + 1 && /auto|scroll/.test(getComputedStyle(e).overflowY)) ?? document.documentElement; return innerHeight + box.scrollHeight - box.clientHeight; });
      await page.setViewportSize({ width, height: Math.min(height, 4000) });
      await page.waitForTimeout(100);
    }
    await page.screenshot({ path: `${out}/${name}-${width}-${colorScheme}.png` });
    if (full) await page.setViewportSize(viewport);
  }
  await context.close();
}));
await browser.close();
for (const p of new Set(problems)) console.log(p);
console.log(`${chosen.length * jobs.length} pictures in ${out}`);
