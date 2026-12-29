// A person of a TEST MatFamily without a browser: signs in (or registers), sends forms with their antiforgery token, and gets a token of the device sign-in.
// Only for test servers: it types the password of the test account. The session stays in the folder for temporary files for the next run (sign-ins are limited per minute).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

export const PASSWORD = process.env.MATFAMILY_E2E_PASSWORD ?? 'Start12345';
export const EMAIL = process.env.MATFAMILY_E2E_EMAIL ?? 'admin@example.com';

/** With MATFAMILY_E2E_CLOUD=1 the server is a TEST MatCloud with the module "family": its sign-in, its device tokens, the pages under /Family. */
export const CLOUD = process.env.MATFAMILY_E2E_CLOUD === '1';
export const PAGES = CLOUD ? '/Family' : '';
const API = CLOUD ? '/api/v1/family' : '/api/apps/v1';

export class Person {
  constructor(base, email = EMAIL, name = 'Anna') { this.base = base; this.email = email; this.name = name; this.cookies = new Map(); }

  async request(path, options = {}) {
    const headers = { 'accept-language': 'de', ...(options.headers ?? {}), cookie: [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; ') };
    const response = await fetch(new URL(path, this.base), { ...options, headers, redirect: 'manual' });
    for (const line of response.headers.getSetCookie?.() ?? []) {
      const [pair] = line.split(';');
      const index = pair.indexOf('=');
      this.cookies.set(pair.slice(0, index), pair.slice(index + 1));
    }
    return response;
  }

  /** GET a page (following redirects inside MatFamily), then POST its form with the fields. */
  async submit(path, fields, handler) {
    let page = await this.request(path);
    for (let hops = 0; hops < 3 && page.status >= 300 && page.status < 400 && page.headers.get('location'); hops++) {
      const next = new URL(page.headers.get('location'), this.base);
      path = next.pathname + next.search;
      page = await this.request(path);
    }
    const token = (await page.text()).match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/)?.[1];
    if (!token) throw new Error(`no form on ${path} (${page.status})`);
    const target = handler ? `${path.split('?')[0]}?handler=${handler}` : path;
    return this.request(target, { method: 'POST', body: new URLSearchParams({ ...fields, __RequestVerificationToken: token }), headers: { 'content-type': 'application/x-www-form-urlencoded' } });
  }

  /** Signs in, or registers; on an installation that is closed for registration a new person needs the path of an invitation (/Join/…). */
  async signIn(invitation) {
    const signedIn = async () => (await this.request('/Account')).status === 200;
    const login = () => this.submit('/Account/Login?local=1', { [CLOUD ? 'UserName' : 'Email']: this.email, Password: PASSWORD, Remember: 'true' });
    const kept = path.join(os.tmpdir(), `matfamily-e2e-${new URL(this.base).host}-${this.email}`.replace(/[^\w.@-]/g, '_') + '.json');
    if (fs.existsSync(kept)) {
      this.cookies = new Map(JSON.parse(fs.readFileSync(kept, 'utf8')));
      if (await signedIn()) return this;
      this.cookies.clear();
    }
    if (!invitation || CLOUD) await login();
    if (!(await signedIn()) && !CLOUD) {
      await this.submit('/Account/Register' + (invitation ? `?returnUrl=${encodeURIComponent(invitation)}` : ''), { DisplayName: this.name, Email: this.email, Password: PASSWORD, TimeZone: 'Europe/Berlin', ReturnUrl: invitation ?? '' });
      if (!(await signedIn())) await login();
    }
    if (!(await signedIn())) throw new Error(`cannot sign in as ${this.email}`);
    fs.writeFileSync(kept, JSON.stringify([...this.cookies]));
    return this;
  }

  /** The device sign-in of an app, allowed in the web like a person does. */
  async token(client = 'matfamily-desktop', deviceName = 'Test') {
    const json = { method: 'POST', headers: { 'content-type': 'application/json' } };
    if (CLOUD) {
      const login = await this.request('/api/v1/devices/login', { ...json, body: JSON.stringify({ userName: this.email, password: PASSWORD, deviceName, platform: client.endsWith('ios') ? 'ios' : 'windows', appVersion: 'test', app: 'family' }) });
      if (login.status !== 200) throw new Error(`no token (${login.status}: ${await login.text()})`);
      return (await login.json()).token;
    }
    const started = await this.request('/api/apps/v1/device/start', { ...json, body: JSON.stringify({ client, deviceName }) });
    if (started.status !== 200) throw new Error(`device/start answered ${started.status}`);
    const start = await started.json();
    const allowed = await this.submit(`/Account/Apps/Link?code=${encodeURIComponent(start.userCode)}`, { Code: start.userCode }, 'Allow');
    if (allowed.status >= 400) throw new Error(`allowing the device failed (${allowed.status})`);
    const poll = await this.request('/api/apps/v1/device/poll', { ...json, body: JSON.stringify({ deviceCode: start.deviceCode }) });
    if (poll.status !== 200) throw new Error(`no token (${poll.status}: ${await poll.text()})`);
    return (await poll.json()).token;
  }

  /** Calls of the API for apps with a token of this person: api('GET', 'me'), api('POST', 'circles', { name }). A FormData goes as it is. */
  async api(client) {
    const token = await this.token(client);
    return async (method, path, body) => {
      const form = body instanceof FormData;
      const answer = await fetch(`${this.base}${API}/${path}`, {
        method, body: form ? body : body === undefined ? undefined : JSON.stringify(body),
        headers: { authorization: `Bearer ${token}`, 'accept-language': 'de', ...(form || body === undefined ? {} : { 'content-type': 'application/json' }) },
      });
      const text = await answer.text();
      if (!answer.ok) throw new Error(`${method} ${path}: ${answer.status} ${text.slice(0, 300)}`);
      return text ? JSON.parse(text) : null;
    };
  }
}
