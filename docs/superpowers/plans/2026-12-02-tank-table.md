# All-tanks table Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A `#list` page showing every tank in one sortable, filterable table of stats, plus response compression in the host.

**Architecture:** Pure table logic in `app/js/lib/tank-table.js` (rows from index + nation records via `STAT_ROWS`, filter, sort, saved-settings sanitising), tested with `node --test`. A thin view `app/js/views/list.js` loads all nation files through `ctx.nation`, renders, and saves settings under state key `list`. The ASP.NET host gains built-in response compression.

**Tech Stack:** Vanilla ES modules, node:test, ASP.NET Core (.NET 10) shared framework only.

**Spec:** `docs/superpowers/specs/2026-12-02-tank-table-design.md`

## Global Constraints

- No bundler, no external scripts, no NuGet packages.
- Data values are text: `escapeHtml` / `textContent`; missing numbers render `–` via `formatStat`.
- Stat formulas only in `app/js/lib/stats.js` (`STAT_ROWS`, `statValue`); never re-implemented.
- Tests first: JS in `app/test/*.test.js`; .NET registered in `tests/WotCompanion.Tests/Program.cs`.
- No personal data in code, fixtures, docs or commits.

## Review Focus

1. Saved settings from an older version name a column key that no longer exists → dropped silently, rest kept (test in Task 1).
2. A tank in `index.json` whose nation file failed or lacks its record → row still present, every stat `null`, sorts last (Task 1).
3. Sorting a column where all values are `null` (camo today) → falls back to tier desc, name order; no throw (Task 1).
4. Filters that match nothing → "No tank matches" message, count "0 of N tanks", headers still clickable (Task 2, manual check).
5. Garbage in saved state (`sort.dir: 'up'`, `config: 'elite'`, `columns: 'x'`) → defaults (Task 1).

---

### Task 1: Table logic

**Files:**
- Create: `app/js/lib/tank-filter.js`, `app/js/lib/tank-table.js`, `app/test/tank-table.test.js`
- Modify: `app/js/views/search.js` (use `tankMatcher`)

**Interfaces:**
- Produces:
  - `tankMatcher(query: string, filters: {tier?, nation?, type?, premium?: 'only'|'none', playedOnly?}, playedIds: Set<number>) → (indexTank) => boolean` in `lib/tank-filter.js`; `searchTanks` keeps its behaviour (empty query + no filter → `[]`, limit 50) and uses it.
  - In `lib/tank-table.js`:
    - `DEFAULT_COLUMNS = ['hp','alpha','pen1','dpm','reload','aim','dispersion','speedFwd','pw','viewRange']`
    - `DEFAULT_LIST = { columns: DEFAULT_COLUMNS, sort: { key: 'tier', dir: 'desc' }, filters: {}, config: 'top' }`
    - `readListSettings(saved) → { columns, sort, filters, config }` — sanitised copy of `DEFAULT_LIST` merged with `saved`.
    - `buildRows(indexTanks, records: Map<number, record>, config: 'stock'|'top') → [{ tank, values: { [statKey]: number|null } }]`
    - `firstDir(key) → 'asc'|'desc'`; identity keys are `'tier'|'name'|'nation'|'type'`.
    - `sortRows(rows, { key, dir }) → new array`

- [ ] **Step 1: Write failing tests** in `app/test/tank-table.test.js`, using `readData` fixtures (sample: 8 tanks).
  - `buildRows gives every index tank a row, stats from the chosen profile`: 8 rows; T-34 (id 1) top `alpha` 85, stock `alpha` 110; SU-5 (3089) `viewRange` null.
  - `tank without a nation record keeps its row with null stats`: records missing czech → Škoda T 50 row present, `values.hp === null`.
  - `sortRows by stat puts nulls last both ways`: key `viewRange` desc → last row SU-5; asc → last row still SU-5; first asc row MS-1 (270).
  - `ties and all-null columns fall back to tier desc then name`: key `camoStill` desc → names equal sort by tier desc, name → `['TVP T 50/51','Škoda T 50','T-34-85','SU-85','T-34','SU-5','T-127','MS-1']`.
  - `sort by name/nation/type/tier`: name asc first `'MS-1'`; tier desc first `'TVP T 50/51'`.
  - `firstDir follows better`: `alpha`→desc, `reload`→asc, `caliber`→asc, `tier`→desc, `name`→asc.
  - `readListSettings sanitises`: `{columns:['hp','gone','reload'], sort:{key:'gone',dir:'up'}, config:'elite', filters:{tier:'5'}}` → columns `['hp','reload']`, sort `{key:'tier',dir:'desc'}`, config `'top'`, filters `{tier:'5'}`; `readListSettings(null)` deep-equals `DEFAULT_LIST`; `columns: 'x'` → `DEFAULT_COLUMNS`.
  - `tankMatcher matches like search`: `filter(tankMatcher('', {playedOnly:true}, new Set([1])))` → `['T-34']`; existing `search.test.js` still passes.
