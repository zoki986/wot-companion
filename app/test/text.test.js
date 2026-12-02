import { test } from 'node:test';
import assert from 'node:assert/strict';
import { fold, escapeHtml, formatStat } from '../js/lib/text.js';

test('fold strips diacritics, case and separators', () => {
  assert.equal(fold('Škoda T 50'), 'skodat50');
  assert.ok(fold('T-34-85').includes(fold('t-34')));
  assert.ok(fold('TVP T 50/51').includes(fold('tvp t50')));
  assert.equal(fold(null), '');
});

test('escapeHtml escapes markup characters', () => {
  assert.equal(escapeHtml(`<b a="x">'&`), '&lt;b a=&quot;x&quot;&gt;&#39;&amp;');
  assert.equal(escapeHtml(5), '5');
});

test('formatStat renders missing values as a dash', () => {
  assert.equal(formatStat(null), '–');
  assert.equal(formatStat(undefined), '–');
  assert.equal(formatStat(NaN), '–');
  assert.equal(formatStat(1650), '1,650');
  assert.equal(formatStat(2.345, 2, 's'), '2.35 s');
  assert.equal(formatStat(0.33, 2), '0.33');
});
