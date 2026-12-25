# Changelog

## 0.6.9
- Code clean-up; no change in behaviour.

## 0.6.8
- Lighter on the game, with the same lines. A very steep stretch that a line can't get around is now marked once; before, it was marked again on every pass and every 2 seconds for the ship's monitor, so routes got slower the longer a landing went on, and each pass was spent on the same stretch instead of the next hazard.
- The ship's monitor no longer works out the followed player's line again every 2 seconds while they stand still (within 1 m), and no longer builds a piece of text every frame to see whether a setting changed.
- Starts a little faster with Store Sections installed (its section is found without searching every loaded mod), and the settings file is written once at start-up instead of 51 times.
- Scans make less garbage for the game to clean up (the check for markers inside something solid, and the colour settings, read once per scan).

## 0.6.7
- Fixed: on Experimentation, a player standing at certain spots outside could get a wrong main entrance line: a 2 m stub ending in the open, or a 35 m straight dotted line through the air. The spot sometimes lands on a sliver of the walking map a couple of metres across, 1 to 2 m from the main ground, and the line started on that sliver. Now, when the start's walking map doesn't get near the destination, the line starts from a point up to 8 m away that is joined better, after a short dotted bit.

## 0.6.6
- No change to the lines drawn. The game test's `routes_reach` check now names each route that stops short: its line, start, length, how far from the target it ends, and why. Test only.

## 0.6.5
- No change to the lines drawn. On Vow, 0.6.4's test stood the player on an AI node over the ravine (y -1.0), and they fell 37 m. Now the test's outside spot has to be somewhere to stand: on the walking map within 2 m, with a whole path from the ship, ground within 1 m below, not on the collapsing bridge, and out of hazards. Nodes that fail are logged with the reason (`test_spot_rejected`). After the teleport, `test_spot_stable` fails with "test spot not stable" if the player has moved more than 2 m. Test only.

## 0.6.4
- No change to the lines drawn. The game test picks its outside spot more than 25 m from both the ship and the main entrance. Near the ship, "you to the ship" and "you to the main entrance" are left out on purpose, and the followed player's monitor line goes while they're in the ship room. On Vow, 0.6.3's better ground search shifted which spot the test picked, most likely to one by the ship. The test now logs the spot (`test_spot`), where you stand and which lines a scan left out and why (`you_now`, and in `outside_lines`). Trail Lines keeps that list for the test. Test only otherwise.

