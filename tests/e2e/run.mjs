// MatFamily in a browser: what only a browser shows. In a circle of its own (made and deleted here) beside a seeded family: first page, empty pages, adding and
// checking off without a new page, the other window follows, an event with its pickers, a recipe onto the list, a post with a photo and its dialog, the menu of a
// phone, no network; at 1280 and 390 px, light and dark. No page may write an error to the console or be wider than its window.
//   node run.mjs http://localhost:7140
// In a TEST MatCloud with the module (MATFAMILY_E2E_CLOUD=1) the same, and MatFamily's own worker of its notifications.
import { CLOUD, PAGES, Person } from './web.mjs';
import { launch, windowOf } from './browser.mjs';

const base = (process.argv[2] || 'http://localhost:7140').replace(/\/$/, '');
let failures = 0;
const person = await new Person(base).signIn();
const browser = await launch();
const picture = await (async () => {
  const page = await browser.newPage({ viewport: { width: 2400, height: 1600 } });
  await page.setContent('<body style="margin:0;background:linear-gradient(45deg,#c33,#36c)">');
  const bytes = await page.screenshot({ type: 'jpeg' });
  await page.close();
  return { name: 'photo.jpg', mimeType: 'image/jpeg', buffer: bytes };
})();

async function run(width, colorScheme) {
  const phone = width < 600, log = [];
  const check = (ok, what) => { log.push(`${ok ? '  ok ' : '  FAIL'} ${what}`); if (!ok) failures++; };
  const context = await windowOf(browser, person, { viewport: { width, height: 844 }, colorScheme, hasTouch: phone, isMobile: phone });
  const page = await context.newPage();
  const problems = [];
  const listen = p => {
    p.on('pageerror', e => { if (!e.message.startsWith('Transition was aborted')) problems.push(`${p.url()}: ${e.message}`); });
    p.on('console', m => { if (m.type() === 'error' && !/Transition was aborted|ERR_INTERNET_DISCONNECTED/.test(m.text())) problems.push(`${p.url()}: ${m.text()}`); });
    p.on('response', r => { if (r.status() >= 400) problems.push(`${r.status()} ${r.url()}`); });
  };
  listen(page);
  page.setDefaultTimeout(8000);
  const name = `Test ${width} ${Date.now()}`;
  const save = () => Promise.all([page.waitForNavigation(), page.locator('main .mat-btn--primary[type=submit]').first().click()]);
  const step = async (what, work) => { try { await work(); } catch (e) { check(false, `${what}: ${e.message.split('\n')[0]} (${page.url()})`); } };

  await step('a circle', async () => {
    await page.goto(base + PAGES + '/Circle/New');
    await page.locator('[name=Name]').fill(name);
    await save();
    check(await page.locator('h1', { hasText: name }).count() === 1, 'a new circle opens its page');
  });
  const pages = ['/Home', '/Calendar?view=month', '/Calendar?view=week', '/Calendar?view=agenda', '/Lists', '/Meals', '/Meals/Shop', '/Recipes', '/Board', '/Circle'];
  await step('empty pages', async () => {
    for (const path of pages) {
      const response = await page.goto(base + PAGES + path);
      const wide = await page.evaluate(() => document.documentElement.scrollWidth - innerWidth);
      if (response.status() !== 200 || wide > 0) check(false, `${path} empty: ${response.status()}, ${wide} px too wide`);
    }
    check(true, `${pages.length} empty pages`);
  });

  const other = await context.newPage();
  listen(other);
  await step('a shopping list', async () => {
    await page.goto(base + PAGES + '/Lists');
    await Promise.all([page.waitForNavigation(), page.locator('a[href*="/Lists/View?id="]').first().click()]);
    await other.goto(page.url());
    await other.waitForTimeout(300);
    const at = page.url();
    for (const text of ['2 l Milch', 'Brot', '1 l Milch']) {
      await page.locator('#add').fill(text);
      await page.keyboard.press('Enter');
      await page.waitForFunction(() => document.getElementById('add').value === '');
    }
    await page.locator('.mf-item', { hasText: 'Brot' }).waitFor();
    await page.locator('.mf-qty', { hasText: '3 l' }).waitFor();
    check(page.url() === at && await page.evaluate(() => document.activeElement.id) === 'add', 'three entries without a new page, the field is ready for the next, the milk adds up');
    await page.locator('.mf-item', { hasText: 'Brot' }).locator('.mf-check').click();
    await page.locator('.mf-done .mf-item', { hasText: 'Brot' }).waitFor();
    check(true, 'checked off');
    await other.locator('.mf-done .mf-item', { hasText: 'Brot' }).waitFor();
    check(true, 'the other window follows');
    await page.locator('.mf-done .mf-item', { hasText: 'Brot' }).locator('.mf-check').click();
    await page.waitForFunction(() => !document.querySelector('.mf-done'));
    check(true, 'opened again');
  });

  await step('an event', async () => {
    await page.goto(base + PAGES + '/Calendar/Edit');
    await page.locator('[name=Title]').fill('Schwimmen');
    check(!(await page.locator('#RepeatDays').isVisible()), 'the days of the week only for a weekly repetition');
    await page.locator('.mat-field', { has: page.locator('[name=Repeats]') }).locator('button').first().click();
    await page.getByRole('option', { name: 'Wöchentlich' }).click();
    check(await page.locator('#RepeatDays').isVisible(), 'the days of the week show up');
    await page.locator('label', { hasText: /^ganztägig$/ }).first().click();
    check(!(await page.locator('.mat-field', { has: page.locator('[name=StartTime]') }).isVisible()), 'no time for a whole day');
    await save();
    await page.goto(base + PAGES + '/Calendar?view=month');
    check(await page.locator('text=Schwimmen').count() > 0, 'the event is in the calendar');
    await page.goto(base + PAGES + '/Calendar?view=agenda');
    check(await page.locator('text=Schwimmen').count() >= 4, 'and comes back every week');
  });

  await step('a recipe', async () => {
    await page.goto(base + PAGES + '/Recipes/Edit');
    await page.locator('[name=Name]').fill('Waffeln');
    await page.locator('[name=Ingredients]').fill('250 g Mehl\n1 l Milch');
    await page.locator('input[type=file]').setInputFiles(picture);
    await save();
    await page.locator('[data-mf-key=more]').click();
    await page.locator('text=312.5 g').or(page.locator('text=312,5 g')).first().waitFor();
    check(true, 'the ingredients for one more person');
    await page.locator('button', { hasText: 'Auf die Einkaufsliste' }).click();
    await page.waitForTimeout(600);
    await other.locator('.mf-item', { hasText: 'Mehl' }).waitFor();
    check(true, 'the ingredients are on the list in the other window');
  });

  await step('a post', async () => {
    await page.goto(base + PAGES + '/Board/New');
    await page.locator('[name=Text]').fill('Schau mal');
    await page.locator('input[type=file]').setInputFiles([picture, { ...picture, name: 'two.jpg' }]);
    await page.waitForTimeout(400);
    await save();
    await page.locator('a[data-mf-photo] img').first().waitFor();
    check(await page.locator('a[data-mf-photo] img').first().evaluate(async i => { await i.decode(); return i.naturalWidth; }) <= 2048, 'the photo was made smaller');
    await page.locator('a[data-mf-photo]').first().click();
    await page.locator('dialog[open] img').waitFor();
    check(true, 'the photo opens large');
    await page.keyboard.press('Escape');
    await page.locator('.mf-like').first().click();
    await page.locator('.mf-like[aria-pressed=true]').first().waitFor();
    check(true, 'liked without a new page');
  });

  await step('the menu', async () => {
    if (!phone) return;
    await page.locator('[data-nav-toggle]').first().click();
    await page.locator('#mat-nav a', { hasText: 'Essensplan' }).click();
    await page.waitForURL(/\/Meals/);
    check(true, 'the menu of a phone opens and leads on');
  });

  await step('a notification', async () => {
    if (!CLOUD) return;
    await page.goto(base + PAGES + '/Home');
    const scope = await page.evaluate(() => MatFamilyHost.worker().then(r => (r.active ? '' : 'not active ') + new URL(r.scope).pathname));
    check(scope === '/Family/', `the worker of the notifications: ${scope}`);
    const worker = context.serviceWorkers().find(w => w.url().endsWith('/Family/sw.js'));
    const shown = await worker.evaluate(async () => {
      const seen = [];
      const own = self.registration.showNotification;
      Object.defineProperty(self.registration, 'showNotification', { configurable: true, value: (title, o) => { seen.push([title, o.body, o.data.url, o.icon]); return Promise.resolve(); } });
      self.dispatchEvent(new PushEvent('push', { data: JSON.stringify({ title: 'Ben', body: 'Hallo', url: '/Family/Board' }) }));
      Object.defineProperty(self.registration, 'showNotification', { configurable: true, value: own });
      return seen;
    });
    check(shown[0]?.join() === 'Ben,Hallo,/Family/Board,/img/apps/matfamily-256.png', 'it shows what the server sends');
  });

  await step('the notifications of this browser belong to one person', async () => {
    // a browser with notifications: its push service is none that a test can use, so the subscription is made up
    const other = await context.newPage();
    listen(other);
    await other.addInitScript(() => {
      Object.defineProperty(Notification, 'permission', { configurable: true, get: () => 'granted' });
      const gone = { endpoint: 'https://example.com/x', unsubscribe() { sessionStorage.setItem('ended', '1'); return Promise.resolve(true); } };
      PushManager.prototype.getSubscription = () => Promise.resolve(sessionStorage.getItem('ended') ? null : gone);
    });
    const told = [];
    other.on('request', r => { if (r.url().endsWith('/push/unsubscribe')) told.push(r.postDataJSON()?.endpoint); });
    const ended = () => other.evaluate(() => sessionStorage.getItem('ended') === '1');
    const open = async () => { await other.goto(base + PAGES + '/Home'); await other.evaluate(() => MatFamilyHost.worker().then(() => true)); await other.waitForTimeout(300); };
    await open();
    await other.evaluate(() => localStorage.setItem('matfamily-push-person', MatFamilyHost.person || '?'));
    await open();
    check(!await ended(), 'they stay while the same person is there');

    await other.evaluate(() => localStorage.setItem('matfamily-push-person', '999999'));
    await open();
    check(await ended() && told.join() === 'https://example.com/x', 'the first page of somebody else ends them, here and on the server');

    // whoever switched them on before this was kept has no mark in the browser
    await other.evaluate(() => { sessionStorage.removeItem('ended'); localStorage.removeItem('matfamily-push-person'); });
    told.length = 0;
    let sent = 0;
    await other.route('**/Account/Logout', route => { sent = Date.now(); return route.fulfill({ status: 200, contentType: 'text/html', body: '<title>out</title>' }); });
    const start = Date.now();
    await Promise.all([other.waitForURL('**/Account/Logout'), other.locator('form[action="/Account/Logout"]').first().evaluate(f => f.requestSubmit())]);
    check(sent - start < 1900, `signing out does not wait long (${sent - start} ms)`);
    check(await ended() && told.join() === 'https://example.com/x', 'signing out ends them, here and on the server');
    await other.close();
  });

  await step('no network', async () => {
    await page.goto(base + PAGES + '/Lists');
    await page.evaluate(() => navigator.serviceWorker?.ready.then(() => true));
    if (CLOUD) await page.evaluate(() => navigator.serviceWorker.register('/sw.js').then(r => r.active || new Promise(done => { const w = r.installing || r.waiting; w.onstatechange = () => w.state === 'activated' && done(true); })).then(() => true)); // MatCloud's: it keeps the offline page
    await page.waitForTimeout(500);
    const before = problems.length;
    const at = base + PAGES + '/Calendar?view=agenda&member=';
    await context.setOffline(true);
    await page.goto(at).catch(() => {});
    check(await (CLOUD ? page.getByRole('heading').count() : page.locator('.mf-offline-page').count()) === 1, 'the offline page without a network');
    await context.setOffline(false);
    if (!CLOUD) await page.reload(); // MatCloud's offline page goes back by itself
    await page.locator('main .mf-cal, main .mf-agenda, main [data-mf-region]').first().waitFor();
    check(page.url() === at, 'with the network the same page is there again');
    await page.waitForTimeout(300);
    problems.length = before; // without a network every request is an error
  });

  await step('the circle goes', async () => {
    await page.goto(base + PAGES + '/Circle/Edit');
    await page.locator('main .mat-btn--danger, main [formaction*=Delete]').first().click();
    await Promise.all([page.waitForNavigation(), page.locator('dialog[open] .mat-btn--danger, .mat-dialog .mat-btn--danger').first().click()]);
    check(!(await page.content()).includes(name), 'the circle is gone');
  });

  check(problems.length === 0, `no errors in the console (${[...new Set(problems)].slice(0, 6).join(' | ')})`);
  await context.close();
  return `-- ${width} px, ${colorScheme}\n${log.join('\n')}`;
}

// one after the other: both would change the circle the same person is in
for (const [width, scheme] of [[1280, 'light'], [390, 'dark']]) console.log(await run(width, scheme));
await browser.close();
if (failures) { console.error(`${failures} failed`); process.exit(1); }
