import { STAT_ROWS, STAT_GROUPS, statValue, statText, bestIndex } from '../lib/stats.js';
import { escapeHtml as esc, formatStat } from '../lib/text.js';
import { searchTanks } from './search.js';
import { tankIcon, roman, CLASSES } from '../ui.js';
import { addToCompare, removeFromCompare, MAX_COMPARE } from '../actions.js';
import { playerWords } from '../player.js';

/**
 * Comparison table (pure; no DOM).
 * @param entries  [{ tankId, config: 'stock'|'top' }]
 * @param records  Map tankId → nation-file record
 * @param tanks    Map tankId → index record
 * @returns { columns: [{tankId, name, tier, config}], groups: [{group, rows: [{key, label, cells: [{text, best}]}]}] }
 */
export function compareTable(entries, records, tanks) {
  const cols = entries.filter(e => tanks.has(e.tankId) && records.has(e.tankId));
  const columns = cols.map(e => ({ tankId: e.tankId, name: tanks.get(e.tankId).name, tier: tanks.get(e.tankId).tier, config: e.config }));
  const groups = STAT_GROUPS.map(group => ({
    group,
    rows: STAT_ROWS.filter(r => r.group === group).map(r => {
      const profiles = cols.map(e => records.get(e.tankId));
      const values = profiles.map((rec, i) => statValue(r, rec.profiles?.[cols[i].config], rec.extra));
      if (values.every(v => v === null)) return null;
      const best = new Set(bestIndex(values, r.better));
      return { key: r.key, label: r.label, cells: values.map((v, i) => ({ text: statText(r, profiles[i].profiles?.[cols[i].config], profiles[i].extra), best: best.has(i) })) };
    }).filter(Boolean),
  })).filter(g => g.rows.length > 0);
  return { columns, groups };
}

export async function renderCompare(root, ctx) {
  const { core, state } = ctx;

  const draw = async () => {
    const entries = state.get('compare', []).filter(e => core.tanks.has(e.tankId));
    const nations = [...new Set(entries.map(e => core.tanks.get(e.tankId).nation))];
    const docs = await Promise.all(nations.map(n => ctx.nation(n)));
    const records = new Map(docs.flatMap(d => Object.entries(d.tanks).map(([id, r]) => [Number(id), r])));
    const table = compareTable(entries, records, core.tanks);
    const playedQuick = [...core.played].filter(id => !entries.some(e => e.tankId === id))
      .sort((a, b) => (core.account.tanks[b]?.battles ?? 0) - (core.account.tanks[a]?.battles ?? 0)).slice(0, 8);

    root.innerHTML = `
      <section class="band"><div class="wrap">
        <h1>Compare</h1>
        <p class="muted">Up to ${MAX_COMPARE} tanks. Each column has its own stock or top configuration. The best value in each row is highlighted.</p>
        ${entries.length < MAX_COMPARE ? `
        <div class="cmp-add">
          <label class="sr" for="cmpSearch">Add a tank</label>
          <input id="cmpSearch" type="search" placeholder="Add a tank: type a name" autocomplete="off">
          <ul class="cmp-hits" id="cmpHits"></ul>
          ${playedQuick.length ? `<p class="muted small">${esc(playerWords(core.account?.nickname).mostPlayed)}: ${playedQuick.map(id => `<button type="button" class="mini" data-add="${id}">${esc(core.tanks.get(id).name)}</button>`).join(' ')}</p>` : ''}
        </div>` : ''}
      </div></section>
      <section class="band" style="padding-top:0"><div class="wrap">
        ${table.columns.length === 0 ? '<p class="empty">Nothing to compare yet. Add tanks here, or with "Compare" on any tank.</p>' : `
        <div class="scroll"><table class="cmp">
          <thead><tr><th></th>${table.columns.map(c => {
            const t = core.tanks.get(c.tankId);
            return `<th class="cmp-col"><a href="#tank-${c.tankId}">${tankIcon(core, t, 'nico')}<span>${roman(t.tier)} ${esc(t.name)}</span></a>
              <span class="muted small">${esc(CLASSES[t.type] ?? '')}</span>
              <span class="seg"><button type="button" class="mini" data-cfg="stock" data-id="${c.tankId}" aria-pressed="${c.config === 'stock'}">Stock</button><button type="button" class="mini" data-cfg="top" data-id="${c.tankId}" aria-pressed="${c.config === 'top'}">Top</button></span>
              <button type="button" class="mini" data-remove="${c.tankId}" aria-label="Remove ${esc(t.name)}">Remove</button></th>`;
          }).join('')}</tr></thead>
          <tbody>${table.groups.map(g => `<tr class="subhead"><th colspan="${table.columns.length + 1}">${g.group}</th></tr>` +
            g.rows.map(r => `<tr><td>${esc(r.label)}</td>${r.cells.map(c => `<td${c.best ? ' class="best"' : ''}>${esc(c.text)}</td>`).join('')}</tr>`).join('')).join('')}
          </tbody></table></div>`}
      </div></section>`;
  };

  root.addEventListener('input', e => {
    if (e.target.id !== 'cmpSearch') return;
    const hits = searchTanks(e.target.value, {}, core.index.tanks, core.played).slice(0, 8);
    root.querySelector('#cmpHits').innerHTML = hits.map(t => `<li><button type="button" class="hit" data-add="${t.id}">${roman(t.tier)} ${esc(t.name)}</button></li>`).join('');
  });
  root.addEventListener('click', async e => {
    const add = e.target.closest('[data-add]');
    if (add) { ctx.toast(addToCompare(state, Number(add.dataset.add)).message); await draw(); root.querySelector('#cmpSearch')?.focus(); return; }
    const rm = e.target.closest('[data-remove]');
    if (rm) { removeFromCompare(state, Number(rm.dataset.remove)); await draw(); return; }
    const cfg = e.target.closest('[data-cfg]');
    if (cfg) {
      const id = Number(cfg.dataset.id);
      state.set('compare', state.get('compare', []).map(x => (x.tankId === id ? { ...x, config: cfg.dataset.cfg } : x)));
      await draw();
    }
  });
  await draw();
}
