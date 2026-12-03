// Stat rows shown on the tank page and in compare. Values come from the API's raw (snake_case)
// profile objects; ammo damage/penetration arrays are [min, average, max] → index 1.

import { formatStat } from './text.js';

const num = v => (typeof v === 'number' && Number.isFinite(v) ? v : null);
const at = (obj, ...path) => path.reduce((o, k) => (o == null ? undefined : o[k]), obj);
const avg = (p, shell, key) => num(at(p, 'ammo', shell, key, 1));
const spread = (p, shell, key) => {
  const lo = num(at(p, 'ammo', shell, key, 0)), hi = num(at(p, 'ammo', shell, key, 2));
  return lo === null || hi === null ? null : [lo, hi];
};
const arcs = p => [num(at(p, 'turret', 'traverse_left_arc')), num(at(p, 'turret', 'traverse_right_arc'))];

export const derived = {
  dpm(p) {
    const a = avg(p, 0, 'damage'), r = num(at(p, 'gun', 'fire_rate'));
    return a === null || r === null ? null : a * r;
  },
  powerToWeight(p) {
    const power = num(at(p, 'engine', 'power')), kg = num(at(p, 'weight'));
    return power === null || !kg ? null : power / (kg / 1000);
  },
  potentialDamage(p) {
    const a = avg(p, 0, 'damage'), n = num(at(p, 'max_ammo'));
    return a === null || n === null ? null : a * n;
  },
};

/**
 * key, label, group, unit, digits, better: 'high' | 'low' | 'none',
 * get(profile, extra) → number | null. `extra` is phase-2 game-file data (null for now).
 * Optional: range(profile) → [min, max] | null; text(profile) → display text when a number alone misleads;
 * turretArmor: true marks rows that mean nothing on a turretless tank.
 */
