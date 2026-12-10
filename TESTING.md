# Trail Lines: every test run

Game v81, Debug build (the release build without the game test), Modpack Builder's Core essentials (MoreCompany, LethalLib, LethalLevelLoader, Lategame Upgrades, LethalConfig, Coroner, CSync, Modpack Harmonizer 0.1.16 for 0.1.0, 0.1.18 for 0.1.1, and the rest), LobbyCompatibility and Blame Finder. Each run: Modpack Builder's smoke test hosts, lands, and later dies and leaves; the game test (`--traillines-test`) runs while landed. Weather forced with `--tl-weather`. "Plain" = the game's own NavMesh path, "lines" = Trail Lines' routes, from up to 15 outdoor AI nodes and the ship to every door and the ship.

| Date | Run | Moon, weather | Players | Hazards found | Plain path in hazards -> lines | Slowest line | Checks | Errors from Trail Lines |
|---|---|---|---|---|---|---|---|---|
| 2026-12-06 | solo | March, rain | 1 | quicksand 15, water 3, death 11, mines 5 | 2,677 m -> 653 m (water 2,435 m of it; +12% length) | 32 ms | 13 of 13 | none |
| 2026-12-06 | solo | Vow, rain | 1 | quicksand 33, water 3, death 14 | 440 m -> 21 m (+5% length) | 60 ms | 14 of 14 | none |
| 2026-12-06 | solo | Experimentation, clear | 1 | quicksand 108 (none near any path), death 5, mines 10 | 0 -> 0 | 4 ms | 14 of 14 | none |
| 2026-12-06 | two game copies over LAN | Vow, rain (host; the forced weather isn't sent to the client) | 2 | as above | host and client each drew their own lines | host 118 ms (two copies paging on a 16 GB laptop), client 7 ms | host 15 of 15, client 15 of 15; 0 host/client differences | none |
| 2026-12-06 | two game copies over LAN, client without Trail Lines | Experimentation | 2 | | | | the host refused the client 20 times out of 20 (network marker): passed | none |
| 2026-12-06 | 0.1.1 solo, run 1 | March, rain | 1 | quicksand 21, water 3, death 26, mines 6 | 2,779 m -> 995 m | 73 ms | 10 of 15 | none. The test stood the player in the lake for the outside scan and they drowned, so the later scans failed; two lines to fire exit 3 touched 3 m more hazard than the plain path (fixed: the plain path is kept when it touches less; the test now picks a dry spot) |
| 2026-12-06 | 0.1.1 solo, run 2 (with a 0.1.0 settings file) | March, rain | 1 | quicksand 27, water 3, death 14 | 3,110 m -> 1,088 m (+12% length) | 74 ms | 15 of 15 | none; the 0.1.0 settings were replaced by the new defaults (7 old keys dropped) |
| 2026-12-06 | 0.1.1 two game copies over LAN | Vow, rain (host) | 2 | host: quicksand 39, water 3, death 6 | host 299 m -> 78 m (+2% length) | host 49 ms, client 5 ms | host 15 of 15, client 15 of 15; 0 host/client differences | none |
| 2026-12-08 | 0.2.0 solo, run 1 | March, fog | 1 | water 3, death 17, mines 9 | 2,453 m -> 402 m (+10% length) | 16 ms | 19 of 19 | none; monitor lines thin and dim in the radar picture (made brighter and wider for run 2) |
| 2026-12-08 | 0.2.0 solo, run 2 | March, clear | 1 | | | | 19 of 19 | none |
| 2026-12-08 | 0.2.0 two game copies over LAN | Vow | 2 | | | | client 19 of 19, host 17 of 19 (the smoke test took the host to the ship to collect scrap during the inside checks); monitor checks passed on both; 0 host/client differences | none |
| 2026-12-08 | 0.3.0 solo, run 1 (no Company R&D) | March, rain | 1 | | | 51 ms | 24 of 24, incl. store hidden when Free, none until bought, lines once bought, CompanyRnD without it = free + one warning | none |
| 2026-12-08 | 0.3.0 solo, run 2 (with Company R&D) | March, rain | 1 | | | | 24 of 24, incl. Company R&D adds the project and the lines stay off until researched | none |
| 2026-12-09 | 0.3.1 solo (one patch fewer) | March, rain | 1 | | | 34 ms | 24 of 24, incl. entered_main | none |
| 2026-12-08 | 0.3.0 two game copies over LAN | Vow | 2 | | | | 0 host/client differences; the client got the host's UnlockedBy and price | none |

Checks added in 0.2.0: the ship's monitor shows the main entrance to the ship, one line per fire exit and the followed player to the ship (when away from it); those lines are on a layer the radar camera draws and the player's camera doesn't; with ShowWhenScanning off a scan shows nothing and the monitor keeps its lines; with ShowOnShipMonitor off the monitor shows nothing and a scan still does. A picture of the radar camera is saved.

Checks in each 0.1.1 game test: the lobby carries the network marker; routes found; no line nearer hazards than the plain path; time per line; in the ship, only the main entrance to the ship (the default lines); colours green / blue / red; nothing left after show + fade; outside, you to the ship and the main entrance to the ship, dots lit; every outdoor line switched on (adds you to the main entrance and the ship to each fire exit); in by the main entrance, then from deep inside you to the main entrance plus the main entrance to the ship; YouToEnteredDoor adds nothing when that door is the main one; YouToEveryExit gives one line per exit plus the ship line; out again.

Checks in each 0.1.0 game test: the lobby carries the network marker; routes found; no line nearer hazards than the plain path; time per line; in the ship, a line from the ship to the main entrance and one to each fire exit; main and fire exit colours differ; nothing left after show + fade; outside, the ship lines plus one from you to the main entrance, dots lit; in by the main entrance (the game's door code), one line back to that door from deep inside; with YouToEveryExit, one line per exit; out again.

The only errors in these runs were LethalLevelLoader's own transpiler message at start-up and, in LAN mode, a NullReferenceException in the game's `IngamePlayerSettings.waitToLoadSettings` (no mod in the stack). Logs are kept locally, not in this repository (they hold local paths).
