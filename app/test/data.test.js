import { test } from 'node:test';
import assert from 'node:assert/strict';
import { loadCore, loadNation, BundleError } from '../js/data.js';
import { fakeFetch, readData } from './helpers.js';

test('loadCore reads manifest, index, account and icons', async () => {
  const core = await loadCore(fakeFetch());
  assert.equal(core.manifest.tankCount, 8);
  assert.equal(core.tanks.size, 8);
  assert.equal(core.tanks.get(1).name, 'T-34');
  assert.ok(core.played.has(1));
  assert.equal(core.account.tanks['1'].battles, 85);
  await core.iconsReady;
  assert.ok(core.icons['1'].startsWith('data:image/png'));
});

test('loadCore rejects another schema version with a readable message', async () => {
  const manifest = { ...readData('manifest.json'), schemaVersion: 2 };
  await assert.rejects(loadCore(fakeFetch({ 'manifest.json': manifest })), err =>
    err instanceof BundleError && /schema 2/.test(err.message) && /wot-export/.test(err.message));
});

test('loadCore explains a missing bundle', async () => {
  await assert.rejects(loadCore(fakeFetch({ 'manifest.json': null })), err => err instanceof BundleError && /No tank data/.test(err.message));
});

test('loadCore without account.json returns account null and no played tanks', async () => {
  const manifest = { ...readData('manifest.json'), hasAccount: false };
  const core = await loadCore(fakeFetch({ 'manifest.json': manifest, 'account.json': null }));
  assert.equal(core.account, null);
  assert.equal(core.played.size, 0);
});

test('loadCore survives a missing icons file', async () => {
  const core = await loadCore(fakeFetch({ 'icons.json': null }));
  await core.iconsReady;
  assert.deepEqual(core.icons, {});
});

test('loadNation memoises and reports a missing file', async () => {
  let calls = 0;
  const f = fakeFetch();
  const counting = async url => { calls++; return f(url); };
  const a = await loadNation('ussr', counting);
  const b = await loadNation('ussr', counting);
  assert.equal(a, b);
  assert.equal(calls, 1);
  await assert.rejects(loadNation('france', fakeFetch()), BundleError);
});

test('loadCore does not wait for icons; they arrive through iconsReady', async () => {
  const base = fakeFetch();
  let releaseIcons;
  const slowIcons = async url => (String(url).endsWith('icons.json')
    ? new Promise(resolve => { releaseIcons = () => resolve(base(url)); }).then(r => r)
    : base(url));
  const core = await Promise.race([loadCore(slowIcons), new Promise((_, rej) => setTimeout(() => rej(new Error('loadCore waited for icons')), 300))]);
  assert.deepEqual(core.icons, {});
  releaseIcons();
  await core.iconsReady;
  assert.ok(core.icons['1'].startsWith('data:image/png'));
});
