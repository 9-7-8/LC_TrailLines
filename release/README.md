# Trail Lines

**Never lose the way back to the ship again. Press scan and follow the glowing line.**

You're deep inside the facility, arms full of scrap, every corridor looks the same and something is breathing behind you. Or you're out on a dark, foggy moon and the ship could be anywhere. Trail Lines turns your scan into directions: a glowing dotted line on the ground, showing the way for a couple of seconds, then fading out.

![Inside: green to the main entrance](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/inside-green.png)

## What it shows

- **Inside the facility:** a **green** line from you to the **main entrance**, and a **blue** line from the main entrance on to the **ship**, waiting outside for when you come out. The whole way home, in one scan.
- **Outside:** a **blue** line from you straight to the **ship**.
- **Want more?** Lines from the ship to every **fire exit** (**red**), from you to the main entrance outside, to the door you came in through or to every exit: each one is a switch in the settings.
- One colour per place, so you always know where a line leads: green = main entrance, blue = ship, red = fire exit.

![Outside: blue lines to the ship](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/outside-blue.png)

<details><summary>All three colours at once (every line switched on)</summary>

![Green, blue and red lines outside](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/outside-all-colours.png)

</details>

## On the ship's monitor too

Whoever stays on the ship sees the routes on the **radar monitor** while the ship is landed: the way from the main entrance to the ship (blue), from the ship to every **fire exit** (red), and, when the player you're watching is outside, the way from them back to the ship. Now you can actually talk your crew home. Inside the facility the game's own line to the main entrance does the rest.

![The ship's monitor with the routes to the fire exits and the ship](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/monitor.png)

**Arrows show which way is which.** Along every monitor line sit arrows, sized for the radar:

- **Single v, in the door's colour** (green for the main entrance, red for a fire exit): this way to the **facility**.
- **Double v, in the ship's blue:** this way to the **ship**.

A line between the ship and a door has both, taking turns, so the person on the monitor can say "follow the double arrows" or "follow the green ones" without guessing which end is which. The scan lines outside use the same two arrows.

Scan lines and monitor lines each have their own on/off switch, and so do the arrows (`ShipAndFacilityArrows`).

## Free, bought, or researched

By default the lines just work. Want them to be earned? Set `UnlockedBy` to **Store** and the crew buys them once as a ship upgrade (150 credits, or your price), or to **CompanyRnD** and they become a research project in Company R&D.

## It leads you around danger

Plain pathfinding walks you straight into the mud. Trail Lines goes **around quicksand pits** (rain leaves them all over a moon), **around deep water** you could drown in (over the bridge or along the shore), around **death drops** and **landmines**, as long as the detour isn't silly. Where there's no safe way, the line takes the shortest crossing.

## Feels like part of the game

- Only shows when you scan, a couple of seconds, then fades: no clutter on your screen while you play.
- Small v-shaped arrows sit on the ground, also on steep moons (dots are a setting, inside and outside separately). Inside they point to the exit; outside a single v points to the facility and a double blue v to the ship. They run out along the line as they appear.
- Every line can be switched on or off, and the colours, timing, dot size and what to avoid are all in **LethalConfig**.
- Lost in the dark? The colours are bright enough to read on the darkest moons, through fog and rain.

## Good to know

- **Everyone in the lobby needs it**: it helps you find your way, so the game refuses mixed lobbies. LobbyCompatibility shows it too.
- It does the job of exit-line mods indoors as well, so you can use it instead of one.
- On a modded moon with gaps in its walking map, a line ends where walking ends instead of pointing off a cliff.

## Testing

Tested in game on v81 with the Core essentials of the Modpack Builder list and Blame Finder: solo on several moons, in rain (quicksand) and with water, inside and outside, and with two game copies over LAN. Not yet played by two people; this is a pre-release until then. Details on [GitHub](https://github.com/9-7-8/LC_TrailLines).
