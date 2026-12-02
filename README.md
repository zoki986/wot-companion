# WoT Companion

Personal World of Tanks companion (Wargaming **EU**): search, tank stats (stock and top),
tech trees, compare, and the spotting calculator. The UI is a claude.ai artifact that opens
on any device; a .NET tool builds the data it shows.

Design: `docs/superpowers/specs/2026-12-02-wot-companion-design.md`

```
src/WotSpotting.Core   API client, top-configuration selector, bundle builder/writer
src/WotSpotting.Cli    wot-export: `bundle` (data for the app) and `csv` (spreadsheet export)
tests/WotSpotting.Tests  package-free test runner + canned API fixtures
app/                   the artifact: index.html, js/, app.css, data/ (the bundle)
tools/                 make_fixtures.py, mock_api.py
```

## Refresh the data (after a game patch)

1. On either PC, in `src/WotSpotting.Cli`:

   ```bash
   dotnet run -- bundle --app-id YOUR_APP_ID --account sample_player --out ../../app/data
   ```

   About 2,000–3,500 API requests, 5–8 minutes. Responses are cached in `.wgcache/`, so an
   interrupted run resumes where it stopped. Delete `.wgcache/` to force fresh data.
   Exit code 3 means the bundle was written but validation found problems (listed in the output).
2. In a Claude chat on that PC: **"publish the new WoT data"**. Claude reads `app/data`
   through the desktop app and republishes only the data files.
3. The app shows the new data date.

Get an application ID at developers.wargaming.net → My Applications → Add application → *Mobile/Standalone*.
`WG_APP_ID` can replace `--app-id`.

## Without an app ID (development)

```bash
python3 tools/mock_api.py tests/WotSpotting.Tests/Fixtures 8765 &
dotnet run --project src/WotSpotting.Cli -- bundle --app-id x --base-url http://127.0.0.1:8765 --sample --out app/data
```

The fixtures are 8 made-up-but-realistic tanks; the app shows a "sample data" banner.

## Tests

```bash
dotnet run --project tests/WotSpotting.Tests   # .NET (no NuGet packages needed)
npm test                                      # front-end logic (node --test)
```

## Played tanks

The account data is tanks **played** on EU (battles, wins, mastery), from public API data.
It can't show researched-but-unplayed tanks or current garage contents; those need a Wargaming login.
