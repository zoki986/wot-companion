# Public tank data and player lookup Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The host rebuilds tank data by itself once a day for everyone, and any visitor can look up an EU nickname to see that player's played tanks.

**Architecture:** WotCompanion.Core gets a shared request throttle and a hidden-aware account call. WotCompanion.Web gets a persisted run record + pure start policy, a versioned bundle store with a quality gate, a hosted scheduler, and a cached, rate-limited `/api/player`. The page gains a `player.js` module and a top-bar nickname control that fills `core.account` / `core.played` as `account.json` did.

**Tech Stack:** .NET 10 (shared framework only: `TimeProvider`, `System.Threading.RateLimiting`, `BackgroundService`), TestKit console runner; vanilla ES modules, `node --test`.

**Spec:** `docs/superpowers/specs/2026-12-03-public-data-and-player-lookup-design.md`

## Global Constraints

- No NuGet packages; .NET 10; front end vanilla ES modules, no external scripts.
- Tests first. .NET tests registered in `tests/WotCompanion.Tests/Program.cs`; JS in `app/test/*.test.js`.
- Values from data are text (`escapeHtml` / `textContent`); missing numbers render `–`.
- No personal data in the repo; fixtures use `sample_player` (account id `500123456`).
- Wording: "played", never "owned" or "researched".
- Thresholds live in one place: `RefreshPolicy` constants (24 h data age, 6 h backoff, 3 attempts, 1 h check) and `PlayerService` constants (30 min found, 5 min not found, 2,000 entries, 20 misses/min/IP), quality gate (98 % count, 1 % missing stock).
- All host → Wargaming traffic shares one throttle at 8 requests/s.

## Review Focus

1. Visitor changes the nickname while an earlier lookup is still in flight → only the latest answer is shown (test in Task 6).
2. Lookup with different letter case (`SAMPLE_PLAYER`) → one cache entry, response spelled as Wargaming spells it (Task 5).
3. F1 recycles the app mid-refresh again and again → after 3 attempts the scheduler waits 6 h instead of burning the CPU quota (Task 2).
4. A saved nickname that no longer exists, or Wargaming down at page load → the page still renders all tank data, with a message by the player control and no played markers (Task 6).
5. First deploy of this code onto an App Service that already has today's flat bundle in `DataDir` → treated as no bundle, a refresh starts, the flat files are not served (Task 3).

---

### Task 1: Shared throttle and hidden-aware account tanks (Core)

**Files:**
- Create: `src/WotCompanion.Core/RequestThrottle.cs`
- Modify: `src/WotCompanion.Core/WgApiClient.cs`, `src/WotCompanion.Core/Bundle/BundleBuilder.cs:109-125`
- Test: `tests/WotCompanion.Tests/ApiClientTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class RequestThrottle(int maxRequestsPerSecond) : IDisposable { Task WaitAsync(CancellationToken ct); }` — the logic now in `WgApiClient.ThrottleAsync`.
  - `WgApiClient(string baseUrl, string applicationId, int maxRequestsPerSecond = 8, HttpMessageHandler? handler = null, string? cacheDir = null, RequestThrottle? throttle = null)` — uses `throttle` when given (not disposed by the client), else owns its own.
  - `Task<List<AccountTank>?> GetAccountTanksAsync(long accountId, CancellationToken ct)` — `null` when the API returns `null` for the account (hidden), list otherwise (may be empty).
  - `Task<AccountMatch?> FindAccountAsync(string nickname, CancellationToken ct)` with `public sealed record AccountMatch(long AccountId, string Nickname)` — exact, case-insensitive match, Wargaming's spelling. `FindAccountIdAsync` stays as a wrapper.

