# WoT Companion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A claude.ai artifact app (search, tank page, tech tree, compare, spotting) fed by a JSON data bundle that the .NET `wot-export bundle` command builds from the Wargaming EU API, including the owner's played tanks.

**Architecture:** `WotCompanion.Core` gains API methods, a top-configuration selector and a `BundleBuilder` that writes `data/*.json`. The CLI exposes `bundle`. The front end is static files under `app/` (ES modules, no build step) published with `publish_files`; pure logic lives in `app/js/lib/` and is tested with `node --test`. Personal state uses the artifact `db` capability with a `localStorage` fallback.

**Tech Stack:** .NET 8 (no NuGet packages; nuget.org is unreachable from the build sandbox), System.Text.Json; vanilla JS ES modules; Node 22 built-in test runner.

**Spec:** `docs/superpowers/specs/2026-12-02-wot-companion-design.md`

## Global Constraints

- Server: Wargaming EU only; API base `https://api.worldoftanks.eu`. Account nickname default `<nickname>`.
- API throttle ≤ 8 requests/s (Standalone limit is 10/s per IP).
- Page CSP: no `fetch` to other hosts, no remote images; scripts only inline, own files, or cdnjs/jsdelivr/unpkg. No external libraries are planned.
- `publish_files`: ≤ 256 files and ≤ 64 MiB per call, ≤ 32 MiB per file; always `mode: "patch"` on republish.
- Bundle JSON: UTF-8, record fields camelCase, every file has `schemaVersion: 1`. Profile objects are stored **verbatim in the API's snake_case** (see Task 2) — the spec's field list in 5.3 names those fields.
- UI wording: "played", never "owned" or "researched". UI language English, metric units, `.` decimals.
- Every view shows data date (`manifest.generatedUtc`) and source.
- Layout must work at 360 px, 720 px, 1280 px; light and dark (`data-theme` on root, `light-dark()` colours); no page-level horizontal scroll.
- Spotting maths: `Spot = VR − (Camo/100 × CVSmove + Bush × CVSbush) × Retention × (VR − 50)`, clamped 50–445; CVSbush 1/0.85/0.8, CVSmove 1/0.9/0.875; consistent 0.875 for CVS 20 % moving (workbook H18 bug kept out).
- Compare holds at most 4 tanks. Top config rule: highest-tier module of each type; among top-tier guns the highest `damage[0] × penetration[0]` of `ammo[0]`.
- .NET tests: a package-free console test project (`tests/WotCompanion.Tests`, `dotnet run`), since xUnit can't be restored here.

## Review Focus

1. **Missing or null API fields** (SPGs, tanks with no turret traverse, empty `ammo`, null `view_range`): every view renders `–`, never `undefined`/`NaN`, never throws. → Task 7 (`formatStat`) and Task 10 tests.
2. **Account hidden or nickname not found**: bundle builds without `account.json`; app hides all played markers and the "only played" filter. → Task 4 and Task 9 tests.
3. **`db` unavailable (signed out / null)**: state falls back to `localStorage` and the page shows one line saying so. → Task 9 test.
4. **Diacritics and case in search** (`skoda` finds `Škoda T 50`, `t-34` finds `T-34-85`). → Tasks 7 and 9 tests.
5. **Bundle/page mismatch** (`schemaVersion` ≠ 1 or a nation file missing): page shows a clear message instead of a blank view. → Task 9 test.

---

## File Structure

```
src/WotCompanion.Core/
  WgApiClient.cs            (modify) handler injection, disk cache, new endpoints
  ApiModels.cs              (create) DTOs moved out of WgApiClient.cs + new ones
  TopConfigSelector.cs      (create) picks top module set + gun candidates
  Bundle/BundleModels.cs    (create) manifest/index/nation/account records
  Bundle/BundleBuilder.cs   (create) API → bundle objects, validation
  Bundle/BundleWriter.cs    (create) objects → files
  VehicleCatalog.cs         (delete) superseded by BundleBuilder
src/WotCompanion.Cli/Program.cs      (modify) add `bundle` command, keep `csv`
src/WotCompanion.Web/                (delete) retired per spec
tests/WotCompanion.Tests/            (create) console test harness + fixtures
  Fixtures/*.json                   canned API responses (2 nations, 8 tanks)
tools/mock_api.py                   (create) serves Fixtures over HTTP for manual runs
app/                                 artifact root (published as-is)
  index.html, app.css
  js/main.js, js/data.js, js/state.js, js/router.js
  js/views/{search,tank,tree,compare,spotting}.js
  js/lib/{spotting-math,stats,text,tree-layout,xp-path}.js
  data/  (generated; sample bundle committed for development)
app/test/*.test.js                   node --test
```

