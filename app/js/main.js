import { loadCore, loadNation, BundleError } from './data.js';
import { createState } from './state.js';
import { parseHash } from './router.js';
import { nationName, fillIcons } from './ui.js';
import { escapeHtml } from './lib/text.js';
import { MAX_COMPARE } from './actions.js';

{
  const $ = id => document.getElementById(id);

  const state = createState({
    getDb: async () => (window.claude?.use ? window.claude.use('db') : null),
    getUserId: async () => {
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
    $('stateInfo').textContent = state.mode === 'db' ? '' : `Your lists are saved in this browser only${state.reason ? ` (${state.reason})` : ''}.`;
    const n = state.get('compare', []).length;
    $('cmpCount').textContent = n ? `${n}/${MAX_COMPARE}` : '';
  };

  const showError = err => {
    $('view').innerHTML = `<section class="band"><div class="wrap"><div class="panel errorbox"><h2>Can't show the data</h2>
      <p>${escapeHtml(err.message)}</p></div></div></section>`;
  };

  const views = {
    search: () => import('./views/search.js').then(m => m.renderSearch),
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

  (async () => {
    try {
      const core = await loadCore();
      const when = new Date(core.manifest.generatedUtc);
      $('dataInfo').textContent = `${core.manifest.tankCount} tanks · Wargaming EU API · data ${when.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })}`
        + (core.account ? ` · played tanks of ${core.account.nickname}` : '');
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
