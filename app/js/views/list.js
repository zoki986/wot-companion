// All tanks: one sortable, filterable table of every tank's stats (stock or top).
import { STAT_ROWS, STAT_GROUPS } from '../lib/stats.js';
import { escapeHtml as esc, formatStat } from '../lib/text.js';
import { buildRows, sortRows, firstDir, readListSettings } from '../lib/tank-table.js';
import { tankMatcher } from '../lib/tank-filter.js';
import { TYPES } from './search.js';
import { tankIcon, roman, CLASSES, playedBadge, bindTankActions } from '../ui.js';
import { playerWords } from '../player.js';

/** Short column headers; the full label is the header's tooltip. */
const SHORT = {
  alpha: 'Dmg', alphaPrem: 'Dmg prem', alphaHe: 'Dmg HE', ammo: 'Ammo', potential: 'Pot dmg', fireChance: 'Fire %',
  weight: 'Weight', power: 'Power', gunArc: 'Gun arc', pen1: 'Pen', pen2: 'Pen prem', pen3: 'Pen HE', dpm: 'DPM', reload: 'Reload', fireRate: 'RoF',
  aim: 'Aim', dispersion: 'Disp', caliber: 'Cal', depression: 'Depr', elevation: 'Elev', hp: 'HP',
  hullFront: 'Hull F', hullSides: 'Hull S', hullRear: 'Hull R', turretFront: 'Tur F', turretSides: 'Tur S', turretRear: 'Tur R',
  speedFwd: 'Speed', speedBack: 'Reverse', pw: 'P/W', hullTraverse: 'Hull trav', turretTraverse: 'Gun trav',
  viewRange: 'View', signal: 'Signal', camoStill: 'Camo', camoMoving: 'Camo mov',
};

