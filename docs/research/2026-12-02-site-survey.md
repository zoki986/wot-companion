# Feature survey: tanks.gg, tomato.gg, skill4ltu.eu

Date: 2026-12-02 (game version 2.4.2). Read with a headless browser: home pages, menus and one tank page each.
"Have" = already in WoT Companion. Source column says where the data would come from for us.

## tanks.gg

| Feature | Have | Data source for us |
|---|---|---|
| All tanks list, "tanks by stat" list | yes (`#list`) | API |
| Tech tree, compare | yes | API |
| Tank page: weaponry, mobility, armor, HP | yes (subset) | API |
| Shell velocity, max range, potential damage, shell cost, damage vs modules | no | game files (velocity, range); API (shell cost, ammo count) |
| Dispersion factors (moving, hull/turret traverse, after firing, damaged) | no | game files |
| Terrain resistance, effective speed/traverse on hard/medium/soft | no | game files |
| Module health (engine, tracks, ammo rack, fuel tank), repair times, fire chance | partly (fire chance) | game files |
| Camo stationary / moving (and after firing) | no (entered by hand) | game files |
| Gun constraints (depression by angle) | no | game files |
| Loadout: modules, crew, equipment, consumables → recalculated stats | no | game files + equipment/skill tables |
| 3D armor model | no | game files + 3D viewer (large) |
| Server player averages, top tanks by WN8/win rate | no | server-wide collection (see tomato.gg) |
| Lesta (RU) version switch, NA/EU/Asia | no (EU only by design) | — |

## tomato.gg

| Feature | Have | Data source for us |
|---|---|---|
| Player stats: WN8, win rate, recents, per-tank stats | partly (owner's per-tank battles, wins, mastery) | API (`account/info`, `tanks/stats`) + WN8 expected values |
| MoE (gun mark) and Mastery requirements per tank | no | server-wide collection, or third-party published values |
| Server stats, meta insights, tank performance, tier list, economics | no | server-wide collection of many players |
| Leaderboards, top battles, Onslaught | no | server-wide / replays |
| Maps, replays, mod with battle analysis | no | replays / client mod |
| Tank page: same specs as tanks.gg + effective values, gun-handling and speed-over-time charts | partly | game files |
| Tank page: equipment / crew skills / field mods / directives / consumables picker | no | game files + tables |
| Tank page: armor model (live, collision, visual) | no | game files + 3D viewer |
| Tank page tabs: Pro loadouts, maps, top DPGs, leaderboards | no | server-wide collection |
| Compare | yes | API |

## skill4ltu.eu

| Feature | Have | Data source for us |
|---|---|---|
| Search, tech tree, tank specs explorer | yes | API |
| Per tank: written evaluation and star ratings (armor, gun handling, mobility, marking…) | no | hand-written content |
| Per tank: recommended equipment sets, crew skills, field modifications | no | hand-written content (+ game-file tables to show effects) |
| Community ratings (votes) | no | needs user accounts / voting |
| Vehicle changelog per patch; patch balance explorer | no | our own bundle snapshots diffed per refresh |
| Marks of Excellence, Marks of Mastery tables | no | server-wide collection / third party |
| Missions guides, loot box odds, news, calendar | no | hand-written content |
| Map rotation, final scores, matchmaker tiers (server-wide) | no | server-wide collection |
| Replays, archive of old versions, interactive maps | no | replays / game files |

## Cheapest next steps (data we already have or can get from the API)

1. Patch changelog per tank: keep each refreshed bundle, diff stats between versions.
2. Owner's player stats page: WN8 and win rate from the API, using published WN8 expected values.
3. More API stats on the tank page and table: shell cost, ammo capacity, potential damage.
4. Personal build notes per tank (equipment, crew, field mods) stored in state, until game-file data exists.
