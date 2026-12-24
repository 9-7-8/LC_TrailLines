# Trail Lines

**Never lose the way back to the ship again. Press scan and follow the glowing line.**

You're deep inside the facility, arms full of scrap, every corridor looks the same and something is breathing behind you. Or you're out on a dark, foggy moon and the ship could be anywhere. Trail Lines turns your scan into directions: a glowing dotted line on the ground, showing the way for a couple of seconds, then fading out.

![Inside: green to the main entrance](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/inside-green.png)

## What it shows

Twelve lines: ten for scans **outside** and two for scans **inside the facility**. Each is its own purchase in the terminal store, under its own **TRAIL LINES** heading (with Store Sections; without it they're at the end of the item list).

| Outside line (when you scan outside) | What it draws | Price |
|---|---|---|
| Ship -> Main entrance | the ship to the main entrance, arrows to the main entrance (green) | $40 |
| Ship -> Dropship | the ship to where the dropship lands, arrows to the dropship (amber) | $50 |
| Main entrance -> Ship | the main entrance to the ship, arrows to the ship (blue) | $60 |
| Dropship -> Ship | where the dropship lands to the ship (blue) | $70 |
| Ship -> Fire exits | the ship to each fire exit (red) | $80 |
| Fire exits -> Ship | each fire exit to the ship (blue) | $100 |
| Player -> Ship | you to the ship (blue) | $150 |
| Player -> Main entrance | you to the main entrance (green) | $150 |
| Player -> Fire exits | you to each fire exit's outside door (red) | $150 |
| Player -> Dropship | you to where the dropship lands (amber) | $150 |

| Inside line (when you scan inside the facility) | What it draws | Price |
|---|---|---|
| Player -> Main entrance | you to the main entrance's inside door: the way out (green) | $175 |
| Player -> Fire exits | you to each fire exit's inside door (red) | $175 |

The dropship lines go to the dropship's landing spot, whether or not it has landed yet, on moons that have a dropship (on the others they draw nothing).

- **Buy one** at the terminal by typing its name, for example `ship to main`, `player to dropship` or `buy player to fire exits inside`. `info` and the name tells you what it draws; `trail lines` lists all twelve and which you have. Once bought it stays with the ship until the crew is fired.
- **Every line is a setting:** **Enabled** (always on, not in the store), **Store** (bought in the terminal, the default) or **Disabled** (off, not in the store), each with its own price. The host's settings and purchases count for everyone.
- Bought both ways between the ship and a door or the dropship? They make one line, with both arrows taking turns.
- One colour per place, so you always know where a line leads: green = main entrance, blue = ship, red = fire exit, amber = dropship.

![Outside: blue lines to the ship](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/outside-blue.png)

<details><summary>All three colours at once (every line switched on)</summary>

![Green, blue and red lines outside](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/outside-all-colours.png)

</details>

## On the ship's monitor too

Whoever stays on the ship sees the routes on the **radar monitor** while the ship is landed: the way between the main entrance and the ship (once the crew has Ship -> Main entrance or Main entrance -> Ship, outside), between the ship and every **fire exit** (Ship -> Fire exits or Fire exits -> Ship, outside), and, when the player you're watching is outside, the way from them back to the ship (Player -> Ship, outside). Now you can actually talk your crew home. Inside the facility the game's own line to the main entrance does the rest.

![The ship's monitor with the routes to the fire exits and the ship](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/monitor.png)

**Arrows show which way is which.** Along every monitor line sit arrows, sized for the radar:

- **Single v, in the door's colour** (green for the main entrance, red for a fire exit): this way to the **facility**.
- **Double v, in the ship's blue:** this way to the **ship**.

A line between the ship and a door has both, taking turns, so the person on the monitor can say "follow the double arrows" or "follow the green ones" without guessing which end is which. The scan lines outside use the same two arrows.

Scan lines and monitor lines each have their own on/off switch, and so do the arrows (`ShipAndFacilityArrows`).

## It leads you around danger

Plain pathfinding walks you straight into the mud. Trail Lines goes **around quicksand pits** (rain leaves them all over a moon), **around deep water** you could drown in (over the bridge or along the shore), around **death drops** and **landmines**, as long as the detour isn't silly. Where there's no safe way, the line takes the shortest crossing.

## Feels like part of the game

- Only shows when you scan, a couple of seconds, then fades: no clutter on your screen while you play.
- Small v-shaped arrows sit on the ground, also on steep moons (dots are a setting, inside and outside separately). Inside they point to the exit; outside a single v points to the facility and a double blue v to the ship. They run out along the line as they appear.
- Every line can be Enabled, sold or Disabled, and the colours, timing, dot size and what to avoid are all in **LethalConfig**.
- Lost in the dark? The colours are bright enough to read on the darkest moons, through fog and rain.

## Good to know

- **Everyone in the lobby needs it**: it helps you find your way, so the game refuses mixed lobbies. LobbyCompatibility shows it too.
- It does the job of exit-line mods indoors as well, so you can use it instead of one.
- On a modded moon with gaps in its walking map, a line ends where walking ends instead of pointing off a cliff.

## Testing

Tested in game on v81 with the Core essentials of the Modpack Builder list and Blame Finder: solo on several moons, in rain (quicksand) and with water, inside and outside, and with two game copies over LAN. Not yet played by two people; this is a pre-release until then. Details on [GitHub](https://github.com/9-7-8/LC_TrailLines).
