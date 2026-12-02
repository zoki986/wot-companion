// The all-tanks table (pure; no DOM). Stats come from STAT_ROWS so they match the tank page and Compare.
import { STAT_ROWS, statValue } from './stats.js';

export const DEFAULT_COLUMNS = ['hp', 'alpha', 'pen1', 'dpm', 'reload', 'aim', 'dispersion', 'speedFwd', 'pw', 'viewRange'];
export const DEFAULT_LIST = { columns: DEFAULT_COLUMNS, sort: { key: 'tier', dir: 'desc' }, filters: {}, config: 'top' };

const STAT_BY_KEY = new Map(STAT_ROWS.map(r => [r.key, r]));
const IDENTITY_KEYS = ['tier', 'name', 'nation', 'type'];
const isSortKey = k => IDENTITY_KEYS.includes(k) || STAT_BY_KEY.has(k);

/**
 * Saved settings merged over the defaults; anything unknown or malformed falls back.
 * @param allowed { tiers, nations, types, played } what the current data can show; filters outside it are dropped,
 *   so a stale saved filter can't hide every tank behind a control that no longer offers it.
 */
export function readListSettings(saved, allowed = null) {
  const s = saved && typeof saved === 'object' ? saved : {};
  const columns = Array.isArray(s.columns) ? s.columns.filter(k => STAT_BY_KEY.has(k)) : [...DEFAULT_COLUMNS];
  const sort = s.sort && isSortKey(s.sort.key) && (s.sort.dir === 'asc' || s.sort.dir === 'desc')
    ? { key: s.sort.key, dir: s.sort.dir } : { ...DEFAULT_LIST.sort };
  const filters = cleanFilters(s.filters, allowed);
  const config = s.config === 'stock' ? 'stock' : 'top';
  return { columns, sort, filters, config };
}

function cleanFilters(saved, allowed) {
  if (!saved || typeof saved !== 'object' || Array.isArray(saved)) return {};
  const ok = (v, list) => (typeof v === 'string' || typeof v === 'number') && (!list || list.map(String).includes(String(v)));
  const out = {};
  if (ok(saved.tier, allowed?.tiers)) out.tier = saved.tier;
  if (ok(saved.nation, allowed?.nations)) out.nation = saved.nation;
  if (ok(saved.type, allowed?.types)) out.type = saved.type;
  if (saved.premium === 'only' || saved.premium === 'none') out.premium = saved.premium;
  if (saved.playedOnly === true && (allowed ? allowed.played : true)) out.playedOnly = true;
  return out;
}

/** One row per index tank; a tank without a nation record gets null stats. */
export function buildRows(indexTanks, records, config) {
  return indexTanks.map(tank => {
    const rec = records.get(tank.id);
    const values = {};
    for (const row of STAT_ROWS) values[row.key] = rec ? statValue(row, rec.profiles?.[config], rec.extra) : null;
    return { tank, values };
  });
}

/** Direction of the first click on a column: the better values first for stats. */
export function firstDir(key) {
  if (key === 'tier') return 'desc';
  const row = STAT_BY_KEY.get(key);
  return row?.better === 'high' ? 'desc' : 'asc';
}

const valueOf = (r, key) => {
  if (IDENTITY_KEYS.includes(key)) return r.tank[key] ?? null;
  const v = r.values[key];
  return typeof v === 'number' && Number.isFinite(v) ? v : null;
};

/** Sorted copy. Missing values last in both directions; ties by tier (high first), then name. */
export function sortRows(rows, { key, dir }) {
  const sign = dir === 'desc' ? -1 : 1;
  const fallback = (a, b) => (b.tank.tier ?? 0) - (a.tank.tier ?? 0) || String(a.tank.name).localeCompare(String(b.tank.name));
  return [...rows].sort((a, b) => {
    const va = valueOf(a, key), vb = valueOf(b, key);
    if (va === null || vb === null) return va === vb ? fallback(a, b) : va === null ? 1 : -1;
    const c = typeof va === 'string' ? va.localeCompare(vb) : va - vb;
    return c ? sign * c : fallback(a, b);
  });
}
