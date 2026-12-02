import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { STAT_ROWS, derived, bestIndex, statValue } from '../js/lib/stats.js';

const ussr = JSON.parse(readFileSync(new URL('../data/nations/ussr.json', import.meta.url)));
const t34Top = ussr.tanks['1'].profiles.top;
const su5 = ussr.tanks['3089'].profiles.stock;

test('derived DPM and power-to-weight from a raw profile', () => {
  // 57 mm ZiS-4: avg damage 85, fire_rate 60/2.3 = 26.09 -> 2217.6
  assert.ok(Math.abs(derived.dpm(t34Top) - 85 * 26.09) < 0.01);
  // 520 hp / 29.8 t
  assert.ok(Math.abs(derived.powerToWeight(t34Top) - 520 / 29.8) < 0.001);
  assert.equal(derived.dpm({}), null);
});

test('stat rows read API fields', () => {
  const v = key => statValue(STAT_ROWS.find(r => r.key === key), t34Top, null);
  assert.equal(v('alpha'), 85);
  assert.equal(v('pen1'), 112);
  assert.equal(v('hp'), 470);
  assert.equal(v('viewRange'), 350);
  assert.equal(v('hullFront'), 45);
  assert.equal(v('reload'), 2.3);
});

test('every stat row returns null, never throws, on empty or partial profiles', () => {
  for (const row of STAT_ROWS) {
    assert.equal(statValue(row, {}, null), null, row.key);
    assert.equal(statValue(row, null, null), null, row.key);
  }
  assert.equal(statValue(STAT_ROWS.find(r => r.key === 'viewRange'), su5, null), null);
  assert.equal(statValue(STAT_ROWS.find(r => r.key === 'pen2'), su5, null), null);
});

test('camo rows only have values when game-file extra data exists', () => {
  const camo = STAT_ROWS.find(r => r.key === 'camoStill');
  assert.equal(statValue(camo, t34Top, null), null);
  assert.equal(statValue(camo, t34Top, { camo: { stationary: 15.2 } }), 15.2);
});

test('bestIndex respects direction and needs two values', () => {
  assert.deepEqual(bestIndex([7.2, 6.9, null], 'low'), [1]);
  assert.deepEqual(bestIndex([300, 350, 350], 'high'), [1, 2]);
  assert.deepEqual(bestIndex([null, 5], 'high'), []);
  assert.deepEqual(bestIndex([4, 4], 'none'), []);
  assert.deepEqual(bestIndex([600, 600, 600], 'high'), [], 'all equal: nothing is best');
  assert.deepEqual(bestIndex([600, null, 600], 'low'), []);
});
