/* MatFamily: where its pages and its API are. The host's shell says it (#mf-shell: data-matfamily-base = "/" in the standalone MatFamily, "/Family" in MatCloud;
   data-matfamily-api = the browser API), and every script of MatFamily builds its addresses here, never as fixed paths (MatDesign docs/PRODUCT-MODULES.md section 1). */
(function () {
  'use strict';
  var shell = document.getElementById('mf-shell');
  var base = ((shell && shell.getAttribute('data-matfamily-base')) || '/').replace(/\/+$/, '');
  var api = ((shell && shell.getAttribute('data-matfamily-api')) || '/api/app').replace(/\/+$/, '');
  var person = (shell && shell.getAttribute('data-matfamily-person')) || '';
  // a host whose own worker knows no notifications of MatFamily names one for these pages (data-matfamily-worker)
  var address = (shell && shell.getAttribute('data-matfamily-worker')) || '';
  var own = null;
  if (address && 'serviceWorker' in navigator && window.isSecureContext) {
    own = navigator.serviceWorker.register(address, { scope: base + '/' }).then(active);
    own.catch(function () { /* the pages work without it */ });
  }

  /** The registration once its worker runs (a subscription needs one). */
  function active(registration) {
    var worker = registration.active ? null : registration.installing || registration.waiting;
    if (!worker) { return registration; }
    return new Promise(function (resolve) {
      worker.addEventListener('statechange', function () { if (worker.state === 'activated') { resolve(registration); } });
    });
  }

  // ---- the notifications of this browser belong to one person ----------------------------------------------------------------------------------------------
  // The subscription outlives the session: without this, whoever used the browser before would go on getting the news of their family on it. Who switched the
  // notifications on is kept here (js/push.js); signing out ends them, and so does the first page of somebody else.
  var PUSH = 'matfamily-push-person';
  function pushPerson(value) {
    try {
      if (value === undefined) { return localStorage.getItem(PUSH) || ''; }
      if (value) { localStorage.setItem(PUSH, value); } else { localStorage.removeItem(PUSH); }
    } catch (e) { /* no storage: switching them on as somebody else hands the subscription over */ }
    return value || '';
  }
  function registered() { return own || navigator.serviceWorker.ready; }
  function mayPush() { return 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window && Notification.permission === 'granted'; }
  function endPush() {
    if (!mayPush()) { pushPerson(''); return Promise.resolve(); } // without the permission the browser has ended them itself
    // not "ready": it would wait for ever in a browser without a worker
    return Promise.resolve(own || navigator.serviceWorker.getRegistration()).then(function (registration) {
      return registration ? registration.pushManager.getSubscription() : null;
    }).then(function (subscription) {
      if (!subscription) { return null; }
      // both at once, and the call outlives the page: whoever signs out does not wait for the one to start the other
      return Promise.all([
        fetch(api + '/push/unsubscribe', {
          method: 'POST', credentials: 'same-origin', keepalive: true,
          headers: { 'Accept': 'application/json', 'Content-Type': 'application/json', 'X-MatFamily-Request': '1' },
          body: JSON.stringify({ endpoint: subscription.endpoint })
        }),
        subscription.unsubscribe()
      ]);
    }).then(function () { pushPerson(''); }, function () { /* the next page of somebody else tries again */ });
  }

  // Signing out, in the standalone MatFamily or from a page of MatFamily in MatCloud (data-logout). The form waits for it, two seconds at most. It does not ask who switched
  // them on: a browser from before that was kept does not know. On the window, after the listeners of the document: a host that holds the form back for its own end of the
  // notifications sends it itself.
  window.addEventListener('submit', function (e) {
    var form = e.target;
    if (!form.matches || !form.matches('form[data-mf-signout], form[data-logout]') || !mayPush()) { return; }
    var gone = endPush();
    if (e.defaultPrevented) { return; }
    e.preventDefault();
    Promise.race([gone, new Promise(function (done) { setTimeout(done, 2000); })]).then(function () { form.submit(); });
  });

  var ended = person && pushPerson() && pushPerson() !== person ? endPush() : null;

  window.MatFamilyHost = {
    /** The address of a page of MatFamily: page('/Home') */
    page: function (path) { return base + path; },
    /** The address of a call of the browser API: api('/photos/5') */
    api: function (path) { return api + path; },
    /** The service worker that shows the notifications (a promise of its registration) */
    worker: function () { return ended ? ended.then(registered) : registered(); },
    /** Who gets the notifications of this browser: pushPerson() reads it, pushPerson(id) keeps it, pushPerson('') forgets it */
    pushPerson: pushPerson,
    /** The person of the page ('' on a page without one, such as the offline page) */
    person: person,
    /** The person of the page ('' on a page without one, such as the offline page) */
    person: person
  };

  // the offline page has its words in both languages: it shows those the app had last (the cookie), else the browser's
  if (document.querySelector('.mf-offline-page')) {
    var cookie = /(?:^|; )\.MatFamily\.Language=(en|de)/.exec(document.cookie);
    document.documentElement.lang = cookie ? cookie[1] : (navigator.language || 'en').toLowerCase().indexOf('de') === 0 ? 'de' : 'en';
  }
})();
