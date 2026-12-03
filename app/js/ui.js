// Shared HTML pieces. Every value from data goes through esc().
import { escapeHtml, formatStat } from './lib/text.js';
import { addToCompare, setSpottingTank } from './actions.js';
import { playerWords } from './player.js';

export const el = { text: escapeHtml };
const esc = escapeHtml;

export const NATIONS = {
  ussr: 'USSR', germany: 'Germany', usa: 'USA', france: 'France', uk: 'UK', china: 'China', japan: 'Japan',
  czech: 'Czechoslovakia', sweden: 'Sweden', poland: 'Poland', italy: 'Italy', intunion: 'International',
};
export const nationName = n => NATIONS[n] ?? (n ? n[0].toUpperCase() + n.slice(1) : '');

export const CLASSES = { lightTank: 'LT', mediumTank: 'MT', heavyTank: 'HT', 'AT-SPG': 'TD', SPG: 'SPG' };
export const CLASS_NAMES = { lightTank: 'Light tank', mediumTank: 'Medium tank', heavyTank: 'Heavy tank', 'AT-SPG': 'Tank destroyer', SPG: 'SPG' };

const ROMAN = ['', 'I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII', 'IX', 'X', 'XI', 'XII'];
export const roman = n => (n == null ? '–' : ROMAN[n] ?? String(n));

export const MASTERY = ['', 'Class III', 'Class II', 'Class I', 'Ace Tanker'];

/** Icon image or a class badge when the bundle has no icon. */
export function tankIcon(core, t, cls = 'ico') {
  const src = core.icons[String(t.id)];
  return src && src.startsWith('data:image/')
    ? `<img class="${cls}" src="${esc(src)}" alt="" width="60" height="30" loading="lazy">`
    : `<span class="${cls} ico-none" data-icon-for="${t.id}" aria-hidden="true">${esc(CLASSES[t.type] ?? '')}</span>`;
}

/** Swaps class-badge placeholders for icons that arrived after the view rendered. */
export function fillIcons(root, core) {
  for (const ph of root.querySelectorAll('[data-icon-for]')) {
    const src = core.icons[ph.dataset.iconFor];
    if (!src || !src.startsWith('data:image/')) continue;
    const img = document.createElement('img');
    img.className = ph.className.replace('ico-none', '').trim();
    img.src = src; img.alt = ''; img.width = 60; img.height = 30;
    ph.replaceWith(img);
  }
}

export function playedBadge(core, id) {
  const rec = core.account?.tanks?.[String(id)];
  if (!rec) return '';
  const wr = rec.battles > 0 ? ` · ${formatStat(rec.wins / rec.battles * 100, 1)}%` : '';
  return `<span class="played" title="${escapeHtml(playerWords(core.account.nickname).badgeTitle)}">${formatStat(rec.battles)} battles${wr}</span>`;
}

/** One search/list row with actions. */
export function tankRow(ctx, t) {
  const h = t.head ?? {};
  return `<li class="tankrow" role="option" data-id="${t.id}">
    <a class="tanklink" href="#tank-${t.id}">
      ${tankIcon(ctx.core, t)}
      <span class="tier">${roman(t.tier)}</span>
      <span class="tname">${esc(t.name)}${t.isPremium ? ' <span class="prem">premium</span>' : ''}</span>
      <span class="tmeta">${esc(CLASSES[t.type] ?? t.type)} · ${esc(nationName(t.nation))}</span>
      <span class="thead">${formatStat(h.alpha)} dmg · ${formatStat(h.pen)} pen · ${formatStat(h.viewRange)} m</span>
      ${playedBadge(ctx.core, t.id)}
    </a>
    <span class="rowacts">
      <button type="button" class="mini" data-act="compare" data-id="${t.id}">Compare</button>
      <button type="button" class="mini" data-act="enemy" data-id="${t.id}">As enemy</button>
    </span>
  </li>`;
}

/** Delegated handlers for data-act buttons inside root. */
export function bindTankActions(root, ctx) {
  root.addEventListener('click', e => {
    const b = e.target.closest('button[data-act]');
    if (!b) return;
    const id = Number(b.dataset.id);
    if (b.dataset.act === 'compare') ctx.toast(addToCompare(ctx.state, id, b.dataset.config ?? 'top').message);
    if (b.dataset.act === 'enemy') { setSpottingTank(ctx.state, 'enemy', id); ctx.go('#spotting'); }
    if (b.dataset.act === 'mine') { setSpottingTank(ctx.state, 'mine', id); ctx.go('#spotting'); }
  });
}