## 0.6.3
- Fixed: markers hanging in the air where a line goes straight down into a dip and up the other side (Vow's ravine): the straight bit between the two rims ran more than 6 m over the ground, out of reach of the marker's ground search. They now sit on the ground under the line.
- Fixed: on Vow the dropship lines still drew nothing after 0.6.2. The landing spot was on the walking map, but most likely on a piece not joined to the ship's. The line now leads to the nearest spot by the landing spot (up to 15 m) that the ship's walking map reaches, or to where it gets closest.
- The game test says why a dropship route failed (`dropship_route`).

## 0.6.2
- Fixed: the dropship lines could draw nothing on moons where the dropship lands away from the walking map (Vow). The landing spot is now moved onto the walking map nearest to it, up to 20 m away.
- The game test says how far the landing spot was from the walking map, and its ground check lists floating, buried and no-floor markers by what they are over or under, with the worst spots in the log. Test only otherwise.

## 0.6.1
- The ship's monitor draws the followed player's line again straight after a line is bought or a setting changes (it came back up to 2 seconds later).
- The game test's monitor checks switch on Ship -> Fire exits (outside) before counting a monitor line per fire exit: since 0.5.0 a fire exit's monitor line needs an outside fire exit line, and the test's start lines leave them off. The store check waits for the monitor to redraw after the lines' settings change. Test only otherwise; the lines are drawn as in 0.6.0.

## 0.6.0
- Inside lines cleaned up: inside the facility a scan now draws only **Player -> Main entrance** and **Player -> Fire exits**. The inside Ship -> Main entrance, Main entrance -> Ship, Ship -> Fire exits, Fire exits -> Ship and Player -> Ship lines are gone (settings, prices and store items); their old keys are dropped from the settings file. The outside lines are unchanged.
- New outside lines to the **dropship**: Player -> Dropship ($150), Ship -> Dropship ($50) and Dropship -> Ship ($70), each Enabled / Store / Disabled with a price, like the others. They lead to where the dropship lands, whether it has landed yet or not, on moons that have one (nothing on the others). Amber (`Look/DropshipLineColor`). Typed at the terminal as `player to dropship`, `ship to drop ship`, and so on.
- Clearer descriptions: the settings and store texts say each line is for scans outside or inside, and the old references to the [Lines] section are gone.
- Everyone in the lobby needs 0.6.0 (the line list changed).

## 0.5.0
- New: every line is its own store purchase, under its own **TRAIL LINES** heading in the store (with Store Sections 0.2.0 or later). Seven routes, each for scans outside and for scans inside the facility: Ship -> Main entrance ($40 / $50 inside), Main entrance -> Ship ($60 / $70), Ship -> Fire exits ($80 / $90), Fire exits -> Ship ($100 / $110), Player -> Ship ($150 / $200), Player -> Fire exits ($150 / $175), Player -> Main entrance ($150 / $175).
- Each line has a setting, Enabled (always on, not in the store), Store (the default) or Disabled (off, not in the store), and a price, under [Outside lines] and [Inside lines]. The host's settings count; purchases are made by the host, saved with the ship, sent to everyone, and lost when the crew is fired.
- Each item's store line says where it starts and ends and whether it is outside or inside; `info <name>` explains what it draws, and `trail lines` lists all fourteen.
- One-way lines: a line bought one way has arrows pointing that way only (blue to the ship, green to the main entrance, red to a fire exit). Both ways between the ship and a door make one line with both arrows, as before.
- New line: you to each fire exit outside (Player -> Fire exits, outside).
- The ship's monitor shows the main entrance and fire exit lines once the crew has either direction outside, and the followed player's line with Player -> Ship (outside).
- Removed: `UnlockedBy` (Free / Store / CompanyRnD) and `StorePrice`, the [Lines] switches, `YouToEnteredDoor` and `YouToEveryExit` (Player -> Main entrance and Player -> Fire exits inside cover every exit). Their keys are dropped from the settings file. The Company R&D research project is gone. Everything starts as Store, so a crew that had the lines for free buys them now, or the host sets them to Enabled.

## 0.4.6
- No change in the game: the lines are drawn exactly as in 0.4.5. The game test keeps the player alive while it runs (a modded enemy killed the player in 0.4.5's test run, and a dead player gets no lines, so most checks failed), and marks checks made after a death as void. Test only.

## 0.4.5
- Fixed: on Experimentation, markers where the lines cross the raised railway bridge were still inside its solid ends. They now go on top of the bridge, and a marker with no spot nearby outside solid matter is left out instead of hidden inside it.
- Fixed: on steep slopes (the hillside next to Experimentation's ship) a few markers floated up to 1 m over the ground; they now sit on it.

## 0.4.4
- Fixed: on Experimentation, markers next to the raised railway bridge were placed inside its solid end, out of sight (the game's walking map runs on the ground under it there). A marker whose spot is inside something solid now goes on the ground straight under the line, or on top of what it was inside.
- The game test's list of the worst-placed markers shows each spot once, with how many lines pass it. Test only.

## 0.4.3
- Fixed: where the game's walking map doesn't reach a door (Experimentation's main entrance in a large pack: it sits on a piece of the map of its own), the lines now get there. Before, the main entrance to the ship line was a 25 m stub at the door that never reached the ship, and lines to the main entrance stopped where the ground's walking map ended. Now a line that ends near the door is finished with a straight bit, and two pieces of the walking map are joined where they come nearest (up to 40 m apart), each piece still going around hazards. The bits off the walking map are drawn as small dots, twice as close, in the line's colour.
- The game test's outside pictures are taken from a fixed spot above and behind the ship, looking at the main entrance, with a camera of its own (0.4.1's came out black in a full pack). Test only.

## 0.4.2
- No change in the game: the markers are placed exactly as in 0.4.1. This version fixes the game test's ground check, which counted a marker lying on the ground under something (a catwalk, a pipe, stairs, the ship's hull) as floating by the height of whatever was over it. It now measures from the nearest floor in the column and still counts a marker inside a rock or a hill as off. The test's debug log lists the worst few markers (where, how far off, what they're over or under) so the next run shows what's left.

## 0.4.1
- New: arrows on the ship's monitor. Along every line on the radar, every few metres and sized for the radar's zoom, arrows show which way is which: **towards the facility** (the main entrance or a fire exit), a single v in that door's colour (green or red); **towards the ship**, a double v in the ship's blue. A line between the ship and a door alternates the two; the followed player's line to the ship has only ship arrows.
- The scan lines outside use the same two looks: on the lines that touch the ship, arrows towards the ship are double blue v's, and the main entrance to ship and ship to fire exit lines alternate them with single v's towards the door. Inside the facility nothing changes.
- New setting `Look/ShipAndFacilityArrows` (on). Off: plain lines on the monitor and 0.4.0's scan arrows.

## 0.4.0
- New: the lines are small v-shaped arrows lying on the ground, pointing towards the facility's entrance (the main entrance or a fire exit; on a line to the ship that doesn't touch an entrance, towards the ship). `InsideMarkers` and `OutsideMarkers` choose Arrows or Dots separately; `ArrowSize` sets their width.
- Steep moons: markers are put on the ground through the walking map first, so they no longer sink into slopes or float over dips where the old short ray missed.
- Steep moons: lines go around very steep slopes instead of climbing them (`AvoidSteepSlopes`, on; `SteepSlopeAngle`, 45 degrees). Stairs stay in.

## 0.3.1
- Smaller: one game patch fewer. The door you came in by is remembered for that landing by the day's map seed, instead of being cleared when the ship leaves. No change in what you see.

## 0.3.0
- New: choose how the crew gets the lines with `UnlockedBy`: Free (the default, as before), Store (a ship upgrade bought once, `StorePrice` 150 by default) or CompanyRnD (a research project in Company R&D; without Company R&D they're free and the log says so once). The host's choice and price apply to everyone.
- Now needs LethalLib (for the store upgrade).

## 0.2.0
- New: the lines on the ship's monitor. While the ship is landed, the radar map shows the way from the main entrance to the ship, from the ship to each fire exit, and from the player you're watching to the ship when they're outside. Same safe routes as the scan lines.
- New settings: ShowWhenScanning and ShowOnShipMonitor turn the scan lines and the monitor lines on or off separately; [Monitor] has a switch for each monitor line.

## 0.1.1
- New defaults: the way back. Inside, a line from you to the main entrance and on from the main entrance to the ship; outside, a line from you to the ship. Every other line (ship to fire exits, you to the main entrance outside, you to the door you came in, you to every exit) is still a setting, off by default.
- New colours by where a line leads: to the main entrance green, to the ship blue, to a fire exit red (all settings).
- Settings renamed (section Routes is now Lines), so settings from 0.1.0 move to the new defaults.
- A line is never nearer hazards than the game's own path (two fire exit lines on March touched 3 m more).

## 0.1.0
- First release (GitHub pre-release). Scan: glowing dotted lines on the ground from the ship to the main entrance and each fire exit, from you to the main entrance outside, and from you to the door you came in through inside (or every exit). They show a few seconds, then fade. Outdoor lines go around quicksand, deep water, death pits and landmines. Every setting in LethalConfig; everyone in the lobby needs it (network marker, LobbyCompatibility).
