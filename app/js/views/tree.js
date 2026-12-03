import { layoutNation } from '../lib/tree-layout.js';
import { xpToTarget } from '../lib/xp-path.js';
import { escapeHtml as esc, formatStat } from '../lib/text.js';
import { tankIcon, roman, nationName, CLASSES } from '../ui.js';
import { playerWords } from '../player.js';

const COL_W = 200, ROW_H = 74, NODE_W = 150, NODE_H = 58, HEAD_H = 34, PAD = 12;

export async function renderTree(root, ctx, nationArg) {
  const { core, state } = ctx;
  const nations = core.manifest.nations;
  const nation = nations.includes(nationArg) ? nationArg : (nations.includes(state.get('treeNation')) ? state.get('treeNation') : nations[0]);
  if (!nation) { root.innerHTML = '<section class="band"><div class="wrap empty">No nations in the data.</div></section>'; return; }
  if (nationArg !== nation) history.replaceState(null, '', `#tree-${nation}`);
  state.set('treeNation', nation);

  root.innerHTML = `<section class="band"><div class="wrap muted">Loading ${esc(nationName(nation))}…</div></section>`;
  const nationDoc = await ctx.nation(nation);
  const tanks = core.index.tanks.filter(t => t.nation === nation);
  const layout = layoutNation(tanks);
  const tiers = [...new Set(layout.nodes.map(n => n.tier))].sort((a, b) => a - b);
  const col = new Map(tiers.map((t, i) => [t, i]));
  const rows = layout.nodes.reduce((m, n) => Math.max(m, n.row), -1) + 1;
  const pos = new Map(layout.nodes.map(n => [n.id, { x: PAD + col.get(n.tier) * COL_W, y: HEAD_H + PAD + n.row * ROW_H }]));
  const width = PAD * 2 + Math.max(tiers.length, 1) * COL_W - (COL_W - NODE_W);
  const height = HEAD_H + PAD * 2 + Math.max(rows, 1) * ROW_H - (ROW_H - NODE_H);
  const targetKey = `treeTarget:${nation}`;
  let target = state.get(targetKey, null);

  const draw = () => {
    const result = target ? xpToTarget(target, core.tanks, nationDoc, core.played) : null;
    const onPath = new Set(result?.path ?? []);
    const pathEdges = new Set((result?.path ?? []).slice(1).map((id, i) => `${result.path[i]}>${id}`));
    const treeTanks = layout.nodes.map(n => core.tanks.get(n.id)).sort((a, b) => a.tier - b.tier || a.name.localeCompare(b.name));

    const edgeSvg = layout.edges.map(e => {
      const a = pos.get(e.from), b = pos.get(e.to);
      if (!a || !b) return '';
      const x1 = a.x + NODE_W, y1 = a.y + NODE_H / 2, x2 = b.x, y2 = b.y + NODE_H / 2, mx = (x1 + x2) / 2;
      const hot = pathEdges.has(`${e.from}>${e.to}`);
      const label = `${Math.round(e.xp / 1000)}k`;
      return `<path d="M${x1},${y1} C${mx},${y1} ${mx},${y2} ${x2},${y2}" class="edge${hot ? ' hot' : ''}"/>
        <text x="${mx}" y="${y2 - 6}" text-anchor="middle" class="xp${hot ? ' hot' : ''}">${label}</text>`;
    }).join('');

    const nodesHtml = layout.nodes.map(n => {
      const t = core.tanks.get(n.id);
      const p = pos.get(n.id);
      const rec = core.account?.tanks?.[String(n.id)];
      const cls = ['node', rec ? 'is-played' : '', onPath.has(n.id) ? 'onpath' : '', n.id === target ? 'target' : ''].filter(Boolean).join(' ');
      return `<a class="${cls}" href="#tank-${n.id}" data-id="${n.id}" style="left:${p.x}px;top:${p.y}px;width:${NODE_W}px;height:${NODE_H}px"
          title="${esc(t.name)}${rec ? ` · ${rec.battles} battles` : ''}">
        ${tankIcon(core, t, 'nico')}<span class="nname">${esc(t.shortName || t.name)}</span>
        <span class="ncls">${esc(CLASSES[t.type] ?? '')}${rec ? ` · <b>${formatStat(rec.battles)}</b>` : ''}</span>
      </a>`;
    }).join('');

    const others = layout.others.map(id => core.tanks.get(id)).filter(Boolean);
    const othersByTier = [...new Set(others.map(t => t.tier))].sort((a, b) => a - b);

    root.innerHTML = `
      <section class="band tree-head"><div class="wrap">
        <div class="tree-title">
          <h1>${esc(nationName(nation))} tech tree</h1>
          <label class="sr" for="nationSel">Nation</label>
          <select id="nationSel">${nations.map(n => `<option value="${esc(n)}"${n === nation ? ' selected' : ''}>${esc(nationName(n))}</option>`).join('')}</select>
        </div>
        <div class="target-bar">
          <label for="targetSel"><b>XP to a target tank</b></label>
          <select id="targetSel"><option value="">Pick a target…</option>${treeTanks.map(t => `<option value="${t.id}"${t.id === target ? ' selected' : ''}>${roman(t.tier)} ${esc(t.name)}</option>`).join('')}</select>
          ${target ? '<button type="button" class="mini" id="clearTarget">Clear</button>' : ''}
        </div>
        ${targetPanel(core, result, target)}
        ${core.account ? `<p class="muted small legend"><span class="key"></span> played on ${esc(core.account.nickname)} (battles shown) · numbers on lines are research XP in thousands</p>` : '<p class="muted small">Numbers on lines are research XP in thousands.</p>'}
      </div></section>
      <section class="treebox" aria-label="${esc(nationName(nation))} research tree">
        <div class="treecanvas" style="width:${width}px;height:${height}px">
          ${tiers.map(t => `<div class="tierhead" style="left:${PAD + col.get(t) * COL_W}px;width:${NODE_W}px">Tier ${roman(t)}</div>`).join('')}
          <svg width="${width}" height="${height}" aria-hidden="true">${edgeSvg}</svg>
          ${nodesHtml}
        </div>
      </section>
      ${others.length ? `<section class="band"><div class="wrap"><h2>Premium and other tanks</h2>
        <div class="others">${othersByTier.map(tier => `<div class="otier"><h3>Tier ${roman(tier)}</h3>
          ${others.filter(t => t.tier === tier).map(t => `<a class="chip${core.played.has(t.id) ? ' is-played' : ''}" href="#tank-${t.id}">${tankIcon(core, t, 'nico')}<span>${esc(t.name)}</span></a>`).join('')}
        </div>`).join('')}</div></div></section>` : ''}`;
  };

  root.addEventListener('change', e => {
    if (e.target.id === 'nationSel') ctx.go(`#tree-${e.target.value}`);
    if (e.target.id === 'targetSel') { target = Number(e.target.value) || null; state.set(targetKey, target); draw(); }
  });
  root.addEventListener('click', e => {
    if (e.target.id === 'clearTarget') { target = null; state.set(targetKey, null); draw(); }
  });
  draw();
  if (target && pos.has(target)) root.querySelector('.treebox')?.scrollTo({ left: Math.max(0, pos.get(target).x - 200) });
}

export function targetPanel(core, result, target) {
  if (!target) return '';
  const t = core.tanks.get(target);
  if (!result) return `<p class="target-result">${esc(t?.name ?? 'This tank')} can't be reached by research in this tree.</p>`;
  if (result.path.length === 1) return `<p class="target-result">${esc(result.start === target && core.account
    ? playerWords(core.account.nickname).alreadyPlayed(t.name)
    : `${t.name} starts its line: there is nothing to research.`)}</p>`;
  const from = result.start ? core.tanks.get(result.start) : core.tanks.get(result.path[0]);
  const words = playerWords(core.account?.nickname);
  const startText = esc(result.start ? words.fromNearest(from.name) : words.notPlayedLine(roman(from.tier), from.name));
  return `<div class="target-result">
    <p><b>${formatStat(result.tankXp + result.moduleXp)} XP</b> at most to reach ${esc(t.name)}, ${startText}.</p>
    <p class="muted small">${formatStat(result.tankXp)} XP for ${result.path.length - 1} tank${result.path.length > 2 ? 's' : ''} + ${formatStat(result.moduleXp)} XP for the modules that unlock them.
    Upper bound: modules already researched and free XP aren't known.</p>
  </div>`;
}
