// Hash routes: # (search), #tank-<id>, #tree-<nation>, #list, #compare, #spotting.

export function parseHash(hash) {
  const h = String(hash ?? '').replace(/^#/, '');
  let m;
  if ((m = /^tank-(\d+)$/.exec(h))) return { view: 'tank', arg: Number(m[1]) };
  if ((m = /^tree-([a-z_]+)$/.exec(h))) return { view: 'tree', arg: m[1] };
  if (h === 'tree') return { view: 'tree', arg: null };
  if (h === 'list') return { view: 'list', arg: null };
  if (h === 'compare') return { view: 'compare', arg: null };
  if (h === 'spotting') return { view: 'spotting', arg: null };
  return { view: 'search', arg: null };
}
