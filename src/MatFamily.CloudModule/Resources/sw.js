/* MatFamily in MatCloud: the service worker of the pages under /Family. It only shows MatFamily's notifications (Web Push: NotificationService on the server, push.js
   subscribes); MatCloud's own worker (/sw.js) knows none. It keeps nothing: without a network a page is MatCloud's offline page, which MatCloud's worker put into its cache. */
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('fetch', event => {
  if (event.request.mode !== 'navigate') { return; }
  event.respondWith(fetch(event.request).catch(() => caches.match('/offline.html', { ignoreSearch: true }).then(page => page || Response.error())));
});

// a message is JSON: title, body, url (opened by a click), tag (a new one of the same thing replaces the old)
self.addEventListener('push', event => {
  let data = {};
  try { data = event.data ? event.data.json() : {}; } catch (e) { /* no text of ours */ }
  event.waitUntil(self.registration.showNotification(data.title || 'MatFamily', {
    body: data.body || '',
    icon: '/img/apps/matfamily-256.png',
    tag: data.tag || undefined,
    renotify: !!data.tag,
    timestamp: Date.now(),
    data: { url: data.url || '/Family/Home' },
  }));
});

// a click opens the page: in a window that shows MatFamily already, else in a new one
self.addEventListener('notificationclick', event => {
  const target = new URL((event.notification.data || {}).url || '/Family/Home', self.location.origin);
  event.notification.close();
  if (target.origin !== self.location.origin) { return; }
  event.waitUntil(self.clients.matchAll({ type: 'window' }).then(windows => {
    const open = windows.find(w => new URL(w.url).pathname.startsWith('/Family/'));
    return open ? open.focus().then(w => w.navigate(target.href)).catch(() => self.clients.openWindow(target.href)) : self.clients.openWindow(target.href);
  }));
});

// the browser renewed the subscription by itself: tell the server the new one
self.addEventListener('pushsubscriptionchange', event => {
  if (!event.newSubscription) { return; }
  const json = event.newSubscription.toJSON();
  event.waitUntil(fetch('/live/family/push/subscribe', {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-MatFamily-Request': '1' },
    body: JSON.stringify({ endpoint: json.endpoint, p256dh: json.keys && json.keys.p256dh, auth: json.keys && json.keys.auth }),
  }).catch(() => {}));
});