- [ ] **Step 2: Run** `npm test` → new tests FAIL (module not found).
- [ ] **Step 3: Implement** `lib/tank-filter.js` and `lib/tank-table.js` per the interfaces; `buildRows` calls `statValue(row, record?.profiles?.[config], record?.extra)` for every `STAT_ROWS` entry. Sort comparator: nulls last regardless of dir, then value per dir, then tier desc, then `name.localeCompare`. Refactor `searchTanks` onto `tankMatcher`.
- [ ] **Step 4: Run** `npm test` → all pass.
- [ ] **Step 5: Commit** `feat(app): table logic for the all-tanks list`.

### Task 2: The `#list` view

**Files:**
- Create: `app/js/views/list.js`
- Modify: `app/js/router.js`, `app/js/main.js` (views map), `app/index.html` (nav "All tanks" between Search and Tech trees), `app/app.css`, `app/test/search.test.js` (router test), `CLAUDE.md`, `README.md`

**Interfaces:**
- Consumes: Task 1 exports; `ctx.nation(n)`, `ctx.state`, `ctx.core.index.tanks`, `core.played`, `bindTankActions`, `tankIcon`, `roman`, `CLASSES`, `nationName`, `playedBadge`.
- Produces: `renderList(root, ctx)`; route `parseHash('#list') → { view: 'list', arg: null }`.

- [ ] **Step 1: Failing test** — router test asserts `parseHash('#list')` deep-equals `{ view: 'list', arg: null }`. Run `npm test` → FAIL.
- [ ] **Step 2: Router + nav + views map.** Run `npm test` → pass.
- [ ] **Step 3: View.** Settings from `readListSettings(state.get('list'))`; every change `state.set('list', settings)`.
  - Load: `Promise.allSettled(manifest.nations.map(ctx.nation))`, progress text `Loading tank data… k of N nations` updated as each settles; failed nations → notice `Couldn't load: <names>` + Retry button (re-render).
  - Controls: name search box (not saved), Search's filter selects/checkbox (saved), Stock/Top segmented switch, "Columns" `<details>` with checkboxes grouped by `STAT_GROUPS`.
  - Table inside `.scroll`: headers are buttons with `aria-sort`; first click on a new key uses `firstDir`, same key toggles. Columns: icon, tier, name (+ premium + played badge), class, nation, chosen stats in `STAT_ROWS` order, a `+` button (`data-act="compare"`, `data-config` = current config).
  - Row click (outside buttons) or Enter on the focused row → `ctx.go('#tank-<id>')`.
  - Count line `<shown> of <total> tanks`; empty → `No tank matches. Try fewer letters or clear a filter.`
  - Cells `formatStat(value, row.digits)`; unit in the header.
  - CSS: tier+name column `position: sticky; left: 0`; the table box scrolls horizontally, the page does not.
- [ ] **Step 4: Manual check** with Playwright against the host on sample data at 390×844 and 1280×800: sort toggles, nulls last, column toggle persists across reload, filter to zero rows, row opens tank page, no page-level horizontal scroll.
- [ ] **Step 5: Docs** — `CLAUDE.md` route list / README feature list mention "All tanks".
- [ ] **Step 6: Commit** `feat(app): all-tanks table view`.

### Task 3: Response compression

**Files:**
- Create: `src/WotCompanion.Web/Compression.cs`, test in `tests/WotCompanion.Tests/ServerTests.cs`
- Modify: `src/WotCompanion.Web/Program.cs`

**Interfaces:**
- Produces: `static class Compression { static IServiceCollection AddAppCompression(this IServiceCollection services); }` — Brotli + Gzip providers at `CompressionLevel.Fastest`, `EnableForHttps = true`, MIME types = defaults + `application/json`.

- [ ] **Step 1: Failing test** `Compression_Covers_Json_And_Https`: build `new ServiceCollection().AddAppCompression().BuildServiceProvider()`, read `IOptions<ResponseCompressionOptions>`: `EnableForHttps` true, `MimeTypes` contains `application/json`, `text/javascript`, `text/css`. Register in `Register()`. Run `dotnet run --project tests/WotCompanion.Tests Compression` → FAIL (build error).
- [ ] **Step 2: Implement** and call `builder.Services.AddAppCompression()` + `app.UseResponseCompression()` before the `/data` endpoint and static files.
- [ ] **Step 3: Run** the .NET tests → pass; manual `curl -sI -H 'Accept-Encoding: gzip' http://localhost:5080/data/nations/ussr.json` shows `Content-Encoding: gzip`.
- [ ] **Step 4: Commit** `feat(web): compress responses`.
