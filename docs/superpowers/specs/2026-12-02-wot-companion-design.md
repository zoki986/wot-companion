# WoT Companion — design

Date: 2026-12-02 · Owner: the owner · Status: draft for approval

## 1. Intent

A personal World of Tanks companion for one player (the owner) on the **Wargaming EU** server.
It replaces juggling tanks.gg, the in-game garage and an Excel spotting sheet with one tool
that opens on both of his PCs (one has the game installed, one does not) and on his phone.

He uses it for three things, all equally important:

1. **Choosing what to grind**: browse a nation's tech tree, see unlock costs and how a line
   develops from stock to top.
2. **Buying or researching one tank**: full stats, stock vs top, side-by-side comparison.
3. **Knowing the enemy**: quick search, armor, gun, view range, and the spotting calculator.

The spotting calculator (already built, formulas verified against iyouxin's Spotting
Calculator V5) becomes one feature among four.

## 2. Goals, non-goals, anti-goals

**Goals (phase 1, API data)**
- Search any EU tank by name and open its page in two keystrokes.
- Tank page: identity, stock and top configuration stats, armor, shells, modules, unlock path.
- Tech tree per nation: lines, tiers, research XP / credit costs, premiums listed separately.
- Compare up to 4 tanks side by side, each in stock or top configuration, best value per row marked.
- Spotting calculator: enemy view range from data, own camo from data (phase 2) or entered by hand.
- Works identically on both PCs and the phone; personal inputs (camo values, favourites,
  compare list, spotting inputs) are the same on every device.
- Knows the owner's own tanks (EU account **sample_player**): marks played tanks in the tree, search and
  compare, shows his battles / win rate / mastery per tank, and counts the XP left to a target tank.
- Refreshing data after a game patch takes one command plus one request to Claude.

**Goals (phase 2, game files)** — designed for now, built later
- Extract data the API lacks from the game install on the gaming PC: camouflage (stationary,
  moving, firing penalty), dispersion factors, terrain resistance, and anything else needed
  to match tanks.gg. Camo then auto-fills in the spotting calculator.

**Non-goals**
- Other servers (Lesta / Мир танков, NA, Asia), console or Blitz.
- Player statistics beyond the owner's own per-tank battles, wins and mastery; WN8, clan data, replays.
- Multi-user features, sharing, accounts beyond the owner's own.
- Equipment / crew-skill / consumable calculators beyond what the spotting calculator already does
  (possible phase 3, not designed here).

**Anti-goals** (would be a failure even if it technically works)
- Showing a number that is wrong without saying where it came from or how old it is.
- Data silently going stale: every view shows the data date and game version source.
- Anything that only works on the PC where the game is installed.
- A page that breaks or becomes unusable on a phone.

## 3. Constraints

- **Hosting:** a claude.ai artifact published from files (`index.html`, scripts, styles, data files).
  The page runs under a content-security policy:
  - no `fetch` to other hosts → it **cannot call the Wargaming API**;
  - no remote images → tank icons must be published as the artifact's own files;
  - scripts only inline or from the allowed CDNs (cdnjs, jsdelivr, unpkg);
  - `localStorage` is per-browser only, so cross-device state goes in the artifact **db** capability.
- **Publishing limits:** `publish_files` takes ≤ 256 files and ≤ 64 MiB per call, ≤ 32 MiB per file.
  Republishing in `patch` mode replaces only the named files.
- **Data collection** runs on the owner's PCs, not in Claude's cloud sandbox (the sandbox's network
  allowlist blocks `api.worldoftanks.eu`). Phase 2 additionally needs the gaming PC.
- **API limits:** Standalone application, 10 requests/s per IP (current client throttles to 8/s).
- **Existing code** (WotSpotting solution, .NET 8):
  - `WotSpotting.Core`: `WgApiClient` (throttling, paging, retry on `REQUEST_LIMIT_EXCEEDED`),
    `VehicleCatalog` — kept and extended.
  - `WotSpotting.Cli` (`wot-export`) — becomes the data tool.
  - `WotSpotting.Web` (local ASP.NET app) — **retired**; its calculator page is the starting point
    for the spotting view in the artifact.
