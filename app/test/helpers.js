import { readFileSync, existsSync } from 'node:fs';

const DATA = new URL('../data/', import.meta.url);

/** fetch() stand-in serving app/data, with optional overrides { 'manifest.json': {...} | null (=404) }. */
export function fakeFetch(overrides = {}) {
  return async url => {
    const name = String(url).replace(/^.*?data\//, '');
    if (name in overrides) {
      const body = overrides[name];
      return body === null ? { ok: false, status: 404, json: async () => ({}) } : { ok: true, status: 200, json: async () => body };
    }
    const file = new URL(name, DATA);
    if (!existsSync(file)) return { ok: false, status: 404, json: async () => ({}) };
    return { ok: true, status: 200, json: async () => JSON.parse(readFileSync(file, 'utf8')) };
  };
}

export const readData = name => JSON.parse(readFileSync(new URL(name, DATA), 'utf8'));

/** In-memory localStorage. */
export function memoryStorage() {
  const m = new Map();
  return {
    getItem: k => (m.has(k) ? m.get(k) : null), setItem: (k, v) => m.set(k, String(v)), removeItem: k => m.delete(k),
    key: i => [...m.keys()][i] ?? null, get length() { return m.size; },
  };
}

/** Minimal db capability stand-in: data/users/<uid>/<key> documents. */
export function fakeDb() {
  const docs = new Map();
  const writes = [];
  const docRef = path => ({
    get: async () => ({ id: path.split('/').pop(), exists: docs.has(path), data: () => docs.get(path) }),
    set: async body => { writes.push([path, body]); docs.set(path, structuredClone(body)); },
  });
  return {
    docs, writes,
    doc: docRef,
    collection: col => ({
      doc: id => docRef(`${col}/${id}`),
      get: async () => {
        const list = [...docs.entries()].filter(([p]) => p.startsWith(col + '/') && p.split('/').length === col.split('/').length + 1)
          .map(([p, body]) => ({ id: p.split('/').pop(), exists: true, data: () => body }));
        return { docs: list, size: list.length, empty: list.length === 0 };
      },
    }),
  };
}
