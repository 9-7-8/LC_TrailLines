# Trail Lines: every test run

Game v81, Debug build (the release build without the game test), Modpack Builder's Core essentials (MoreCompany, LethalLib, LethalLevelLoader, Lategame Upgrades, LethalConfig, Coroner, CSync, Modpack Harmonizer 0.1.16 and the rest), LobbyCompatibility and Blame Finder. Each run: Modpack Builder's smoke test hosts, lands, and later dies and leaves; the game test (`--traillines-test`) runs while landed. Weather forced with `--tl-weather`. "Plain" = the game's own NavMesh path, "lines" = Trail Lines' routes, from up to 15 outdoor AI nodes and the ship to every door and the ship.

| Date | Run | Moon, weather | Players | Hazards found | Plain path in hazards -> lines | Slowest line | Checks | Errors from Trail Lines |
|---|---|---|---|---|---|---|---|---|
| 2026-12-06 | solo | March, rain | 1 | quicksand 15, water 3, death 11, mines 5 | 2,677 m -> 653 m (water 2,435 m of it; +12% length) | 32 ms | 13 of 13 | none |
| 2026-12-06 | solo | Vow, rain | 1 | quicksand 33, water 3, death 14 | 440 m -> 21 m (+5% length) | 60 ms | 14 of 14 | none |
| 2026-12-06 | solo | Experimentation, clear | 1 | quicksand 108 (none near any path), death 5, mines 10 | 0 -> 0 | 4 ms | 14 of 14 | none |
| 2026-12-06 | two game copies over LAN | Vow, rain (host; the forced weather isn't sent to the client) | 2 | as above | host and client each drew their own lines | host 118 ms (two copies paging on a 16 GB laptop), client 7 ms | host 15 of 15, client 15 of 15; 0 host/client differences | none |
| 2026-12-06 | two game copies over LAN, client without Trail Lines | Experimentation | 2 | | | | the host refused the client 20 times out of 20 (network marker): passed | none |

Checks in each game test: the lobby carries the network marker; routes found; no line nearer hazards than the plain path; time per line; in the ship, a line from the ship to the main entrance and one to each fire exit; main and fire exit colours differ; nothing left after show + fade; outside, the ship lines plus one from you to the main entrance, dots lit; in by the main entrance (the game's door code), one line back to that door from deep inside; with YouToEveryExit, one line per exit; out again.

The only errors in these runs were LethalLevelLoader's own transpiler message at start-up and, in LAN mode, a NullReferenceException in the game's `IngamePlayerSettings.waitToLoadSettings` (no mod in the stack). Logs are kept locally, not in this repository (they hold local paths).
