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
  const index = await getJson(fetchFn, 'index.json');
  checkSchema(index, 'index.json');

  const account = manifest.hasAccount ? await getJson(fetchFn, 'account.json', { optional: true }) : null;
  const iconsDoc = await getJson(fetchFn, 'icons.json', { optional: true });

  const tanks = new Map(index.tanks.map(t => [t.id, t]));
  const played = new Set(Object.keys(account?.tanks ?? {}).map(Number).filter(id => tanks.has(id)));
  return { manifest, index, tanks, account: account ?? null, played, icons: iconsDoc?.icons ?? {} };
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