---

### Task 1: Repo, test harness, retire the local web app

**Files:**
- Create: `tests/WotCompanion.Tests/WotCompanion.Tests.csproj`, `tests/WotCompanion.Tests/Program.cs`, `tests/WotCompanion.Tests/TestKit.cs`, `nuget.config`
- Delete: `src/WotCompanion.Web/` (remove from `WotCompanion.sln`)

**Interfaces:**
- Produces: `TestKit.Test(string name, Func<Task> body)`, `TestKit.Equal<T>(T expected, T actual)`, `TestKit.True(bool, string)`, `TestKit.Throws<TEx>(Func<Task>)`; `Program` runs all registered tests, prints `PASS/FAIL name`, exits 1 on any failure. `FakeHandler : HttpMessageHandler` mapping URL path → fixture file name, recording requests.

- [ ] **Step 1:** `git init`, commit current tree as baseline (`chore: baseline`).
- [ ] **Step 2:** Add `nuget.config` with `<clear/>` package sources (restore works offline; no packages used).
- [ ] **Step 3:** Create the test project (references Core), `TestKit`, `FakeHandler`, and one smoke test `TestKit_Equal_Fails_On_Mismatch`.
- [ ] **Step 4:** Run `dotnet run --project tests/WotCompanion.Tests` → `1 passed, 0 failed`.
- [ ] **Step 5:** Delete `src/WotCompanion.Web`, `dotnet sln remove`, `dotnet build` → succeeds.
- [ ] **Step 6:** Commit `chore: test harness, retire local web app`.

### Task 2: API client — handler injection, disk cache, new endpoints

**Files:**
- Modify: `src/WotCompanion.Core/WgApiClient.cs`
- Create: `src/WotCompanion.Core/ApiModels.cs`, `tests/WotCompanion.Tests/Fixtures/` (vehicles p1/p2, modules, vehicleprofile ×N, account_list, account_tanks, account_list_empty), `tests/WotCompanion.Tests/ApiClientTests.cs`

**Interfaces:**
- Produces:
  - `WgApiClient(string baseUrl, string applicationId, int maxRequestsPerSecond = 8, HttpMessageHandler? handler = null, string? cacheDir = null)`
  - `Task<List<VehicleInfo>> GetAllVehiclesAsync(string language, CancellationToken ct)` — `VehicleInfo` adds `Tag`, `IsGift`, `IsWheeled`, `PriceCredit`, `PriceGold`, `NextTanks: Dictionary<long,int>?`, `PricesXp: Dictionary<long,int>?`, `ModulesTree: Dictionary<long, ModuleNode>?`, `Images: VehicleImages?`, and `DefaultProfileRaw: JsonObject?` (the untouched `default_profile`).
  - `ModuleNode { long ModuleId; string Name; string Type; bool IsDefault; int? PriceXp; int? PriceCredit; List<long>? NextModules; List<long>? NextTanks }`
  - `Task<Dictionary<long,int>> GetModuleTiersAsync(CancellationToken ct)` — `/wot/encyclopedia/modules/`, paged, `fields=module_id,tier`.
  - `Task<JsonObject?> GetVehicleProfileAsync(long tankId, ModuleSet modules, CancellationToken ct)` — returns the raw profile object; `null` when the API rejects the combination.
  - `record ModuleSet(long? TurretId, long? GunId, long? EngineId, long? SuspensionId, long? RadioId)`
  - `Task<long?> FindAccountIdAsync(string nickname, CancellationToken ct)` — `/wot/account/list/?search=…&type=exact`.
  - `Task<List<AccountTank>> GetAccountTanksAsync(long accountId, CancellationToken ct)` — `AccountTank(long TankId, int Battles, int Wins, int MarkOfMastery)`.
  - `Task<byte[]?> GetBytesAsync(string url, CancellationToken ct)` — for icons; `null` on 404.
  - Disk cache: when `cacheDir` is set, each successful response body is stored under `SHA256(url without application_id).json` and reused on the next run (resume).

