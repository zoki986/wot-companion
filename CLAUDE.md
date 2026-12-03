# CLAUDE.md

Personal World of Tanks companion for the Wargaming **EU** server: search, a sortable all-tanks table, tank stats (stock and top
configuration), tech trees, compare, spotting calculator. Public site; the owner signs in for extras.

## Layout

```
src/WotCompanion.Core    Wargaming API client, top-configuration selector, data bundle builder/writer
src/WotCompanion.Web     ASP.NET Core host: serves app/, /data, /api (refresh, state, me, status)
src/WotCompanion.Cli     wot-export: `bundle` (data files) and `csv`
tests/WotCompanion.Tests package-free console test runner (TestKit) + canned API fixtures
app/                    the page: plain ES modules, no build step; app/data = sample bundle
app/test/               node --test suites for app/js
tools/                  make_fixtures.py (writes tests/.../Fixtures), mock_api.py (serves them)
docs/superpowers/       original design spec and implementation plan
```

## Commands

```bash
dotnet build
dotnet run --project tests/WotCompanion.Tests          # .NET tests; optional name filter as first arg
npm test                                              # front-end tests (Node 22+)

# run the host against the fake API (no Wargaming app id needed)
python3 tools/mock_api.py tests/WotCompanion.Tests/Fixtures 8765 &
cd src/WotCompanion.Web && WG_APP_ID=x Wargaming__BaseUrl=http://127.0.0.1:8765 dotnet run   # http://localhost:5080

# regenerate fixtures, then the sample bundle the JS tests read
python3 tools/make_fixtures.py
dotnet run --project src/WotCompanion.Cli -- bundle --app-id x --base-url http://127.0.0.1:8765 --account sample_player --sample --out app/data
```

CI (`.github/workflows/ci.yml`) runs both suites on every push and PR. `deploy.yml` deploys `main`
to Azure App Service when the repo variable `AZURE_WEBAPP_NAME` and the secret
`AZURE_WEBAPP_PUBLISH_PROFILE` are set. Merging to `main` deploys.

## Rules

- **No personal data in the repo.** No player nicknames, account ids, GitHub usernames or real names
  in code, fixtures, docs or commit messages. Accounts come from settings
  (the CLI's `--account` / `WG_ACCOUNT`, `Access:AllowedUsers`) or from what a visitor types. Fixtures use `sample_player`.
- **Tests first.** Every behaviour change gets a failing test before the code. .NET tests register in
  `tests/WotCompanion.Tests/Program.cs`; JS tests are `app/test/*.test.js`.
- **Target .NET 10 (LTS).** No NuGet packages: `nuget.config` clears package sources on purpose.
  Adding a package means changing that file deliberately.
- **Front end:** vanilla ES modules, no bundler, no external scripts. Values from data are text, never
  markup: use `escapeHtml` / `textContent`. Missing numbers render as `–` (`formatStat`), never
  `undefined` or `NaN`.

## Data contract (bundle, `schemaVersion: 1`)

`manifest.json`, `index.json`, `nations/<nation>.json`, `account.json` (optional), `icons.json`.
Bundle records are camelCase. Profile objects (`profiles.stock`, `profiles.top`, `altGuns[].profile`)
are the Wargaming API's **raw snake_case JSON**. Ammo `damage` and `penetration` arrays are
`[min, average, max]`; use index 1. Changing the shape means bumping `schemaVersion` in both
`BundleBuilder.SchemaVersion` and `app/js/data.js`.

"Top" configuration: highest-tier module of each type; among accepted guns, highest gun tier, then
average damage × average penetration of the first shell (`TopConfigSelector`).

## Access model (`AccessGate`)

- The site is public, including tank data and `GET /api/player?name=` (any EU player's played tanks,
  cached; `LookupGate`: 20/min per visitor plus a site-wide 2/s, burst 10). **Owner-only:** `POST /api/data/refresh`, `GET/PUT /api/state`.
- Tank data rebuilds itself (`RefreshScheduler` + `RefreshPolicy`): on start without data, then when it is
  24 h old; 6 h backoff after a failed/held run or 3 interrupted attempts. Bundles are dated folders under
  `DataDir`, `current.txt` names the served one (`BundleStore`); `BundleQuality` holds back broken rebuilds.
  All host → Wargaming traffic shares one `RequestThrottle` (8/s).
- Identity comes from `X-MS-CLIENT-PRINCIPAL-NAME`, set by App Service authentication. It is trusted
  **only** when `WEBSITE_AUTH_ENABLED` is true; otherwise every request is anonymous. Never trust that
  header any other way.
- No `Access:AllowedUsers` configured (local use) means every visitor is the owner.
- Writable files (`DataDir`, `CacheDir`, `StateFile`) resolve via `HostPaths`: next to the app locally,
  under `%HOME%/data/wot-companion` on App Service, because deploys replace `site/wwwroot`.

## Known limits

- The Wargaming API has no camouflage values or shell velocity; camo is entered by hand per tank.
  Reading them from game files is the planned phase 2 (see the design spec).
- "Played tanks" come from public account data: tanks played, not researched or owned. The host no
  longer writes `account.json`; the CLI still can (`--account`) for static hosting.
- Azure Free F1: 60 CPU minutes/day per region, no Always On (slow first request after idle).