export const STAT_ROWS = [
  { key: 'alpha', label: 'Damage', group: 'Firepower', unit: 'HP', digits: 0, better: 'high', get: p => avg(p, 0, 'damage'), range: p => spread(p, 0, 'damage') },
  { key: 'alphaPrem', label: 'Damage, premium', group: 'Firepower', unit: 'HP', digits: 0, better: 'high', get: p => avg(p, 1, 'damage'), range: p => spread(p, 1, 'damage') },
  { key: 'alphaHe', label: 'Damage, HE', group: 'Firepower', unit: 'HP', digits: 0, better: 'high', get: p => avg(p, 2, 'damage'), range: p => spread(p, 2, 'damage') },
  { key: 'pen1', label: 'Penetration, standard', group: 'Firepower', unit: 'mm', digits: 0, better: 'high', get: p => avg(p, 0, 'penetration'), range: p => spread(p, 0, 'penetration') },
  { key: 'pen2', label: 'Penetration, premium', group: 'Firepower', unit: 'mm', digits: 0, better: 'high', get: p => avg(p, 1, 'penetration'), range: p => spread(p, 1, 'penetration') },
  { key: 'pen3', label: 'Penetration, HE', group: 'Firepower', unit: 'mm', digits: 0, better: 'high', get: p => avg(p, 2, 'penetration'), range: p => spread(p, 2, 'penetration') },
  { key: 'dpm', label: 'Damage per minute', group: 'Firepower', unit: 'HP', digits: 0, better: 'high', get: p => derived.dpm(p) },
  { key: 'reload', label: 'Reload', group: 'Firepower', unit: 's', digits: 2, better: 'low', get: p => num(at(p, 'gun', 'reload_time')) },
  { key: 'fireRate', label: 'Rate of fire', group: 'Firepower', unit: '/min', digits: 2, better: 'high', get: p => num(at(p, 'gun', 'fire_rate')) },
  { key: 'aim', label: 'Aiming time', group: 'Firepower', unit: 's', digits: 2, better: 'low', get: p => num(at(p, 'gun', 'aim_time')) },
  { key: 'dispersion', label: 'Dispersion at 100 m', group: 'Firepower', unit: 'm', digits: 2, better: 'low', get: p => num(at(p, 'gun', 'dispersion')) },
  { key: 'caliber', label: 'Caliber', group: 'Firepower', unit: 'mm', digits: 0, better: 'none', get: p => num(at(p, 'gun', 'caliber')) },
  { key: 'depression', label: 'Gun depression', group: 'Firepower', unit: '°', digits: 0, better: 'high', get: p => num(at(p, 'gun', 'move_down_arc')) },
  { key: 'elevation', label: 'Gun elevation', group: 'Firepower', unit: '°', digits: 0, better: 'high', get: p => num(at(p, 'gun', 'move_up_arc')) },
  { key: 'ammo', label: 'Ammo capacity', group: 'Firepower', unit: 'shells', digits: 0, better: 'high', get: p => num(at(p, 'max_ammo')) },
  { key: 'potential', label: 'Potential damage', group: 'Firepower', unit: 'HP', digits: 0, better: 'high', get: p => derived.potentialDamage(p) },
  { key: 'hp', label: 'Hit points', group: 'Survivability', unit: 'HP', digits: 0, better: 'high', get: p => num(at(p, 'hp')) },
  { key: 'hullFront', label: 'Hull armor, front', group: 'Survivability', unit: 'mm', digits: 0, better: 'high', get: p => num(at(p, 'armor', 'hull', 'front')) },
  { key: 'hullSides', label: 'Hull armor, sides', group: 'Survivability', unit: 'mm', digits: 0, better: 'high', get: p => num(at(p, 'armor', 'hull', 'sides')) },
  { key: 'hullRear', label: 'Hull armor, rear', group: 'Survivability', unit: 'mm', digits: 0, better: 'high', get: p => num(at(p, 'armor', 'hull', 'rear')) },
  { key: 'turretFront', label: 'Turret armor, front', group: 'Survivability', unit: 'mm', digits: 0, better: 'high', turretArmor: true, get: p => num(at(p, 'armor', 'turret', 'front')) },
  { key: 'turretSides', label: 'Turret armor, sides', group: 'Survivability', unit: 'mm', digits: 0, better: 'high', turretArmor: true, get: p => num(at(p, 'armor', 'turret', 'sides')) },
  { key: 'turretRear', label: 'Turret armor, rear', group: 'Survivability', unit: 'mm', digits: 0, better: 'high', turretArmor: true, get: p => num(at(p, 'armor', 'turret', 'rear')) },
  { key: 'fireChance', label: 'Engine fire chance', group: 'Survivability', unit: '%', digits: 0, better: 'low', get: p => { const f = num(at(p, 'engine', 'fire_chance')); return f === null ? null : Math.round(f * 1000) / 10; } },
  { key: 'speedFwd', label: 'Top speed', group: 'Mobility', unit: 'km/h', digits: 0, better: 'high', get: p => num(at(p, 'speed_forward')) },
  { key: 'speedBack', label: 'Reverse speed', group: 'Mobility', unit: 'km/h', digits: 0, better: 'high', get: p => num(at(p, 'speed_backward')) },
  { key: 'weight', label: 'Weight', group: 'Mobility', unit: 't', digits: 1, better: 'none', get: p => { const kg = num(at(p, 'weight')); return kg ? kg / 1000 : null; } },
  { key: 'power', label: 'Engine power', group: 'Mobility', unit: 'hp', digits: 0, better: 'high', get: p => num(at(p, 'engine', 'power')) },
  { key: 'pw', label: 'Power-to-weight', group: 'Mobility', unit: 'hp/t', digits: 1, better: 'high', get: p => derived.powerToWeight(p) },
  { key: 'hullTraverse', label: 'Hull traverse', group: 'Mobility', unit: '°/s', digits: 0, better: 'high', get: p => num(at(p, 'suspension', 'traverse_speed')) },
  // Turret speed on turreted tanks; a turretless tank's gun turns on its own mount.
  { key: 'turretTraverse', label: 'Gun traverse', group: 'Mobility', unit: '°/s', digits: 0, better: 'high', get: p => num(at(p, 'turret', 'traverse_speed')) ?? num(at(p, 'gun', 'traverse_speed')) },
  { key: 'gunArc', label: 'Gun traverse arc', group: 'Mobility', unit: '°', digits: 0, better: 'high',
    get: p => { const [l, r] = arcs(p); return l === null || r === null ? null : Math.min(l + r, 360); },
    text: p => { const [l, r] = arcs(p); return l + r >= 360 ? 'full turn' : `−${l}° / +${r}°`; } },
  { key: 'viewRange', label: 'View range', group: 'Spotting', unit: 'm', digits: 0, better: 'high', get: p => num(at(p, 'turret', 'view_range')) },
  { key: 'signal', label: 'Signal range', group: 'Spotting', unit: 'm', digits: 0, better: 'high', get: p => num(at(p, 'signal_range')) ?? num(at(p, 'radio', 'signal_range')) },
  { key: 'camoStill', label: 'Camo, stationary', group: 'Spotting', unit: '%', digits: 2, better: 'high', get: (p, x) => num(at(x, 'camo', 'stationary')) },
  { key: 'camoMoving', label: 'Camo, moving', group: 'Spotting', unit: '%', digits: 2, better: 'high', get: (p, x) => num(at(x, 'camo', 'moving')) },
];

export const STAT_GROUPS = ['Firepower', 'Survivability', 'Mobility', 'Spotting'];

/** A row's value for a profile; null for anything missing, never throws. */
export function statValue(row, profile, extra) {
  try {
    return row.get(profile ?? {}, extra ?? null) ?? null;
  } catch {
    return null;
  }
}

/** A row's display text: its own text() when it has one, else the formatted number; '–' when missing. */
export function statText(row, profile, extra) {
  const v = statValue(row, profile, extra);
  if (v === null) return '–';
  if (row.text) {
    try { return row.text(profile ?? {}, extra ?? null); } catch { /* fall through */ }
  }
  return formatStat(v, row.digits, row.unit);
}

/** [min, max] for rows that have a spread (damage, penetration); null otherwise. */
export function statRange(row, profile) {
  if (!row.range) return null;
  try {
    return row.range(profile ?? {}) ?? null;
  } catch {
    return null;
  }
}

/** Indices of the best non-null values; empty when fewer than two values, all values tie, or no direction. */
export function bestIndex(values, better) {
  const present = values.map((v, i) => [v, i]).filter(([v]) => typeof v === 'number' && !Number.isNaN(v));
  if (present.length < 2 || better === 'none') return [];
  if (present.every(([v]) => v === present[0][0])) return [];
  const target = better === 'low' ? Math.min(...present.map(([v]) => v)) : Math.max(...present.map(([v]) => v));
  return present.filter(([v]) => v === target).map(([, i]) => i);
}
