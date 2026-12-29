// A family with a full house in a fresh TEST MatFamily, over the API for apps: people, a month of events, lists, recipes, meals and a board with photos.
//   node seed.mjs http://localhost:7140
// Anna is admin@example.com / Start12345 (the administrator of a fresh installation), Ben is ben@example.com with the same password.
import { Person } from './web.mjs';
import { launch } from './browser.mjs';

const base = (process.argv[2] || 'http://localhost:7140').replace(/\/$/, '');
const anna = await new Person(base).signIn();
const call = await anna.api();
const me = await call('GET', 'me');
if (me.circles.length) { console.log('there is a family already: ' + me.circles.map(c => c.name).join(', ')); process.exit(0); }

const day = n => { const d = new Date(); d.setHours(12, 0, 0, 0); d.setDate(d.getDate() + n); return d.toISOString().slice(0, 10); };
const weekday = n => new Date(day(n) + 'T12:00:00Z').getUTCDay();
const next = wd => [0, 1, 2, 3, 4, 5, 6].find(n => weekday(n) === wd); // days until a weekday (0 = Sunday)
const color = i => me.colors[i % me.colors.length];

const made = await call('POST', 'circles', { name: 'Familie Berg', color: color(0) });
const c = `circles/${made.id}`;
const annaId = made.members[0].id;
await call('PUT', `${c}/members/${annaId}`, { name: 'Anna', color: color(6), birthday: '1988-03-14' });
const mia = await call('POST', `${c}/members`, { name: 'Mia', color: color(3), role: 'child', birthday: `2016-${day(4).slice(5)}` });
const leo = await call('POST', `${c}/members`, { name: 'Leo', color: color(5), role: 'child', birthday: '2019-07-22' });
const oma = await call('POST', `${c}/members`, { name: 'Oma Inge', color: color(7), role: 'guest', birthday: '1955-11-02' });

const invite = await call('POST', `${c}/invites`, { role: 'adult' });
const ben = await new Person(base, 'ben@example.com', 'Ben').signIn(new URL(invite.url).pathname);
const benCall = await ben.api();
await benCall('POST', `invites/${invite.url.split('/').pop()}/join`, {});
const family = await call('GET', c);
const benId = family.members.find(m => m.name === 'Ben').id;
await call('PUT', `${c}/members/${benId}`, { name: 'Ben', color: color(1), birthday: '1986-09-30' });

const event = (title, n, time, end, members, more = {}) => call('POST', `${c}/events`, { title, start: day(n), startTime: time, endTime: end, end: day(more.days ? n + more.days : n), members, reminder: 60, ...more });
await event('Fußballtraining', next(2), '17:00', '18:30', [leo.id], { rule: 'FREQ=WEEKLY;BYDAY=TU,TH', location: 'Sportplatz' });
await event('Klavierstunde', next(3), '15:30', '16:15', [mia.id], { rule: 'FREQ=WEEKLY', location: 'Musikschule' });
await event('Zahnarzt', 1, '09:15', '10:00', [mia.id, annaId], { location: 'Praxis Dr. Keller, Lindenstraße 4', notes: 'Versichertenkarte mitnehmen' });
await event('Elternabend', next(1) + 7, '19:30', '21:00', [annaId, benId], { location: 'Grundschule, Raum 12' });
await event('Einkauf', 0, '16:00', '17:00', [benId]);
await event('Abendessen bei Oma', next(0), '18:00', '20:30', [annaId, benId, mia.id, leo.id, oma.id]);
await event('Skiurlaub', next(6) + 7, null, null, [annaId, benId, mia.id, leo.id], { days: 6, location: 'Oberstdorf' });
await event('Papiermüll', next(5), null, null, [], { rule: 'FREQ=WEEKLY;INTERVAL=2' });
await event('Yoga', next(4), '19:00', '20:15', [annaId], { rule: 'FREQ=WEEKLY' });
await event('Kindergeburtstag Tom', 0, '14:30', '17:30', [leo.id], { location: 'Kletterhalle' });

