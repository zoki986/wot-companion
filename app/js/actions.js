// Actions on personal state shared by several views.

export const MAX_COMPARE = 4;
const MAX_RECENT = 20;

/** Adds a tank to the compare list. Returns { ok, message }. */
export function addToCompare(state, tankId, config = 'top') {
  const list = state.get('compare', []);
  if (list.some(e => e.tankId === tankId)) return { ok: false, message: 'Already in compare.' };
  if (list.length >= MAX_COMPARE) return { ok: false, message: `Compare holds ${MAX_COMPARE} tanks. Remove one first.` };
  state.set('compare', [...list, { tankId, config }]);
  return { ok: true, message: `Added to compare (${list.length + 1}/${MAX_COMPARE}).` };
}

export function removeFromCompare(state, tankId) {
  state.set('compare', state.get('compare', []).filter(e => e.tankId !== tankId));
}

export function toggleFavourite(state, tankId) {
  const fav = state.get('favourites', []);
  const on = !fav.includes(tankId);
  state.set('favourites', on ? [tankId, ...fav] : fav.filter(id => id !== tankId));
  return on;
}

export function pushRecent(state, tankId) {
  const recent = state.get('recent', []).filter(id => id !== tankId);
  state.set('recent', [tankId, ...recent].slice(0, MAX_RECENT));
}

/** Sets the enemy or own tank in the spotting calculator. */
export function setSpottingTank(state, role, tankId) {
  const s = state.get('spotting', {});
  state.set('spotting', { ...s, [role === 'mine' ? 'mineId' : 'enemyId']: tankId });
}