- [ ] **Step 1: Failing tests** in `ApiClientTests.cs`:
  - `GetAllVehicles_Reads_All_Pages_And_TechTree_Fields` → 8 vehicles; T-34 `NextTanks` contains T-34-85 id with XP 30200 (fixture value); `ModulesTree` non-empty; `DefaultProfileRaw["turret"]["view_range"] == 350`.
  - `GetVehicleProfile_Returns_Null_On_Invalid_Combination` → fixture error 402 → `null`.
  - `FindAccountId_Exact_Match` → `<nickname>` → fixture id; `account_list_empty` → `null`.
  - `GetAccountTanks_Maps_Stats` → battles, wins, mark_of_mastery mapped.
  - `Cache_Second_Run_Makes_No_Requests` → two clients on same temp cacheDir; second records 0 requests.
  - `RateLimit_407_Retries` (existing behaviour, now via FakeHandler).
- [ ] **Step 2:** Run tests → the new ones fail (missing members).
- [ ] **Step 3:** Implement. Move DTOs to `ApiModels.cs`. `application_id` excluded from cache key so the key survives an app-id change.
- [ ] **Step 4:** Run tests → all pass.
- [ ] **Step 5:** Commit `feat(core): api client endpoints, cache, handler injection`.

### Task 3: Top configuration selector

**Files:**
- Create: `src/WotCompanion.Core/TopConfigSelector.cs`, `tests/WotCompanion.Tests/TopConfigSelectorTests.cs`

**Interfaces:**
- Consumes: `ModuleNode`, `ModuleSet` (Task 2).
- Produces:
  - `static ModuleSet TopModules(IReadOnlyDictionary<long, ModuleNode> tree, IReadOnlyDictionary<long,int> tiers)` — highest-tier module of each type (`vehicleTurret`, `vehicleGun`, `vehicleEngine`, `vehicleChassis`, `vehicleRadio`); ties → higher `PriceXp`.
  - `static IReadOnlyList<ModuleSet> GunCandidates(ModuleSet top, IReadOnlyDictionary<long, ModuleNode> tree, IReadOnlyDictionary<long,int> tiers)` — the top set once per gun, guns ordered by tier desc; includes guns one tier below the top gun (they may be the only ones fitting the top turret).
  - `static JsonObject PickBest(IEnumerable<(ModuleSet set, JsonObject profile)> ok)` — max gun tier, then max `ammo[0].damage[0] × ammo[0].penetration[0]`.

- [ ] **Step 1: Failing tests:** `TopModules_Picks_Highest_Tier_Per_Type`; `TopModules_Single_Config_Equals_Defaults` (premium fixture); `GunCandidates_Ordered_By_Tier_Desc_Includes_One_Tier_Below`; `PickBest_Prefers_Tier_Then_DamageTimesPen` (two tier-10 guns: 390×258 beats 320×300? → 100,620 vs 96,000 → first wins).
- [ ] **Step 2:** Run → fail.
- [ ] **Step 3:** Implement (pure functions, no I/O).
- [ ] **Step 4:** Run → pass.
- [ ] **Step 5:** Commit `feat(core): top configuration selector`.

### Task 4: Bundle builder, writer and validation

**Files:**
- Create: `src/WotCompanion.Core/Bundle/BundleModels.cs`, `BundleBuilder.cs`, `BundleWriter.cs`, `tests/WotCompanion.Tests/BundleTests.cs`
- Delete: `src/WotCompanion.Core/VehicleCatalog.cs` (update CLI `csv` command to build rows from `BundleBuilder` output)

