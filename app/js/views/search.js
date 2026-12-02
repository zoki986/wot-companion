import { fold } from '../lib/text.js';
import { tankRow, el, bindTankActions } from '../ui.js';

const MAX_RESULTS = 50;

/**
 * @param filters { tier?, nation?, type?, premium?: 'only'|'none', playedOnly? }
 * @returns matching index tanks, tier desc then name; [] when there's no query and no filter.
 */
export function searchTanks(query, filters, tanks, playedIds) {
  const q = fold(query);
  const f = filters ?? {};
  const active = q || f.tier || f.nation || f.type || f.premium || f.playedOnly;
  if (!active) return [];
  return tanks
    .filter(t => !q || fold(t.name).includes(q) || fold(t.shortName).includes(q))
    .filter(t => !f.tier || t.tier === Number(f.tier))
    .filter(t => !f.nation || t.nation === f.nation)
    .filter(t => !f.type || t.type === f.type)
    .filter(t => f.premium !== 'only' || t.isPremium)
    .filter(t => f.premium !== 'none' || !t.isPremium)
    .filter(t => !f.playedOnly || playedIds.has(t.id))
    .sort((a, b) => b.tier - a.tier || a.name.localeCompare(b.name))
    .slice(0, MAX_RESULTS);
}

const TYPES = [['lightTank', 'Light tanks'], ['mediumTank', 'Medium tanks'], ['heavyTank', 'Heavy tanks'], ['AT-SPG', 'Tank destroyers'], ['SPG', 'SPGs']];

export function renderSearch(root, ctx) {
  const { core, state } = ctx;
  const saved = state.get('searchFilters', {});
  const tiers = [...new Set(core.index.tanks.map(t => t.tier))].sort((a, b) => a - b);
  const opt = (v, label, cur) => `<option value="${v}"${String(cur ?? '') === String(v) ? ' selected' : ''}>${label}</option>`;

  root.innerHTML = `
    <section class="band search-band">
      <div class="wrap">
        <label class="sr" for="q">Search tanks</label>
        <input id="q" class="bigsearch" type="search" placeholder="Search a tank: T-34, Škoda, IS-7…" autocomplete="off" spellcheck="false">
        <div class="filters">
          <select id="f-tier" aria-label="Tier">${opt('', 'All tiers')}${tiers.map(t => opt(t, `Tier ${t}`, saved.tier)).join('')}</select>
          <select id="f-nation" aria-label="Nation">${opt('', 'All nations')}${core.manifest.nations.map(n => opt(n, ctx.nationName(n), saved.nation)).join('')}</select>
          <select id="f-type" aria-label="Class">${opt('', 'All classes')}${TYPES.map(([v, l]) => opt(v, l, saved.type)).join('')}</select>
          <select id="f-prem" aria-label="Premium">${opt('', 'Premium and tech tree')}${opt('only', 'Premium only', saved.premium)}${opt('none', 'Tech tree only', saved.premium)}</select>
          ${core.account ? `<label class="check"><input id="f-played" type="checkbox"${saved.playedOnly ? ' checked' : ''}> Only tanks I've played</label>` : ''}
        </div>
      </div>
    </section>
    <section class="band"><div class="wrap" id="results"></div></section>`;

  const q = root.querySelector('#q');
  const results = root.querySelector('#results');
  let active = -1;

  const readFilters = () => ({
    tier: root.querySelector('#f-tier').value || null,
    nation: root.querySelector('#f-nation').value || null,
    type: root.querySelector('#f-type').value || null,
    premium: root.querySelector('#f-prem').value || null,
    playedOnly: root.querySelector('#f-played')?.checked || false,
  });

  const draw = () => {
    const filters = readFilters();
    const hits = searchTanks(q.value, filters, core.index.tanks, core.played);
    active = -1;
    if (hits.length > 0 || q.value.trim() || Object.values(filters).some(Boolean)) {
      results.innerHTML = hits.length
        ? `<p class="muted">${hits.length === MAX_RESULTS ? `First ${MAX_RESULTS} matches` : `${hits.length} match${hits.length === 1 ? '' : 'es'}`}</p>
           <ul class="tanklist" role="listbox" aria-label="Matching tanks">${hits.map(t => tankRow(ctx, t)).join('')}</ul>`
        : `<p class="empty">No tank matches. Try fewer letters or clear a filter.</p>`;
    } else {
      results.innerHTML = startLists(ctx);
    }
  };

  const startLists = () => {
    const list = (title, ids, note = '') => {
      const tanks = ids.map(id => core.tanks.get(id)).filter(Boolean);
      return tanks.length ? `<h2>${title}</h2>${note}<ul class="tanklist">${tanks.map(t => tankRow(ctx, t)).join('')}</ul>` : '';
    };
    const played = [...core.played].sort((a, b) => (core.account.tanks[b]?.battles ?? 0) - (core.account.tanks[a]?.battles ?? 0)).slice(0, 12);
    const html = list('Favourites', state.get('favourites', []))
      + list('Recently viewed', state.get('recent', []).slice(0, 10))
      + (core.account ? list(`Most played by ${el.text(core.account.nickname)}`, played) : '');
    return html || `<p class="empty">Type a tank name, or pick a tier or nation. Favourites and recently viewed tanks show up here.</p>`;
  };

  root.addEventListener('input', e => {
    if (e.target.matches('select, input[type=checkbox]')) {
      const f = readFilters();
      state.set('searchFilters', { tier: f.tier, nation: f.nation, type: f.type, premium: f.premium, playedOnly: f.playedOnly });
    }
    draw();
  });
  q.addEventListener('keydown', e => {
    const rows = [...results.querySelectorAll('.tankrow')];
    if (!rows.length) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      active = (active + (e.key === 'ArrowDown' ? 1 : -1) + rows.length) % rows.length;
      rows.forEach((r, i) => r.setAttribute('aria-selected', String(i === active)));
      rows[active].scrollIntoView({ block: 'nearest' });
    } else if (e.key === 'Enter') {
      e.preventDefault();
      ctx.go(`#tank-${rows[Math.max(active, 0)].dataset.id}`);
    }
  });
  bindTankActions(results, ctx);
  draw();
  q.focus({ preventScroll: true });
}
