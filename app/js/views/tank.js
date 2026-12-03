import { STAT_ROWS, STAT_GROUPS, statValue, statText, statRange, derived } from '../lib/stats.js';
import { escapeHtml as esc, formatStat } from '../lib/text.js';
import { tankIcon, roman, nationName, CLASS_NAMES, MASTERY, bindTankActions } from '../ui.js';
import { toggleFavourite, pushRecent } from '../actions.js';

const CAMO_KEYS = new Set(['camoStill', 'camoMoving']);

/**
 * Stat sections for one tank in one configuration (pure; no DOM).
 * @param record nation-file record { profiles: {stock, top}, extra }
 * @param config 'stock' | 'top'
 * @param extra  phase-2 game-file data or null
 * @returns [{ group, rows: [{ key, label, value }] }] — value is display text
 */
export function tankSections(record, config, extra) {
  const profile = record?.profiles?.[config] ?? null;
  const turretless = profile?.armor != null && profile.armor.turret == null;
  return STAT_GROUPS.map(group => ({
    group,
    rows: STAT_ROWS.filter(r => r.group === group && !(turretless && r.turretArmor)).map(r => {
      const v = statValue(r, profile, extra);
      const range = v === null ? null : statRange(r, profile);
      const text = v === null && CAMO_KEYS.has(r.key) && !extra ? 'not in API data'
        : statText(r, profile, extra) + (range ? ` (${formatStat(range[0])}–${formatStat(range[1])})` : '');
      return { key: r.key, label: r.label, value: text };
    }),
  }));
}

const MODULE_TYPES = [['vehicleGun', 'Guns'], ['vehicleTurret', 'Turrets'], ['vehicleEngine', 'Engines'], ['vehicleChassis', 'Suspensions'], ['vehicleRadio', 'Radios']];

export async function renderTank(root, ctx, tankId) {
  const { core, state } = ctx;
  const t = core.tanks.get(tankId);
  if (!t) {
    root.innerHTML = `<section class="band"><div class="wrap"><div class="panel"><h2>Tank not found</h2><p>No tank with id ${esc(tankId)} in this data. <a href="#">Back to search</a></p></div></div></section>`;
    return;
  }
  pushRecent(state, t.id);
  root.innerHTML = `<section class="band"><div class="wrap muted">Loading ${esc(t.name)}…</div></section>`;
  const nation = await ctx.nation(t.nation);
  const record = nation.tanks[String(t.id)];
  const extra = record?.extra ?? null;
  let config = state.get('tankConfig', 'top');

  const draw = () => {
    const fav = state.get('favourites', []).includes(t.id);
    const rec = core.account?.tanks?.[String(t.id)];
    const sections = tankSections(record, config, extra);
    const parents = Object.entries(t.pricesXp ?? {}).map(([id, xp]) => [core.tanks.get(Number(id)), xp]).filter(([p]) => p);
    const children = Object.entries(t.nextTanks ?? {}).map(([id, xp]) => [core.tanks.get(Number(id)), xp]).filter(([c]) => c);
    const price = t.isPremium || t.isGift
      ? (t.priceGold ? `${formatStat(t.priceGold)} gold` : 'Premium, not sold for gold')
      : [parents.length ? `${formatStat(Math.min(...parents.map(([, xp]) => xp)))} XP` : null, t.priceCredit ? `${formatStat(t.priceCredit)} credits` : null].filter(Boolean).join(' · ') || 'Starting tank';

    root.innerHTML = `
      <section class="band plate">
        <div class="wrap plate-grid">
          <div class="plate-id">
            ${tankIcon(core, t, 'ico big')}
            <div>
              <p class="muted plate-kicker">Tier ${roman(t.tier)} · ${esc(CLASS_NAMES[t.type] ?? t.type)} · ${esc(nationName(t.nation))}${t.isPremium ? ' · premium' : ''}</p>
              <h1>${esc(t.name)}</h1>
              <p class="plate-price">${esc(price)}</p>
            </div>
          </div>
          <div class="plate-side">
            ${rec ? `<p class="record"><b>${formatStat(rec.battles)}</b> battles · <b>${formatStat(rec.battles ? rec.wins / rec.battles * 100 : null, 1)}%</b> wins${rec.markOfMastery ? ` · ${esc(MASTERY[rec.markOfMastery] ?? '')}` : ''}</p>` : (core.account ? `<p class="muted">Not played on ${esc(core.account.nickname)}.</p>` : '')}
            <div class="seg" role="group" aria-label="Configuration">
              <button type="button" data-cfg="stock" aria-pressed="${config === 'stock'}">Stock</button>
              <button type="button" data-cfg="top" aria-pressed="${config === 'top'}">Top</button>
            </div>
            <div class="acts">
              <button type="button" data-act="compare" data-id="${t.id}" data-config="${config}">Add to compare</button>
              <button type="button" data-act="enemy" data-id="${t.id}">As enemy</button>
              <button type="button" data-act="mine" data-id="${t.id}">As my tank</button>
              <button type="button" data-fav aria-pressed="${fav}">${fav ? '★ Favourite' : '☆ Favourite'}</button>
              <a class="btn" href="#tree-${esc(t.nation)}">Open in tree</a>
            </div>
          </div>
        </div>
      </section>
      <section class="band"><div class="wrap">
        <p class="muted small">${config === 'top' ? 'Top configuration: best researched modules' : 'Stock configuration: modules the tank comes with'} · ${esc(gunName(record, config))} · source: Wargaming EU API</p>
        <div class="stat-grid">${sections.map(s => `
          <div class="panel"><h2>${s.group}</h2><table><tbody>
            ${s.rows.map(r => `<tr><td>${esc(r.label)}</td><td>${esc(r.value)}</td></tr>`).join('')}
          </tbody></table></div>`).join('')}
        </div>
        ${altGunsTable(record)}
        ${lineHtml(core, parents, children)}
        ${modulesHtml(record)}
      </div></section>`;
  };

  root.addEventListener('click', e => {
    const cfg = e.target.closest('[data-cfg]');
    if (cfg) { config = cfg.dataset.cfg; state.set('tankConfig', config); draw(); }
    if (e.target.closest('[data-fav]')) { const on = toggleFavourite(state, t.id); ctx.toast(on ? 'Added to favourites.' : 'Removed from favourites.'); draw(); }
  });
  bindTankActions(root, ctx);
  draw();
}

