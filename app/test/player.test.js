import { test } from 'node:test';
import assert from 'node:assert/strict';
import { isValidNickname, normalizeNickname, lookupPlayer, setPlayer, createLatest, afterLookup, playerWords } from '../js/player.js';
import { readData } from './helpers.js';

const sample = { nickname: 'sample_player', accountId: 500123456, fetchedUtc: '2026-12-03T09:00:00Z', hidden: false,
  tanks: { 1: { battles: 85, wins: 46, markOfMastery: 2 }, 3329: { battles: 120, wins: 63, markOfMastery: 3 }, 424242: { battles: 1, wins: 0, markOfMastery: 0 } } };
const reply = (status, body, headers = {}) => async () => ({
  ok: status >= 200 && status < 300, status, json: async () => body,
  headers: { get: k => headers[k.toLowerCase()] ?? null },
});

test('nickname rules', () => {
  assert.equal(isValidNickname('sample_player'), true);
  for (const bad of ['ab', 'a b', 'x'.repeat(25), '<b>', '', null]) assert.equal(isValidNickname(bad), false, String(bad));
  assert.equal(normalizeNickname('  sample_player '), 'sample_player');
});

test('lookupPlayer maps answers to accounts and messages', async () => {
  const ok = await lookupPlayer('sample_player', reply(200, sample));
  assert.equal(ok.ok, true);
  assert.equal(ok.account.tanks['1'].battles, 85);
  assert.equal(ok.message, undefined);

  const hidden = await lookupPlayer('sample_player', reply(200, { ...sample, hidden: true, tanks: {} }));
  assert.equal(hidden.ok, true);
  assert.equal(hidden.message, 'sample_player keeps their tank data private.');

  assert.deepEqual(await lookupPlayer('nobody', reply(404, { error: 'x' })), { ok: false, notFound: true, message: 'No EU player named nobody.' });
  assert.equal((await lookupPlayer('a b', reply(400, {}))).message, "That isn't a valid nickname (3–24 letters, digits or _).");
  assert.equal((await lookupPlayer('abc', reply(429, {}, { 'retry-after': '30' }))).message, 'Too many lookups. Try again in 30 s.');
  for (const status of [502, 503, 500])
    assert.equal((await lookupPlayer('abc', reply(status, {}))).message, "Player lookup isn't available right now.");
  assert.equal((await lookupPlayer('abc', async () => { throw new Error('offline'); })).message, "Player lookup isn't available right now.");
});

test('lookupPlayer asks the host with the name URL-encoded', async () => {
  let asked;
  await lookupPlayer('sample_player', async url => { asked = url; return reply(200, sample)(); });
  assert.equal(asked, 'api/player?name=sample_player');
});

test('setPlayer fills core.account and core.played from known tanks only', () => {
  const tanks = new Map(readData('index.json').tanks.map(t => [t.id, t]));
  const core = { tanks, account: null, played: new Set() };
  setPlayer(core, sample);
  assert.equal(core.account.nickname, 'sample_player');
  assert.deepEqual([...core.played].sort((a, b) => a - b), [1, 3329]);
  setPlayer(core, { ...sample, hidden: true, tanks: {} });
  assert.equal(core.account, null);
  assert.equal(core.played.size, 0);
  setPlayer(core, sample);
  setPlayer(core, null);
  assert.equal(core.account, null);
  assert.equal(core.played.size, 0);
});

test('createLatest marks answers that a newer lookup overtook', async () => {
  const latest = createLatest();
  let releaseA;
  const a = latest.run(() => new Promise(r => { releaseA = r; }));
  const b = latest.run(async () => 'B');
  assert.deepEqual(await b, { stale: false, value: 'B' });
  releaseA('A');
  assert.deepEqual(await a, { stale: true, value: 'A' });
});

test('lookupPlayer marks an unknown nickname as notFound', async () => {
  assert.equal((await lookupPlayer('nobody', reply(404, { error: 'x' }))).notFound, true);
  assert.equal((await lookupPlayer('nobody', reply(502, { error: 'x' }))).notFound, undefined);
});

test('afterLookup: what the box saves after an answer', () => {
  const found = { ok: true, account: sample };
  assert.deepEqual(afterLookup('SAMPLE_PLAYER', found, 'old_name'), { save: { nickname: 'sample_player' }, editing: false });
  const hidden = { ok: true, account: { ...sample, hidden: true }, message: 'private' };
  assert.deepEqual(afterLookup('sample_player', hidden, 'old_name'), { save: undefined, editing: true }, 'hidden profile is not saved');
  const missing = { ok: false, notFound: true, message: 'No EU player named nobody.' };
  assert.deepEqual(afterLookup('nobody', missing, 'old_name'), { save: undefined, editing: true }, 'a typo keeps the saved player');
  assert.deepEqual(afterLookup('Gone_Player', missing, 'gone_player'), { save: null, editing: true }, 'the saved player no longer exists');
  assert.deepEqual(afterLookup('sample_player', { ok: false, message: 'busy' }, 'sample_player'), { save: undefined, editing: true });
});

test('playerWords name the player shown, never "you"', () => {
  const w = playerWords('sample_player');
  const all = [w.badgeTitle, w.mostPlayed, w.onlyPlayed, w.alreadyPlayed('T-34'), w.fromNearest('T-34'), w.notPlayedLine('V', 'T-34')];
  for (const s of all) {
    assert.match(s, /sample_player/);
    assert.doesNotMatch(s, /\b(you|your|I've|I)\b/i, s);
  }
  assert.equal(w.mostPlayed, 'Most played by sample_player');
});

test('playerWords without a player stay neutral', () => {
  const w = playerWords(null);
  assert.equal(w.notPlayedLine('V', 'T-34'), 'from tier V T-34, where the line starts');
  assert.doesNotMatch(w.notPlayedLine('V', 'T-34'), /null|undefined|\s{2}/);
});