const lists = await call('GET', `${c}/lists`);
const shopping = lists.find(l => l.kind === 'shopping'), todo = lists.find(l => l.kind === 'tasks');
const bought = await call('POST', `${c}/lists/${shopping.id}/items`, { text: '2 l Milch\nBrot\n6 Eier\nÄpfel\n500 g Hackfleisch\nTomaten\nNudeln\nWaschmittel\nEis\nApfelsaft' });
for (const item of bought.items.filter(i => /Brot|Nudeln/.test(i.text))) await call('POST', `${c}/items/${item.id}/check`, { done: true });
const tasks = await call('POST', `${c}/lists/${todo.id}/items`, { text: 'Müll rausbringen\nSkier wachsen\nGeschenk für Tom einpacken\nZimmer aufräumen\nSteuerunterlagen sortieren' });
const task = t => tasks.items.find(i => i.text === t).id;
await call('PUT', `${c}/items/${task('Müll rausbringen')}`, { text: 'Müll rausbringen', assignee: leo.id, due: day(0), rule: 'FREQ=WEEKLY;BYDAY=TU,FR' });
await call('PUT', `${c}/items/${task('Geschenk für Tom einpacken')}`, { text: 'Geschenk für Tom einpacken', assignee: annaId, due: day(0), dueTime: '13:00' });
await call('PUT', `${c}/items/${task('Zimmer aufräumen')}`, { text: 'Zimmer aufräumen', assignee: mia.id, due: day(-1) });
await call('PUT', `${c}/items/${task('Skier wachsen')}`, { text: 'Skier wachsen', assignee: benId, due: day(5), notes: 'Wachs liegt im Keller' });
const packing = await call('POST', `${c}/lists`, { name: 'Packliste Skiurlaub', kind: 'other', color: color(4) });
await call('POST', `${c}/lists/${packing.list.id}/items`, { text: 'Helme\nHandschuhe\nSonnencreme\nSpiele für abends' });

// photos: drawn here, so the repository needs none
const browser = await launch();
const page = await browser.newPage({ viewport: { width: 1200, height: 900 } });
const photo = async (body, height = 900) => {
  await page.setViewportSize({ width: 1200, height });
  await page.setContent(`<body style="margin:0"><svg width="1200" height="${height}" viewBox="0 0 1200 ${height}" xmlns="http://www.w3.org/2000/svg">${body}</svg>`);
  return new Blob([await page.screenshot({ type: 'jpeg', quality: 88 })], { type: 'image/jpeg' });
};
const mountains = await photo('<defs><linearGradient id="s" x2="0" y2="1"><stop stop-color="#7db6e8"/><stop offset="1" stop-color="#e9f3fb"/></linearGradient></defs><rect width="1200" height="900" fill="url(#s)"/><circle cx="930" cy="190" r="70" fill="#fff3c4"/><path d="M0 620 260 300 430 500 640 210 900 560 1060 400 1200 560V900H0Z" fill="#6d86a5"/><path d="M640 210 560 320 610 340 640 310 690 350 730 330Z M260 300 205 368 250 380 290 350 318 368Z" fill="#fff"/><path d="M0 700Q300 600 620 690T1200 660V900H0Z" fill="#f7fbff"/><path d="M130 720l45-120 45 120z M190 740l40-105 40 105z M980 700l45-120 45 120z" fill="#2f5d4a"/>');
const pancakes = await photo('<rect width="1200" height="900" fill="#e8d6bf"/><ellipse cx="600" cy="560" rx="430" ry="190" fill="#fff"/><ellipse cx="600" cy="545" rx="350" ry="145" fill="#f2f0ec"/>' + [0, 1, 2, 3, 4].map(i => `<ellipse cx="600" cy="${510 - i * 42}" rx="260" ry="86" fill="#b9732f"/><ellipse cx="600" cy="${498 - i * 42}" rx="260" ry="86" fill="#e3a657"/>`).join('') + '<path d="M400 320Q500 270 600 290T800 330Q790 400 740 410 700 380 650 430 600 390 540 440 480 400 400 320Z" fill="#8a3b12" opacity=".8"/><rect x="560" y="262" width="90" height="56" rx="10" fill="#ffe79a"/>');
const soup = await photo('<rect width="1200" height="900" fill="#36505c"/><circle cx="600" cy="450" r="350" fill="#f4f1ea"/><circle cx="600" cy="450" r="285" fill="#d9542b"/><path d="M450 420q80-90 160 0t170 10" stroke="#f7d9c4" stroke-width="26" fill="none" stroke-linecap="round"/><g fill="#3f7d3a"><ellipse cx="560" cy="520" rx="46" ry="20" transform="rotate(-25 560 520)"/><ellipse cx="640" cy="530" rx="46" ry="20" transform="rotate(20 640 530)"/></g>');
const cake = await photo('<rect width="1200" height="1200" fill="#fbdfe6"/><rect x="300" y="560" width="600" height="360" rx="40" fill="#fff"/><path d="M300 640q75 90 150 0t150 0 150 0 150 0V600q0-40-40-40H340q-40 0-40 40Z" fill="#d46a8b"/><g fill="#8ec5e8">' + [0, 1, 2, 3, 4, 5, 6].map(i => `<rect x="${360 + i * 76}" y="430" width="24" height="130" rx="8"/>`).join('') + '</g><g fill="#f6b73c">' + [0, 1, 2, 3, 4, 5, 6].map(i => `<path d="M${372 + i * 76} 360q26 36 0 62-26-26 0-62z"/>`).join('') + '</g>', 1200);
await browser.close();

