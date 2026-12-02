# WotSpotting

World of Tanks spotting calculator: a local web UI plus a CSV exporter. Both use the Wargaming Public API.

```
src/
  WotSpotting.Core   API client (throttling, paging, retry) + VehicleCatalog (stock / top-turret view range)
  WotSpotting.Cli    wot-export: writes vehicles to CSV
  WotSpotting.Web    ASP.NET Core minimal API + calculator page (wwwroot/index.html)
```

## Get an application ID

developers.wargaming.net → My Applications → Add application. Pick **Mobile/Standalone**
(no IP whitelist). If you later host the web app on a server with a fixed IP, a **Server** app is
also fine.

## Web UI

```bash
cd src/WotSpotting.Web
export WG_APP_ID=your_id            # PowerShell: $env:WG_APP_ID="your_id"
dotnet run
```

Open http://localhost:5080 and press **Update from API**. The list is saved to
`vehicles-cache.json`, so later starts make no API calls. Refresh after a game patch.

- **Update from API**: stock turret view range, about 10 requests in total.
- **Update (top turrets)**: best view range across all turrets, with one request per turret.
  It takes a few minutes.

Settings live in `appsettings.json` under `Wargaming` (ApplicationId, Region `eu|na|asia`, Language,
CacheFile). The port is set by `Urls`.

With no application ID you can still use the page: export a CSV with the CLI and import it under
"Import a CSV from wot-export". The imported list is remembered in the browser.

### Endpoints

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/status` | Configured?, cache date, count |
| GET | `/api/vehicles` | Cached vehicle list |
| POST | `/api/vehicles/refresh?topTurret=true` | Re-download from the API |

## CLI

```bash
cd src/WotSpotting.Cli
dotnet run -- --app-id YOUR_ID --region eu --top-turret --delimiter ";" --out vehicles.csv
```

Options: `--region`, `--out`, `--top-turret`, `--tier`, `--delimiter`, `--language`, `--base-url`.

## Calculator

Formulas come from iyouxin's Spotting Calculator V5 (the "extended" sheet):

```
Spot = VR − (Camo/100 × CVSmove + Bush × CVSbush) × Retention × (VR − 50), clamped to 50–445 m
CVSbush = 1 / 0.85 / 0.8, CVSmove = 1 / 0.9 / 0.875   (no CVS / CVS 15% / CVS 20%)
Fired, in bush: bush capped at 50%, Retention = after-firing camo / camo
Unspotted kill range = velocity / 6 − 5
```

All 72 cells were checked against the workbook's cached results: 70 match exactly. The 2 that differ
(moving, CVS 20%, fired in bush, 80% and 50% bush) are a bug in the workbook, where cell H18 mixes
0.875, 0.85 and 0.9 inside one IF. This page uses 0.875 throughout.

**Not in the API:** camouflage values. Enter them yourself, for example from tanks.gg.