function gunName(record, config) {
  return record?.profiles?.[config]?.gun?.name ?? 'gun unknown';
}

function altGunsTable(record) {
  const alts = record?.altGuns ?? [];
  if (!alts.length) return '';
  const row = (name, p) => {
    const a = p?.ammo?.[0];
    return `<tr><td>${esc(name)}</td><td>${roman(p?.gun?.tier)}</td><td>${formatStat(a?.damage?.[1])}</td><td>${formatStat(a?.penetration?.[1])}</td>
      <td>${formatStat(p?.gun?.reload_time, 2, 's')}</td><td>${formatStat(derived.dpm(p ?? {}))}</td><td>${formatStat(p?.gun?.aim_time, 2, 's')}</td><td>${formatStat(p?.gun?.dispersion, 2)}</td></tr>`;
  };
  return `<div class="panel spaced"><h2>Guns on the top turret</h2><div class="scroll"><table>
    <thead><tr><th>Gun</th><th>Tier</th><th>Damage</th><th>Pen</th><th>Reload</th><th>DPM</th><th>Aim</th><th>Dispersion</th></tr></thead>
    <tbody>${row(gunName(record, 'top') + ' (top)', record?.profiles?.top)}${alts.map(g => row(g.name, g.profile)).join('')}</tbody></table></div></div>`;
}

function lineHtml(core, parents, children) {
  if (!parents.length && !children.length) return '';
  const link = ([t, xp]) => `<li><a href="#tank-${t.id}">${roman(t.tier)} ${esc(t.name)}</a> <span class="muted">${formatStat(xp)} XP</span>${core.played.has(t.id) ? ' <span class="played">played</span>' : ''}</li>`;
  return `<div class="panel spaced line"><h2>Research line</h2><div class="line-cols">
    <div><h3>Researched from</h3>${parents.length ? `<ul>${parents.map(link).join('')}</ul>` : '<p class="muted">Starting tank or not in the tree.</p>'}</div>
    <div><h3>Leads to</h3>${children.length ? `<ul>${children.map(link).join('')}</ul>` : '<p class="muted">End of the line.</p>'}</div>
  </div></div>`;
}

function modulesHtml(record) {
  const modules = Object.entries(record?.modulesTree ?? {}).map(([id, m]) => ({ id, ...m }));
  if (!modules.length) return '';
  return `<div class="panel spaced"><h2>Modules</h2><div class="scroll"><table>
    <thead><tr><th>Module</th><th>Tier</th><th>Research XP</th><th>Credits</th></tr></thead><tbody>
    ${MODULE_TYPES.map(([type, label]) => {
      const list = modules.filter(m => m.type === type).sort((a, b) => (a.tier ?? 0) - (b.tier ?? 0));
      return list.length ? `<tr class="subhead"><th colspan="4">${label}</th></tr>` + list.map(m => `<tr><td>${esc(m.name)}${m.isDefault ? ' <span class="muted">stock</span>' : ''}</td><td>${roman(m.tier)}</td><td>${m.isDefault ? '–' : formatStat(m.priceXp)}</td><td>${m.isDefault ? '–' : formatStat(m.priceCredit)}</td></tr>`).join('') : '';
    }).join('')}
    </tbody></table></div></div>`;
}