**Interfaces:**
- Consumes: Tasks 2–3.
- Produces (JSON contract the front end relies on; `schemaVersion: 1` on every file):
  - `manifest.json`: `{ schemaVersion, region: "eu", sample: bool, generatedUtc, sources: { api: { fetchedUtc } , gameFiles: null }, tankCount, nations: ["ussr", …], hasAccount: bool }`
  - `index.json`: `{ schemaVersion, tanks: [ { id, tag, name, shortName, nation, tier, type, isPremium, isGift, isWheeled, priceCredit, priceGold, nextTanks: { "<id>": xp }, pricesXp: { "<parentId>": xp }, hasIcon, head: { hp, alpha, pen, viewRange } } ] }` — `head` from the top profile.
  - `nations/<nation>.json`: `{ schemaVersion, nation, tanks: { "<id>": { modulesTree: { "<moduleId>": { name, type, tier, isDefault, priceXp, priceCredit, nextModules, nextTanks } }, profiles: { stock: <raw default_profile>, top: <raw profile> }, altGuns: [ { gunId, name, tier, profile: <raw> } ], extra: null } } }`
  - `account.json` (only when found): `{ schemaVersion, nickname, accountId, fetchedUtc, tanks: { "<id>": { battles, wins, markOfMastery } } }`
  - `icons.json`: `{ schemaVersion, icons: { "<id>": "data:image/png;base64,…" } }` (spec left the sprite format to the builder; a data-URI map needs no .NET image library).
  - `BundleBuilder(WgApiClient api, BundleOptions options)`; `BundleOptions(string? Nickname, string Language = "en", bool Icons = true, bool Sample = false, IProgress<string>? Progress = null)`; `Task<Bundle> BuildAsync(CancellationToken)`; `Bundle` holds the five documents above.
  - `static IReadOnlyList<string> BundleValidator.Validate(Bundle b, int apiTotal)` → list of problems (empty = valid): tank count ≠ `apiTotal`; a `nextTanks`/`pricesXp` id not in index; a tank without `profiles.stock`.
  - `BundleWriter.Write(Bundle b, string outDir)` → writes `manifest.json`, `index.json`, `nations/*.json`, `account.json` (if any), `icons.json`; deletes stale `nations/*.json` not in the bundle.

- [ ] **Step 1: Failing tests:**
  - `Build_From_Fixtures_Produces_All_Documents` → 8 tanks, 2 nation docs, account with T-34 battles from fixture.
  - `Build_Top_Uses_Best_Gun_And_AltGuns_Listed`.
  - `Build_Without_Account_When_Nickname_Not_Found` → `account == null`, `manifest.hasAccount == false`. *(Review Focus 2)*
  - `Validate_Reports_Dangling_NextTank_And_Count_Mismatch`.
  - `Writer_Output_Roundtrips_And_Removes_Stale_Nation_File`.
- [ ] **Step 2:** Run → fail.
- [ ] **Step 3:** Implement. Requests: all vehicles; module tiers; per tank with >1 module of any type, one profile per gun candidate (stop at first success for the top gun tier, keep others as `altGuns` only if same top turret accepts them); account lookup + tanks; icons from `images.small_icon` (skip on failure, `hasIcon: false`). Report progress every 25 tanks.
- [ ] **Step 4:** Run → pass.
- [ ] **Step 5:** Commit `feat(core): data bundle builder and writer`.

### Task 5: CLI `bundle` command, mock API, sample bundle

**Files:**
- Modify: `src/WotCompanion.Cli/Program.cs`
- Create: `tools/mock_api.py`, `app/data/` (sample bundle generated from fixtures), `README.md` (rewrite)

**Interfaces:**
- Produces: `wot-export bundle --app-id <id> [--account <nickname>] [--out ./bundle] [--cache ./.wgcache] [--no-icons] [--base-url <url>] [--sample]` (`--sample` sets `manifest.sample = true`); exit 0 valid, 3 when `BundleValidator` reports problems (files still written, problems printed). `wot-export csv …` keeps the old options.

