# WoT Companion

Personal World of Tanks companion (Wargaming **EU**): search, a sortable all-tanks table, tank stats (stock and top),
tech trees, compare, and the spotting calculator. An ASP.NET Core host serves the page,
pulls tank data from the Wargaming API and keeps your lists.

Design: `docs/superpowers/specs/2026-12-02-wot-companion-design.md`

```
src/WotCompanion.Core   API client, top-configuration selector, bundle builder/writer
src/WotCompanion.Web    ASP.NET Core host: serves the app, updates data, stores your lists
src/WotCompanion.Cli    wot-export: `bundle` (data files) and `csv` (spreadsheet export)
tests/WotCompanion.Tests  package-free test runner + canned API fixtures
app/                   the page: index.html, js/, app.css, data/ (sample bundle)
tools/                 make_fixtures.py, mock_api.py
```

## Run it

```bash
cd src/WotCompanion.Web
export WG_APP_ID=YOUR_APP_ID        # PowerShell: $env:WG_APP_ID="YOUR_APP_ID"
dotnet run
```

Open http://localhost:5080. With an application ID the host fetches all tank data by itself when it
starts without data, and rebuilds it once a day (it checks hourly whether the data is 24 hours old).
A rebuild makes about 2,000–3,500 Wargaming API requests (5–8 minutes); the previous data stays live
until the new data is complete, and a rebuild that looks broken (fewer than 98 % of the API's tanks) is
held back. Until the first rebuild finishes the page shows 8 sample tanks. The owner can also press
**Update data** to rebuild now.

Every rebuild fetches fresh answers; `App_Data/wgcache/run` only lets an interrupted rebuild resume and is
removed when it finishes. Rebuilt data goes to a dated folder under `App_Data/bundle`, and
`App_Data/bundle/current.txt` names the one being served.

Get an application ID at developers.wargaming.net → My Applications → Add application.
For this host use **Server** if it runs on a machine with a fixed IP, otherwise **Mobile/Standalone**.

Settings (`appsettings.json`, section `Wargaming`): `ApplicationId` (or `WG_APP_ID`), `Region` (eu),
`DataDir`, `CacheDir`, `StateFile`. Everything the host writes goes to `App_Data/` (on App Service,
`%HOME%/data/wot-companion`).

### Played tanks for any player

Anyone can type an EU nickname in the top bar to see that player's played tanks (battles, win rate,
mastery) in search, the all-tanks table, tank pages, tech trees and compare. The page asks the host
(`/api/player`), which asks Wargaming; answers are kept for 30 minutes (5 for unknown names). Each
visitor gets 20 lookups a minute that the host has to forward to Wargaming, and the whole site 2 a second
(bursts of 10), so lookups never crowd out the daily rebuild. The nickname is remembered
in the visitor's browser.

### Public site, optional sign-in

Everything is public: tank data, player lookup and every view; visitors' lists stay in their own
browser. Signing in with an account listed in `Access:AllowedUsers` (the owner) adds the **Update data**
button and keeps lists on the host (`App_Data/state.json`) for every device.

Sign-in uses Azure App Service authentication (GitHub provider) with **Allow unauthenticated access**.
The identity header it sets is trusted only while that sign-in is on (`WEBSITE_AUTH_ENABLED`); with it
off, every visitor is treated as anonymous. Running locally with no allowlist, you're the owner.

### Hosting on Azure

Runs on an Azure App Service web app (.NET 10, Windows). `.github/workflows/deploy.yml` deploys `main`
when the repo variable `AZURE_WEBAPP_NAME` and secret `AZURE_WEBAPP_PUBLISH_PROFILE` are set.
Set the App setting `WG_APP_ID` (a **Mobile/Standalone** application ID: App Service's outgoing addresses
change); the first visit after a deploy or idle period starts the rebuild when the data is a day old.
Each rebuild logs its duration, request count and CPU seconds (Log stream), to keep an eye on the
Free plan's 60 CPU minutes a day.

### Endpoints

| Method | Path | |
|---|---|---|
| GET | `/data/*.json` | Data bundle being served (refreshed, or the sample until the first rebuild) |
| GET | `/api/status` | Configured?, data source, data age (hours), next check, rebuild progress |
| GET | `/api/player?name=` | Played tanks of an EU player: 200, 400 invalid name, 404 unknown, 429 too many lookups (`Retry-After`), 502/503 |
| GET | `/api/me` | Who is viewing: signed in, owner, sign-in available |
| POST | `/api/data/refresh` | Rebuild now (owner; 202, 409 while one runs) |
| GET | `/api/state` | All saved lists (owner) |
| PUT | `/api/state/{key}` | Save one (owner): `{"value": …}`; `null` removes it |

## Without the host

`wot-export bundle --app-id … --out app/data` writes the same data files; `app/` is a static site
and can be served by anything (it ran as a claude.ai artifact first).

## Development without an app ID

```bash
python3 tools/mock_api.py tests/WotCompanion.Tests/Fixtures 8765 &
cd src/WotCompanion.Web
WG_APP_ID=x Wargaming__BaseUrl=http://127.0.0.1:8765 dotnet run
```

## Tests

```bash
dotnet run --project tests/WotCompanion.Tests   # .NET (no NuGet packages needed)
npm test                                      # front-end logic (node --test)
```

## Played tanks

The account data is tanks **played** on EU (battles, wins, mastery), from public API data.
It can't show researched-but-unplayed tanks or current garage contents; those need a Wargaming login.