- [ ] **Step 1: Failing tests** in `ApiClientTests.Register()`:
  - `Account_Tanks_Hidden_Is_Null`: `Standard(accountHidden: true)` → `GetAccountTanksAsync(AccountId)` is `null`; `Standard()` → count equals the fixture's tank count (not null).
  - `Find_Account_Returns_Wargaming_Spelling`: `FindAccountAsync("SAMPLE_PLAYER")` → `AccountId == 500123456`, `Nickname == "sample_player"` (add a `FakeHandler` map for `("search","SAMPLE_PLAYER")` → `account_list.json` in the test); `"nobody"` → `null`.
  - `Shared_Throttle_Spaces_Two_Clients`: one `RequestThrottle(5)`, two clients on `Standard()`; 4 `FindAccountAsync` calls alternating clients take ≥ 550 ms total.
- [ ] **Step 2: Run** `dotnet run --project tests/WotCompanion.Tests Account` → build error (missing members).
- [ ] **Step 3: Implement**; `BundleBuilder.AccountAsync` treats `null` as hidden (same message as today), empty list as "0 played tanks".
- [ ] **Step 4: Run** `dotnet run --project tests/WotCompanion.Tests` → all pass (incl. `Build_Without_Account_When_Profile_Hidden`).
- [ ] **Step 5: Commit** `feat(core): shared request throttle; tell hidden accounts from empty ones`.

### Task 2: Run record and start policy (Web)

**Files:**
- Create: `src/WotCompanion.Web/RefreshPolicy.cs`
- Test: `tests/WotCompanion.Tests/RefreshPolicyTests.cs` (register in `Program.cs`)

**Interfaces:**
- Produces:
  - `public enum RunOutcome { Running, Ok, Failed, Held }`
  - `public sealed record RunRecord(DateTime StartedUtc, DateTime? EndedUtc, RunOutcome Outcome, int Attempts)`
  - `public sealed class RunRecordStore(string path) { RunRecord? Load(); void Save(RunRecord r); }` — JSON, temp-file + replace; corrupt or missing file → `null`.
  - `public static class RefreshPolicy` with `DataMaxAge = 24h`, `Backoff = 6h`, `MaxAttempts = 3`, `CheckInterval = 1h`, and `static bool ShouldStart(DateTime nowUtc, bool configured, bool running, DateTime? dataGeneratedUtc, RunRecord? last)`.
    - false when `!configured || running`; false when data exists and `now - dataGeneratedUtc < 24h`;
    - backoff applies when `last.Outcome is Failed or Held` (from `EndedUtc`), or `last.Attempts >= 3` and outcome isn't `Ok` (from `EndedUtc ?? StartedUtc`): false until 6 h have passed;
    - a `Running` record with `Attempts < 3` (died mid-run) → true.
  - `static RunRecord Begin(RunRecord? last, DateTime nowUtc)` → `Running`, `Attempts = last is { Outcome: not RunOutcome.Ok } ? last.Attempts + 1 : 1`.
  - `static RunRecord End(RunRecord current, DateTime nowUtc, RunOutcome outcome)` → `Ok` resets `Attempts` to 0.

- [ ] **Step 1: Failing tests** (`now = 2026-12-03T12:00Z`):
  - `Policy_Starts_When_No_Bundle` (`dataGeneratedUtc: null, last: null` → true); `Policy_Not_Configured_Or_Running` → false.
  - `Policy_Data_Age`: 23 h old → false; 24 h → true.
  - `Policy_Failed_Backs_Off_Six_Hours`: `Failed` ended 5 h ago → false; 7 h ago → true; same for `Held`.
  - `Policy_Died_Run_Resumes_Then_Backs_Off`: `Running` started 1 h ago, `Attempts 2` → true; `Attempts 3` → false; `Attempts 3` started 7 h ago → true.
  - `Policy_Begin_End_Counts_Attempts`: `Begin(null)` → 1; `Begin(Running a=1)` → 2; `End(.., Ok).Attempts` → 0; `Begin(Ok)` → 1.
  - `RunRecordStore_Roundtrip_And_Corrupt`: save/load equal; file `"{bad"` → `null`.
- [ ] **Step 2: Run** `dotnet run --project tests/WotCompanion.Tests Policy` → build error.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the full .NET suite → pass.
- [ ] **Step 5: Commit** `feat(web): refresh start policy and persisted run record`.

