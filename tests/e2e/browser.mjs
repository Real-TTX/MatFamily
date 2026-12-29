// Never an installed Edge or Chrome on Windows (each start with a fresh profile costs a failed Windows sign-in): Playwright's own headless shell.
import fs from 'node:fs';
import path from 'node:path';

const { chromium } = await import(process.env.MATFAMILY_E2E_PLAYWRIGHT || 'playwright-core');

function target() {
  if (process.platform !== 'win32') return { channel: process.env.MATFAMILY_E2E_CHANNEL || 'chromium' };
  const root = path.join(process.env.LOCALAPPDATA || '', 'ms-playwright');
  const shells = fs.existsSync(root) ? fs.readdirSync(root).filter(d => d.startsWith('chromium_headless_shell-')) : [];
  shells.sort((a, b) => Number(b.split('-')[1]) - Number(a.split('-')[1]));
  for (const d of shells) {
    const exe = path.join(root, d, 'chrome-headless-shell-win64', 'chrome-headless-shell.exe');
    if (fs.existsSync(exe)) return { executablePath: exe };
  }
  throw new Error('no headless shell: npx playwright-core install chromium-headless-shell');
}

export const launch = () => chromium.launch({ ...target(), headless: true });

/** A window of a signed-in person (web.mjs). */
export async function windowOf(browser, person, options) {
  const context = await browser.newContext({ locale: 'de-DE', timezoneId: 'Europe/Berlin', ...options });
  await context.addCookies([...person.cookies].map(([name, value]) => ({ name, value, url: person.base })));
  return context;
}