- [ ] **Step 1:** `tools/mock_api.py <fixturesDir> <port>` serves the Task 2 fixtures by path + query (`page_no`, `tank_id`, `gun_id`, `search`).
- [ ] **Step 2:** Implement the command; argument parsing errors → usage + exit 1.
- [ ] **Step 3:** Verify: start mock, run `bundle --base-url http://127.0.0.1:8765 --sample --out app/data` → exit 0, prints `8 tanks, 2 nations, account: <nickname>`; run again → `0 API requests (cache)`.
- [ ] **Step 4:** README: data refresh workflow from spec 5.6, CLI usage, test commands.
- [ ] **Step 5:** Commit `feat(cli): bundle command, mock api, sample data`.

### Task 6: Spotting maths module

**Files:**
- Create: `app/js/lib/spotting-math.js`, `app/test/spotting-math.test.js`, `app/test/fixtures/workbook-extended.json` (the 72 cached cells + inputs extracted from the workbook)

**Interfaces:**
- Produces: `export const CVS` (`[{name,bush,move}]` ×3), `export const BUSH` (`[0.8,0.5,0.25,0]`), `export function spot(vr, camo, camoFired, bush, cvs, moving, fire) -> number` (fire: 0 not firing, 1 fired 15 m behind bush, 2 fired in bush), `export function unspottedKillRange(velocity) -> number|null` (null when < 51).

- [ ] **Step 1: Failing test** `matches workbook except documented H18 cells`: 70 cells equal within 1e-6; the two moving/CVS20/fire=2 cells at bush 0.8 and 0.5 equal `422.374615…`.
- [ ] **Step 2:** `node --test app/test` → fail.
- [ ] **Step 3:** Port `spot` from the retired page.
- [ ] **Step 4:** Run → pass.
- [ ] **Step 5:** Commit `feat(app): spotting maths with workbook test`.

### Task 7: Text and stats helpers

**Files:**
- Create: `app/js/lib/text.js`, `app/js/lib/stats.js`, `app/test/text.test.js`, `app/test/stats.test.js`

**Interfaces:**
- Produces:
  - `text.js`: `fold(s) -> string` (NFD, strip combining marks, lower-case, drop `-`/space/`.`), `escapeHtml(s)`, `formatStat(value, digits=0, unit='') -> string` (`–` for null/undefined/NaN).
  - `stats.js`: `STAT_ROWS` — ordered `[{key, label, group, unit, better: 'high'|'low', get(profile, tank) }]` covering spec 5.4 sections (alpha, pen ×3 shells, DPM, reload, aim time, dispersion, depression/elevation, HP, hull & turret armour ×3, speed fwd/back, P/W, hull & turret traverse, view range, signal range, camo when `extra` present); `derived.dpm(profile)` = `ammo[0].damage[0] × fire_rate`; `derived.powerToWeight(profile)` = `engine.power / weight × 1000` (hp/t); `bestIndex(values, better) -> number[]` (indices of best non-null values; empty when < 2 non-null).

- [ ] **Step 1: Failing tests:** `fold('Škoda T 50') === 'skodat50'`; `fold('T-34-85').includes(fold('t-34'))`; `formatStat(null) === '–'`; `formatStat(NaN) === '–'`; `dpm` for fixture profile = expected; `bestIndex([7.2, 6.9, null], 'low')` → `[1]`; `bestIndex([null, 5], 'high')` → `[]`; every `STAT_ROWS.get` returns null (not throws) on `{}`. *(Review Focus 1, 4)*
- [ ] **Step 2:** Run → fail.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run → pass.
- [ ] **Step 5:** Commit `feat(app): text and stats helpers`.

### Task 8: Tech-tree layout and XP-to-target

**Files:**
- Create: `app/js/lib/tree-layout.js`, `app/js/lib/xp-path.js`, `app/test/tree-layout.test.js`, `app/test/xp-path.test.js`