### Task 3: Versioned bundle store, per-run cache, quality gate (Web)

**Files:**
- Create: `src/WotCompanion.Web/BundleStore.cs`, `src/WotCompanion.Web/BundleQuality.cs`
- Modify: `src/WotCompanion.Web/RefreshService.cs`, `src/WotCompanion.Web/Program.cs` (`/data` endpoint, `/api/status`), `src/WotCompanion.Web/WargamingSettings.cs` (remove `Account`), `appsettings.json` (remove `Account`)
- Test: `tests/WotCompanion.Tests/ServerTests.cs`

**Interfaces:**
- Consumes: Task 1 `RequestThrottle`, Task 2 `RunRecordStore`, `RefreshPolicy.Begin/End`, `RunOutcome`.
- Produces:
  - `public sealed class BundleStore(string dataDir)`: `string? CurrentDir` (folder named by `current.txt`, only if it has `manifest.json`), `bool HasBundle`, `DateTime? GeneratedUtc` (from current manifest), `string NewVersionDir(DateTime nowUtc)` (`yyyyMMdd-HHmmss`, created), `void Publish(string versionDir)` (temp file + replace `current.txt`; then delete version folders other than the new and the previous one, ignoring `IOException`/`UnauthorizedAccessException`).
  - `public static class BundleQuality { static (bool Servable, IReadOnlyList<string> Problems) Check(Bundle b, int apiTotal); }` — not servable when `tanks < 0.98 × apiTotal` or tanks without stock profile `> 1 %` of tanks; problems from `BundleValidator.Validate` always returned.
  - `RefreshService(WargamingSettings settings, BundleStore store, RunRecordStore runs, RequestThrottle throttle, TimeProvider time, Func<HttpMessageHandler?>? handlerFactory = null, ILogger<RefreshService>? logger = null)`; keeps `Start()`, `Status`, `Current`, `Configured`; `HasBundle` delegates to the store. Each run: `runs.Save(Begin(...))`; cache dir `CacheDir/run` (deleted first when its oldest file is ≥ 24 h old); build without account (`BundleOptions(Nickname: null, …)`); `BundleQuality.Check`; servable → write to `store.NewVersionDir`, `Publish`, delete `CacheDir/run`, outcome `Ok`; not servable → `Held` (status `Error` = "held back: …"); exception → `Failed`. Logs duration, `api.NetworkRequests`, CPU (`Process.GetCurrentProcess().TotalProcessorTime` delta).
  - `/data/{path}` serves from `store.CurrentDir` else the sample; `account.json` gets no special rule. `/api/status` adds `dataAgeHours` (rounded to 0.1, null without bundle).

- [ ] **Step 1: Failing tests** (replace `Refresh_Builds_Bundle_Into_DataDir`; adapt the other `Refresh_*` tests to the new constructor with a fake `public sealed class FixedTime(DateTimeOffset now) : TimeProvider` in TestKit: `GetUtcNow()` returns the current value, `Advance(TimeSpan)` moves it):
  - `Refresh_Publishes_Version_Folder`: after a run `current.txt` names a folder with `manifest.json` and `nations/ussr.json`; `HasBundle`; `GeneratedUtc` set; no `account.json` in it; run record `Ok`, `Attempts 0`; `CacheDir/run` gone.
  - `Refresh_Second_Run_Refetches`: two runs on one handler → the handler's `Requests.Count` after run 2 is at least double that after run 1.
  - `Refresh_Drops_Old_Run_Cache`: put `stale.json` in `CacheDir/run` with `LastWriteTimeUtc` = now − 25 h; start a run on a `GatedHandler` → while it waits, `stale.json` is already gone; put `young.json` (now − 1 h) in a fresh setup → still there while the gated run waits.
  - `Quality_Gate`: `BundleQuality.Check` on a bundle built from `Standard()` with `apiTotal` 8 → servable; same bundle with the index cut to 7 tanks → not servable (7 < 7.84); a bundle where 1 of 8 tanks has `Profiles.Stock = null` → not servable. `Refresh_Api_Failure_Is_Reported_Not_Thrown` additionally asserts run outcome `Failed` and `HasBundle` false.
  - `Store_Ignores_Flat_Legacy_Bundle`: `DataDir/manifest.json` present but no `current.txt` → `HasBundle` false, `CurrentDir` null.
  - `Store_Keeps_Previous_Version_Only`: publish three versions → two folders remain (newest two).
