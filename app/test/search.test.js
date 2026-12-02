import { test } from 'node:test';
import assert from 'node:assert/strict';
import { searchTanks } from '../js/views/search.js';
import { parseHash } from '../js/router.js';
import { readData } from './helpers.js';

const tanks = readData('index.json').tanks;
const played = new Set([3329, 1, 61953]);
const names = list => list.map(t => t.name);

test('search folds diacritics and separators', () => {
  assert.deepEqual(names(searchTanks('skoda', {}, tanks, played)), ['Škoda T 50']);
  assert.deepEqual(names(searchTanks('t-34', {}, tanks, played)), ['T-34-85', 'T-34']);
  assert.deepEqual(names(searchTanks('T34', {}, tanks, played)), ['T-34-85', 'T-34']);
});

test('filters: tier, nation, class, premium, played only', () => {
  assert.deepEqual(names(searchTanks('', { tier: 5 }, tanks, played)), ['SU-85', 'T-34']);
  assert.deepEqual(names(searchTanks('', { nation: 'czech' }, tanks, played)), ['TVP T 50/51', 'Škoda T 50']);
  assert.deepEqual(names(searchTanks('', { type: 'SPG' }, tanks, played)), ['SU-5']);
  assert.deepEqual(names(searchTanks('', { premium: 'only' }, tanks, played)), ['T-127']);
  assert.deepEqual(names(searchTanks('', { playedOnly: true }, tanks, played)), ['Škoda T 50', 'T-34', 'MS-1']);
  assert.deepEqual(searchTanks('', { playedOnly: true }, tanks, new Set()), []);
});

test('empty query and no filters returns nothing (start page shows lists instead)', () => {
  assert.deepEqual(searchTanks('  ', {}, tanks, played), []);
});

test('router parses the five routes and falls back to search', () => {
  assert.deepEqual(parseHash(''), { view: 'search', arg: null });
  assert.deepEqual(parseHash('#tank-2049'), { view: 'tank', arg: 2049 });
  assert.deepEqual(parseHash('#tree-ussr'), { view: 'tree', arg: 'ussr' });
  assert.deepEqual(parseHash('#compare'), { view: 'compare', arg: null });
  assert.deepEqual(parseHash('#spotting'), { view: 'spotting', arg: null });
  assert.deepEqual(parseHash('#list'), { view: 'list', arg: null });
  assert.deepEqual(parseHash('#nonsense'), { view: 'search', arg: null });
  assert.deepEqual(parseHash('#tank-abc'), { view: 'search', arg: null });
});
