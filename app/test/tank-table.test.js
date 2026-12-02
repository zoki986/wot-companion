import { test } from 'node:test';
import assert from 'node:assert/strict';
import { buildRows, sortRows, firstDir, readListSettings, DEFAULT_LIST, DEFAULT_COLUMNS } from '../js/lib/tank-table.js';
import { tankMatcher } from '../js/lib/tank-filter.js';
import { readData } from './helpers.js';

const tanks = readData('index.json').tanks;
const ussr = readData('nations/ussr.json');
const czech = readData('nations/czech.json');
const recordsOf = (...docs) => new Map(docs.flatMap(d => Object.entries(d.tanks).map(([id, r]) => [Number(id), r])));
const all = recordsOf(ussr, czech);
const names = rows => rows.map(r => r.tank.name);
const byId = (rows, id) => rows.find(r => r.tank.id === id);

test('buildRows gives every index tank a row, stats from the chosen profile', () => {
  const top = buildRows(tanks, all, 'top');
  assert.equal(top.length, 8);
  assert.equal(byId(top, 1).values.alpha, 85);
  assert.equal(byId(buildRows(tanks, all, 'stock'), 1).values.alpha, 110);
  assert.equal(byId(top, 3089).values.viewRange, null);
});

test('tank without a nation record keeps its row with null stats', () => {
  const rows = buildRows(tanks, recordsOf(ussr), 'top');
  assert.equal(rows.length, 8);
  assert.equal(byId(rows, 61953).values.hp, null);
});

test('sortRows by stat puts nulls last both ways', () => {
  const rows = buildRows(tanks, all, 'top');
  const desc = sortRows(rows, { key: 'viewRange', dir: 'desc' });
  assert.equal(desc.at(-1).tank.name, 'SU-5');
  const asc = sortRows(rows, { key: 'viewRange', dir: 'asc' });
  assert.equal(asc.at(-1).tank.name, 'SU-5');
  assert.equal(asc[0].tank.name, 'MS-1');
  assert.notEqual(desc, rows, 'returns a new array');
});

test('ties and all-null columns fall back to tier desc then name', () => {
  const rows = buildRows(tanks, all, 'top');
  assert.deepEqual(names(sortRows(rows, { key: 'camoStill', dir: 'desc' })),
    ['TVP T 50/51', 'Škoda T 50', 'T-34-85', 'SU-85', 'T-34', 'SU-5', 'T-127', 'MS-1']);
});

test('sort by name, tier, nation and type', () => {
  const rows = buildRows(tanks, all, 'top');
  assert.equal(sortRows(rows, { key: 'name', dir: 'asc' })[0].tank.name, 'MS-1');
  assert.equal(sortRows(rows, { key: 'name', dir: 'desc' }).at(-1).tank.name, 'MS-1');
  assert.equal(sortRows(rows, { key: 'tier', dir: 'desc' })[0].tank.name, 'TVP T 50/51');
  assert.equal(sortRows(rows, { key: 'tier', dir: 'asc' })[0].tank.name, 'MS-1');
  assert.equal(sortRows(rows, { key: 'nation', dir: 'asc' })[0].tank.nation, 'czech');
  assert.equal(sortRows(rows, { key: 'type', dir: 'asc' })[0].tank.type, 'AT-SPG');
});

test('firstDir follows which way is better', () => {
  assert.equal(firstDir('alpha'), 'desc');
  assert.equal(firstDir('reload'), 'asc');
  assert.equal(firstDir('caliber'), 'asc');
  assert.equal(firstDir('tier'), 'desc');
  assert.equal(firstDir('name'), 'asc');
});

test('readListSettings sanitises saved settings', () => {
  const s = readListSettings({ columns: ['hp', 'gone', 'reload'], sort: { key: 'gone', dir: 'up' }, config: 'elite', filters: { tier: '5' } });
  assert.deepEqual(s.columns, ['hp', 'reload']);
  assert.deepEqual(s.sort, { key: 'tier', dir: 'desc' });
  assert.equal(s.config, 'top');
  assert.deepEqual(s.filters, { tier: '5' });
  assert.deepEqual(readListSettings(null), DEFAULT_LIST);
  assert.deepEqual(readListSettings({ columns: 'x' }).columns, DEFAULT_COLUMNS);
  assert.deepEqual(readListSettings({ sort: { key: 'reload', dir: 'asc' }, config: 'stock' }).sort, { key: 'reload', dir: 'asc' });
  assert.equal(readListSettings({ config: 'stock' }).config, 'stock');
});

test('tankMatcher matches like search', () => {
  assert.deepEqual(tanks.filter(tankMatcher('', { playedOnly: true }, new Set([1]))).map(t => t.name), ['T-34']);
  assert.deepEqual(tanks.filter(tankMatcher('skoda', {}, new Set())).map(t => t.name), ['Škoda T 50']);
  assert.equal(tanks.filter(tankMatcher('', {}, new Set())).length, 8, 'no query and no filter matches everything');
});

test('readListSettings drops saved filters the current data cannot show', () => {
  const allowed = { tiers: [1, 5, 9], nations: ['ussr', 'czech'], types: ['mediumTank'], played: false };
  const s = readListSettings({ filters: { tier: {}, nation: 'germany', type: 'mediumTank', premium: 'only', playedOnly: true } }, allowed);
  assert.deepEqual(s.filters, { type: 'mediumTank', premium: 'only' });
  assert.deepEqual(readListSettings({ filters: { tier: '5', nation: 'ussr', playedOnly: true, premium: 'gold' } }, { ...allowed, played: true }).filters,
    { tier: '5', nation: 'ussr', playedOnly: true });
});

test('a tank without stats sorts last on a stat column', () => {
  const rows = buildRows(tanks, recordsOf(ussr), 'top');
  assert.deepEqual(sortRows(rows, { key: 'hp', dir: 'desc' }).slice(-2).map(r => r.tank.nation), ['czech', 'czech']);
  assert.deepEqual(sortRows(rows, { key: 'hp', dir: 'asc' }).slice(-2).map(r => r.tank.nation), ['czech', 'czech']);
});