const recipe = async (fields, picture) => {
  const form = new FormData();
  for (const [k, v] of Object.entries(fields)) form.append(k, String(v));
  if (picture) form.append('photo', picture, 'photo.jpg');
  return call('POST', `${c}/recipes`, form);
};
const p = await recipe({ name: 'Pfannkuchen', servings: 4, minutes: 25, favorite: true, ingredients: '250 g Mehl\n500 ml Milch\n3 Eier\n1 Prise Salz\nButter', steps: 'Mehl, Milch, Eier und Salz glatt rühren und 10 Minuten ruhen lassen.\nButter in der Pfanne heiß werden lassen.\nDünne Pfannkuchen von beiden Seiten goldbraun backen.' }, pancakes);
const s = await recipe({ name: 'Tomatensuppe', servings: 4, minutes: 35, ingredients: '1 kg Tomaten\n1 Zwiebel\n2 Zehen Knoblauch\n200 ml Sahne\nBasilikum', steps: 'Zwiebel und Knoblauch anschwitzen.\nTomaten dazu und 20 Minuten köcheln.\nPürieren, Sahne unterrühren, mit Basilikum servieren.' }, soup);
const l = await recipe({ name: 'Lasagne', servings: 6, minutes: 80, ingredients: '500 g Hackfleisch\n12 Lasagneplatten\n800 g Tomaten\n500 ml Milch\n200 g Käse', steps: 'Hackfleisch anbraten, Tomaten dazu.\nBéchamel kochen.\nSchichten und 40 Minuten backen.' });
await recipe({ name: 'Kartoffelsalat von Oma', servings: 6, minutes: 45, favorite: true, ingredients: '1 kg Kartoffeln\n1 Zwiebel\n200 ml Brühe\nEssig\nÖl' });
const monday = -((weekday(0) + 6) % 7);
for (const [n, kind, r, text] of [[0, 'dinner', s.id], [1, 'dinner', p.id], [2, 'dinner', null, 'Reste'], [3, 'lunch', null, 'Brotzeit'], [3, 'dinner', l.id], [5, 'breakfast', null, 'Brunch mit Waffeln'], [5, 'dinner', null, 'Pizza bestellen']])
  await call('POST', `${c}/meals`, { date: day(monday + n), kind, recipeId: r, text });

const post = async (who, text, ...photos) => {
  const form = new FormData();
  if (text) form.append('text', text);
  photos.forEach((b, i) => form.append('photos', b, `photo${i}.jpg`));
  return who('POST', `${c}/posts`, form);
};
const first = await post(call, 'Die Unterkunft in Oberstdorf ist gebucht! Direkt an der Piste.', mountains);
await benCall('POST', `${c}/posts/${first.id}/like`, { on: true });
await benCall('POST', `${c}/posts/${first.id}/comments`, { text: 'Super, ich freue mich schon!' });
await post(benCall, 'Generalprobe für Mias Geburtstag 🎂', cake, pancakes, soup);
const last = await post(benCall, 'Wer holt Leo heute vom Kindergeburtstag ab?');
await call('POST', `${c}/posts/${last.id}/comments`, { text: 'Ich, bin um halb sechs da.' });
await call('POST', `${c}/invites`, { role: 'guest', memberId: oma.id });
console.log(`Familie Berg: circle ${made.id}`);
