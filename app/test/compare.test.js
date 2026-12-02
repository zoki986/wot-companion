import { test } from 'node:test';
import assert from 'node:assert/strict';
import { compareTable } from '../js/views/compare.js';
import { addToCompare } from '../js/actions.js';
import { createState } from '../js/state.js';
import { readData, memoryStorage } from './helpers.js';

const ussr = readData('nations/ussr.json');
const czech = readData('nations/czech.json');
const records = new Map(Object.entries({ ...ussr.tanks, ...czech.tanks }).map(([id, r]) => [Number(id), r]));
const tanks = new Map(readData('index.json').tanks.map(t => [t.id, t]));
const row = (table, key) => table.groups.flatMap(g => g.rows).find(r => r.key === key);

test('marks the best value per row in the right direction', () => {
  const table = compareTable([{ tankId: 1, config: 'top' }, { tankId: 2049, config: 'top' }, { tankId: 61953, config: 'top' }], records, tanks);
  assert.deepEqual(table.columns.map(c => c.name), ['T-34', 'T-34-85', 'Škoda T 50']);
  const reload = row(table, 'reload');            // 2.3 s, 11.3 s, 5.5 s → lower is better
  assert.deepEqual(reload.cells.map(c => c.best), [true, false, false]);
  const alpha = row(table, 'alpha');              // 85, 370, 240 → higher is better
  assert.deepEqual(alpha.cells.map(c => c.best), [false, true, false]);
  assert.equal(alpha.cells[1].text, '370 HP');
});

test('each column follows its own stock/top choice', () => {
  const table = compareTable([{ tankId: 1, config: 'stock' }, { tankId: 1, config: 'top' }], records, tanks);
  assert.deepEqual(row(table, 'alpha').cells.map(c => c.text), ['110 HP', '85 HP']);
});

test('rows with no values for any tank are dropped', () => {
  const table = compareTable([{ tankId: 1, config: 'top' }, { tankId: 3089, config: 'top' }], records, tanks);
  assert.equal(row(table, 'camoStill'), undefined);
  assert.ok(row(table, 'viewRange'), 'view range kept: T-34 has it even though SU-5 does not');
  assert.equal(row(table, 'viewRange').cells[1].text, '–');
});

test('unknown tank ids are skipped', () => {
  const table = compareTable([{ tankId: 424242, config: 'top' }, { tankId: 1, config: 'top' }], records, tanks);
  assert.equal(table.columns.length, 1);
});

test('compare list refuses a fifth tank and duplicates', async () => {
  const s = createState({ getDb: async () => null, getUserId: async () => null }, memoryStorage());
  await s.ready;
  for (const id of [1, 2049, 3329, 33]) assert.ok(addToCompare(s, id).ok);
  const fifth = addToCompare(s, 61953);
  assert.equal(fifth.ok, false);
  assert.match(fifth.message, /4 tanks/);
  assert.equal(addToCompare(s, 1).ok, false);
  assert.equal(s.get('compare').length, 4);
});
