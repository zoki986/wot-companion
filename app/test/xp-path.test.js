import { test } from 'node:test';
import assert from 'node:assert/strict';
import { xpToTarget } from '../js/lib/xp-path.js';
import { byId, nationDoc, A, B, C, D, E, F, P } from './tree.fixture.js';

test('from a played tank, picks the cheaper branch by tank XP', () => {
  const r = xpToTarget(E, byId, nationDoc, new Set([B]));
  assert.deepEqual(r.path, [B, D, E]);
  assert.equal(r.tankXp, 9000);
  assert.equal(r.start, B);
});

test('module XP counts the unlocking module and its prerequisites, skipping defaults', () => {
  const r = xpToTarget(C, byId, nationDoc, new Set([A]));
  assert.deepEqual(r.path, [A, B, C]);
  assert.equal(r.tankXp, 7000);
  // A→B: a-sus 300; B→C: b-eng 1500 + prerequisite b-sus 700 (b-tur is default)
  assert.equal(r.moduleXp, 2500);
});

test('with nothing played, starts from the tier I root and reports start null', () => {
  const r = xpToTarget(F, byId, nationDoc, new Set());
  assert.deepEqual(r.path, [A, B, D, F]);
  assert.equal(r.tankXp, 16000);
  assert.equal(r.start, null);
});

test('played target costs nothing; unreachable target returns null', () => {
  assert.deepEqual(xpToTarget(D, byId, nationDoc, new Set([D])), { path: [D], tankXp: 0, moduleXp: 0, start: D });
  assert.equal(xpToTarget(P, byId, nationDoc, new Set([A])), null);
});

test('played tanks of another nation are ignored', () => {
  const r = xpToTarget(C, byId, nationDoc, new Set([12345]));
  assert.equal(r.start, null);
  assert.deepEqual(r.path, [A, B, C]);
});
