# Trail Lines (LC_TrailLines)

A Lethal Company (v81) BepInEx mod: press scan and glowing dotted lines on the ground show the way back, for a couple of seconds, then fade.

- **Inside the facility**: from you to the **main entrance** (green), and on from the main entrance to the **ship** (blue), so the whole way back is drawn.
- **Outside**: from you to the **ship** (blue), and from the main entrance to the ship.
- Off by default, each a setting: the ship to **each fire exit** (red), you to the main entrance outside, you to the door you came in through, you to every exit.
- Outdoor lines go **around quicksand, deep water, death pits and landmines**.
- **On the ship's monitor** (0.2.0), while the ship is landed: the main entrance to the ship (blue), the ship to each fire exit (red), and the player the monitor follows to the ship while they're outside (blue), so whoever stays on the ship can talk people back.
- **Arrows on the monitor** (0.4.1): along each monitor line, a single v in the door's colour points to the facility (main entrance green, fire exit red), a double v in the ship's blue points to the ship; lines between the ship and a door alternate the two. The scan lines outside use the same two looks. `ShipAndFacilityArrows` (on).
- Scan lines and monitor lines each have their own switch (`ShowWhenScanning`, `ShowOnShipMonitor`).

GUID `nine78.traillines`, Thunderstore name `Trail_Lines`, version 0.4.5 (GitHub pre-release; not on Thunderstore). Depends on LethalLib (since 0.3.0, for the optional store unlock). Soft: LethalConfig (every setting), LobbyCompatibility (registered as Everyone / Minor), Company R&D (the optional research unlock). Licence GPL-3.0. Player-facing page: [`release/README.md`](release/README.md).

It is meant to replace indoor exit-line mods (for example ExitLineFromEnteredDoor) as well as add the outdoor lines; it is our own code and art, nothing is taken from another mod. Running both at once works but shows two lines indoors.

## How it works

### Scan, routes, dots (`Trails.cs`)

