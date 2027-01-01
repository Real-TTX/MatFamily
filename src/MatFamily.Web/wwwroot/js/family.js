/* MatFamily: the pages stay where they are while something changes. Every form and link works without this script; with it, a form or link marked data-mf-live is
   sent in the background, and the parts of the page that carry data-mf-region (with an id) are taken from the page the server answers with. The same happens when
   somebody else changed something (GET /api/app/events, Server-Sent Events, LiveService): the parts are fetched anew, but never while the person is typing or has a
   dialog open. Photos are made smaller before they are sent. */
(function () {
  'use strict';

  if (!window.MatFamilyHost || !window.fetch || !window.DOMParser) { return; }
  var texts = {};
  try { texts = JSON.parse(document.getElementById('mf-texts').textContent); } catch (e) { /* the keys are shown */ }
  function t(key) { return texts[key] || key; }
  var tab = (window.crypto && crypto.randomUUID ? crypto.randomUUID() : String(Math.random()).slice(2)) + '';
  var REGION = '[data-mf-region][id]';

  // ---- one request after the other: a second click never overtakes the first ----------------------------------------------------------------------
  var queue = Promise.resolve();
  var waiting = 0;
  function enqueue(work) {
    waiting++;
    queue = queue.then(work).catch(function (e) {
      if (window.MatUi) { MatUi.toast(t(navigator.onLine === false ? 'Js.Offline' : 'Js.Failed'), { tone: 'danger' }); }
      if (window.console) { console.warn(e); }
      return refresh(true);
    }).then(function () { waiting--; });
    return queue;
  }

  function path(url) { return new URL(url, location.href).pathname; }

  // the token of a form is another one on every page: it is no difference
  function plain(html) { return html.replace(/<input name="__RequestVerificationToken"[^>]*>/g, ''); }

  // ---- take the parts of an answered page -----------------------------------------------------------------------------------------------------------
  var refused = false;
  function take(html, keepFocus) {
    var page = new DOMParser().parseFromString(html, 'text/html');
    var taken = 0;
    document.querySelectorAll(REGION).forEach(function (old) {
      var fresh = page.getElementById(old.id);
      if (!fresh || !fresh.matches(REGION)) { return; }
      taken++;
      var html = plain(fresh.outerHTML);
      if (html === old._mfHtml) { return; } // nothing new here
      var focus = keepFocus && old.contains(document.activeElement) ? document.activeElement : null;
      var name = focus && (focus.id || focus.getAttribute('data-mf-key'));
      var node = document.importNode(fresh, true);
      old.replaceWith(node);
      node._mfHtml = html;
      if (window.MatUi && MatUi.refresh) { MatUi.refresh(node); }
      if (name) {
        var again = document.getElementById(name) || node.querySelector('[data-mf-key="' + CSS.escape(name) + '"]');
        if (again) { again.focus({ preventScroll: true }); }
      }
    });
    page.querySelectorAll('[data-toast]').forEach(function (el) {
      if (window.MatUi) { MatUi.toast(el.getAttribute('data-toast'), { tone: el.getAttribute('data-tone') || undefined }); }
    });
    if (page.title) { document.title = page.title; }
    refused = !!page.querySelector('[data-toast][data-tone="danger"]');
    return taken;
  }

  function load(url, options) {
    options = options || {};
    options.credentials = 'same-origin';
    options.cache = 'no-store';
    options.headers = Object.assign({ 'Accept': 'text/html', 'X-MatFamily-Tab': tab }, options.headers);
    return fetch(url, options);
  }

  // the answer of a form or a link: the same page brings its parts, another page is opened
  function answer(r, push) {
    var there = r.url || location.href;
    if (path(there) !== location.pathname) { location.href = there; return null; }
    if (!r.ok) { throw new Error(String(r.status)); }
    return r.text().then(function (html) {
      refused = false;
      if (waiting > 1 && !push && html.indexOf('data-toast') < 0) { return; } // more clicks wait: the last answer shows them all
      if (!take(html, true)) { location.href = there; return; }
      if (push && there !== location.href) { history.pushState({ mf: true }, '', there); }
    });
  }

  function refresh(force) {
    if (!document.querySelector(REGION)) { return Promise.resolve(); }
    return load(location.href).then(function (r) {
      if (!r.ok || path(r.url || location.href) !== location.pathname) { if (force) { location.reload(); } return null; }
      return r.text();
    }).then(function (html) { if (html && (force || !busy())) { take(html, true); } }).catch(function () { /* no network: the next change or visit brings it */ });
  }

  // ---- forms ------------------------------------------------------------------------------------------------------------------------------------------
  // in the capture phase after MatUi's own listeners: what its checks or its questions stopped is not sent
  document.addEventListener('submit', function (e) {
    var form = e.target;
    if (e.defaultPrevented || !form.matches || !form.matches('form')) { return; }
    var photos = form.querySelector('input[type=file][data-mf-photos]');
    if (!form.hasAttribute('data-mf-live') && !photos) { return; }
    var button = e.submitter;
    var url = (button && button.getAttribute('formaction')) || form.getAttribute('action') || location.href;
    e.preventDefault();
    e.stopPropagation();
    if (form._mfBusy && !form.hasAttribute('data-mf-many')) { return; }
    form._mfBusy = true;
    var body = new FormData(form);
    if (button && button.name) { body.append(button.name, button.value); }
    mark(button);
    if (photos && button) { button.disabled = true; }
    enqueue(function () {
      return smaller(body).then(function (data) { return load(url, { method: 'POST', body: data }); }).then(function (r) { return answer(r, false); })
        .finally(function () { form._mfBusy = false; if (button) { button.disabled = false; } });
    }).then(function () {
      // a line to add things with stays open for the next one
      var input = form.isConnected && form.querySelector('[data-mf-next]');
      if (input) { if (!refused) { form.reset(); } input.focus({ preventScroll: true }); }
    });
  }, true);

  // a check shows at once, before the server has answered
  function mark(button) {
    var row = button && button.closest('[data-mf-check]');
    if (!row || !button.hasAttribute('data-mf-checks')) { return; }
    var done = row.classList.toggle('is-done');
    button.setAttribute('aria-pressed', String(done));
  }

  // ---- links that change the view (the next month, another person, more servings) ----------------------------------------------------------------------
  document.addEventListener('click', function (e) {
    var link = e.target.closest && e.target.closest('a[data-mf-live]');
    if (!link || e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) { return; }
    e.preventDefault();
    enqueue(function () { return load(link.href).then(function (r) { return answer(r, true); }); });
  });
  window.addEventListener('popstate', function (e) { if (document.querySelector(REGION)) { load(location.href).then(function (r) { return r.text(); }).then(function (h) { take(h); }, function () { location.reload(); }); } });

  // ---- photos: at most 2048 px, so a post is sent in a moment and without the place it was taken at -----------------------------------------------------
  var LONGEST = 2048;
  function smaller(body) {
    var jobs = [];
    var out = new FormData();
    body.forEach(function (value, key) { jobs.push({ key: key, value: value }); });
    return Promise.all(jobs.map(function (job) {
      return job.value instanceof File && /^image\//.test(job.value.type) && job.value.size > 0 ? shrink(job.value).then(function (blob) { job.blob = blob; }) : null;
    })).then(function () {
      jobs.forEach(function (job) {
        if (job.blob) { out.append(job.key, job.blob, job.value.name.replace(/\.\w+$/, '') + '.jpg'); } else { out.append(job.key, job.value); }
      });
      return out;
    });
  }
  function shrink(file) {
    if (!window.createImageBitmap) { return Promise.resolve(null); }
    return createImageBitmap(file, { imageOrientation: 'from-image' }).then(function (image) {
      var scale = Math.min(1, LONGEST / Math.max(image.width, image.height));
      if (scale === 1 && file.size < 1500000 && file.type === 'image/jpeg') { return null; }
      var canvas = document.createElement('canvas');
      canvas.width = Math.round(image.width * scale);
      canvas.height = Math.round(image.height * scale);
      var pen = canvas.getContext('2d');
      pen.fillStyle = '#fff';
      pen.fillRect(0, 0, canvas.width, canvas.height);
      pen.drawImage(image, 0, 0, canvas.width, canvas.height);
      if (image.close) { image.close(); }
      return new Promise(function (done) { canvas.toBlob(function (blob) { done(blob && (blob.size < file.size || scale < 1) ? blob : null); }, 'image/jpeg', 0.85); });
    }).catch(function () { return null; }); // a kind the browser cannot draw: the server says whether it can
  }

  // ---- a photo in full: a dialog with the photos of the same post -----------------------------------------------------------------------------------------
  document.addEventListener('click', function (e) {
    var link = e.target.closest && e.target.closest('a[data-mf-photo]');
    if (!link || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || !window.HTMLDialogElement) { return; }
    e.preventDefault();
    var all = Array.prototype.slice.call((link.closest('[data-mf-photos-of]') || document).querySelectorAll('a[data-mf-photo]'));
    var at = all.indexOf(link);
    var box = document.createElement('dialog');
    box.className = 'mf-photo';
    box.setAttribute('aria-label', t('Js.Photo'));
    var img = document.createElement('img');
    img.alt = t('Js.Photo');
    function button(cls, icon, label, act) {
      var b = document.createElement('button');
      b.type = 'button';
      b.className = 'mf-photo__btn ' + cls;
      b.setAttribute('aria-label', t(label));
      b.innerHTML = '<svg class="mat-icon" aria-hidden="true"><use href="#mat-i-' + icon + '"></use></svg>';
      b.addEventListener('click', act);
      box.appendChild(b);
      return b;
    }
    function show(i) { at = (i + all.length) % all.length; img.src = all[at].href; }
    box.appendChild(img);
    var close = button('mf-photo__close', 'x', 'Js.Close', function () { box.close(); });
    if (all.length > 1) {
      button('mf-photo__prev', 'chevron-left', 'Js.Previous', function () { show(at - 1); });
      button('mf-photo__next', 'chevron-right', 'Js.Next', function () { show(at + 1); });
      box.addEventListener('keydown', function (k) { if (k.key === 'ArrowLeft') { show(at - 1); } else if (k.key === 'ArrowRight') { show(at + 1); } });
    }
    box.addEventListener('click', function (c) { if (c.target === box) { box.close(); } });
    box.addEventListener('close', function () { box.remove(); link.focus({ preventScroll: true }); });
    document.body.appendChild(box);
    show(at);
    box.showModal();
    close.focus();
  });

  // ---- share or copy an address (an invitation, the calendar address) -------------------------------------------------------------------------------------
  document.querySelectorAll('[data-mf-share]').forEach(function (b) { b.hidden = !navigator.share; });
  document.addEventListener('click', function (e) {
    var b = e.target.closest && e.target.closest('[data-mf-share]');
    if (b && navigator.share) { navigator.share({ title: b.getAttribute('data-title') || document.title, url: b.getAttribute('data-mf-share') }).catch(function () { /* closed */ }); }
  });

  // ---- what others change ---------------------------------------------------------------------------------------------------------------------------------
  function busy() {
    var a = document.activeElement;
    if (waiting > 0) { return true; }
    if (document.querySelector('dialog[open], .mat-item.is-swiping')) { return true; }
    return Array.prototype.some.call(document.querySelectorAll(REGION + ' textarea, ' + REGION + ' input[type=text]'), function (i) { return i.value !== i.defaultValue; });
  }
  var timer = 0;
  function changed(wait) { clearTimeout(timer); timer = setTimeout(function () { if (busy()) { changed(1000); } else { refresh(false); } }, wait || 200); }

  if (!document.querySelector(REGION) || !window.EventSource || !MatFamilyHost.person) { return; }
  var source = null;
  var hiddenAt = 0;
  // the server ends the stream after some minutes (LiveStream.Longest) or when it restarts, and the browser opens it again by itself: what changed in between is fetched then
  var lost = false;
  function open() {
    if (source) { return; }
    source = new EventSource(MatFamilyHost.api('/events?tab=' + encodeURIComponent(tab)));
    source.addEventListener('changed', function () { changed(); });
    source.addEventListener('error', function () { lost = true; });
    source.addEventListener('open', function () { if (lost) { lost = false; changed(); } });
  }
  function close() { if (source) { source.close(); source = null; } }
  document.addEventListener('visibilitychange', function () {
    if (document.hidden) { hiddenAt = Date.now(); close(); return; }
    open();
    if (hiddenAt && Date.now() - hiddenAt > 3000) { changed(); } // what came while the window was away
    hiddenAt = 0;
  });
  window.addEventListener('pagehide', close);
  window.addEventListener('pageshow', function (e) { if (e.persisted) { open(); changed(); } });
  if (!document.hidden) { open(); }
})();
