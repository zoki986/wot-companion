// Layered layout of a nation's research tree: x = tier, y = row.

const ids = obj => Object.keys(obj ?? {}).map(Number);

/** True when a tank takes part in the research tree (has a parent or a child). */
export function isResearchable(t) {
  return !t.isPremium && !t.isGift && (ids(t.nextTanks).length > 0 || ids(t.pricesXp).length > 0);
}

/**
 * @param tanks index records of one nation
 * @returns {{nodes: {id, tier, row}[], edges: {from, to, xp}[], others: number[]}}
 *   others = premium, gift and unconnected tanks (shown in a grid below the tree), ordered by tier then id.
 */
export function layoutNation(tanks) {
  const byId = new Map(tanks.map(t => [t.id, t]));
  const tree = tanks.filter(isResearchable);
  const inTree = new Set(tree.map(t => t.id));
  const roots = tree
    .filter(t => !ids(t.pricesXp).some(p => inTree.has(p)))
    .sort((a, b) => a.tier - b.tier || a.id - b.id);

  const rowOf = new Map();
  const taken = new Set();
  let maxRow = -1;
  const place = (id, row) => {
    rowOf.set(id, row);
    taken.add(`${byId.get(id).tier}:${row}`);
    maxRow = Math.max(maxRow, row);
  };

  const visit = (id, preferredRow) => {
    if (rowOf.has(id)) return;
    const tier = byId.get(id).tier;
    place(id, preferredRow !== null && !taken.has(`${tier}:${preferredRow}`) ? preferredRow : maxRow + 1);
    const children = ids(byId.get(id).nextTanks)
      .filter(c => inTree.has(c))
      .sort((a, b) => byId.get(a).tier - byId.get(b).tier || a - b);
    for (const c of children) visit(c, rowOf.get(id));
  };
  for (const r of roots) visit(r.id, null);
  // Anything not reached from a root (broken data) still gets its own row.
  for (const t of tree) visit(t.id, null);

  const nodes = tree.map(t => ({ id: t.id, tier: t.tier, row: rowOf.get(t.id) }));
  const edges = tree.flatMap(t => Object.entries(t.nextTanks ?? {})
    .filter(([to]) => inTree.has(Number(to)))
    .map(([to, xp]) => ({ from: t.id, to: Number(to), xp })));
  const others = tanks.filter(t => !inTree.has(t.id))
    .sort((a, b) => a.tier - b.tier || a.id - b.id)
    .map(t => t.id);
  return { nodes, edges, others };
}