- The Excel workbook's formula for "moving, CVS 20%, fired in bush" has a bug (mixed factors in
  cell H18); the app keeps the consistent 0.875 factor, as already documented.

## 4. Approaches considered

| | Approach | Trade-off |
|---|---|---|
| **A (chosen)** | Artifact app as the only UI; .NET tool produces a JSON data bundle; Claude publishes it | Opens everywhere incl. phone, nothing to run or host. Data refresh goes through Claude, not an in-page button. |
| B | Keep the local ASP.NET app, run on each PC, sync cache via OneDrive/git | Full control and direct API calls, but must be started on each machine, no phone, PCs can drift. |
| C | Artifact as UI plus the local app as an admin/fetch tool | Two front ends to maintain for a one-person tool. |

the owner picked **A**. Earlier decisions in the same conversation: personal use only; all three
usage goals equally important; API data first, game-file extraction as phase 2; EU server.

## 5. Design

### 5.1 Parts

```
Gaming PC / other PC                         claude.ai
┌──────────────────────────┐   publish     ┌───────────────────────────────┐
│ wot-export bundle        │ ───────────▶  │ Artifact "WoT Companion"       │
│  ├ Wargaming API (ph. 1) │  (Claude,     │  index.html + app.js + app.css │
│  └ game files   (ph. 2)  │  publish_files│  data/*.json, data/icons.png   │
└──────────────────────────┘   patch)      │  db: the owner's personal state    │
                                           └───────────────────────────────┘
```

1. **Data tool** (`wot-export bundle --out ./bundle`): builds the data bundle from the API
   (phase 1) and, later, merges game-file data (phase 2).
2. **Data bundle**: static files published next to the page.
3. **Artifact app**: one page with hash routes; reads the bundle with `fetch()` from its own
   files and personal state from `db`.

### 5.2 Data bundle

All files UTF-8 JSON. Field names camelCase. Every file carries `schemaVersion`.

| File | Content | Loaded |
|---|---|---|
| `data/manifest.json` | `schemaVersion`, `region: "eu"`, `generatedUtc`, `sources` (`api` with date; `gameFiles` with client version, phase 2), tank count, list of nation files | at start |
| `data/index.json` | One light record per tank: `id`, `name`, `shortName`, `nation`, `tier`, `type`, `isPremium`, `isCollector`/`isGift` where available, `isWheeled`, `nextTanks`, `pricesXp` (parent id → XP), `priceCredit`, `priceGold`, `icon` (sprite index), headline stats for lists (hp, top alpha, top pen, top view range) | at start |
| `data/nations/<nation>.json` | Full records for one nation: `modulesTree`, and `profiles.stock` + `profiles.top` (see 5.3), plus `extra` (phase 2: camo, dispersion factors, terrain resistance) | on demand |
| `data/account.json` | the owner's account: `nickname`, `accountId`, `fetchedUtc`, and per played tank `{tankId, battles, wins, markOfMastery}` | at start |
| `data/icons.png` + `data/icons.json` | One sprite sheet of all small/contour tank icons + index → x/y/w/h | at start |

Size expectation: ~900 tanks; `index.json` well under 1 MB; nation files a few hundred KB each.

### 5.3 Stock and top configuration

- **Stock** = the API's `default_profile` from `/wot/encyclopedia/vehicles/`.
- **Top** = the best fully researched configuration: the highest-tier module of each type
  (turret, gun, engine, suspension, radio) that can be mounted together. Fetched with
  `/wot/encyclopedia/vehicleprofile/` using module ids (or `profile_id` from
  `/wot/encyclopedia/vehicleprofiles/`). Tanks with a single configuration (most premiums)
  have top = stock.
- Where several top guns exist (e.g. alternative guns at the same tier), **top uses the gun
  with the highest tier, then the highest `damage × penetration` of the standard shell**, and the
  tank page lists the alternatives with their own stats (from `modulesTree` + one profile
  request each).
