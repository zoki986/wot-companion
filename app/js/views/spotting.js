import { spot, unspottedKillRange, CVS, BUSH, BUSH_LABELS, FIRE_LABELS, MAX_RANGE } from '../lib/spotting-math.js';
import { escapeHtml as esc, formatStat } from '../lib/text.js';
import { searchTanks } from './search.js';
import { roman } from '../ui.js';

const CAMO_FIELDS = [['cs', 'stationary', 'Stationary'], ['csf', 'stationaryFired', 'after firing'], ['cm', 'moving', 'Moving'], ['cmf', 'movingFired', 'after firing']];

export async function renderSpotting(root, ctx) {
  const { core, state } = ctx;
  const s = { enemyConfig: 'top', mode: 'stat', cvs: 0, fire: 0, bush: 1, vr: 400, vel: 800, cs: '', csf: '', cm: '', cmf: '', ...state.get('spotting', {}) };
  const save = () => state.set('spotting', s);

  const profileOf = async (id, config) => {
    const t = core.tanks.get(id);
    if (!t) return { rec: null, profile: null };
    const rec = (await ctx.nation(t.nation)).tanks[String(id)];
    return { rec, profile: rec?.profiles?.[config] ?? null };
  };

  // Fill view range from the enemy tank, camo from game data or the saved values for my tank.
  const applyEnemy = async () => {
    if (!s.enemyId) return;
    const { profile } = await profileOf(s.enemyId, s.enemyConfig);
    const vr = profile?.turret?.view_range;
    if (typeof vr === 'number') s.vr = vr;
  };
  const camoSource = { kind: 'manual' };
  const applyMine = async () => {
    camoSource.kind = 'manual';
    if (!s.mineId) return;
    const { rec } = await profileOf(s.mineId, 'top');
    const fromGame = rec?.extra?.camo;
    const saved = state.get(`camo:${s.mineId}`);
    const src = fromGame ?? saved;
    camoSource.kind = fromGame ? 'game' : saved ? 'saved' : 'empty';
    for (const [k, field] of CAMO_FIELDS) s[k] = src?.[field] ?? '';
  };
  await applyEnemy();
  await applyMine();

  const num = v => { const n = parseFloat(v); return Number.isFinite(n) ? n : null; };

  const picker = (role, label) => {
    const id = role === 'enemy' ? s.enemyId : s.mineId;
    const t = core.tanks.get(id);
    return `<div class="picker" data-role="${role}">
      <label for="pick-${role}">${label}</label>
      ${t ? `<div class="picked"><a href="#tank-${t.id}"><b>${roman(t.tier)} ${esc(t.name)}</b></a>
              <button type="button" class="mini" data-clear="${role}">Change</button></div>`
          : `<input id="pick-${role}" type="search" placeholder="Search a tank" autocomplete="off" data-pick="${role}"><ul class="cmp-hits" data-hits="${role}"></ul>`}
    </div>`;
  };

  const shell = () => {
    root.innerHTML = `
      <section class="band"><div class="wrap">
        <h1>Spotting calculator</h1>
        <p class="muted">When the enemy lights you up, by bush cover, CVS and firing. Formulas from iyouxin's Spotting Calculator V5.</p>
      </div></section>
      <section class="band" style="padding-top:0"><div class="wrap spot-grid">
        <form class="panel" id="spotForm" autocomplete="off">
          <h3>Enemy spotter</h3>
          ${picker('enemy', 'Enemy tank')}
          ${s.enemyId ? `<div class="seg" role="group" aria-label="Enemy configuration">
            <button type="button" data-ecfg="stock" aria-pressed="${s.enemyConfig === 'stock'}">Stock</button>
            <button type="button" data-ecfg="top" aria-pressed="${s.enemyConfig === 'top'}">Top</button></div>` : ''}
          <label for="vr">View range (m)</label>
          <input id="vr" name="vr" type="number" min="50" max="1000" step="1" value="${esc(s.vr)}" inputmode="numeric">
          <p class="note">Base value from the data. Add the enemy's equipment and skills by hand.</p>

          <h3 class="gap">Your tank's camo (%)</h3>
          ${picker('mine', 'My tank')}
          <div class="pair">${CAMO_FIELDS.map(([k, , l]) => `<div><label for="${k}">${l}</label><input id="${k}" name="${k}" type="number" step="0.01" min="0" max="100" value="${esc(s[k])}"></div>`).join('')}</div>
          <p class="note">${camoNote(camoSource.kind, s.mineId)}</p>
        </form>
        <div class="panel card" aria-live="polite" id="card"></div>
      </div></section>
      <section class="band" style="padding-top:0"><div class="wrap"><h2>Full tables</h2>
        <p class="muted">Every combination for these inputs. The cell on the range card is highlighted.</p><div id="tables"></div>
        <details class="formula"><summary>Formulas</summary>
          <p><code>Spot = VR − (Camo/100 × CVSmove + Bush × CVSbush) × Retention × (VR − 50)</code>, limited to 50–445 m.</p>
          <p class="muted small">CVSbush = 1 / 0.85 / 0.8 and CVSmove = 1 / 0.9 / 0.875 for no CVS / CVS 15% / CVS 20%; CVSmove only while moving.
          "Fired, 15 m behind bush": after-firing camo with full bush cover. "Fired, in bush": at most one bush (50%) and everything × Retention = after-firing camo ÷ camo.
          Unspotted kill range = shell velocity ÷ 6 − 5. The workbook's cell H18 mixes CVS factors; this uses 0.875 throughout.</p>
        </details>
      </div></section>`;
    drawResults();
  };

  const calc = (mode, cvs, fire, bush) => {
    const vr = num(s.vr) ?? 0;
    const moving = mode === 'move';
    const camo = num(moving ? s.cm : s.cs) ?? 0, fired = num(moving ? s.cmf : s.csf) ?? 0;
    return spot(vr, camo, fired, bush, CVS[cvs], moving, fire);
  };

  const drawResults = () => {
    const vr = num(s.vr) ?? 0;
    const scale = Math.max(MAX_RANGE, vr);
    const seg = (k, v, label) => `<button type="button" data-k="${k}" data-v="${v}" aria-pressed="${String(s[k]) === String(v)}">${label}</button>`;
    const big = calc(s.mode, s.cvs, s.fire, BUSH[s.bush]);
    const kill = unspottedKillRange(num(s.vel) ?? 0);
    const missingCamo = num(s.mode === 'move' ? s.cm : s.cs) === null;
    root.querySelector('#card').innerHTML = `
      <div class="seg">${seg('mode', 'stat', 'Stationary')}${seg('mode', 'move', 'Moving')}</div>
      <div class="seg">${CVS.map((c, i) => seg('cvs', i, c.name)).join('')}</div>
      <div class="seg">${FIRE_LABELS.map((l, i) => seg('fire', i, l)).join('')}</div>
      <div class="hero"><div class="big">${formatStat(big, 1)}<small>m</small></div>
        <p>${s.mode === 'move' ? 'Moving' : 'Stationary'}, ${BUSH_LABELS[s.bush].toLowerCase()}, ${FIRE_LABELS[s.fire].toLowerCase()}: the enemy (${CVS[s.cvs].name}) spots you inside this distance.
        ${missingCamo ? '<br><b>Enter your camo values to get a real number.</b>' : ''}</p></div>
      <div class="rows">${BUSH.map((b, k) => {
        const v = calc(s.mode, s.cvs, s.fire, b);
        return `<button type="button" class="row" data-bush="${k}" aria-pressed="${k === s.bush}">
          <span class="lab">${BUSH_LABELS[k]}</span>
          <span class="trk"><span class="fill" style="width:${(v / scale * 100).toFixed(2)}%"></span><span class="vrm" style="left:${(Math.min(vr, scale) / scale * 100).toFixed(2)}%"></span></span>
          <span class="val">${formatStat(v, 1)} m</span></button>`;
      }).join('')}</div>
      <div class="axis" aria-hidden="true"><i></i><div class="ticks">${[0, 100, 200, 300, 400].filter(t => t <= scale).map(t => `<span style="left:${t / scale * 100}%">${t}</span>`).join('')}</div><i></i></div>
      <p class="legend small"><span><i class="lg"></i>You're spotted inside this distance</span><span><i class="lg l"></i>Enemy view range</span><span>Limited to 50–445 m</span></p>
      <div class="kill"><div><label for="vel">Your shell velocity (m/s)</label><input id="vel" name="vel" form="spotForm" type="number" min="100" max="2500" value="${esc(s.vel)}"></div>
        <div><span class="muted small">Unspotted kill range</span><output>${kill === null ? '< 50 m' : `${formatStat(kill, 1)} m`}</output></div></div>`;

    root.querySelector('#tables').innerHTML = ['stat', 'move'].map(mode => `
      <h3 class="gap">${mode === 'stat' ? 'Stationary' : 'Moving'}</h3><div class="scroll"><table class="spot-table">
      <thead><tr><th></th>${CVS.map(c => `<th colspan="3" class="c">${c.name}</th>`).join('')}</tr>
      <tr><th>Cover</th>${CVS.map(() => FIRE_LABELS.map(f => `<th>${f.replace('Fired, ', 'Fired: ')}</th>`).join('')).join('')}</tr></thead>
      <tbody>${BUSH.map((b, bk) => `<tr><td>${BUSH_LABELS[bk]}</td>${CVS.map((_, c) => FIRE_LABELS.map((__, f) => {
        const hot = mode === s.mode && c === s.cvs && f === s.fire && bk === s.bush;
        return `<td${hot ? ' class="best"' : ''}>${formatStat(calc(mode, c, f, b), 1)}</td>`;
      }).join('')).join('')}</tr>`).join('')}</tbody></table></div>`).join('');
  };

  let camoTimer;
  root.addEventListener('input', e => {
    const t = e.target;
    if (t.dataset.pick) {
      const hits = searchTanks(t.value, {}, core.index.tanks, core.played).slice(0, 8);
      root.querySelector(`[data-hits="${t.dataset.pick}"]`).innerHTML = hits.map(h => `<li><button type="button" class="hit" data-choose="${t.dataset.pick}" data-id="${h.id}">${roman(h.tier)} ${esc(h.name)}</button></li>`).join('');
      return;
    }
    if (!t.name) return;
    s[t.name] = t.value;
    save();
    if (s.mineId && CAMO_FIELDS.some(([k]) => k === t.name)) {
      clearTimeout(camoTimer);   // one write per pause
      camoTimer = setTimeout(() => {
        state.set(`camo:${s.mineId}`, Object.fromEntries(CAMO_FIELDS.map(([k, field]) => [field, num(s[k])])));
      }, 600);
    }
    drawResults();
  });
  root.addEventListener('click', async e => {
    const b = e.target.closest('button');
    if (!b) return;
    if (b.dataset.k) { s[b.dataset.k] = b.dataset.k === 'mode' ? b.dataset.v : Number(b.dataset.v); save(); drawResults(); }
    else if (b.dataset.bush) { s.bush = Number(b.dataset.bush); save(); drawResults(); }
    else if (b.dataset.choose) {
      const id = Number(b.dataset.id);
      if (b.dataset.choose === 'enemy') { s.enemyId = id; await applyEnemy(); } else { s.mineId = id; await applyMine(); }
      save(); shell();
    } else if (b.dataset.clear) {
      if (b.dataset.clear === 'enemy') s.enemyId = null; else { s.mineId = null; camoSource.kind = 'manual'; }
      save(); shell(); root.querySelector(`#pick-${b.dataset.clear}`)?.focus();
    } else if (b.dataset.ecfg) { s.enemyConfig = b.dataset.ecfg; await applyEnemy(); save(); shell(); }
  });
  root.addEventListener('submit', e => e.preventDefault());
  shell();
}

function camoNote(kind, mineId) {
  if (kind === 'game') return 'Camo values from the game files.';
  if (kind === 'saved') return 'Your saved values for this tank, on every device.';
  if (mineId) return 'No camo data for this tank yet. Enter it from <a href="https://tanks.gg" target="_blank" rel="noopener">tanks.gg</a>; it\'s saved for this tank.';
  return 'The Wargaming API has no camo values. Pick your tank and enter them once from <a href="https://tanks.gg" target="_blank" rel="noopener">tanks.gg</a>; they\'re saved per tank.';
}
