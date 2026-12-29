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

  window.MatFamilyHost = {
    /** The address of a page of MatFamily: page('/Home') */
    page: function (path) { return base + path; },
    /** The address of a call of the browser API: api('/photos/5') */
    api: function (path) { return api + path; },
    /** The service worker that shows the notifications (a promise of its registration) */
    worker: function () { return own || navigator.serviceWorker.ready; },
    /** The person of the page ('' on a page without one, such as the offline page) */
    person: person
  };

  // the offline page has its words in both languages: it shows those the app had last (the cookie), else the browser's
  if (document.querySelector('.mf-offline-page')) {
    var cookie = /(?:^|; )\.MatFamily\.Language=(en|de)/.exec(document.cookie);
    document.documentElement.lang = cookie ? cookie[1] : (navigator.language || 'en').toLowerCase().indexOf('de') === 0 ? 'de' : 'en';
  }
})();