- Stats kept per profile (API field names): `hp`, `hull_hp`, `weight`, `max_weight`,
  `speed_forward`, `speed_backward`, `signal_range`, `armor.hull/turret.front/sides/rear`,
  `gun.{name,tier,caliber,reload_time,fire_rate,aim_time,dispersion,traverse_speed,move_up_arc,move_down_arc}`,
  `ammo[] {type,damage[],penetration[],stun}`, `engine.{name,power,fire_chance}`,
  `suspension.{traverse_speed,load_limit,steering_lock_angle}`,
  `turret.{name,hp,view_range,traverse_speed,traverse_left_arc,traverse_right_arc}`,
  `radio.signal_range`, `max_ammo`, and `siege`/`rapid` sub-profiles for siege-mode and
  wheeled vehicles. Derived on the page, not stored: power-to-weight, DPM, alpha.
- API request budget per full refresh: ~10 list pages + ~1 `vehicleprofiles` per tank + ~1–3
  `vehicleprofile` per tank ≈ 2,000–3,500 requests ≈ 5–8 minutes at 8 req/s. Acceptable; the
  tool shows progress and can resume (cache of raw responses on disk).

### 5.3a the owner's tanks

- Account lookup: `/wot/account/list/?search=sample_player&type=exact` → `account_id` (stored in the
  tool's config after the first run, so a later nickname change doesn't break it).
- Played tanks: `/wot/account/tanks/?account_id=…` → `tank_id`, `statistics.battles`,
  `statistics.wins`, `mark_of_mastery`. Public data, no login.
