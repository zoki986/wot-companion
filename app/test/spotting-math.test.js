import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { spot, CVS, BUSH, unspottedKillRange } from '../js/lib/spotting-math.js';

const wb = JSON.parse(readFileSync(new URL('./fixtures/workbook-extended.json', import.meta.url)));

test('matches workbook except documented H18 cells', () => {
  const i = wb.inputs;
  const h18 = [];
  let matched = 0;
  for (const c of wb.cells) {
    const moving = c.mode === 'move';
    const got = spot(i.vr, moving ? i.cm : i.cs, moving ? i.cmf : i.csf, BUSH[c.bush], CVS[c.cvs], moving, c.fire);
    if (Math.abs(got - c.value) < 1e-6) matched++;
    else h18.push({ ...c, got });
  }
  assert.equal(wb.cells.length, 72);
  assert.equal(matched, 70);
  // The workbook mixes 0.875/0.85/0.9 in H18; we keep 0.875 consistently.
  assert.deepEqual(h18.map(c => [c.mode, c.cvs, c.fire, BUSH[c.bush]]), [['move', 2, 2, 0.8], ['move', 2, 2, 0.5]]);
  for (const c of h18) assert.ok(Math.abs(c.got - 422.37461538461537) < 1e-9);
});

test('clamps to 50..445 m', () => {
  assert.equal(spot(600, 0, 0, 0, CVS[0], false, 0), 445);
  assert.equal(spot(200, 90, 90, 0.8, CVS[0], false, 0), 50);
});

test('unspotted kill range is velocity/6 - 5, null below 51 m', () => {
  assert.ok(Math.abs(unspottedKillRange(800) - 128.333) < 0.001);
  assert.equal(unspottedKillRange(300), null);
});
