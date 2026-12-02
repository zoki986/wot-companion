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

Open http://localhost:5080 and press **Update data** in the header. The first update makes about
2,000–3,500 Wargaming API requests (5–8 minutes); responses are cached in `App_Data/wgcache`,
so an interrupted update resumes and later updates after a patch are quicker.
Until the first update the page shows 8 sample tanks.

Get an application ID at developers.wargaming.net → My Applications → Add application.
For this host use **Server** if it runs on a machine with a fixed IP, otherwise **Mobile/Standalone**.

Settings (`appsettings.json`, section `Wargaming`): `ApplicationId`, `Region` (eu), `Account`
(your EU nickname, or the `WG_ACCOUNT` environment variable; empty = no played-tank data), `DataDir`, `CacheDir`, `StateFile`. Everything the host writes goes to `App_Data/`.

### Public site, optional sign-in

Anyone can use search, the all-tanks table, tank pages, tech trees, compare and the spotting calculator; their lists
stay in their own browser. Signing in with an account listed in `Access:AllowedUsers` (the owner)
adds the **Update data** button, keeps lists on the host (`App_Data/state.json`) for every device,
and shows the played-tanks data, which is hidden from everyone else.

Sign-in uses Azure App Service authentication (GitHub provider) with **Allow unauthenticated access**.
The identity header it sets is trusted only while that sign-in is on (`WEBSITE_AUTH_ENABLED`); with it
off, every visitor is treated as anonymous. Running locally with no allowlist, you're the owner.

### Hosting on Azure

Runs on an Azure App Service web app (.NET 10, Windows). `.github/workflows/deploy.yml` deploys `main`
when the repo variable `AZURE_WEBAPP_NAME` and secret `AZURE_WEBAPP_PUBLISH_PROFILE` are set.

### Endpoints

| Method | Path | |
|---|---|---|
| GET | `/data/*.json` | Data bundle (refreshed, or the sample until the first update); `account.json` owner only |
| GET | `/api/status` | Configured?, data source, update progress |
| GET | `/api/me` | Who is viewing: signed in, owner, sign-in available |
| POST | `/api/data/refresh` | Start a data update (owner; 202, 409 while one runs) |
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
