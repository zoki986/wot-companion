# All-tanks table — design

Date: 2026-12-02 · Status: draft for approval · Size: small change

## Intent

First step toward the features of tanks.gg / tomato.gg / skill4ltu: one table of every tank,
sortable by any stat, so the owner can answer "which tier VIII medium has the best DPM / view range /
depression" without opening tanks one by one. Uses only data the bundle already has.

## Goals, non-goals, anti-goals

- **Goals:** every tank in one table; sort by any column; filter like Search; Stock/Top switch;
  pick which stat columns show; click a row to open the tank. Works on the phone.
- **Non-goals:** equipment/crew/field-mod adjusted stats, server-wide win rates, patch diffs (later steps).
- **Anti-goals:** a missing stat sorting as 0 or showing as `NaN`/`undefined`; the page horizontally
  scrolling as a whole on a phone; a second copy of the stat formulas.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| **A (picked)** | Load all `nations/*.json` when the table opens; compute columns with `STAT_ROWS` from `lib/stats.js` | All 28 stats + Stock/Top, no data or .NET change; ~3.5 MB first load (less with compression), cached after |
| B | New slim `list.json` from `wot-export` | Fast, but stat formulas duplicated in C# and JS |
| C | More headline stats in `index.json` | Slows the start page for everyone; schema bump per column |

The owner picked **A**.

## Design

- **Route and nav:** `#list`, nav item "All tanks" between Search and Tech trees.
- **Loading:** fetch every nation in `manifest.nations` through the existing `loadNation` cache, in
  parallel; show "Loading tank data… 3 of 13 nations". A nation that fails still shows its tanks
  (identity from `index.json`, stats `–`) plus a notice naming the nation and a Retry button.
- **Columns:** fixed identity columns (icon, tier, name, nation, class, premium/played markers) and
  one column per `STAT_ROWS` entry. Header shows the short label and unit. Default visible stats:
  HP, Damage, Penetration (standard), DPM, Reload, Aiming time, Dispersion, Top speed,
  Power-to-weight, View range. A "Columns" panel (checkboxes grouped by Firepower / Survivability /
  Mobility / Spotting) changes them. Camo columns show `–` until phase-2 data exists.
- **Sorting:** click a header to sort; first click uses the stat's better direction (high-is-better
  → descending, low-is-better → ascending, `none` → ascending), second click reverses. Missing values
  always sort last in both directions. Ties break by tier (descending), then name. Default sort:
  tier descending, then name.
- **Filters:** name text box plus the Search filters (tier, nation, class, premium, only played),
  same widgets and meaning; row count shown ("214 of 912 tanks").
- **Stock/Top:** one switch for the whole table (default Top).
- **Rows:** click/Enter on a row opens `#tank-<id>`; a small "+" adds the tank to Compare in the
  table's current configuration. Played tanks get the same marker as in Search.
- **Saved settings:** visible columns, sort, filters and Stock/Top are saved under one state key
  (`list`), like the Search filters, so they follow the owner across devices.
- **Phone:** the table scrolls sideways inside its own box; the tier+name column stays sticky.
- **Code split:** pure logic in `app/js/lib/tank-table.js` (build rows from index + nation docs +
  config, filter, sort with null-last, default columns) with `node --test` coverage first; the view
  `app/js/views/list.js` only renders and wires events. Values go through `formatStat` / `escapeHtml`.
- **Compression (host):** enable ASP.NET Core response compression (built in, no package) for JSON
  and the app's static files, so the nation files shrink to roughly a fifth over the wire. Covered by a
  server test that requests `/data/index.json` with `Accept-Encoding: gzip` and checks the encoding.

## Left to the builder

Exact short header labels, CSS details, and whether rows render in one pass or in chunks
(one pass first; chunk only if ~900 rows measurably lag on a phone).