- [ ] **Step 2: Run** `dotnet run --project tests/WotCompanion.Tests` → build errors / failures.
- [ ] **Step 3: Implement**; wire `BundleStore`, `RunRecordStore` (path `HostPaths` of `App_Data/refresh-run.json`, i.e. next to `StateFile`), one `RequestThrottle(8)` and `TimeProvider.System` as singletons in `Program.cs`.
- [ ] **Step 4: Run** full .NET suite → pass. Manual: host against `tools/mock_api.py`, press **Update data**, `curl /data/manifest.json` shows `"sample":false`, `curl /api/status` shows `dataAgeHours`.
- [ ] **Step 5: Commit** `feat(web): versioned bundles, fresh data per refresh, quality gate`.

### Task 4: Daily scheduler (Web)

**Files:**
- Create: `src/WotCompanion.Web/RefreshScheduler.cs`
- Modify: `src/WotCompanion.Web/Program.cs` (`AddHostedService`), `/api/status` (`nextCheckUtc`)
- Test: `tests/WotCompanion.Tests/ServerTests.cs`

**Interfaces:**
- Consumes: Task 2 `RefreshPolicy.ShouldStart`, `CheckInterval`; Task 3 `RefreshService`, `BundleStore.GeneratedUtc`, `RunRecordStore.Load()`.
- Produces: `public sealed class RefreshScheduler(RefreshService refresh, BundleStore store, RunRecordStore runs, TimeProvider time, ILogger<RefreshScheduler>? logger = null) : BackgroundService` with `public bool Tick()` (one decision: calls `refresh.Start()` when `ShouldStart` → returns whether it started) and `DateTime? NextCheckUtc`. `ExecuteAsync`: waits for `IHostApplicationLifetime.ApplicationStarted` (inject `IHostApplicationLifetime`), `Tick()`, then `Tick()` every `CheckInterval` via `PeriodicTimer` on `time`.

- [ ] **Step 1: Failing tests**:
  - `Scheduler_Starts_Without_Bundle`: fresh dirs, `Tick()` → true and a run completes (`await refresh.Current`) → `store.HasBundle`.
  - `Scheduler_Skips_Fresh_Data_Then_Runs_After_A_Day`: after that run, `Tick()` → false; advance `FixedTime` by 24 h → `Tick()` → true.
  - `Scheduler_Backs_Off_After_Failure`: handler that 404s → run ends `Failed`; `Tick()` at +1 h → false; at +7 h → true.
- [ ] **Step 2: Run** `dotnet run --project tests/WotCompanion.Tests Scheduler` → build error.
- [ ] **Step 3: Implement** and register with `builder.Services.AddHostedService(sp => sp.GetRequiredService<RefreshScheduler>())` after adding it as a singleton.
- [ ] **Step 4: Run** full suite → pass. Manual: start the host against the mock API with an empty `App_Data` → log shows a refresh starting by itself; `/data/manifest.json` becomes non-sample without pressing anything.
- [ ] **Step 5: Commit** `feat(web): rebuild tank data once a day by itself`.

### Task 5: Player lookup endpoint (Web)

**Files:**
- Create: `src/WotCompanion.Web/PlayerService.cs`, `src/WotCompanion.Web/ClientIp.cs`
- Modify: `src/WotCompanion.Web/Program.cs`
- Test: `tests/WotCompanion.Tests/PlayerTests.cs` (register)

