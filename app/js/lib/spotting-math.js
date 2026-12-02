// Spotting formulas from iyouxin's Spotting Calculator V5 ("extended" sheet).
// Spot = VR − (Camo/100 × CVSmove + Bush × CVSbush) × Retention × (VR − 50), clamped to 50–445 m.

export const MAX_RANGE = 445;
export const MIN_RANGE = 50;

/** Enemy CVS level: factor on bush camo, and on the tank's own camo while it moves. */
export const CVS = [
  { name: 'No CVS', bush: 1, move: 1 },
  { name: 'CVS 15%', bush: 0.85, move: 0.9 },
  { name: 'CVS 20%', bush: 0.8, move: 0.875 },
];

export const BUSH = [0.8, 0.5, 0.25, 0];
export const BUSH_LABELS = ['80% bush', '50% bush', '25% bush', 'No bush'];
export const FIRE_LABELS = ['Not firing', 'Fired, 15 m behind bush', 'Fired, in bush'];

/**
 * Distance (m) inside which the enemy spots you.
 * @param fire 0 not firing, 1 fired 15 m behind the bush (after-firing camo, full bush),
 *             2 fired inside the bush (bush capped at 50 %, everything × after-firing/camo retention)
 */
export function spot(vr, camo, camoFired, bush, cvs, moving, fire) {
  const moveFactor = moving ? cvs.move : 1;
  let c = camo, b = bush, retention = 1;
  if (fire === 1) c = camoFired;
  if (fire === 2) { b = Math.min(bush, 0.5); retention = camo > 0 ? camoFired / camo : 1; }
  const v = vr - (c / 100 * moveFactor + b * cvs.bush) * retention * (vr - 50);
  return v > MAX_RANGE ? MAX_RANGE : v > MIN_RANGE ? v : MIN_RANGE;
}

/** Shell velocity (m/s) / 6 − 5; null when that's under 51 m (shown as "< 50 m"). */
export function unspottedKillRange(velocity) {
  const k = velocity / 6 - 5;
  return k < 51 ? null : k;
}
