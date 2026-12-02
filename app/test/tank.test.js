import { test } from 'node:test';
import assert from 'node:assert/strict';
import { tankSections } from '../js/views/tank.js';
import { readData } from './helpers.js';

const ussr = readData('nations/ussr.json');
const rec = id => ussr.tanks[String(id)];
const value = (sections, key) => sections.flatMap(s => s.rows).find(r => r.key === key)?.value;

test('SPG with null view range shows a dash and no undefined/NaN anywhere', () => {
  const s = tankSections(rec(3089), 'stock', null);
  assert.equal(value(s, 'viewRange'), '–');
  assert.equal(value(s, 'pen2'), '–');
  const text = JSON.stringify(s);
  assert.ok(!/undefined|NaN|null/.test(text), text);
});

test('stock and top differ for the T-34 gun', () => {
  assert.equal(value(tankSections(rec(1), 'stock', null), 'alpha'), '110 HP');
  assert.equal(value(tankSections(rec(1), 'top', null), 'alpha'), '85 HP');
  assert.equal(value(tankSections(rec(1), 'top', null), 'viewRange'), '350 m');
});

test('premium tank: stock and top are identical', () => {
  assert.deepEqual(tankSections(rec(33), 'stock', null), tankSections(rec(33), 'top', null));
});

test('camo rows say the API lacks them until game-file data exists', () => {
  assert.equal(value(tankSections(rec(1), 'top', null), 'camoStill'), 'not in API data');
  assert.equal(value(tankSections(rec(1), 'top', { camo: { stationary: 15.2 } }), 'camoStill'), '15.20 %');
});

test('sections follow the spec order and a missing record gives empty sections', () => {
  assert.deepEqual(tankSections(rec(1), 'top', null).map(s => s.group), ['Firepower', 'Survivability', 'Mobility', 'Spotting']);
  const empty = tankSections(undefined, 'top', null);
  assert.ok(empty.every(s => s.rows.every(r => r.value === '–' || r.value === 'not in API data')));
});

test('tier numerals never print undefined', async () => {
  const { roman } = await import('../js/ui.js');
  assert.equal(roman(undefined), '–');
  assert.equal(roman(null), '–');
  assert.equal(roman(7), 'VII');
});
