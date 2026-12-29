/* MatFamily service worker: the app as a PWA – small on purpose.
   - Static files (toolkit, styles, scripts, icons): from the cache first, refreshed in the background (their addresses carry ?v=<hash>).
   - Pages always come from the network; without one the offline page (offline.html).
   - Notifications (Web Push): shown here; a click opens what they are about.
   - POST requests and the APIs are never cached. */
const VERSION = 'matfamily-v1';
const SHELL = ['/offline.html', '/_content/MatFamily.Web/js/shell.js', '/matui/matui.css', '/_content/MatFamily.Web/css/app.css', '/favicon.svg', '/img/icon-192.png', '/img/icon-512.png', '/img/badge-96.png', '/img/logo/matfamily-logo.svg', '/img/logo/matfamily-logo-dark.svg', '/manifest.webmanifest'];

self.addEventListener('install', event => {
  event.waitUntil(caches.open(VERSION).then(cache => cache.addAll(SHELL)).then(() => self.skipWaiting()));
});

// an older version and the copies of pages an older version kept are gone
self.addEventListener('activate', event => {
  event.waitUntil(caches.keys()
    .then(keys => Promise.all(keys.filter(k => k !== VERSION).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});

function isStatic(url) {
  return /^\/(matui|css|js|img|_content)\//.test(url.pathname) || url.pathname === '/favicon.svg' || url.pathname === '/manifest.webmanifest' || url.pathname === '/offline.html';
}

self.addEventListener('fetch', event => {
  const request = event.request;
  if (request.method !== 'GET') { return; }
  const url = new URL(request.url);
  if (url.origin !== self.location.origin || url.pathname.startsWith('/api/') || url.pathname === '/health' || url.pathname === '/sw.js') { return; }

  if (request.mode === 'navigate') {
    event.respondWith(fetch(request).catch(() => caches.match('/offline.html')));
    return;
  }

  if (isStatic(url)) {
    event.respondWith(caches.open(VERSION).then(cache => cache.match(request).then(hit => {
      const fresh = fetch(request).then(response => { if (response.ok) { cache.put(request, response.clone()); } return response; }).catch(() => hit);
      return hit || fresh;
    })));
  }
});

// ---- notifications (Web Push: NotificationService on the server, push.js subscribes) -------------------------------------
// A message is JSON: title, body, url (opened by a click), tag (a new one of the same thing replaces the old).
self.addEventListener('push', event => {
  let data = {};
  try { data = event.data ? event.data.json() : {}; } catch (e) { data = { title: 'MatFamily', body: event.data ? event.data.text() : '' }; }
  const options = {
    body: data.body || '',
    icon: '/img/icon-192.png',
    badge: '/img/badge-96.png',
    tag: data.tag || undefined,
    renotify: !!data.tag,
    timestamp: Date.now(),
    data: { url: data.url || '/Home' },
  };
  event.waitUntil(self.registration.showNotification(data.title || 'MatFamily', options));
});

self.addEventListener('notificationclick', event => {
  const n = event.notification;
  const data = n.data || {};
  n.close();
  // open the page: in a window of the app that is open already, else in a new one
  const target = new URL(data.url || '/Home', self.location.origin).href;
  event.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(windows => {
    const open = windows.find(w => new URL(w.url).origin === self.location.origin);
    if (open) { return open.focus().then(w => (w || open).navigate ? (w || open).navigate(target) : null).catch(() => self.clients.openWindow(target)); }
    return self.clients.openWindow(target);
  }));
});

// the browser renewed the subscription by itself: tell the server the new one (the page sends it the next time otherwise)
self.addEventListener('pushsubscriptionchange', event => {
  const next = event.newSubscription;
  if (!next) { return; }
  const json = next.toJSON();
  event.waitUntil(fetch('/api/app/push/subscribe', {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-MatFamily-Request': '1' },
    body: JSON.stringify({ endpoint: json.endpoint, p256dh: json.keys && json.keys.p256dh, auth: json.keys && json.keys.auth }),
  }).catch(() => {}));
});