- **Scan:** a `MonoBehaviour` watches `HUDManager.playerPingingScan`; it jumps to 0.3 when the game accepts a scan (`HUDManager.PingScan_performed`), so a rising edge is one scan, from the keyboard or from a mod that scans for you. No game method is patched for this.
- **Which lines:** from the settings and where you are. Doors are `EntranceTeleport`s (`isEntranceToBuilding` = the outside one; `entranceId 0` = main, others = fire exits); the ship is its door (`StartOfRound.shipDoorNode`). Default lines: inside, you to the inside main door, plus the main entrance's outside door to the ship (drawn outside, waiting for you when you come out); outside, the main entrance to the ship, plus you to the ship unless you're at the ship (inside it, or within 20 m of its door) or within 20 m of the main entrance (the same line). Optional lines: ship to each fire exit; you to the main entrance outside (left out at the main entrance, and at the ship while the main-to-ship line is on); inside, you to the door you came in through (the nearest when unknown) and you to every door, each door at most once. In the mineshaft, while you're more than 10 m below the elevator's top, a line to a door above ends at the elevator's bottom (the walking map doesn't run through the elevator).
- **Routes are worked out one per frame** (never more than one route's cost in a frame). Lines between fixed points (main entrance to ship, ship to fire exits) are worked out once per landing and reused.
- **Dots:** one quad per dot (Unity's built-in quad mesh, `HDRP/Unlit`, no shadows), every `DotSpacing` metres (spaced out further on very long lines, at most 500 per line), dropped onto the ground with a raycast (`collidersAndRoomMaskAndDefault`) because the walking map's straight segments cut through bumps, and turned to face your camera each frame. **Arrows (since 0.4.0):** a flat v mesh made at runtime, lying on the ground tilted to its slope and turned along the line: towards the door it leads to, or back towards the main entrance on the main-entrance-to-ship line. **Two looks outside (0.4.1, `ShipAndFacilityArrows`):** on a line that touches the ship, arrows towards the ship use a second mesh (a double v) and the ship's material; the main-entrance-to-ship and ship-to-fire-exit lines alternate them with single v's towards the door in the door's material. Off: 0.4.0's arrows. **Ground (since 0.4.0):** each marker is first moved to the nearest point of the NavMesh (`NavMesh.SamplePosition`, 6 m), which follows the terrain, then a 1.2 m ray finds the real floor under it; 0.3.1's ray from 1.2 m above the straight segment (2.6 m long) is the fallback. **Not inside things (0.4.4):** when the floor found that way has something solid within 3 m over it and a ray up from it hits nothing on the way (it is inside that thing; rays don't hit a mesh from inside), the marker goes on the floor straight under the line instead (0.3.1's ray, if that spot isn't inside something too), else on the top of what it is in (0.4.5: first the first floor down from 2.5 m over the walking-map spot, if it is more than 0.4 m higher; then from 2.5 m over the line); when none of these works the marker is left out, a gap rather than a buried marker. 0.4.5 also adds a third ray, 2 m down from the NavMesh spot, for steep slopes where the NavMesh lies up to 1 m over the terrain. On Experimentation the NavMesh runs on the ground inside the solid end of the raised railway bridge (`CementRaisedBridge (1)`), 1.7 m under its top. On steep moons the straight segments between NavMesh corners run metres inside hills or above dips, where the old ray alone missed. They run out from the start towards the door in 0.5 s, glow (colour times `Glow`, with a slight shimmer) for `ShowSeconds`, then dim and shrink over `FadeSeconds`, and are destroyed. A new scan replaces the lines. They're a snapshot from where you scanned.
- **Colours** go by where a line leads: every line to the main entrance green `#1EFF00` (the game's terminal green), every line to the ship blue `#4FB8FF` (a light blue, because a deep blue all but disappears on dark moons), every line to a fire exit red `#FF1A1A` (the stylebook's alert red). All three are settings; the dots keep their glow.

### The ship's monitor (`Monitor.cs`, 0.2.0)

- **What it draws:** while the ship is landed (not in orbit, not leaving), on the radar map (`StartOfRound.mapScreen`, a `ManualCameraRenderer`): the outside main entrance to the ship's door, the ship's door to each outside fire exit, and, while the player the monitor follows (`targetedPlayer`, or the radar booster at `radarTargets[targetTransformIndex]`) is outside, alive and more than 12 m from the ship's door, that player to the ship. Inside the facility the game already draws its own line from the followed player to the main entrance (`ManualCameraRenderer.SetLineToExitFromRadarTarget`), so nothing is added there.
- **Routes:** the same `Router.Route` as the scan lines (around quicksand, deep water, death pits and mines), one per frame. The fixed lines are worked out once per landing (and again when a monitor or colour setting changes); the followed player's line every 2 s.
- **Drawing:** each line is a `LineRenderer` copying the game's own radar line (`lineFromRadarTargetToExit`): its layer (14, `MapRadar`, which the radar camera draws and the players' cameras don't; checked at start, and the monitor lines are skipped with a log line if that ever isn't so), its alignment, texture mode, corner vertices and dotted material, tinted with the line colours (times 2.5, the radar screen is dim) and 1.6 times as wide. Points are lifted 1.25 m, as the game lifts its line. The dots march along (texture offset), like the game's line.
- **Arrows (0.4.1, `Chevron.cs`):** two looks. Towards the facility: one flat v (0.4.0's arrow shape) in the door's colour; towards the ship: two v's one behind the other in the ship's colour. Both 35% paler than the line colour, so a v reads over a line of its own colour. Each monitor line gets two extra renderers on the same layer, one combined mesh per look (no object per arrow), using a copy of the radar line's material with the dotted texture (`_UnlitColorMap`) swapped for white. Arrows lie flat (the radar camera looks straight down), 0.3 m above the line, every 0.4 x the radar camera's `orthographicSize` (8 m at the game's ~20) and 0.075 x it wide (1.5 m), at most 120 per line; a line with a door at one end alternates door / ship, the followed player's line has ship arrows only. The meshes are rebuilt only when the line is redrawn (once per landing, every 2 s for the followed line) or the camera's zoom changes by more than 5%.
- Nothing is sent; each player's game draws its own monitor (everyone has the mod anyway).

### Routes that avoid hazards (`Router.cs`, `Hazards.cs`)

The game's walking map (Unity NavMesh) doesn't mark quicksand: rain's quicksand is spawned on a random walkable spot (`RoundManager.SpawnOutsideHazards`), so a plain path walks straight through it. Some moons do mark water as the NavMesh area "Water" (March: about a sixth of its NavMesh, under the lake), but with the same cost as land. So:

1. **Water area cost:** when the NavMesh has a "Water" area and AvoidWater is on, every path query uses a `NavMeshQueryFilter` with that area 30 times as costly, so Unity's own search goes around water where it can (plain query as a fallback).
2. **Hazards gathered per scan:** `QuicksandTrigger` (quicksand; outdoor water when `isWater`, counted only where it's deeper than 1.6 m below its top, because the game drowns you when your eyes are inside the water's bounds, `PlayerControllerB`: `underwaterCollider.bounds.Contains(camera)`; indoor water skipped), `KillLocalPlayer` triggers (death pits) and `Landmine`s not yet gone off, each grown by `HazardMargin`, in an 8 m grid.
3. **Detours:** walk the path in 0.5 m steps; at the first hazard, try waypoints in two rings around it (small hazards) and steps sideways from where the path meets it (any size), snapped to the NavMesh; keep the one whose two legs cost least (length plus 30 m per metre in quicksand or deep water, 300 for a mine, 1000 for a death pit). Repeat for the next hazard (up to 10, and at most 60 ms per line). A hazard nothing goes around, or whose detour would be longer than `MaxDetour` times the direct path, is crossed the short way and not looked at again; one at your feet or at the door is ignored.
4. **Never worse than the plain path:** when the detours ran out of time or room, the game's own path (no area costs) is measured too, and kept if it touches less hazard.
5. **Gaps** (0.4.3; before: the line ended where walking ended, with a straight piece only when the rest was under 15 m): when `NavMesh.CalculatePath` gives `PathPartial`, the line is finished. If the start's piece of the NavMesh gets within 8 m of the end, a straight bit finishes it ("next to the end"); likewise at the start ("next to the start"); otherwise the two pieces are joined where they come nearest (the end's piece nearest the partial path's end, then the start's piece nearest that), up to 40 m apart ("bridged"), and each walked piece gets its own detours (the 60 ms shared between them). Past 40 m, 0.4.1's way. The straight bits (`Router.Result.Gaps`) are drawn as small camera-facing dots at half the spacing, in the line's colour, put on a floor only when one is within 0.4 m under them (stairs); they don't count as walked near hazards. The monitor draws them as part of its line.

### How the crew gets the lines (`Unlock.cs`, 0.3.0)

`UnlockedBy` (host's value): **Free** (default: they just work), **Store** (bought once, `StorePrice` credits, default 150) or **CompanyRnD** (researched with Company R&D). The user's answer to queue question 37 (2026-12-08): "Yes, and 150 credits, but the cost can also be changed in the config"; the Company R&D option lives in this mod (question 39).
- **Store:** a LethalLib ship upgrade that spawns nothing (`unlockableType 1`, no prefab), so the game buys, syncs, saves and clears it on firing. Its entry is hidden (`RegisteredUnlockable.disabled`) unless `UnlockedBy` is Store; buying it anyway (by its word) says why and charges nothing. Owned = the unlockable's `hasBeenUnlockedByPlayer`.
- **CompanyRnD:** when Company R&D is installed, Awake calls `CompanyRnD.Api.AddUnlock("traillines", "Trail Lines", ..., tags navigation + light)` by reflection, and `Api.IsResearched("traillines")` decides. Without Company R&D the lines work for free and one warning goes to the log (the rule for every Company R&D option).
- **Sync:** clients ask the host for `UnlockedBy` and `StorePrice` on joining (named messages `nine78.traillines.ask` / `.settings`); the host sends them again when either changes.
- While locked, neither the scan lines nor the monitor lines show.

### Everyone needs it

The lines help one player find their way, so everyone in the lobby must have the mod (Thunderstore's fairness rule). An empty network prefab with this mod's own ID (`NetworkMarker.cs`, added in a `GameNetworkManager.Start` postfix) goes into the game's prefab list, which the game compares when someone joins, so mixed lobbies are refused. LobbyCompatibility, when installed, lists it as required by everyone (same minor version).

### Game methods patched

| Method | Patch | Why |
|---|---|---|
| `EntranceTeleport.TeleportPlayer` | postfix | Remember which door the local player went in through (it runs only for the player using the door), with the day's map seed: it counts for that landing only. (Up to 0.3.0 a `StartOfRound.ShipHasLeft` postfix cleared it instead.) |
| `GameNetworkManager.Start` | postfix | Register the network marker. |
| `Terminal.Start` | postfix | Put the host's price and the store entry's hidden state on the store (0.3.0). |
| `Terminal.LoadNewNodeIfAffordable` | prefix | When the lines aren't sold on this ship, buying them shows why instead (0.3.0; skips the original only then). |
| `StartOfRound.Start` | postfix | Register the host-settings messages; a client asks for them (0.3.0). |
| `StartOfRound.OnDestroy` | prefix | Unregister them (0.3.0). |

## Settings

All in `nine78.traillines.cfg` and in LethalConfig; all apply at once. 0.1.1 renamed the line settings (section `Routes` became `Lines`) and the colour keys, so a 0.1.0 settings file gets the new defaults; the old keys are dropped from the file at start-up (BepInEx's orphaned entries).

| Section | Setting | Default | Meaning |
|---|---|---|---|
| General | Enabled | true | Trail Lines on or off completely. |
| General | UnlockedBy | Free | Free, Store (bought once) or CompanyRnD (researched; free without Company R&D). Host's value. |
| General | StorePrice | 150 | Store price when UnlockedBy is Store. Host's value. |
| General | ShowWhenScanning | true | Lines on the ground when you scan (the [Lines] below). |
| General | ShowOnShipMonitor | true | Lines on the ship's monitor while landed (the [Monitor] below). |
| Monitor | MainEntranceToShip | true | Monitor: the main entrance to the ship (blue). |
| Monitor | ShipToFireExits | true | Monitor: the ship to each fire exit (red). |
| Monitor | FollowedToShip | true | Monitor: the followed player (or radar booster) to the ship while outside, every 2 s (blue). |
| Lines | YouToMainEntranceInside | true | Inside: you to the main entrance. |
| Lines | MainEntranceToShip | true | The main entrance to the ship's door (shown outside, and when you scan inside). |
| Lines | YouToShip | true | Outside: you to the ship (left out at the ship, and near the main entrance while MainEntranceToShip is on). |
| Lines | YouToMainEntranceOutside | false | Outside: you to the main entrance. |
| Lines | ShipToFireExits | false | The ship's door to each fire exit. |
| Lines | YouToEnteredDoor | false | Inside: you to the door you came in through (skipped when that's the main entrance and YouToMainEntranceInside is on). |
| Lines | YouToEveryExit | false | Inside: you to every exit. |
| Look | MainEntranceLineColor / ShipLineColor / FireExitLineColor | 1EFF00 / 4FB8FF / FF1A1A | Line colours: to the main entrance, to the ship, to a fire exit. |
| Look | ShowSeconds / FadeSeconds | 3 / 1.2 | Time at full glow, and the fade. |
| Look | InsideMarkers / OutsideMarkers | Arrows / Arrows | What lines inside and outside are drawn with: Arrows (flat v shapes on the ground, pointing towards the entrance) or Dots (since 0.4.0). |
| Look | ShipAndFacilityArrows | true | Two arrow looks (since 0.4.1): single v in the door's colour towards the facility, double v in the ship's colour towards the ship, along the monitor lines and on the scan lines outside. |
| Look | ArrowSize | 0.3 | Arrow width in metres (since 0.4.0). |
| Look | DotSize / DotSpacing / Glow | 0.1 / 0.9 / 1 | Dot size and gap (also the arrows' gap) in metres, brightness. |
| Safety | AvoidQuicksand / AvoidWater / AvoidDeathPits / AvoidMines | true | What lines go around. |
| Safety | AvoidSteepSlopes / SteepSlopeAngle | true / 45 | Go around slopes steeper than the angle for 2 m or more (since 0.4.0): Router walks each leg every metre on the real ground and adds each such stretch as a round hazard, so the usual detours go around it. |
| Safety | HazardMargin / MaxDetour | 1.5 / 3 | Metres kept from hazards; longest detour as a multiple of the direct route. |

## Source files

`Plugin.cs` (settings), `Unlock.cs` (Free / Store / Company R&D, host sync), `Trails.cs` (scan, lines, dots), `Monitor.cs` (lines on the ship's monitor), `Chevron.cs` (the two arrow shapes), `Doors.cs` (doors, ship, entered door, elevator), `Router.cs` + `Hazards.cs` (routes), `NetworkMarker.cs`, `LobbyCompat.cs`, `LethalConfigSupport.cs`. `SelfTest/SelfTest.cs` is the game test, in Debug builds only (the Release build leaves the folder out; `tools/package_release.py` decompiles the release DLL and refuses test code).

## Building

`python -I tools/package_release.py`: Release build against the game's `Managed` folder and a profile with BepInEx, LethalConfig and LobbyCompatibility (paths in the csproj), the test-code check, and the Thunderstore-format zip. `tools/make_icon.py` draws the icon.

## Testing

**0.4.5** (2026-12-12): built and checked in code; not run in the game yet. The laptop's full-pack 0.4.4 run on Experimentation passed 27 of 28: `on_the_ground` 88 of 6,467 off (0.3.1: 543; 79 buried, 9 floating; 73 moved off a spot inside something). The two worst spots were still the bridge ends, (-75.6,4.3,-44.4) in `CementRaisedBridge (1)` (57 lines) and (-75.6,4.3,14.6) in `CementRaisedBridge (2)` (22 lines). From the level file: the floor at y 4.3 is `navObstacle`, an invisible non-trigger `BoxCollider` on Default (x -77.2 to -74.6, y 2.55 to 4.28, running the whole length of the railway, z -97 to 196) inside the bridges; the NavMesh lies on its top, so the game's path runs inside the bridge's end blocks (solid from -2.32 to 6.01) and under the deck between them. The terrain there is at -1.6 (east of the wall, -2.1). The line between NavMesh corners runs in the air beside the bridge's east wall, so 0.4.4's two fallbacks, both in the line's column, found nothing; the top over the walking-map spot (6.01, 1.73 m up) is now tried, and a marker with no spot outside solid matter is left out. The 9 floating markers were on the ship lines at about (10,-3,1), 0.6 to 1.05 m over `terrainMap` on 40 to 50 degree slopes (terrain heights read from the level file match): the NavMesh there lies up to 1 m over the terrain, out of reach of the 0.6 m ray under it and of the line's own ray, so the marker stayed on the NavMesh; a third ray reaching 2 m under the NavMesh spot finds the terrain. Both changes only touch markers the check already counted as off (or that had no floor found), so Titan can't get worse. The `ground` fact also counts the markers left out.

**0.4.4** (2026-12-12): built and checked in code; not run in the game yet. The laptop's full-pack 0.4.3 run on Experimentation passed 27 of 28: `on_the_ground` failed with 147 of 6,045 off (0.3.1: 382; 9 floating, 138 buried), and all 8 `TL ground worst` lines were one spot, (-75.6,4.3,-44.4), 1.73 m under the top of `CementRaisedBridge (1)` and moved 1.9 to 2.6 m sideways from the line by the NavMesh snap. The bridge's collider, read from the game's level file (non-convex `MeshCollider`, mesh `CementRaisedBridge`), is solid at that spot from y -2.32 to its top at 6.01 (its end block, z -55 to -37; the span beyond has an open deck from 5.04 to 6.01). So the check was right: the marker was inside the bridge, where the NavMesh runs on the ground under the collider, and the ray up from it hit nothing because PhysX doesn't hit a mesh from inside. Fix in placement (`Trails.Ground`, see Ground above), not the check. Titan: the new branch only changes markers the check already called buried, so it can't add off markers there. The test's worst list now has one line per spot (within 0.5 m) with how many lines pass it, and the `ground` fact counts the markers moved off a spot inside something.

**0.4.3** (2026-12-12): built and checked in code; not run in the game yet. From the laptop's full-pack 0.4.1 log on Experimentation: all 22 routes to the main entrance (from the ship and 14 outdoor AI nodes) came back `PathPartial`, every route to the ship and to the fire exit complete, and the main entrance to the ship was 25 m from one path query. So the spot the main entrance snaps to (within 6 m of `EntranceTeleport.entrancePoint`) lies on a piece of the NavMesh that isn't joined to the ground the ship stands on and that is only about 25 m across towards the ship; an off-mesh link would have made the paths complete (`CalculatePath` uses links). Which of "the door's spot snaps to a catwalk or roof piece" and "the stairs up to it aren't on the NavMesh" isn't in that log; the new `main_entrance` fact says (the door's spot against the NavMesh and the colliders, off-mesh links and NavMeshLinks within 40 m, and where the door-to-ship path stops). What a player saw in 0.4.1: the main entrance to the ship line (default, inside and outside) was a 25 m stub at the door that never reached the ship (also on the monitor), and lines to the main entrance followed the ground to its nearest point to the door and stopped there, straight to the door only if that was under 15 m. The game test adds `partial_routes` and `routes_reach` (no route left short), logs each partial route's finish, straight metres and why, compares a finished route with the game's own paths over the same walked pieces, and leaves the straight bits out of `on_the_ground` (counted apart). The outside pictures (`<moon>-1-outside.png`, `<moon>-1b-outside-all.png`) are taken by a camera of its own 12 m above and 14 m behind the ship (`elevatorTransform`), looking at the main entrance, copying the player camera's settings (`Camera.CopyFrom`, `HDAdditionalCameraData.CopyTo`) into its own render texture, so no HUD and no screen fade; it waits 0.6 s for exposure and tries again every 0.5 s (up to 3 s) while the picture is black. The `shot_*` facts log its position, target, average brightness and the player camera's, with a `shot_*_not_black` check.

**0.4.2** (2026-12-12): built and checked in code; not run in the game yet. Game test only (the release DLL places markers as 0.4.1 did). The laptop's full-pack run of 0.4.1 on Experimentation passed 24 of 25: `on_the_ground` failed with 216 of 6,567 markers more than 0.4 m off (0.3.1's ray 494; worst 2.8 m; every main-entrance route was a partial NavMesh path). `Off()` took the first floor from 3 m above, so a marker on the ground under a catwalk, pipe, stairs or the ship's hull read as floating by the height of what was over it. That is the likely cause (none of the 216 was over a 3 m drop, which reads 3.0); the next run's Debug lines will confirm it. It now takes the nearest floor in the column (`Physics.RaycastAll`, 3 m up to 3 m down) and counts a floor above the marker against it when a ray up from the marker hits no underside (inside a rock or hill). It is never higher than the old measure for the same marker, so Titan stays at 6 or fewer. The `ground` fact splits the off markers into floating, buried and no floor, and counts those the old check flagged under cover; a Debug line `TL ground worst:` lists the worst 8 (position, metres off, the line, sideways move from the line, whether on a partial route's straight end, the colliders over and under it).

**0.4.1** (2026-12-12): built and checked in code; not run in the game yet. The game test adds `monitor_arrows` (both looks on the monitor: at least one arrow towards a door and one towards the ship) and its radar pictures (`<moon>-0-monitor.png`) show them.

**0.3.1** (2026-12-09; one game patch fewer, 5gy slim; Core essentials, LobbyCompatibility, Blame Finder): solo, March in rain,
Debug build: all 24 checks passed, including `entered_main` (the door you came in by is remembered) and the inside
lines that use it. Blame Finder: one known LethalLevelLoader error, nothing from Trail Lines.

**0.2.0** (2026-12-08; Modpack Harmonizer 0.1.23, Core essentials, LobbyCompatibility, Blame Finder):

- **Solo, March** (fog, then clear), two runs: all 19 checks passed in each. New checks: 5 monitor lines (main entrance to the ship, 3 fire exits, the followed player to the ship), on layer 14 (MapRadar), which the radar camera draws and the player's camera doesn't; scan switched off leaves the monitor lines; monitor switched off leaves the scan lines. The test saved what the radar camera sees (`docs/monitor.png`, zoomed out). Run 2 has the brighter, wider lines.
- **Two game copies over LAN (Vow)**: the monitor checks passed on both sides; client 19 of 19, host 17 of 19: the smoke test carried the host back to the ship to collect scrap in the middle of the inside checks, so two inside scans ran from the ship (one line, as expected there). 0 host/client differences.

**0.1.1** (2026-12-06 night; same setup, Modpack Harmonizer 0.1.18):

- **Solo, March in rain**, starting from a 0.1.0 settings file (moved to the new defaults): 73 routes, 3,110 m in hazards on the plain paths -> 1,088 m on the lines; in the ship only the main-entrance-to-ship line, outside you to the ship + main entrance to the ship, inside you to the main entrance + main entrance to the ship, colours green / blue / red. 15 of 15. (Run 1 failed: the test stood the player in the lake, and two fire exit lines touched 3 m more hazard than the plain path; both fixed.)
- **Two game copies over LAN (Vow, rain)**: 15 of 15 on each side, 0 host/client differences.
- Screenshots in `docs/` (from that March run).

**0.1.0**: game v81, 2026-12-06, automated runs on one laptop, each with Modpack Builder's Core essentials, LobbyCompatibility and Blame Finder (full table: [TESTING.md](TESTING.md)):

- **Solo, March in rain** (quicksand, the lake marked as NavMesh "Water"): 73 routes; the game's plain paths spent 2,677 m in hazards (2,435 m in deep water), Trail Lines' lines 653 m, for 12% more walking. All 13 in-game checks passed.
- **Solo, Vow in rain**: 44 routes; 440 m in quicksand -> 21 m, 5% more walking. 14 of 14.
- **Solo, Experimentation, clear**: 44 routes, nothing in the way, lines identical to the plain paths. 14 of 14.
- **Two game copies over LAN (Vow)**: host and client each drew their own lines (ship, outside, inside, every exit); 15 of 15 on each side, 0 host/client differences.
- **LAN with the client missing Trail Lines**: the host refused the client every time (network marker).
- In every run: no errors or warnings from Trail Lines. The slowest single line took 118 ms with two game copies paging on a 16 GB laptop, up to 60 ms alone.

**Not tested yet:** two people playing together (it stays a pre-release until then), modded moons, the mineshaft elevator case, LethalConfig's menu in the game (the settings were read and applied), and a line through rain-spawned quicksand on a LAN client (the test forces rain on the host only).
