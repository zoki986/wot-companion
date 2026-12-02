import { test } from 'node:test';
import assert from 'node:assert/strict';
import { layoutNation } from '../js/lib/tree-layout.js';
import { tanks, A, B, C, D, E, F, P } from './tree.fixture.js';

const layout = layoutNation(tanks);
const node = id => layout.nodes.find(n => n.id === id);

test('every researchable tank gets exactly one node at its tier', () => {
  assert.deepEqual(layout.nodes.map(n => n.id).sort(), [A, B, C, D, E, F]);
  for (const n of layout.nodes) assert.equal(n.tier, tanks.find(t => t.id === n.id).tier);
});

test('no two nodes share a (tier, row) cell', () => {
  const cells = layout.nodes.map(n => `${n.tier}:${n.row}`);
  assert.equal(new Set(cells).size, cells.length);
});

test('a line stays on its parent row where it can', () => {
  assert.equal(node(B).row, node(A).row);
  assert.equal(node(C).row, node(B).row);
  assert.equal(node(F).row, node(D).row);
});

test('edges carry research XP; premium tanks go to others', () => {
  assert.equal(layout.edges.length, 6);
  assert.deepEqual(layout.edges.find(e => e.from === D && e.to === E), { from: D, to: E, xp: 3000 });
  assert.deepEqual(layout.others, [P]);
});

test('a tank with no links at all goes to others', () => {
  const lone = { id: 99, tier: 5, isPremium: false, isGift: false, nextTanks: {}, pricesXp: {} };
  assert.deepEqual(layoutNation([...tanks, lone]).others, [P, 99]);
});