**Interfaces:**
- Consumes: Task 1 `FindAccountAsync`, `GetAccountTanksAsync` (nullable), shared `RequestThrottle`.
- Produces:
  - `public sealed record PlayerTank(int Battles, int Wins, int MarkOfMastery)` and `public sealed record PlayerDoc(string Nickname, long AccountId, DateTime FetchedUtc, bool Hidden, IReadOnlyDictionary<string, PlayerTank> Tanks)` → JSON camelCase `{nickname, accountId, fetchedUtc, hidden, tanks:{id:{battles,wins,markOfMastery}}}`.
  - `public enum PlayerStatus { Found, NotFound, Invalid, NotConfigured, Unavailable }`; `public sealed record PlayerResult(PlayerStatus Status, PlayerDoc? Player, string? Error, bool FromCache)`.
  - `public sealed class PlayerService(WargamingSettings settings, RequestThrottle throttle, TimeProvider time, Func<HttpMessageHandler?>? handlerFactory = null)`: `Task<PlayerResult> LookupAsync(string? name, CancellationToken ct)`; `static bool IsValidNickname(string? name)` (`^[A-Za-z0-9_]{3,24}$`); constants `FoundTtl = 30 min`, `NotFoundTtl = 5 min`, `MaxEntries = 2000`. Cache key = lower-cased name; `WgApiException`/`HttpRequestException` → `Unavailable` (not cached).
  - `public static class ClientIp { static string Of(string? forwardedFor, string? remoteIp, bool onAppService); }` — on App Service the last `X-Forwarded-For` entry with any `:port` stripped (IPv6 in brackets kept), else `remoteIp ?? "unknown"`.
  - Endpoint `GET /api/player?name=`: `Invalid` → 400, `NotFound` → 404, `NotConfigured` → 503, `Unavailable` → 502 (all `{ "error": "…" }`), `Found` → 200 `PlayerDoc`. Rate limit: a `PartitionedRateLimiter<string>` (`FixedWindowRateLimiter`, 20 permits / 1 min, no queue) keyed by `ClientIp.Of(...)`, acquired only when the service would miss the cache (`PlayerService.IsCached(name)`), 429 with `Retry-After` seconds when denied. `onAppService` = `WEBSITE_SITE_NAME` set.

- [ ] **Step 1: Failing tests** (fake time, `Standard()` / `Standard(accountHidden: true)`):
  - `Player_Invalid_Names`: `""`, `"ab"`, `"a b"`, `"x".PadRight(25,'x')`, `"<script>"` → `Invalid`, no HTTP requests.
  - `Player_Found_With_Tanks`: `"sample_player"` → `Found`, `Tanks["1"].Battles == 85`, `Hidden == false`.
  - `Player_Case_Insensitive_Cached`: `"SAMPLE_PLAYER"` (map that search) then `"sample_player"` → second `FromCache`, `Player.Nickname == "sample_player"`, request count unchanged.
  - `Player_Cache_Expires`: +31 min → not `FromCache`.
  - `Player_Hidden`: hidden fixture → `Found`, `Hidden == true`, `Tanks` empty.
  - `Player_Not_Found_Cached_Five_Minutes`: `"nobody"` → `NotFound`; again at +4 min → from cache; at +6 min → new request.
  - `Player_Unavailable_Not_Cached`: `new FakeHandler()` (404s) → `Unavailable`; second call makes a new request.
  - `Player_Not_Configured`: empty app id → `NotConfigured`.
  - `ClientIp_Forwarded`: `("1.2.3.4:5678", "10.0.0.1", true)` → `"1.2.3.4"`; `("5.6.7.8, 1.2.3.4", …, true)` → `"1.2.3.4"`; `("[2001:db8::1]:443", …, true)` → `"[2001:db8::1]"`; `(…, "10.0.0.1", false)` → `"10.0.0.1"`; `(null, null, true)` → `"unknown"`.