export async function renderList(root, ctx) {
  const { core, state } = ctx;
  const nations = core.manifest.nations;
  const tiers = [...new Set(core.index.tanks.map(t => t.tier))].sort((a, b) => a - b);
  let settings = readListSettings(state.get('list'), { tiers, nations, types: TYPES.map(([v]) => v), played: Boolean(core.account) });
  const save = () => state.set('list', settings);
  const opt = (v, label, cur) => `<option value="${esc(v)}"${String(cur ?? '') === String(v) ? ' selected' : ''}>${esc(label)}</option>`;
  const f = settings.filters;

  root.innerHTML = `
    <section class="band search-band"><div class="wrap">
      <h1>All tanks</h1>
      <div class="filters">
        <label class="sr" for="l-q">Filter by name</label>
        <input id="l-q" type="search" placeholder="Name…" autocomplete="off" spellcheck="false">
        <select id="f-tier" aria-label="Tier">${opt('', 'All tiers')}${tiers.map(t => opt(t, `Tier ${t}`, f.tier)).join('')}</select>
        <select id="f-nation" aria-label="Nation">${opt('', 'All nations')}${nations.map(n => opt(n, ctx.nationName(n), f.nation)).join('')}</select>
        <select id="f-type" aria-label="Class">${opt('', 'All classes')}${TYPES.map(([v, l]) => opt(v, l, f.type)).join('')}</select>
        <select id="f-prem" aria-label="Premium">${opt('', 'Premium and tech tree')}${opt('only', 'Premium only', f.premium)}${opt('none', 'Tech tree only', f.premium)}</select>
        ${core.account ? `<label class="check"><input id="f-played" type="checkbox"${f.playedOnly ? ' checked' : ''}> ${esc(playerWords(core.account.nickname).onlyPlayed)}</label>` : ''}
      </div>
      <div class="list-tools">
        <span class="seg" role="group" aria-label="Configuration"><button type="button" data-cfg="stock">Stock</button><button type="button" data-cfg="top">Top</button></span>
        <details class="cols"><summary>Columns</summary><div class="colgroups">
          ${STAT_GROUPS.map(g => `<fieldset><legend>${esc(g)}</legend>${STAT_ROWS.filter(r => r.group === g).map(r =>
            `<label class="check"><input type="checkbox" data-col="${r.key}"${settings.columns.includes(r.key) ? ' checked' : ''}> ${esc(r.label)}</label>`).join('')}</fieldset>`).join('')}
        </div></details>
      </div>
    </div></section>
    <section class="band"><div class="wrap">
      <div id="l-status" role="status"></div>
      <p class="muted" id="l-count"></p>
      <div class="scroll listbox" id="l-table"></div>
    </div></section>`;

  const $ = sel => root.querySelector(sel);
  const records = new Map();
  let failed = [];

  const readFilters = () => ({
    tier: $('#f-tier').value || null, nation: $('#f-nation').value || null, type: $('#f-type').value || null,
    premium: $('#f-prem').value || null, playedOnly: $('#f-played')?.checked || false,
  });

  const head = (key, label, title = label, unit = '') => {
    const on = settings.sort.key === key;
    const aria = on ? ` aria-sort="${settings.sort.dir === 'desc' ? 'descending' : 'ascending'}"` : '';
    const arrow = on ? (settings.sort.dir === 'desc' ? ' ▼' : ' ▲') : '';
    return { aria, html: `<button type="button" class="sorter" data-sort="${key}" title="${esc(title)}">${esc(label)}${arrow}${unit ? `<small>${esc(unit)}</small>` : ''}</button>` };
  };

  const draw = () => {
    root.querySelectorAll('[data-cfg]').forEach(b => b.setAttribute('aria-pressed', String(b.dataset.cfg === settings.config)));
    const match = tankMatcher($('#l-q').value, settings.filters, core.played);
    const rows = sortRows(buildRows(core.index.tanks.filter(match), records, settings.config), settings.sort);
    const cols = STAT_ROWS.filter(r => settings.columns.includes(r.key));
    $('#l-count').textContent = `${rows.length} of ${core.index.tanks.length} tanks · ${settings.config === 'top' ? 'top' : 'stock'} configuration`;
    const tier = head('tier', 'Tier'), name = head('name', 'Name'), type = head('type', 'Class'), nation = head('nation', 'Nation');
    const stats = cols.map(r => head(r.key, SHORT[r.key] ?? r.label, r.label, r.unit));
    $('#l-table').innerHTML = `<table class="alltanks"><thead><tr>
        <th class="stick"${tier.aria || name.aria}>${tier.html} ${name.html}</th>
        <th${type.aria}>${type.html}</th><th${nation.aria}>${nation.html}</th>
        ${stats.map(s => `<th${s.aria}>${s.html}</th>`).join('')}<th><span class="sr">Actions</span></th>
      </tr></thead><tbody>${rows.length ? '' : `<tr class="none"><td colspan="${cols.length + 4}"><p class="empty">No tank matches. Try fewer letters or clear a filter.</p></td></tr>`}${rows.map(({ tank: t, values }) => `<tr data-id="${t.id}">
        <td class="stick"><div class="nm"><span class="lt">${roman(t.tier)}</span>${tankIcon(core, t)}<a href="#tank-${t.id}">${esc(t.name)}</a>${t.isPremium ? ' <span class="prem">premium</span>' : ''} ${playedBadge(core, t.id)}</div></td>
        <td>${esc(CLASSES[t.type] ?? t.type)}</td><td>${esc(ctx.nationName(t.nation))}</td>
        ${cols.map(r => `<td>${formatStat(values[r.key], r.digits)}</td>`).join('')}
        <td><button type="button" class="mini" data-act="compare" data-id="${t.id}" data-config="${settings.config}" aria-label="Add ${esc(t.name)} to compare">+</button></td>
      </tr>`).join('')}</tbody></table>`;
  };

  const load = async () => {
    let done = 0;
    const status = $('#l-status');
    const progress = () => { status.innerHTML = `<p class="muted">Loading tank data… ${done} of ${nations.length} nations</p>`; };
    progress();
    const results = await Promise.allSettled(nations.map(n => ctx.nation(n).finally(() => { done++; progress(); })));
    failed = [];
    results.forEach((r, i) => {
      if (r.status === 'fulfilled') for (const [id, rec] of Object.entries(r.value.tanks ?? {})) records.set(Number(id), rec);
      else failed.push(nations[i]);
    });
    status.innerHTML = failed.length
      ? `<p class="panel errorbox">Couldn't load: ${esc(failed.map(ctx.nationName).join(', '))}. Their tanks show without stats.
         <button type="button" class="mini" id="l-retry">Retry</button></p>`
      : '';
    draw();
  };

  root.addEventListener('input', e => {
    if (e.target.dataset.col !== undefined) {
      const on = new Set([...root.querySelectorAll('[data-col]')].filter(c => c.checked).map(c => c.dataset.col));
      settings.columns = STAT_ROWS.map(r => r.key).filter(k => on.has(k));
      save();
    } else if (e.target.matches('select, #f-played')) {
      settings.filters = readFilters();
      save();
    }
    draw();
  });
  root.addEventListener('click', e => {
    const sorter = e.target.closest('[data-sort]');
    const cfg = e.target.closest('[data-cfg]');
    if (sorter) {
      const key = sorter.dataset.sort;
      settings.sort = settings.sort.key === key
        ? { key, dir: settings.sort.dir === 'desc' ? 'asc' : 'desc' }
        : { key, dir: firstDir(key) };
      save(); draw();
      root.querySelector(`[data-sort="${key}"]`)?.focus();
    } else if (cfg) {
      settings.config = cfg.dataset.cfg === 'stock' ? 'stock' : 'top';
      save(); draw();
    } else if (e.target.closest('#l-retry')) {
      load();
    } else if (!e.target.closest('button, a, input, select, summary')) {
      const tr = e.target.closest('tbody tr[data-id]');
      if (tr) ctx.go(`#tank-${tr.dataset.id}`);
    }
  });
  bindTankActions($('#l-table'), ctx);
  draw();
  await load();
}
