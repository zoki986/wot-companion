import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { STAT_ROWS, derived, bestIndex, statValue, statText, statRange } from '../js/lib/stats.js';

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

// Turretless tank destroyer, shaped like the API's raw profile.
const td = {
  hp: 1850, weight: 57600, max_ammo: 30,
  engine: { power: 1000, fire_chance: 0.15 },
  armor: { turret: null, hull: { front: 180, sides: 80, rear: 40 } },
  turret: { traverse_speed: null, traverse_left_arc: 10, traverse_right_arc: 10, view_range: 380 },
  gun: { traverse_speed: 26, fire_rate: 3 },
  ammo: [
    { damage: [563, 750, 938], penetration: [220, 293, 366] },
    { damage: [563, 750, 938], penetration: [296, 395, 494] },
    { damage: [825, 1100, 1375], penetration: [68, 90, 113] },
  ],
};
const row = key => STAT_ROWS.find(r => r.key === key);

test('rows for data the API already gives: shell damage, ammo, weight, power, fire chance', () => {
  const v = key => statValue(row(key), td, null);
  assert.equal(v('alphaPrem'), 750);
  assert.equal(v('alphaHe'), 1100);
  assert.equal(v('ammo'), 30);
  assert.equal(v('potential'), 22500);
  assert.equal(v('weight'), 57.6);
  assert.equal(v('power'), 1000);
  assert.equal(v('fireChance'), 15);
});

test('gun traverse uses the turret when there is one, else the gun', () => {
  assert.equal(statValue(row('turretTraverse'), td, null), 26);
  assert.equal(statValue(row('turretTraverse'), { ...td, turret: { traverse_speed: 34 }, gun: { traverse_speed: 44 } }, null), 34);
});

test('gun arc: total degrees as the value, limits or full turn as text', () => {
  assert.equal(statValue(row('gunArc'), td, null), 20);
  assert.equal(statText(row('gunArc'), td, null), '−10° / +10°');
  const turreted = { turret: { traverse_left_arc: 180, traverse_right_arc: 180 } };
  assert.equal(statText(row('gunArc'), turreted, null), 'full turn');
  assert.equal(statText(row('gunArc'), {}, null), '–');
  assert.equal(statText(row('alpha'), td, null), '750 HP');
});

test('damage and penetration rows give min–max ranges', () => {
  assert.deepEqual(statRange(row('alpha'), td), [563, 938]);
  assert.deepEqual(statRange(row('pen2'), td), [296, 494]);
  assert.deepEqual(statRange(row('alphaHe'), td), [825, 1375]);
  assert.equal(statRange(row('alpha'), {}), null);
  assert.equal(statRange(row('hp'), td), null);
});
