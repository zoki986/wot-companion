import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createState, serverDb } from '../js/state.js';
import { memoryStorage } from './helpers.js';

function fakeServer(initial = {}) {
  const store = { ...initial };
  const calls = [];
  const fetchFn = async (url, opts = {}) => {
    calls.push([opts.method ?? 'GET', url, opts.body]);
    if (url === 'api/state' && !opts.method) return { ok: true, status: 200, json: async () => structuredClone(store) };
    const m = /^api\/state\/(.+)$/.exec(url);
    if (m && opts.method === 'PUT') {
      const { value } = JSON.parse(opts.body);
      if (value === null) delete store[decodeURIComponent(m[1])]; else store[decodeURIComponent(m[1])] = value;
      return { ok: true, status: 204, json: async () => ({}) };
    }
    return { ok: false, status: 404, json: async () => ({}) };
  };
  return { fetchFn, store, calls };
}

test('server state: loads saved values and writes through the API', async () => {
  const srv = fakeServer({ compare: [{ tankId: 1, config: 'top' }] });
  const s = createState({ getDb: async () => serverDb(srv.fetchFn), getUserId: async () => 'me' }, memoryStorage());
  await s.ready;
  assert.equal(s.mode, 'db');
  assert.deepEqual(s.get('compare'), [{ tankId: 1, config: 'top' }]);
  await s.set('camo:2049', { stationary: 9.18 });
  assert.deepEqual(srv.store['camo:2049'], { stationary: 9.18 });
  assert.deepEqual(srv.calls.at(-1).slice(0, 2), ['PUT', 'api/state/camo%3A2049']);
});

test('server state: a failing server falls back to this browser', async () => {
  const broken = async () => ({ ok: false, status: 500, json: async () => ({}) });
  const s = createState({ getDb: async () => serverDb(broken), getUserId: async () => 'me' }, memoryStorage());
  await s.ready;
  assert.equal(s.mode, 'local');
});
