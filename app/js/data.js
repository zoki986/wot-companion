// Loads the data bundle published next to the page (data/*.json).

export const SCHEMA_VERSION = 1;

export class BundleError extends Error {}

async function getJson(fetchFn, name, { optional = false } = {}) {
  let res;
  try {
    res = await fetchFn(`data/${name}`);
  } catch (e) {
    if (optional) return null;
    throw new BundleError(`Couldn't load data/${name}: ${e?.message ?? e}`);
  }
  if (!res.ok) {
    if (optional) return null;
    throw new BundleError(`data/${name} is missing (HTTP ${res.status}).`);
  }
  return res.json();
}

function checkSchema(doc, name) {
  if (doc?.schemaVersion !== SCHEMA_VERSION)
    throw new BundleError(`data/${name} has schema ${doc?.schemaVersion ?? 'unknown'}, this page reads schema ${SCHEMA_VERSION}. ` +
      'Rebuild the bundle with the matching wot-export, or update the page.');
}

/** Manifest, index, account (optional) and icons (optional). */
export async function loadCore(fetchFn = fetch) {
  let manifest;
  try {
    manifest = await getJson(fetchFn, 'manifest.json');
  } catch {
    throw new BundleError('No tank data found. Run `wot-export bundle` and publish the data folder.');
  }
  checkSchema(manifest, 'manifest.json');
  // Icons are the largest file (several MB), so the page doesn't wait for them: they fill in via iconsReady.
  const iconsPromise = getJson(fetchFn, 'icons.json', { optional: true }).catch(() => null);
  const [index, account] = await Promise.all([
    getJson(fetchFn, 'index.json'),
    manifest.hasAccount ? getJson(fetchFn, 'account.json', { optional: true }) : null,
  ]);
  checkSchema(index, 'index.json');

  const tanks = new Map(index.tanks.map(t => [t.id, t]));
  const played = new Set(Object.keys(account?.tanks ?? {}).map(Number).filter(id => tanks.has(id)));
  const core = { manifest, index, tanks, account: account ?? null, played, icons: {} };
  core.iconsReady = iconsPromise.then(doc => { Object.assign(core.icons, doc?.icons ?? {}); return core.icons; });
  return core;
}

const nationCache = new Map();

/** One nation file, fetched once per fetch function. */
export function loadNation(nation, fetchFn = fetch) {
  const key = fetchFn;
  if (!nationCache.has(key)) nationCache.set(key, new Map());
  const cache = nationCache.get(key);
  if (!cache.has(nation)) {
    const p = getJson(fetchFn, `nations/${nation}.json`).then(doc => { checkSchema(doc, `nations/${nation}.json`); return doc; });
    p.catch(() => cache.delete(nation));
    cache.set(nation, p);
  }
  return cache.get(nation);
}