**Interfaces:**
- Consumes: `index.json` tank records (Task 4).
- Produces:
  - `layoutNation(tanks) -> { nodes: [{id, tier, row}], edges: [{from, to, xp}], others: [ids of premium/gift/unconnected tanks] }` — layered by tier; row assignment: DFS from tier-I roots in `nextTanks` order, a child inherits its parent's row when free, otherwise the next free row; no two nodes share (tier,row).
  - `xpToTarget(targetId, tanksById, nationTree, playedIds) -> { path: [ids], tankXp, moduleXp, start: id|null }` — cheapest path by tank XP from any played tank of that nation (or from tier-I roots when none) to target; `moduleXp` = sum of non-default module `priceXp` for every tank on the path *before* the target that is needed to unlock the next (modules whose `nextTanks` include the next tank, plus their prerequisite chain). Upper bound; label in UI.

- [ ] **Step 1: Failing tests** on a hand-made 6-tank nation (two lines splitting at tier III): unique (tier,row) per node; children of a single-child parent share its row; premium goes to `others`; `xpToTarget` from played tier-II picks the cheaper branch, sums tank XP correctly, and `start === null` with no played tanks.
- [ ] **Step 2:** Run → fail.
- [ ] **Step 3:** Implement (Dijkstra over `nextTanks` with `pricesXp` weights for path; module chain via `nextModules` reverse lookup).
- [ ] **Step 4:** Run → pass.
- [ ] **Step 5:** Commit `feat(app): tech tree layout and xp-to-target`.

### Task 9: App shell — data, state, router, search

**Files:**
- Create: `app/index.html`, `app/app.css`, `app/js/main.js`, `app/js/data.js`, `app/js/state.js`, `app/js/router.js`, `app/js/views/search.js`, `app/test/data.test.js`, `app/test/state.test.js`, `app/test/search.test.js`

**Interfaces:**
- Produces:
  - `data.js`: `loadCore(fetchFn=fetch) -> {manifest, index, account|null, icons}` (throws `BundleError` with a user message when `schemaVersion !== 1` or a file is missing); `loadNation(nation, fetchFn) -> nationDoc` (memoised); `tankById(id)`.
  - `state.js`: `createState(dbProvider, storage=localStorage) -> { ready: Promise, mode: 'db'|'local', get(key), set(key, value), onChange(fn) }`; keys: `favourites`, `compare`, `recent`, `camo/<tankId>`, `spotting`, stored under the private path `data/users/<await user.id()>/`. Uses `claude.use("db")` and `claude.use("user")`; `null` or error → `mode: 'local'`.
  - `router.js`: `route() -> {view, arg}` for `#`, `#tank-<id>`, `#tree-<nation>`, `#compare`, `#spotting`; unknown hash → search.
  - `search.js`: `searchTanks(query, filters, index, playedIds) -> tanks[]` (uses `fold`; filters tier/nation/type/premium/playedOnly; max 50, sorted tier desc then name); `renderSearch(root, ctx)` — empty query shows favourites, recently viewed (last 10) and played tanks by battles; every result row has "Compare" and "As enemy" buttons.
- Page: header with nav (Search, Trees, Compare, Spotting), data line `N tanks · data <date> · EU`, a banner when `manifest.sample` is true, state-mode line when local.

