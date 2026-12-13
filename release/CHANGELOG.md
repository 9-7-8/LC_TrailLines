# Changelog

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
