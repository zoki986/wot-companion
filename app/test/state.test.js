import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createState } from '../js/state.js';
import { memoryStorage, fakeDb } from './helpers.js';

test('falls back to local storage when the db capability is null', async () => {
  const s = createState({ getDb: async () => null, getUserId: async () => 'u1' }, memoryStorage());
  await s.ready;
  assert.equal(s.mode, 'local');
  s.set('favourites', [1, 2]);
  assert.deepEqual(s.get('favourites'), [1, 2]);
});

test('falls back to local when the user id is null', async () => {
  const s = createState({ getDb: async () => fakeDb(), getUserId: async () => null }, memoryStorage());
  await s.ready;
  assert.equal(s.mode, 'local');
});

test('local values survive a new state object', async () => {
  const storage = memoryStorage();
  const a = createState({ getDb: async () => null, getUserId: async () => null }, storage);
  await a.ready;
  a.set('camo:1', { stationary: 9.18 });
  const b = createState({ getDb: async () => null, getUserId: async () => null }, storage);
  await b.ready;
  assert.deepEqual(b.get('camo:1'), { stationary: 9.18 });
});

test('db mode loads private docs and writes under data/users/<uid>', async () => {
  const db = fakeDb();
  db.docs.set('data/users/u1/compare', { value: [{ tankId: 1, config: 'top' }] });
  const s = createState({ getDb: async () => db, getUserId: async () => 'u1' }, memoryStorage());
  await s.ready;
  assert.equal(s.mode, 'db');
  assert.deepEqual(s.get('compare'), [{ tankId: 1, config: 'top' }]);
  await s.set('camo:2049', { moving: 3 });
  assert.deepEqual(db.writes.at(-1), ['data/users/u1/camo:2049', { value: { moving: 3 } }]);
});

test('db failure while loading falls back to local with a reason', async () => {
  const broken = { collection: () => ({ get: async () => { throw { code: 'unavailable', message: 'down' }; } }) };
  const s = createState({ getDb: async () => broken, getUserId: async () => 'u1' }, memoryStorage());
  await s.ready;
  assert.equal(s.mode, 'local');
  assert.match(s.reason, /unavailable/);
});

test('get returns the fallback for unknown keys and onChange fires on set', async () => {
  const s = createState({ getDb: async () => null, getUserId: async () => null }, memoryStorage());
  await s.ready;
  assert.deepEqual(s.get('recent', []), []);
  let seen = null;
  s.onChange(k => { seen = k; });
  s.set('recent', [5]);
  assert.equal(seen, 'recent');
});
