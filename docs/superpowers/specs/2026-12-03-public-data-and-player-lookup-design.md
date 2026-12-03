# Public tank data and player lookup — design

Date: 2026-12-03 · Status: draft for approval · Size: project

## 1. Intent

The deployed site shows only the 8 sample tanks. Real tank data appears only after the owner signs in
and presses **Update data**, and played-tank data exists for one account fixed in server settings and
is shown only to the owner. That is a design flaw: the owner's words, "Tech tree and tank data should be
visible to all users. Only data related to the user should require login or username."

After this change:

- **Tank data is public and keeps itself fresh.** The host rebuilds the bundle by itself once a day.
  Nobody has to sign in for the real data to appear.
- **Player data is per visitor.** Any visitor types an EU nickname and sees that account's played tanks
  (battles, win rate, mastery), marked everywhere the owner's tanks are marked today. This is what
  tomato.gg does; the data is public in the Wargaming API.
- **Sign-in is only for the owner's extras:** lists kept on the server across devices, and the manual
  **Update data** button.

## 2. Goals, non-goals, anti-goals

**Goals**
- A fresh deploy with `WG_APP_ID` set shows every EU tank to everyone after the first automatic refresh,
  with no sign-in.
- The bundle is rebuilt once a day (owner's decision: a full rebuild every day, not only after a patch).
- Each rebuild fetches fresh data from Wargaming; saved responses are used only to resume an interrupted run.
- Any visitor can enter a nickname; the page then shows that player's played tanks in search, the
  all-tanks table, the tank page, the tech tree (incl. "XP to target" starting from played tanks) and compare.
- The nickname is remembered in the visitor's browser (owner: in server state, as other lists are).
- Player lookups go through the host (owner's decision): the application ID never reaches the browser.

**Non-goals**
- WN8, win-rate history, recent stats, per-tank damage: player stats beyond battles / wins / mastery
  (a later step; the survey in `docs/research/2026-12-02-site-survey.md` lists it).
- Showing several players at once, comparing players, clan data.
- Other servers than EU.
- Changing how the owner signs in (App Service authentication, `Access:AllowedUsers`) or what it unlocks,
  beyond removing the owner-only played-tanks data.

**Anti-goals** (failure even if it technically works)
- A refresh that silently reuses old answers, so patch changes never show up (today's bug, §5.2).
- Tank data disappearing or half-updated while a refresh runs: the old bundle stays served until the new one is complete.
- The public lookup endpoint letting anyone make the host hammer Wargaming into its rate limit, so
  the daily refresh or other visitors fail.
- Showing a nickname's data under a different nickname (stale cache, race between two lookups in the page).
- A missing or hidden player turning into `undefined`, `NaN` or an empty page with no explanation.

## 3. Constraints

- Azure App Service Free F1: 60 CPU minutes/day, no Always On (the app sleeps after ~20 idle minutes and
  wakes on the next request). A timer does not fire while the app sleeps.
- Wargaming API: 10 requests/s per IP for the application (all traffic from the host shares it). The
  client throttles to 8/s today and retries on `REQUEST_LIMIT_EXCEEDED`.
- A full rebuild: about 2,000–3,500 requests, 5–8 minutes; CPU use not yet measured on F1.
- .NET 10, shared framework only (no NuGet). Front end: vanilla ES modules, values as text, `–` for missing numbers.
- Tests first; .NET tests registered in `tests/WotCompanion.Tests/Program.cs`, JS tests in `app/test/`.
- No personal data in the repo: fixtures keep using `sample_player`.
- Writable files resolve through `HostPaths` (persistent `%HOME%/data/wot-companion` on App Service).

## 4. Approaches

**Refresh timing** — one sensible way, a hosted background service that checks the data's age on start
and periodically; it covers the sleeping F1 app because waking up runs the start check. A pure timer
(misses runs while asleep) or an external cron hitting a refresh URL (needs a secret and another service)
don't fit.

**Player lookup**

| | Approach | Trade-off |
|---|---|---|
| **1 (picked)** | Host endpoint `GET /api/player?name=…` using the existing `WgApiClient` account calls, short cache | App id stays private; one tested API client; lookups share the host's rate limit |
| 2 | Browser calls Wargaming directly with the app id in the page | No server load; but the app id is public and the API code is duplicated in JS |

The owner picked **1**.

## 5. Design

### 5.1 Daily refresh (`RefreshScheduler`, a hosted `BackgroundService` in WotCompanion.Web)

- **Data age** = `generatedUtc` of the refreshed bundle's `manifest.json` in `DataDir`; no bundle = infinitely old.
  The sample bundle in `app/data` never counts.
- **Decision rule**, evaluated at start-up and then every hour while the app runs: start a refresh when
  `Configured` and no refresh is running and (no bundle **or** data age ≥ 24 h) and the backoff (below)
  allows it. One rule covers the first deploy, the daily rebuild and the app waking from sleep.
- **Run record survives restarts** *(Claude's call, not yet confirmed by the owner)*: a small JSON file next to the state file
  (`App_Data/refresh-run.json` via `HostPaths`) holds `startedUtc`, `endedUtc`, `outcome`
  (`running` | `ok` | `failed` | `held`) and `attempts` (consecutive starts without an `ok`).
  - A record still saying `running` at start-up means the process died mid-run (F1 sleep, recycle, CPU
    quota). That counts as an attempt and resumes at once from the per-run cache (§5.2).
  - **Backoff:** after 3 consecutive attempts without `ok`, or after any `failed`/`held` outcome, wait
    6 h from the last end (or start, for a died run) before the next scheduled attempt. Manual
    **Update data** ignores the backoff. `ok` resets `attempts` to 0.
- The check at start-up runs after the app is listening, not before (start-up must stay fast on F1).
- **Manual "Update data"** (owner) is unchanged and uses the same `RefreshService.Start()`, so a manual run
  and a scheduled run can never overlap.
- **Logging:** each run logs duration, network requests and process CPU time used
  (`Process.TotalProcessorTime` delta), so the F1 budget can be checked in Azure's log stream.
  `/api/status` gains `dataAgeHours` (null when no bundle) and `nextCheckUtc`.
- The page needs no change to pick up new data beyond what exists: data files are served `no-cache`;
  an open page keeps its loaded data until reload.

### 5.2 Fresh data on every run (cache fix)

Today `WgApiClient` caches every successful response on disk forever, keyed by URL, so later refreshes
reuse old answers. New rule:

- The response cache belongs to **one run**. A run uses `CacheDir/run`; at a run's successful end the
  directory is deleted.
- At a run's start, an existing `CacheDir/run` is kept (resume after a crash or an F1 recycle) only if it is
  younger than 24 h (age of its oldest file); otherwise it is deleted first.
- The CLI (`wot-export --cache`) keeps today's behaviour: its cache is explicit and the user deletes it.
- Icon downloads use the same per-run cache.

### 5.3 Quality gate and bundle swap

**Quality gate** *(Claude's call, not yet confirmed by the owner)*: `BundleValidator` runs before the bundle goes live.
- **Held back** (outcome `held`, old bundle stays served, 6 h backoff): tank count below 98 % of the API
  total, or more than 1 % of tanks without a stock profile. These are what a partial Wargaming outage produces.
- **Goes live with warnings** (outcome `ok`, problems listed in `/api/status` and the log): anything else
  the validator reports (a few unknown tank links, a count off by under 2 %).

**Swap:** the App Service plan is Windows (README), where renaming a folder that a request has a file
open in can fail. So bundles are versioned folders instead of a rename:
- Each run writes `DataDir/<yyyyMMdd-HHmmss>/`; when complete, `DataDir/current.txt` is rewritten
  (temp file + replace) to name that folder. `/data/*` reads `current.txt` (cached in memory, re-read when
  the file changes) and serves from the named folder.
- Older folders are deleted after the switch, keeping the previous one (in case a request is mid-read);
  a folder that can't be deleted yet is retried on the next run.
- `HasBundle` = `current.txt` names a folder that has `manifest.json`. A pre-existing flat bundle in
  `DataDir` (from today's code) is ignored; the first run replaces it.

`account.json` is no longer written by the host.

### 5.4 Player lookup endpoint

`GET /api/player?name=<nickname>` — public.

- **Validation:** nickname 3–24 characters of `A–Z a–z 0–9 _` (Wargaming's rule); otherwise `400`
  `{ "error": "…" }`. Matching is case-insensitive; the response carries the nickname as Wargaming spells it.
- **Responses:**
  - `200` `{ "nickname", "accountId", "fetchedUtc", "hidden": false, "tanks": { "<tankId>": { "battles", "wins", "markOfMastery" } } }`
    — same entry shape as today's `account.json` tanks.
  - `200` with `"hidden": true, "tanks": {}` when the account exists but its tank data isn't public.
  - `404` `{ "error": "No EU player named …" }` when the nickname doesn't exist.
  - `503` when no application ID is configured; `502` when Wargaming fails after the client's retries.
- **Cache:** in memory, per lower-cased nickname, 30 minutes for found players, 5 minutes for not-found;
  at most 2,000 entries (oldest evicted). No disk cache (player data must not go stale).
- **Rate limits:**
  - Per client IP: 20 lookups per minute that miss the cache, via ASP.NET Core's built-in rate limiter
    (`Microsoft.AspNetCore.RateLimiting`, shared framework); over the limit → `429` with `Retry-After`.
    Behind App Service the client IP comes from `X-Forwarded-For` (forwarded-headers middleware limited to
    App Service's front end).
  - Wargaming budget: all host traffic (refresh + lookups) together stays at or under 8 requests/s through
    one shared throttle; during a refresh, lookups wait their turn in that throttle.
- A lookup costs 2 Wargaming requests (`account/list` exact, `account/tanks`).
- **Hidden vs no tanks:** `account/tanks` returns `null` for the account when its data isn't public and a
  list (possibly empty) otherwise; `WgApiClient` must keep that difference (today both become an empty list).
- **Client IP** for the per-IP limit *(Claude's call, not yet confirmed by the owner)*: on App Service (`WEBSITE_SITE_NAME` set), the
  last address in `X-Forwarded-For`, port stripped; elsewhere the connection's remote address.

### 5.5 Front end

- **Where the player comes from:** state key `player` holds `{ nickname }`. On load, when served by the
  host (`/api/status` answers), the page calls `/api/player` for that nickname and fills
  `core.account` / `core.played` exactly as `account.json` does today; every view keeps working unchanged.
  Without the host (static hosting / artifact), `account.json` from the bundle is still read when present.
- **Entering a nickname:** a "Player" control in the top bar.
  - No player: a text box "Your EU nickname" + **Show**.
  - Player shown: "Played tanks of *Nickname* · Change · Clear".
  - Looking up: "Looking up *nickname*…"; the views render immediately without player data and redraw
    when it arrives. Only the latest lookup's answer is applied (a slower earlier answer is dropped).
  - Errors are shown in words next to the control: not found, profile hidden, too many lookups (try again
    in N s), Wargaming unavailable, invalid nickname.
- **Wording:** "played" as today, never "owned" or "researched". Where views say "your account", they use
  the nickname shown instead (e.g. "Most played by *Nickname*", "Not played on *Nickname*").
- **Data line** shows "played tanks of *Nickname*" when a player is shown.

### 5.6 Removed or changed

- Host setting `Wargaming:Account` / `WG_ACCOUNT` is removed from the web host (the CLI keeps `--account`
  and `WG_ACCOUNT` for static bundles).
- The host no longer writes `account.json`, so `/data/account.json` is 404 on the host and its owner-only
  rule goes. The access model in `CLAUDE.md` and the README become: owner-only = manual refresh and
  server-side state.
- `README.md`: Azure setup lists `WG_APP_ID` (required for real data) and notes the daily refresh; the
  "press Update data" first-run step goes.

## 6. Left to the builder

- Class and file names, how the shared throttle is shared (one `WgApiClient`, or a shared limiter object).
- Exact thresholds' constants live in one place so they can be tuned.
- Exact copy of messages, the top-bar control's markup and CSS (must work at 390 px width).
- Whether the hourly check uses `PeriodicTimer` or `Task.Delay`.
- How tests fake time (an injected clock is expected so the 24 h / 6 h / 30 min rules are testable).
