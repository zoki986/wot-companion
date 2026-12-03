import { test } from 'node:test';
import assert from 'node:assert/strict';
import { targetPanel } from '../js/views/tree.js';

const core = account => ({ account, tanks: new Map([[1, { id: 1, name: 'MS-1', tier: 1 }], [2, { id: 2, name: 'T-26', tier: 2 }]]) });
const text = html => html.replace(/<[^>]+>/g, '');

test('target that starts its line, no player: no "undefined", no "already played"', () => {
  const t = text(targetPanel(core(null), { path: [1], start: null, tankXp: 0, moduleXp: 0 }, 1));
  assert.doesNotMatch(t, /undefined|null|already played/, t);
  assert.match(t, /MS-1/);
});

test('target the player has played names the player', () => {
  const t = text(targetPanel(core({ nickname: 'sample_player', tanks: {} }), { path: [1], start: 1, tankXp: 0, moduleXp: 0 }, 1));
  assert.equal(t, 'sample_player has already played MS-1.');
});

test('path from the line start without a player stays neutral', () => {
  const t = text(targetPanel(core(null), { path: [1, 2], start: null, tankXp: 1000, moduleXp: 500 }, 2));
  assert.match(t, /from tier I MS-1, where the line starts/);
  assert.doesNotMatch(t, /undefined|null|you/i, t);
});
