import { loadCore, loadNation, BundleError } from './data.js';
import { createState, serverDb } from './state.js';
import { parseHash } from './router.js';
import { nationName, fillIcons } from './ui.js';
import { escapeHtml } from './lib/text.js';
import { MAX_COMPARE } from './actions.js';
import { sessionView, signInUrl, signOutUrl } from './session.js';
import { lookupPlayer, setPlayer, createLatest, normalizeNickname, isValidNickname } from './player.js';

{
  const $ = id => document.getElementById(id);

  // Served by the ASP.NET host → its /api (owner: lists on the server); a claude.ai artifact → the artifact db;
  // otherwise this browser only.
  const getJson = url => fetch(url, { cache: 'no-store' })
    .then(r => (r.ok && (r.headers.get('content-type') ?? '').includes('json') ? r.json() : null))
    .catch(() => null);
  const serverStatus = getJson('api/status');
  const session = Promise.all([serverStatus, getJson('api/me')]).then(([st, me]) => ({ status: st, ...sessionView(st, me) }));
  const state = createState({
    getDb: async () => {
      const s = await session;
      if (s.serverState) return serverDb();
      if (s.status) return null;                      // public visitor on the host: this browser only
      return window.claude?.use ? window.claude.use('db') : null;
    },
    getUserId: async () => {
      if ((await session).serverState) return 'me';
      const user = window.claude?.use ? await window.claude.use('user') : null;
      return user ? await user.id() : null;
    },
  }, (() => { try { return window.localStorage; } catch { return null; } })());

  let toastTimer;
  const toast = message => {
    const t = $('toast');
    t.textContent = message;
    t.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => t.classList.remove('show'), 2600);
  };

  const showStateInfo = () => {
    $('stateInfo').textContent = state.mode === 'db' ? '' : 'Your lists are saved in this browser only.';
    const n = state.get('compare', []).length;
    $('cmpCount').textContent = n ? `${n}/${MAX_COMPARE}` : '';
  };

  const showError = err => {
    $('view').innerHTML = `<section class="band"><div class="wrap"><div class="panel errorbox"><h2>Can't show the data</h2>
      <p>${escapeHtml(err.message)}</p></div></div></section>`;
  };

  const views = {
    search: () => import('./views/search.js').then(m => m.renderSearch),
    list: () => import('./views/list.js').then(m => m.renderList),
    tank: () => import('./views/tank.js').then(m => m.renderTank),
    tree: () => import('./views/tree.js').then(m => m.renderTree),
    compare: () => import('./views/compare.js').then(m => m.renderCompare),
    spotting: () => import('./views/spotting.js').then(m => m.renderSpotting),
  };

  let ctx = null;
  let renderId = 0;
  const render = async () => {
    if (!ctx) return;
    const { view: name, arg } = parseHash(location.hash);
    document.querySelectorAll('nav a').forEach(a => a.toggleAttribute('aria-current', a.dataset.nav === name));
    const id = ++renderId;
    const old = $('view');
    const fresh = old.cloneNode(false);  // a fresh element drops the old view's listeners
    old.replaceWith(fresh);
    if (a11yFocus) fresh.focus({ preventScroll: true });
    try {
      const fn = await views[name]();
      if (id !== renderId) return;
      await fn(fresh, ctx, arg);
      if (name !== 'search') window.scrollTo({ top: 0 });
    } catch (err) {
      if (id === renderId) { console.error(err); showErrorIn(fresh, err); }
    }
  };
  const showErrorIn = (root, err) => {
    root.innerHTML = `<section class="band"><div class="wrap"><div class="panel errorbox"><h2>Something went wrong</h2>
      <p>${escapeHtml(err?.message ?? String(err))}</p></div></div></section>`;
  };
  let a11yFocus = false;

  const showAuth = s => {
    const box = $('authBox');
    if (s.auth === 'signin') box.innerHTML = `<a href="${signInUrl()}">Sign in</a>`;
    else if (s.auth === 'signedin') {
      box.innerHTML = `<span id="who"></span> · <a href="${signOutUrl()}">Sign out</a>`;
      $('who').textContent = `Signed in as ${s.name}`;
    }
  };

  // "Update data" (ASP.NET host only): starts a refresh on the server and follows its progress.
  const setupRefresh = st => {
    const box = $('refreshBox');
    if (!st.configured) { box.textContent = 'Data updates need a Wargaming application ID on the server (see README).'; return; }
    const follow = () => {
      box.innerHTML = '<span id="refreshMsg">Updating data…</span>';
      const tick = async () => {
        const now = await fetch('api/status', { cache: 'no-store' }).then(r => r.json()).catch(() => null);
        const r = now?.refresh;
        if (r?.running) { $('refreshMsg').textContent = `Updating data: ${r.message ?? '…'}`; setTimeout(tick, 2000); return; }
        if (r?.error) { box.textContent = `Data update failed: ${r.error}`; return; }
        location.reload();
      };
      tick();
    };
    if (st.refresh?.running) { follow(); return; }
    box.innerHTML = '<button type="button" class="mini" id="refreshBtn">Update data</button>';
    $('refreshBtn').addEventListener('click', async () => {
      const res = await fetch('api/data/refresh', { method: 'POST' }).catch(() => null);
      if (res && (res.status === 202 || res.status === 409)) follow();
      else toast(`Couldn't start the update${res ? ` (HTTP ${res.status})` : ''}.`);
    });
  };

  // Player box (host only): any visitor types an EU nickname; their played tanks fill core.account/core.played.
  const setupPlayer = (core, changed) => {
    const box = $('playerBox');
    const latest = createLatest();
    let editing = false, pending = null, message = '';
    setPlayer(core, null);            // the host serves no account.json; never show the sample's player
    changed();

    const draw = () => {
      box.hidden = false;
      const nick = core.account?.nickname;
      if (pending) box.innerHTML = `<span>Looking up <b id="pNick"></b>…</span>`;
      else if (nick && !editing)
        box.innerHTML = `<span>Played tanks of <b id="pNick"></b></span> · <button type="button" class="linkish" id="pChange">Change</button> · <button type="button" class="linkish" id="pClear">Clear</button>`;
      else
        box.innerHTML = `<form id="pForm" class="pform"><label class="sr" for="pName">Your EU nickname</label>
          <input id="pName" name="nickname" placeholder="Your EU nickname" autocomplete="nickname" spellcheck="false" maxlength="24">
          <button type="submit" class="mini">Show</button>${nick ? ' <button type="button" class="linkish" id="pCancel">Cancel</button>' : ''}</form>`;
      const n = box.querySelector('#pNick');
      if (n) n.textContent = pending ?? nick;
      const msg = document.createElement('span');
      msg.className = 'pmsg'; msg.setAttribute('role', 'status'); msg.textContent = message;
      box.append(msg);
    };

    const show = async name => {
      pending = name; message = ''; draw();
      const { stale, value: r } = await latest.run(() => lookupPlayer(name));
      if (stale) return;
      pending = null;
      message = r.message ?? '';
      if (r.ok) {
        setPlayer(core, r.account);
        editing = !core.account;          // hidden profile: keep the form open
        if (core.account) state.set('player', { nickname: r.account.nickname });
      } else if (/^No EU player/.test(r.message)) {
        state.set('player', null);
      }
      draw();
      changed();
    };

    box.addEventListener('submit', e => {
      e.preventDefault();
      const name = normalizeNickname(box.querySelector('#pName').value);
      if (!isValidNickname(name)) { message = "That isn't a valid nickname (3–24 letters, digits or _)."; draw(); return; }
      editing = false;
      show(name);
    });
    box.addEventListener('click', e => {
      const id = e.target.id;
      if (id === 'pChange') { editing = true; message = ''; draw(); box.querySelector('#pName')?.focus(); }
      if (id === 'pCancel') { editing = false; message = ''; draw(); }
      if (id === 'pClear') { latest.run(async () => null); setPlayer(core, null); state.set('player', null); message = ''; editing = false; draw(); changed(); }
    });

    draw();
    state.ready.then(() => {
      const saved = state.get('player')?.nickname;
      if (isValidNickname(saved)) show(saved);
    });
  };

  (async () => {
    try {
      const core = await loadCore();
      const when = new Date(core.manifest.generatedUtc);
      const showDataInfo = () => {
        $('dataInfo').textContent = `${core.manifest.tankCount} tanks · Wargaming EU API · data ${when.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })}`
          + (core.account ? ` · played tanks of ${core.account.nickname}` : '');
      };
      showDataInfo();
      if (core.manifest.sample)
        $('banner').innerHTML = '<p class="wrap">Sample data: 8 made-up tanks for testing. Run <code>wot-export bundle</code> and publish to see the real EU tanks.</p>';
      ctx = {
        core, state, toast, nationName,
        nation: n => loadNation(n),
        go: hash => { if (location.hash === hash) render(); else location.hash = hash; },
      };
      showStateInfo();
      state.onChange(() => showStateInfo());
      state.ready.then(() => { showStateInfo(); if (state.mode === 'db') render(); });
      session.then(s => {
        showAuth(s);
        if (s.canRefresh) setupRefresh(s.status);
        if (s.status) setupPlayer(core, () => { showDataInfo(); render(); });
      });
      window.addEventListener('hashchange', () => { a11yFocus = true; render(); });
      await render();
      core.iconsReady.then(() => {
        fillIcons(document.getElementById('view'), core);
        // Views that redraw later pick icons up from core.icons; catch any drawn while icons loaded.
        new MutationObserver(() => fillIcons(document.getElementById('view'), core))
          .observe(document.body, { childList: true, subtree: true });
      });
    } catch (err) {
      $('dataInfo').textContent = 'No data';
      if (err instanceof BundleError) showError(err);
      else { console.error(err); showError(new Error(`Unexpected error: ${err?.message ?? err}`)); }
    }
  })();
}