- [ ] **Step 2: Run** `dotnet run --project tests/WotCompanion.Tests Player` → build error.
- [ ] **Step 3: Implement** and map the endpoint; `PlayerService` singleton sharing the `RequestThrottle` with `RefreshService`.
- [ ] **Step 4: Run** full suite → pass. Manual (mock API): `curl '/api/player?name=sample_player'` → 200 with tanks; `name=nobody` → 404; `name=a b` → 400; 21 different unknown names in a minute → the 21st is 429 with `Retry-After`.
- [ ] **Step 5: Docs** — `README.md` (Azure settings: `WG_APP_ID` required, daily refresh, no first-run button step, `/api/player` in the endpoint table, `account.json` no longer from the host), `CLAUDE.md` (access model: owner-only = manual refresh and server state; `/api/player` public; refresh is daily).
- [ ] **Step 6: Commit** `feat(web): public player lookup`.

### Task 6: Nickname control in the page (front end)

**Files:**
- Create: `app/js/player.js`, `app/test/player.test.js`
- Modify: `app/js/main.js`, `app/index.html` (player box in the top bar), `app/app.css`, `app/js/views/search.js`, `app/js/views/tank.js`, `app/js/views/tree.js`, `app/js/views/compare.js` (wording)

**Interfaces:**
- Consumes: Task 5 endpoint and its status codes.
- Produces (`app/js/player.js`):
  - `normalizeNickname(s) → string` (trimmed) and `isValidNickname(s) → boolean` (`/^[A-Za-z0-9_]{3,24}$/`).
  - `async lookupPlayer(name, fetchFn) → { ok: true, account } | { ok: false, message }` where `account` = `{ nickname, accountId, fetchedUtc, hidden, tanks }`. Messages: 404 `No EU player named <name>.`; 400 `That isn't a valid nickname (3–24 letters, digits or _).`; 429 `Too many lookups. Try again in <Retry-After> s.`; 502/503/network `Player lookup isn't available right now.`; `hidden: true` → `ok: true` plus `message: '<Nickname> keeps their tank data private.'`.
  - `setPlayer(core, account | null)` — sets `core.account` (null when none or hidden) and `core.played` (`Set` of ids present in `core.tanks`).
  - `createLatest()` → `run(promiseFactory) → Promise<{ stale: boolean, value }>`; a result is `stale` when a newer `run` started after it.
  - State key `player` = `{ nickname }`.
- Behaviour in `main.js`: when served by the host, after `loadCore` render at once; if `state.get('player')` has a nickname, look it up (via `createLatest`), `setPlayer`, re-render the current view and update the data line. The top-bar box: no player → input `Your EU nickname` + **Show**; player → `Played tanks of <Nickname> · Change · Clear`; pending → `Looking up <nickname>…`; message line below with `role="status"`. Without the host, keep using `account.json` and hide the box.
- Wording: `search.js` "Most played by <Nickname>" (already uses nickname); `tank.js` `Not played on <Nickname>.`; tree legend `played on <Nickname>` (already); no string says "your account".

- [ ] **Step 1: Failing tests** in `app/test/player.test.js`:
  - `isValidNickname` accepts `sample_player`, rejects `ab`, `a b`, 25 chars, `<b>`.
  - `lookupPlayer` maps fake responses: 200 → `ok` with `account.tanks['1'].battles === 85`; 200 hidden → `ok`, message `sample_player keeps their tank data private.`; 404/400/429 (`Retry-After: 30` → `…in 30 s.`)/502/fetch throws → the messages above.
  - `setPlayer` with the sample index: played set has `1` and ignores ids not in `core.tanks`; `setPlayer(core, null)` → `core.account === null`, empty set; hidden account → same as null.
  - `createLatest`: start A (resolves after B), start B → A `{stale: true}`, B `{stale: false}`.
- [ ] **Step 2: Run** `npm test` → fail (module missing).
- [ ] **Step 3: Implement** `player.js`, then the top-bar control and wiring in `main.js`, and the wording changes.
- [ ] **Step 4: Run** `npm test` → pass. Manual (Playwright, host + mock API, 390×844 and 1280×800): enter `sample_player` → data line and search "Most played by sample_player", tree markers; enter `nobody` → message, no markers, tables still work; reload keeps the nickname; Clear removes markers; no console errors; no page-level horizontal scroll.
- [ ] **Step 5: Commit** `feat(app): look up any EU player's played tanks`.
