// Personal state (favourites, compare list, recent, camo values, spotting inputs).
// Stored in the artifact db under data/users/<uid>/ so it follows the owner across devices;
// falls back to localStorage (this browser only) when the db isn't available.

const PREFIX = 'wotc.';
const DB_TIMEOUT_MS = 10000;

/**
 * @param provider { getDb: () => Promise<db|null>, getUserId: () => Promise<string|null> }
 * @param storage  localStorage-like object (may be null)
 */
export function createState(provider, storage = globalThis.localStorage ?? null) {
  const values = new Map();
  const listeners = new Set();
  const queues = new Map();
  let col = null;

  const api = {
    mode: 'local',
    reason: '',
    get(key, fallback = null) { return values.has(key) ? structuredClone(values.get(key)) : fallback; },
    set(key, value) {
      values.set(key, structuredClone(value));
      try { storage?.setItem(PREFIX + key, JSON.stringify(value)); } catch { /* storage may be full or blocked */ }
      listeners.forEach(fn => fn(key));
      if (api.mode !== 'db') return Promise.resolve();
      // One write at a time per document.
      const prev = queues.get(key) ?? Promise.resolve();
      const next = prev.then(() => col.doc(key).set({ value })).catch(e => { api.reason = `last save failed (${e?.code ?? e})`; });
      queues.set(key, next);
      return next;
    },
    onChange(fn) { listeners.add(fn); return () => listeners.delete(fn); },
    ready: null,
  };

  // Local values first, so the page renders at once.
  try {
    for (let i = 0; i < (storage?.length ?? 0); i++) {
      const k = storage.key(i);
      if (k?.startsWith(PREFIX)) values.set(k.slice(PREFIX.length), JSON.parse(storage.getItem(k)));
    }
  } catch { /* ignore unreadable storage */ }
  api.ready = (async () => {
    try {
      const db = await provider.getDb();
      if (!db) { api.reason = 'not signed in, or cloud storage unavailable'; return; }
      const uid = await provider.getUserId();
      if (!uid) { api.reason = 'no user id'; return; }
      col = db.collection(`data/users/${uid}`);
      let timer;
      const snap = await Promise.race([
        col.get(),
        new Promise((_, reject) => { timer = setTimeout(() => reject({ code: 'timeout' }), DB_TIMEOUT_MS); }),
      ]).finally(() => clearTimeout(timer));
      for (const d of snap.docs) if (d.exists) values.set(d.id, d.data()?.value ?? null);
      api.mode = 'db';
      api.reason = '';
      listeners.forEach(fn => fn('*'));
    } catch (e) {
      api.mode = 'local';
      api.reason = `cloud storage ${e?.code ?? 'error'}`;
    }
  })();

  return api;
}

/**
 * The ASP.NET host's /api/state, shaped like the parts of the artifact db that createState uses:
 * collection(path).get() and collection(path).doc(key).set({ value }).
 */
export function serverDb(fetchFn = fetch) {
  const fail = async res => { throw { code: `http_${res.status}` }; };
  return {
    collection: () => ({
      async get() {
        const res = await fetchFn('api/state');
        if (!res.ok) return fail(res);
        const all = await res.json();
        const docs = Object.entries(all ?? {}).map(([id, value]) => ({ id, exists: true, data: () => ({ value }) }));
        return { docs, size: docs.length, empty: docs.length === 0 };
      },
      doc: key => ({
        async set(body) {
          const res = await fetchFn(`api/state/${encodeURIComponent(key)}`, {
            method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ value: body.value ?? null }),
          });
          if (!res.ok) return fail(res);
        },
      }),
    }),
  };
}
