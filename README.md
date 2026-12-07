# Trail Lines (LC_TrailLines)

A Lethal Company (v81) BepInEx mod: press scan and glowing dotted lines on the ground show the way, for a couple of seconds, then fade.

- **Outside** (and from inside the ship): from the ship's door to the **main entrance** and to **each fire exit**, and from you to the main entrance.
- **Inside the facility**: from you to the **door you came in through** (optionally to every exit).
- Outdoor lines go **around quicksand, deep water, death pits and landmines**.

GUID `nine78.traillines`, Thunderstore name `Trail_Lines`, version 0.1.0 (GitHub pre-release; not on Thunderstore). No dependencies besides BepInEx. Soft: LethalConfig (every setting), LobbyCompatibility (registered as Everyone / Minor). Licence GPL-3.0. Player-facing page: [`release/README.md`](release/README.md).

It is meant to replace indoor exit-line mods (for example ExitLineFromEnteredDoor) as well as add the outdoor lines; it is our own code and art, nothing is taken from another mod. Running both at once works but shows two lines indoors.

## How it works

### Scan, routes, dots (`Trails.cs`)

- **Scan:** a `MonoBehaviour` watches `HUDManager.playerPingingScan`; it jumps to 0.3 when the game accepts a scan (`HUDManager.PingScan_performed`), so a rising edge is one scan, from the keyboard or from a mod that scans for you. No game method is patched for this.
- **Which lines:** from the settings and where you are. Outside: ship door (`StartOfRound.shipDoorNode`) to each outside `EntranceTeleport` (`isEntranceToBuilding`; `entranceId 0` = main, others = fire exits), and you to the main entrance unless you're at the ship (inside it, or within 20 m of its door) and the ship line is on. Inside: you to the inside `EntranceTeleport` with the id of the door you came in through, or the nearest when unknown; optionally every inside door. In the mineshaft, while you're more than 10 m below the elevator's top, a line to a door above ends at the elevator's bottom (the walking map doesn't run through the elevator).
- **Routes are worked out one per frame** (never more than one route's cost in a frame). Lines from the ship are worked out once per landing and reused.
- **Dots:** one quad per dot (Unity's built-in quad mesh, `HDRP/Unlit`, no shadows), every `DotSpacing` metres (spaced out further on very long lines, at most 500 per line), dropped onto the ground with a raycast (`collidersAndRoomMaskAndDefault`) because the walking map's straight segments cut through bumps, and turned to face your camera each frame. They run out from the start towards the door in 0.5 s, glow (colour times `Glow`, with a slight shimmer) for `ShowSeconds`, then dim and shrink over `FadeSeconds`, and are destroyed. A new scan replaces the lines. They're a snapshot from where you scanned.
- **Colours** follow the stylebook: the HUD orange `#FF6A00` for the main entrance, warning red for fire exits; both settings.

### Routes that avoid hazards (`Router.cs`, `Hazards.cs`)

The game's walking map (Unity NavMesh) doesn't mark quicksand: rain's quicksand is spawned on a random walkable spot (`RoundManager.SpawnOutsideHazards`), so a plain path walks straight through it. Some moons do mark water as the NavMesh area "Water" (March: about a sixth of its NavMesh, under the lake), but with the same cost as land. So:

1. **Water area cost:** when the NavMesh has a "Water" area and AvoidWater is on, every path query uses a `NavMeshQueryFilter` with that area 30 times as costly, so Unity's own search goes around water where it can (plain query as a fallback).
2. **Hazards gathered per scan:** `QuicksandTrigger` (quicksand; outdoor water when `isWater`, counted only where it's deeper than 1.6 m below its top, because the game drowns you when your eyes are inside the water's bounds, `PlayerControllerB`: `underwaterCollider.bounds.Contains(camera)`; indoor water skipped), `KillLocalPlayer` triggers (death pits) and `Landmine`s not yet gone off, each grown by `HazardMargin`, in an 8 m grid.
3. **Detours:** walk the path in 0.5 m steps; at the first hazard, try waypoints in two rings around it (small hazards) and steps sideways from where the path meets it (any size), snapped to the NavMesh; keep the one whose two legs cost least (length plus 30 m per metre in quicksand or deep water, 300 for a mine, 1000 for a death pit). Repeat for the next hazard (up to 10, and at most 60 ms per line). A hazard nothing goes around, or whose detour would be longer than `MaxDetour` times the direct path, is crossed the short way and not looked at again; one at your feet or at the door is ignored.
4. **Gaps:** if the NavMesh doesn't reach the door, the line ends where walking ends, with a straight piece only when the rest is under 15 m.

### Everyone needs it

The lines help one player find their way, so everyone in the lobby must have the mod (Thunderstore's fairness rule). An empty network prefab with this mod's own ID (`NetworkMarker.cs`, added in a `GameNetworkManager.Start` postfix) goes into the game's prefab list, which the game compares when someone joins, so mixed lobbies are refused. LobbyCompatibility, when installed, lists it as required by everyone (same minor version).

### Game methods patched

| Method | Patch | Why |
|---|---|---|
| `EntranceTeleport.TeleportPlayer` | postfix | Remember which door the local player went in through (it runs only for the player using the door). |
| `StartOfRound.ShipHasLeft` | postfix | Forget that door when the ship leaves. |
| `GameNetworkManager.Start` | postfix | Register the network marker. |

## Settings

All in `nine78.traillines.cfg` and in LethalConfig; all apply at once.

| Section | Setting | Default | Meaning |
|---|---|---|---|
| General | Enabled | true | Lines on or off. |
| Routes | ShipToMainEntrance | true | Ship's door to the main entrance (outside / in the ship). |
| Routes | ShipToFireExits | true | Ship's door to each fire exit. |
| Routes | YouToMainEntrance | true | You to the main entrance, outside (left out at the ship when the ship line is on). |
| Routes | YouToEnteredDoor | true | Inside: you to the door you came in through. |
| Routes | YouToEveryExit | false | Inside: you to every exit. |
| Look | MainEntranceColor / FireExitColor | FF6A00 / FF1A1A | Line colours. |
| Look | ShowSeconds / FadeSeconds | 3 / 1.2 | Time at full glow, and the fade. |
| Look | DotSize / DotSpacing / Glow | 0.1 / 0.9 / 1 | Dot size and gap in metres, brightness. |
| Safety | AvoidQuicksand / AvoidWater / AvoidDeathPits / AvoidMines | true | What lines go around. |
| Safety | HazardMargin / MaxDetour | 1.5 / 3 | Metres kept from hazards; longest detour as a multiple of the direct route. |

## Source files

`Plugin.cs` (settings), `Trails.cs` (scan, lines, dots), `Doors.cs` (doors, ship, entered door, elevator), `Router.cs` + `Hazards.cs` (routes), `NetworkMarker.cs`, `LobbyCompat.cs`, `LethalConfigSupport.cs`. `SelfTest/SelfTest.cs` is the game test, in Debug builds only (the Release build leaves the folder out; `tools/package_release.py` decompiles the release DLL and refuses test code).

## Building

`python -I tools/package_release.py`: Release build against the game's `Managed` folder and a profile with BepInEx, LethalConfig and LobbyCompatibility (paths in the csproj), the test-code check, and the Thunderstore-format zip. `tools/make_icon.py` draws the icon.

## Testing

Game v81, 2026-12-06, automated runs on one laptop, each with Modpack Builder's Core essentials, LobbyCompatibility and Blame Finder (full table: [TESTING.md](TESTING.md)):

- **Solo, March in rain** (quicksand, the lake marked as NavMesh "Water"): 73 routes; the game's plain paths spent 2,677 m in hazards (2,435 m in deep water), Trail Lines' lines 653 m, for 12% more walking. All 13 in-game checks passed.
- **Solo, Vow in rain**: 44 routes; 440 m in quicksand -> 21 m, 5% more walking. 14 of 14.
- **Solo, Experimentation, clear**: 44 routes, nothing in the way, lines identical to the plain paths. 14 of 14.
- **Two game copies over LAN (Vow)**: host and client each drew their own lines (ship, outside, inside, every exit); 15 of 15 on each side, 0 host/client differences.
- **LAN with the client missing Trail Lines**: the host refused the client every time (network marker).
- In every run: no errors or warnings from Trail Lines. The slowest single line took 118 ms with two game copies paging on a 16 GB laptop, up to 60 ms alone.

**Not tested yet:** two people playing together (it stays a pre-release until then), modded moons, the mineshaft elevator case, LethalConfig's menu in the game (the settings were read and applied), and a line through rain-spawned quicksand on a LAN client (the test forces rain on the host only).
