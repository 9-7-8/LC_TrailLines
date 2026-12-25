# Trail Lines: developer notes

Lethal Company v81 BepInEx mod. GUID `nine78.traillines`, Thunderstore name `Trail_Lines` (GitHub pre-releases; not on
Thunderstore). Depends on LethalLib (only for one hidden unlockable, kept registered so the ship unlockables list keeps
its length). Soft: LethalConfig (every setting), LobbyCompatibility (registered as Everyone / Minor), Store Sections (the
TRAIL LINES heading). Licence GPL-3.0. The player page is [README.md](README.md); the Thunderstore page is
[release/README.md](release/README.md); the version history is [release/CHANGELOG.md](release/CHANGELOG.md); every test
run is in [TESTING.md](TESTING.md).

It is meant to replace indoor exit-line mods (for example ExitLineFromEnteredDoor) as well as add the outdoor lines; it is
our own code and art, nothing is taken from another mod. Running both at once works but shows two lines indoors.

## How it works

### Scan, routes, dots (`Trails.cs`)

- **Scan:** a `MonoBehaviour` watches `HUDManager.playerPingingScan`; it jumps to 0.3 when the game accepts a scan (`HUDManager.PingScan_performed`), so a rising edge is one scan, from the keyboard or from a mod that scans for you. No game method is patched for this.
- **Which lines:** from where you are (`isInsideFactory`) and which lines the crew has (`Shop.Has(route, inside)`: Enabled, or Store and bought). Doors are `EntranceTeleport`s (`isEntranceToBuilding` = the outside one; `entranceId 0` = main, others = fire exits); the ship is its door (`StartOfRound.shipDoorNode`); the dropship is the parent of `ItemDropship` (`ItemShipAnimContainer`, which stays at the landing spot while the animated `ItemShip` flies in and out; a landed dropship's own place if it has no parent), dropped to the ground under it; no `ItemDropship` = no dropship lines. Outside: ship <-> main entrance, ship <-> each fire exit and ship <-> the dropship: both directions owned = one line with alternating arrows; one direction = arrows that way only, coloured by where it leads. You to the ship (left out at the ship, or within 20 m of the main entrance while a main entrance line is drawn), you to the main entrance (left out at the main entrance, and at the ship while a main entrance line is drawn), you to each fire exit and to the dropship more than 20 m away (the dropship one also left out at the ship while a ship-dropship line is drawn). Inside: only you to the inside main door and you to each inside fire exit door. In the mineshaft, while you're more than 10 m below the elevator's top, a line to a door above ends at the elevator's bottom (the walking map doesn't run through the elevator).
- **Routes are worked out one per frame** (never more than one route's cost in a frame). Lines between fixed points (main entrance to ship, ship to fire exits) are worked out once per landing and reused.
- **Dots:** one quad per dot (Unity's built-in quad mesh, `HDRP/Unlit`, no shadows), every `DotSpacing` metres (spaced out further on very long lines, at most 500 per line), dropped onto the ground with a raycast (`collidersAndRoomMaskAndDefault`) because the walking map's straight segments cut through bumps, and turned to face your camera each frame. **Arrows:** a flat v mesh made at runtime, lying on the ground tilted to its slope and turned along the line: towards the door it leads to, or back towards the main entrance on the main-entrance-to-ship line. **Two looks outside (`ShipAndFacilityArrows`):** on a line that touches the ship, arrows towards the ship use a second mesh (a double v) and the ship's material; the main-entrance-to-ship and ship-to-fire-exit lines alternate them with single v's towards the door in the door's material. Off: single v arrows only. **Ground:** each marker is first moved to the nearest point of the NavMesh (`NavMesh.SamplePosition`, 6 m), which follows the terrain, then a 1.2 m ray finds the real floor under it; a ray from 1.2 m above the straight segment (2.6 m long) is the fallback, and when nothing is found that way a 40 m ray down (a straight segment between two rims of a ravine runs through the air). **Not inside things:** when the floor found that way has something solid within 3 m over it and a ray up from it hits nothing on the way (it is inside that thing; rays don't hit a mesh from inside), the marker goes on the floor straight under the line instead (the fallback ray, if that spot isn't inside something too), else on the top of what it is in (first the first floor down from 2.5 m over the walking-map spot, if it is more than 0.4 m higher; then from 2.5 m over the line); when none of these works the marker is left out, a gap rather than a buried marker. A third ray, 2 m down from the NavMesh spot, is for steep slopes where the NavMesh lies up to 1 m over the terrain. On Experimentation the NavMesh runs on the ground inside the solid end of the raised railway bridge (`CementRaisedBridge (1)`), 1.7 m under its top. On steep moons the straight segments between NavMesh corners run metres inside hills or above dips, where the straight-segment ray alone misses. They run out from the start towards the door in 0.5 s, glow (colour times `Glow`, with a slight shimmer) for `ShowSeconds`, then dim and shrink over `FadeSeconds`, and are destroyed. A new scan replaces the lines. They're a snapshot from where you scanned.
- **Colours** go by where a line leads: every line to the main entrance green `#1EFF00` (the game's terminal green), every line to the ship blue `#4FB8FF` (a light blue, because a deep blue all but disappears on dark moons), every line to a fire exit red `#FF1A1A` (the stylebook's alert red). All three are settings; the dots keep their glow.

### The ship's monitor (`Monitor.cs`)

- **What it draws:** while the ship is landed (not in orbit, not leaving), on the radar map (`StartOfRound.mapScreen`, a `ManualCameraRenderer`): the outside main entrance to the ship's door, the ship's door to each outside fire exit, and, while the player the monitor follows (`targetedPlayer`, or the radar booster at `radarTargets[targetTransformIndex]`) is outside, alive and more than 12 m from the ship's door, that player to the ship. Inside the facility the game already draws its own line from the followed player to the main entrance (`ManualCameraRenderer.SetLineToExitFromRadarTarget`), so nothing is added there.
- **Routes:** the same `Router.Route` as the scan lines (around quicksand, deep water, death pits and mines), one per frame. The fixed lines are worked out once per landing (and again when a monitor or colour setting changes); the followed player's line every 2 s, unless they are within 1 m of where the line drawn now starts. Whether a setting changed is checked each frame by comparing the values themselves (a tuple), with nothing built.
- **Drawing:** each line is a `LineRenderer` copying the game's own radar line (`lineFromRadarTargetToExit`): its layer (14, `MapRadar`, which the radar camera draws and the players' cameras don't; checked at start, and the monitor lines are skipped with a log line if that ever isn't so), its alignment, texture mode, corner vertices and dotted material, tinted with the line colours (times 2.5, the radar screen is dim) and 1.6 times as wide. Points are lifted 1.25 m, as the game lifts its line. The dots march along (texture offset), like the game's line.
- **Arrows (`Chevron.cs`):** two looks. Towards the facility: one flat v in the door's colour; towards the ship: two v's one behind the other in the ship's colour. Both 35% paler than the line colour, so a v reads over a line of its own colour. Each monitor line gets two extra renderers on the same layer, one combined mesh per look (no object per arrow), using a copy of the radar line's material with the dotted texture (`_UnlitColorMap`) swapped for white. Arrows lie flat (the radar camera looks straight down), 0.3 m above the line, every 0.4 x the radar camera's `orthographicSize` (8 m at the game's ~20) and 0.075 x it wide (1.5 m), at most 120 per line; a line with a door at one end alternates door / ship, the followed player's line has ship arrows only. The meshes are rebuilt only when the line is redrawn (once per landing, every 2 s for the followed line) or the camera's zoom changes by more than 5%.
- Nothing is sent; each player's game draws its own monitor (everyone has the mod anyway).

### Routes that avoid hazards (`Router.cs`, `Hazards.cs`)

The game's walking map (Unity NavMesh) doesn't mark quicksand: rain's quicksand is spawned on a random walkable spot (`RoundManager.SpawnOutsideHazards`), so a plain path walks straight through it. Some moons do mark water as the NavMesh area "Water" (March: about a sixth of its NavMesh, under the lake), but with the same cost as land. So:

1. **Water area cost:** when the NavMesh has a "Water" area and AvoidWater is on, every path query uses a `NavMeshQueryFilter` with that area 30 times as costly, so Unity's own search goes around water where it can (plain query as a fallback).
2. **Hazards gathered per scan:** `QuicksandTrigger` (quicksand; outdoor water when `isWater`, counted only where it's deeper than 1.6 m below its top, because the game drowns you when your eyes are inside the water's bounds, `PlayerControllerB`: `underwaterCollider.bounds.Contains(camera)`; indoor water skipped), `KillLocalPlayer` triggers (death pits) and `Landmine`s not yet gone off, each grown by `HazardMargin`, in an 8 m grid.
3. **Detours:** walk the path in 0.5 m steps; at the first hazard, try waypoints in two rings around it (small hazards) and steps sideways from where the path meets it (any size), snapped to the NavMesh; keep the one whose two legs cost least (length plus 30 m per metre in quicksand or deep water, 300 for a mine, 1000 for a death pit). Repeat for the next hazard (up to 10, and at most 60 ms per line). A hazard nothing goes around, or whose detour would be longer than `MaxDetour` times the direct path, is crossed the short way and not looked at again; one at your feet or at the door is ignored.
4. **Never worse than the plain path:** when the detours ran out of time or room, the game's own path (no area costs) is measured too, and kept if it touches less hazard.
5. **Gaps:** when `NavMesh.CalculatePath` gives `PathPartial`, the line is finished. If the start's piece of the NavMesh gets within 8 m of the end, a straight bit finishes it ("next to the end"); likewise at the start ("next to the start"); otherwise the two pieces are joined where they come nearest (the end's piece nearest the partial path's end, then the start's piece nearest that), up to 40 m apart ("bridged"), and each walked piece gets its own detours (the 60 ms shared between them). Past 40 m, the line ends where walking ends, with a straight piece only when the rest is under 15 m. The straight bits (`Router.Result.Gaps`) are drawn as small camera-facing dots at half the spacing, in the line's colour, put on a floor only when one is within 0.4 m under them (stairs); they don't count as walked near hazards. The monitor draws them as part of its line.
6. **A start on a sliver of walking map:** when the start sits on a small piece of NavMesh of its own, points up to 8 m round it are tried and the line starts on the one joined nearest the destination (by over 10 m), after a short dotted hop (finish "hopped"). The dropship's landing spot is moved onto the walking map the ship's piece reaches, up to 20 m away.

### How the crew gets the lines (`Shop.cs`)

One store purchase per line, its own store heading, each line Enabled / Store / Disabled, the Player -> lines the dearest and Ship -> Main entrance the cheapest.
- **Settings:** [Outside lines] and [Inside lines], one `LineAccess` (Enabled / Store / Disabled, default Store) and one `...Price` per route. Enabled and Disabled lines are never in the store.
- **Store page:** a `Terminal.TextPostProcess` prefix writes `\n* <name>  //  Price: $<n>` for each line for sale straight after `[buyableItemsList]`; Store Sections (soft, by reflection: `Api.AddSection("TRAIL LINES", "TRAIL LINES", 630)` and `Api.SetSection(name, ...)` for each of the 12 names) puts them under their own heading, after Pegasus (610) and Silver Bars (620). Without it they sit at the end of the item list.
- **Buying:** a `Terminal.ParsePlayerSentence` prefix (high priority) takes sentences made only of the route words (ship, main, fire, dropship / drop ship, player/you, inside/outside, and filler: to, line, entrance, exit ...), naming a start and an end of one of the routes; `buy` is optional, `info` explains, `trail lines` lists all 12. Without inside/outside it asks which. Anything else goes on to the game. Bought at once (no confirm), like Pegasus's homing lines: the host takes the credits (`SyncGroupCreditsClientRpc`); a client asks the host (named message `nine78.traillines.buy`).
- **Saved and synced:** the host saves the bought lines' names (`TrailLines_BoughtLines`, ES3, in the save file) at every `GameNetworkManager.SaveGame`, loads them at `StartOfRound.Start`, and clears them when the crew is fired (`StartOfRound.ResetShip`). Clients ask on joining (`nine78.traillines.ask`); the host sends every line's setting, price and bought state (`nine78.traillines.lines`) then, after each purchase, on firing, and when a setting changes.
- **Not LethalLib unlockables:** they're registered at start-up, so a player whose settings differed from the host's would have a different ship unlockables list (matched by place). One hidden "Trail Lines" unlockable (LethalLib) stays registered so that list keeps its length for saves made with versions that sold all lines as one upgrade; typing its name says the lines are sold one by one.
- The ship's monitor: the main entrance line with either main entrance line (outside), the fire exit lines with either fire exit line (outside), the followed player's line with Player -> Ship (outside), each also behind its [Monitor] switch.

### Everyone needs it

The lines help one player find their way, so everyone in the lobby must have the mod (Thunderstore's fairness rule). An empty network prefab with this mod's own ID (`NetworkMarker.cs`, added in a `GameNetworkManager.Start` postfix) goes into the game's prefab list, which the game compares when someone joins, so mixed lobbies are refused. LobbyCompatibility, when installed, lists it as required by everyone (same minor version).

### Game methods patched

| Method | Patch | Why |
|---|---|---|
| `EntranceTeleport.TeleportPlayer` | postfix | Remember which door the local player went in through (it runs only for the player using the door), with the day's map seed: it counts for that landing only. |
| `GameNetworkManager.Start` | postfix | Register the network marker. |
| `Terminal.TextPostProcess` | prefix | The lines for sale on the store page, after the item list. |
| `Terminal.ParsePlayerSentence` | prefix | Buying, info and the list by typing a line's name (skips the original only then). |
| `Terminal.LoadNewNodeIfAffordable` | prefix | The hidden old unlockable: says the lines are sold line by line (skips the original only then). |
| `GameNetworkManager.SaveGame` | postfix | Host: save the bought lines. |
| `StartOfRound.ResetShip` | postfix | Fired: the bought lines go. |
| `StartOfRound.Start` | postfix | Load the bought lines (host); register the messages; a client asks for the host's lines. |
| `StartOfRound.OnDestroy` | prefix | Unregister them. |

## Settings

All in `nine78.traillines.cfg` and in LethalConfig; all apply at once. Keys that older versions used and this one doesn't are dropped from the file at start-up (BepInEx's orphaned entries).

| Section | Setting | Default | Meaning |
|---|---|---|---|
| General | Enabled | true | Trail Lines on or off completely. |
| General | ShowWhenScanning | true | Lines on the ground when you scan. |
| General | ShowOnShipMonitor | true | Lines on the ship's monitor while landed (the [Monitor] below). |
| Monitor | MainEntranceToShip | true | Monitor: the main entrance to the ship (with either main entrance line, outside). |
| Monitor | ShipToFireExits | true | Monitor: the ship to each fire exit (with either fire exit line, outside). |
| Monitor | FollowedToShip | true | Monitor: the followed player (or radar booster) to the ship while outside, every 2 s (with Player -> Ship, outside). |
| Outside lines | ShipToMainEntrance, MainEntranceToShip, ShipToFireExits, FireExitsToShip, ShipToDropship, DropshipToShip, PlayerToShip, PlayerToMainEntrance, PlayerToFireExits, PlayerToDropship | Store | Enabled (always on, not in the store), Store (bought in the terminal) or Disabled. Host's value. |
| Outside lines | ...Price | 40, 60, 80, 100, 50, 70, 150, 150, 150, 150 | Store price (0 to 10000), in the order above. Host's value. |
| Inside lines | PlayerToMainEntrance, PlayerToFireExits | Store | As above. |
| Inside lines | ...Price | 175, 175 | Store price, in the order above. Host's value. |
| Look | MainEntranceLineColor / ShipLineColor / FireExitLineColor / DropshipLineColor | 1EFF00 / 4FB8FF / FF1A1A / FFB000 | Line colours: to the main entrance, to the ship, to a fire exit, to the dropship. |
| Look | ShowSeconds / FadeSeconds | 3 / 1.2 | Time at full glow, and the fade. |
| Look | InsideMarkers / OutsideMarkers | Arrows / Arrows | What lines inside and outside are drawn with: Arrows (flat v shapes on the ground, pointing towards the entrance) or Dots. |
| Look | ShipAndFacilityArrows | true | Two arrow looks: single v in the door's colour towards the facility, double v in the ship's colour towards the ship, along the monitor lines and on the scan lines outside. |
| Look | ArrowSize | 0.3 | Arrow width in metres. |
| Look | DotSize / DotSpacing / Glow | 0.1 / 0.9 / 1 | Dot size and gap (also the arrows' gap) in metres, brightness. |
| Safety | AvoidQuicksand / AvoidWater / AvoidDeathPits / AvoidMines | true | What lines go around. |
| Safety | AvoidSteepSlopes / SteepSlopeAngle | true / 45 | Go around slopes steeper than the angle for 2 m or more: Router walks each leg every metre on the real ground and adds each such stretch as a round hazard, so the usual detours go around it. A stretch already marked is not marked again (`HazardSet.SteepAt`), also when it was judged unavoidable. |
| Safety | HazardMargin / MaxDetour | 1.5 / 3 | Metres kept from hazards; longest detour as a multiple of the direct route. |

## Source files

`Plugin.cs` (settings), `Shop.cs` (the 12 lines' settings, the store, buying, saving, host sync), `Trails.cs` (scan, lines, dots), `Monitor.cs` (lines on the ship's monitor), `Chevron.cs` (the two arrow shapes), `Doors.cs` (doors, ship, entered door, elevator), `Router.cs` + `Hazards.cs` (routes), `NetworkMarker.cs`, `LobbyCompat.cs`, `LethalConfigSupport.cs`. `SelfTest/SelfTest.cs` is the game test, in Debug builds only (the Release build leaves the folder out; `tools/package_release.py` decompiles the release DLL and refuses test code).

## Building

`python -I tools/package_release.py`: Release build against the game's `Managed` folder and a profile with BepInEx, LethalConfig and LobbyCompatibility (paths in the csproj), the test-code check, and the Thunderstore-format zip. `tools/make_icon.py` draws the icon.

## Testing

Every run is in [TESTING.md](TESTING.md). Game v81, automated runs on one laptop with a Debug build (`--traillines-test`,
lines `TL FACT` / `TL PASS` / `TL FAIL` / `TL VOID`), Modpack Builder's Core essentials or the full pack,
LobbyCompatibility and Blame Finder.

- **Latest (2026-12-24, full pack, clear weather forced):** Vow three times and Experimentation once: all checks passed
  in all four runs. The build after that changed comments, two named constants and formatting only, and was not run in
  the game.
- **What the game test checks:** the lobby carries the network marker; routes found and none left short
  (`partial_routes`, `routes_reach`); no line nearer hazards than the plain path; time per line; markers on the ground
  (`on_the_ground`: at most 1% more than 0.4 m off, split into floating, buried and no floor); colours; nothing left
  after show + fade; the store page, typed names, a Store line not drawn until bought, a one-way line once bought; the
  dropship lines on a moon with and without a dropship; the monitor lines on layer 14 (MapRadar) and both arrow looks;
  scan off leaves the monitor lines and monitor off leaves the scan lines. The test turns off
  `StartOfRound.allowLocalPlayerDeath` while it runs, and a check made while the player is dead is logged `TL VOID`.
- **Hazard numbers (2026-12-06, solo, rain):** March, 73 routes: the game's plain paths spent 2,677 m in hazards (2,435 m
  in deep water), the lines 653 m, for 12% more walking. Vow, 44 routes: 440 m in quicksand against 21 m, 5% more
  walking. Experimentation in clear weather: nothing in the way, lines identical to the plain paths. Titan (2026-12-12):
  steep stretches 225 m against 1.8 m, 8% more walking.
- **Two game copies over LAN (Vow):** host and client each drew their own lines; 0 host/client differences. With the
  client missing Trail Lines, the host refused the client every time (network marker).
- In every run: no errors or warnings from Trail Lines. The slowest single line took 118 ms with two game copies paging
  on a 16 GB laptop, up to 74 ms alone.

**Not tested yet:** two people playing together (it stays a pre-release until then), modded moons, the mineshaft elevator
case, LethalConfig's menu in the game (the settings were read and applied), and a line through rain-spawned quicksand on
a LAN client (the test forces rain on the host only).