- [ ] **Step 1: Failing tests:** `loadCore rejects schemaVersion 2 with readable message` *(Review Focus 5)*; `loadCore without account.json returns account null`; `createState falls back to local when db provider returns null` *(Review Focus 3)*; `searchTanks('skoda')` finds Škoda; `playedOnly` with empty played set returns []; router parses all five routes. *(Review Focus 2, 4)*
- [ ] **Step 2:** Run → fail.
- [ ] **Step 3:** Implement; `index.html` loads `js/main.js` as `type="module"`; follow the artifact design rules (style comment block, `light-dark()` palette — keep the spotting page's olive/khaki/flare look).
- [ ] **Step 4:** Run → pass; serve `app/` with `python3 -m http.server`, open in headless Chrome: search "t-34" lists T-34 and T-34-85, Enter opens `#tank-<id>`, no console errors.
- [ ] **Step 5:** Commit `feat(app): shell, data, state, search`.

### Task 10: Tank page

**Files:**
- Create: `app/js/views/tank.js`, `app/test/tank.test.js`

**Interfaces:**
- Consumes: `STAT_ROWS`, `formatStat` (Task 7); `loadNation` (Task 9); state keys.
- Produces: `renderTank(root, ctx, tankId)`; `tankSections(tank, nationRecord, config) -> [{group, rows:[{label, value}]}]` (pure, tested).

- [ ] **Step 1: Failing tests:** `tankSections` for fixture SPG with null `view_range` returns `–` there and no `undefined` anywhere in output *(Review Focus 1)*; stock vs top differ for T-34 gun; premium returns identical stock/top.
- [ ] **Step 2:** Run → fail.
- [ ] **Step 3:** Implement page: header (icon, name, tier, nation, class, price, played record when account has it), Stock/Top toggle, sections, alt guns, modules tree with XP, line links, actions (compare, enemy, my tank, favourite, open in tree).
- [ ] **Step 4:** Run tests → pass; headless check at 360 px and 1280 px, no horizontal scroll, no console errors.
- [ ] **Step 5:** Commit `feat(app): tank page`.

### Task 11: Tech tree view

**Files:**
- Create: `app/js/views/tree.js`

**Interfaces:**
- Consumes: `layoutNation`, `xpToTarget` (Task 8); account played ids.

- [ ] **Step 1:** Render nation switcher, tier columns (from data), nodes absolutely positioned in a scroll container, SVG edges with XP labels, played markers, `others` grid by tier below.
- [ ] **Step 2:** Target picker: click "Set target" on a node → highlight path, panel shows tank XP, module XP, start tank, "upper bound" note.
- [ ] **Step 3:** Headless check: sample nation renders all nodes, no overlapping nodes (assert unique positions in the DOM), page width at 360 px equals viewport (only the tree scrolls).
- [ ] **Step 4:** Commit `feat(app): tech tree view`.

### Task 12: Compare view

**Files:**
- Create: `app/js/views/compare.js`, `app/test/compare.test.js`

**Interfaces:**
- Produces: `compareTable(entries, nationDocs) -> {columns, groups:[{group, rows:[{label, cells:[{text, best}]}]}]}` (pure).

- [ ] **Step 1: Failing tests:** best marked per row with direction; a fifth add is refused (max 4); rows where all values are null are dropped.
- [ ] **Step 2:** Run → fail.
- [ ] **Step 3:** Implement view: per-column Stock/Top toggle, remove, quick-add from search and from played tanks; list stored in state `compare`.
- [ ] **Step 4:** Run → pass; headless check at 360 px (table scrolls inside `.scroll`).
- [ ] **Step 5:** Commit `feat(app): compare view`.

### Task 13: Spotting view

**Files:**
- Create: `app/js/views/spotting.js`

**Interfaces:**
- Consumes: `spot`, `CVS`, `BUSH`, `unspottedKillRange` (Task 6); state `camo/<id>`, `spotting`.

- [ ] **Step 1:** Port the retired calculator UI (range card, full tables, kill range) into the view, using `spot`.
- [ ] **Step 2:** Enemy picker → view range (top default, stock toggle). My-tank picker → camo from `extra` (phase 2) else `camo/<id>` else empty with tanks.gg hint; edits saved to `camo/<id>`.
- [ ] **Step 3:** Headless check: pick T-34 as enemy → view range 350 (fixture top) ; enter camo, reload page → values restored (local mode).
- [ ] **Step 4:** Commit `feat(app): spotting view`.

### Task 14: Publish and verify

**Files:** none new (publishes `app/`).

- [ ] **Step 1:** `node --test app/test` and `dotnet run --project tests/WotCompanion.Tests` → all pass.
- [ ] **Step 2:** Publish `app/` with `publish_files` (title "WoT Companion", icon "tank"); then `declare_capabilities` `{db:{}, user:{}}`.
- [ ] **Step 3:** Open the artifact; check search, tank, tree, compare, spotting; confirm the sample-data banner (manifest from fixtures says `sample: true` → page shows "Sample data — run wot-export bundle").
- [ ] **Step 4:** Commit `chore: publish v1 with sample data`; hand the owner the run command for real data.
