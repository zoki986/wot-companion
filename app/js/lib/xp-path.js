// Cheapest research path to a target tank, with the module XP needed along the way.
// An upper bound: free XP and modules already researched are not known.

/**
 * @param targetId   tank to reach
 * @param tanksById  Map id → index record (nextTanks: {id: xp})
 * @param nationDoc  nation file ({tanks: {id: {modulesTree}}}) for module XP
 * @param playedIds  Set of tank ids played on the account
 * @returns {{path: number[], tankXp: number, moduleXp: number, start: number|null} | null}
 */
export function xpToTarget(targetId, tanksById, nationDoc, playedIds) {
  const target = tanksById.get(targetId);
  if (!target) return null;
  if (playedIds.has(targetId)) return { path: [targetId], tankXp: 0, moduleXp: 0, start: targetId };

  const nation = [...tanksById.values()].filter(t => t.nation === target.nation);
  const played = nation.filter(t => playedIds.has(t.id)).map(t => t.id);
  const inNation = new Set(nation.map(t => t.id));
  const starts = played.length > 0
    ? played
    : nation.filter(t => !t.isPremium && Object.keys(t.pricesXp ?? {}).every(p => !inNation.has(Number(p))) && Object.keys(t.nextTanks ?? {}).length > 0).map(t => t.id);

  // Dijkstra from all starts (graphs are small: a few dozen tanks per nation).
  const dist = new Map(starts.map(s => [s, 0]));
  const prev = new Map();
  const open = new Set(starts);
  while (open.size > 0) {
    let u = null;
    for (const id of open) if (u === null || dist.get(id) < dist.get(u)) u = id;
    open.delete(u);
    if (u === targetId) break;
    for (const [to, xp] of Object.entries(tanksById.get(u)?.nextTanks ?? {})) {
      const v = Number(to), d = dist.get(u) + xp;
      if (inNation.has(v) && (!dist.has(v) || d < dist.get(v))) {
        dist.set(v, d); prev.set(v, u); open.add(v);
      }
    }
  }
  if (!dist.has(targetId)) return null;

  const path = [targetId];
  while (prev.has(path[0])) path.unshift(prev.get(path[0]));

  let moduleXp = 0;
  for (let i = 0; i < path.length - 1; i++) moduleXp += unlockModuleXp(nationDoc?.tanks?.[path[i]]?.modulesTree ?? {}, path[i + 1]);

  return { path, tankXp: dist.get(targetId), moduleXp, start: played.length > 0 ? path[0] : null };
}

/** XP of the non-default modules that unlock `nextTank`, plus their prerequisite chain. */
function unlockModuleXp(tree, nextTank) {
  const parentsOf = new Map();
  for (const [id, m] of Object.entries(tree))
    for (const child of m.nextModules ?? []) {
      if (!parentsOf.has(String(child))) parentsOf.set(String(child), []);
      parentsOf.get(String(child)).push(id);
    }
  const needed = new Set();
  const stack = Object.entries(tree).filter(([, m]) => (m.nextTanks ?? []).map(Number).includes(Number(nextTank))).map(([id]) => id);
  while (stack.length > 0) {
    const id = stack.pop();
    if (needed.has(id)) continue;
    needed.add(id);
    stack.push(...(parentsOf.get(id) ?? []));
  }
  let xp = 0;
  for (const id of needed) if (!tree[id].isDefault) xp += tree[id].priceXp ?? 0;
  return xp;
}