- **Limit:** this is tanks *played*, not tanks *researched* or *owned now* (sold tanks still appear;
  researched-but-never-played tanks don't). Research progress and garage contents need a
  Wargaming OpenID login with an access token and are out of scope. The UI wording says
  "played", never "owned" or "researched".
- If the account profile is hidden or the lookup fails, the bundle is still built without
  `account.json`; the app hides the personal markers.

### 5.4 App views (hash routes)

| Route | View |
|---|---|
| `#` (start) | Search box with instant results, favourites, recently viewed, data date |
| `#tank-<id>` | Tank page |
| `#tree-<nation>` | Tech tree |
| `#compare` | Compare (tanks from the personal compare list) |
| `#spotting` | Spotting calculator |

**Search**: matches name and short name, accent-insensitive; filters for tier, nation, class,
premium, and "only tanks I've played". Keyboard: type, arrows, Enter. Every result row offers "compare" and "as enemy".

**Tank page**
- Header: icon, name, tier, nation, class, premium flag, price (XP or gold/credits), data source line,
  and the owner's record on it when played (battles, win rate, mastery badge).
- Stock / Top toggle; all numbers switch together. Phase 2 fields shown when present, otherwise
  "not in API data".
- Sections: Firepower (alpha, pen per shell, DPM, reload, aim time, dispersion, gun arcs),
  Survivability (HP, armor table), Mobility (speeds, P/W, traverse), Spotting (view range, signal
  range, camo when known), Modules (tree with XP costs), Line (previous and next tanks, links).
- Actions: Add to compare, Use as enemy in spotting, Use as my tank in spotting, Favourite,
  Open in tech tree.

**Tech tree**
- One nation at a time; nation switcher. Columns = tiers present in the data (do not hard-code X).
- Researchable tanks as a layered graph from `nextTanks`, edges labelled with XP cost from
  `pricesXp`. Premium, collector and reward tanks in a separate grid below, by tier.
- Node shows icon, short name, class marker; played tanks are marked, with battles on hover/tap;
  click opens the tank page.
- **XP to target**: pick a target tank; the tree highlights the cheapest research path from the
  nearest played tank (or from tier I when none is played) and shows the total XP for tanks and
  the total for the modules needed to reach it (module XP from `modulesTree`). Free XP and
  partially researched modules are not known, so the figure is an upper bound and labelled so.
- On a phone: horizontal scroll inside the tree area; nothing else on the page scrolls sideways.

**Compare**
- 2–4 tanks; quick-add from "my played tanks"; each column has its own Stock/Top toggle. Rows grouped like the tank page.
- Best value per row highlighted, with the direction per stat (lower is better for reload,
  aim time, dispersion).
- Compare list lives in `db` so it carries across devices.

**Spotting**
- The existing calculator (range card, full tables, unspotted kill range), with two pickers:
  - **Enemy tank** → fills view range (top configuration by default, stock on toggle).
  - **My tank** → fills the four camo values from phase 2 data when present, otherwise from
    the owner's saved values for that tank, otherwise empty with the tanks.gg hint.
- Manual edits to camo are saved per tank in `db` (`camo/<tankId>`), so they're remembered
  on every device.

### 5.5 Personal state (`db`)

Private to the owner, under `data/users/<id>/`:
`favourites`, `compare` (ordered list of `{tankId, config}`), `recent`, `camo/<tankId>`
(`{stationary, stationaryFired, moving, movingFired, updatedUtc}`), `spotting` (last inputs).
If `db` is unavailable (signed out, offline), the page falls back to `localStorage` and says
so in one line.

### 5.6 Data refresh workflow

1. On either PC: `wot-export bundle --app-id … --account sample_player --out ./bundle` (phase 2 on the gaming PC adds
   `--game-dir "C:\Games\World_of_Tanks_EU"`).
2. In a Claude chat on that PC: "publish the new WoT data". Claude reads `./bundle` through the
   device bridge and republishes only the `data/` files in patch mode.
3. The page shows the new `generatedUtc` and source versions.

### 5.7 Phase 2: game files (outline only)

- Source: the EU client install on the gaming PC. Vehicle definitions live in the game's
  packages (`res/packages/*.pkg`, zip archives) under `scripts/item_defs/vehicles/<nation>/`,
  stored as BigWorld **packed XML** (binary; open-source decoders exist, e.g. wg-toolkit (Rust)
  and WotDataLib (C#) as references).
- New `WotSpotting.GameData` library: package reader → packed-XML decoder → vehicle mapper,
  matched to API tanks by tag (`tag` field in the API).
- Merged into `extra` in nation files; `manifest.sources.gameFiles` carries the client version.
- Exact file paths and field names are confirmed against the installed client at the start
  of phase 2; nothing in phase 1 depends on them.

## 6. Verification

- Spotting formulas: the existing check against the workbook's cached values stays as a test
  (70/72 cells; 2 differ by the documented workbook bug).
- Account: `account.json` lists the tanks the owner recognises as played; battles for 3 tanks match
  his in-game service record.
- Bundle: tank count equals the API's `meta.total`; every `nextTanks` id exists; every nation
  file parses; schema version matches the page.
- Spot check 5 tanks (one per class, mixed tiers) in stock and top against the in-game garage
  or tanks.gg: HP, alpha, pen, reload, view range, hull front armor.
- Page: works at 360 px, 720 px, 1280 px; light and dark; no console errors; works signed out
  (localStorage fallback).

## 7. Calls made in this design (not discussed; the owner to check)

- UI language English, numbers in metric with `.` decimals.
- Compare holds up to 4 tanks.
- "Top" configuration rule in 5.3 (highest tier, then damage × penetration).
- Tech-tree "XP to target" counts tank + module XP from the nearest played tank, as an upper bound.
- Data tool keeps a raw-response cache and can resume an interrupted refresh.
- The local ASP.NET app is retired once the artifact covers the spotting view.

## 8. Left to the builder

- Tech-tree layout algorithm (layered DAG; row assignment so lines stay straight).
- Visual design of the app (follows the artifact design rules; keep the spotting look).
- Splitting page code into files (`index.html`, `app.js`, `app.css`, per-view modules).
- Raw-response cache format and resume logic in the data tool.
- Exact list of headline stats in `index.json`.
- Sprite sheet layout and image library choice (.NET), as long as it adds no paid dependency.
- Whether alternative top guns get full profile requests or only module stats.
