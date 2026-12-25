# Trail Lines

**Never lose the way back to the ship again. Press scan and follow the glowing line.**

You're deep inside the facility, arms full of scrap, every corridor looks the same and something is breathing behind
you. Or you're out on a dark, foggy moon and the ship could be anywhere. Trail Lines turns your scan into directions:
a glowing line on the ground, showing the way for a few seconds, then fading out.

![Inside: green to the main entrance](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/inside-green.png)

## What you get

Twelve lines, each its own purchase in the terminal store. Ten show when you scan **outside**, two when you scan
**inside the facility**.

| Line | What it draws | Price |
|---|---|---|
| Ship -> Main entrance | the ship to the main entrance (green) | $40 |
| Ship -> Dropship | the ship to where the dropship lands (amber) | $50 |
| Main entrance -> Ship | the main entrance to the ship (blue) | $60 |
| Dropship -> Ship | where the dropship lands to the ship (blue) | $70 |
| Ship -> Fire exits | the ship to each fire exit (red) | $80 |
| Fire exits -> Ship | each fire exit to the ship (blue) | $100 |
| Player -> Ship, Main entrance, Fire exits or Dropship | you to that place | $150 each |
| Inside: Player -> Main entrance | you to the main entrance's inside door, the way out (green) | $175 |
| Inside: Player -> Fire exits | you to each fire exit's inside door (red) | $175 |

- **Buy one** at the terminal by typing its name, for example `ship to main`, `player to dropship` or
  `buy player to fire exits inside`. `info` and the name says what it draws. `trail lines` lists all twelve and which
  you have. A bought line stays with the ship until the crew is fired.
- **One colour per place:** green = main entrance, blue = ship, red = fire exit, amber = dropship. Small arrows on the
  ground point the way: a single v towards the facility, a double v towards the ship. Dots are a setting.
- **It leads you around danger:** quicksand, deep water, death pits, landmines and very steep slopes, as long as the
  detour isn't silly. Where there's no safe way, the line takes the shortest crossing.
- **On the ship's monitor too.** While the ship is landed, the radar shows the way between the main entrance and the
  ship, between the ship and each fire exit, and from the player you're watching back to the ship, once the crew has the
  matching outside lines. Whoever stays on the ship can talk the crew home.
- **Only when you scan.** Lines glow for about 3 seconds, then fade. No clutter while you play.

![Outside: blue lines to the ship](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/outside-blue.png)

![The ship's monitor with the routes to the fire exits and the ship](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/monitor.png)

## What it needs

- Lethal Company v81, [BepInEx 5](https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/) and
  [LethalLib](https://thunderstore.io/c/lethal-company/p/Evaisa/LethalLib/).
- **Everyone in the lobby needs it.** It helps you find your way, so the game refuses lobbies where someone is missing
  it. The host's settings and purchases count for everyone.
- Works with [Store Sections](https://github.com/9-7-8/LC_StoreSections) (the lines get their own TRAIL LINES heading;
  without it they're at the end of the item list),
  [LethalConfig](https://thunderstore.io/c/lethal-company/p/AinaVT/LethalConfig/) (settings in game) and
  [LobbyCompatibility](https://thunderstore.io/c/lethal-company/p/BMX/LobbyCompatibility/).
- It does the job of indoor exit-line mods, so you can use it instead of one. Running both shows two lines indoors.

## Settings

In the BepInEx config (`nine78.traillines.cfg`) or LethalConfig's menu. All apply at once.

- **Each line** is `Enabled` (always on, not in the store), `Store` (bought in the terminal, the default) or `Disabled`,
  with its own price.
- `ShowWhenScanning` and `ShowOnShipMonitor` turn the scan lines and the monitor lines on or off.
- **Look:** the four colours, `ShowSeconds` (3), `FadeSeconds` (1.2), arrows or dots inside and outside, sizes and glow.
- **Safety:** what to go around (`AvoidQuicksand`, `AvoidWater`, `AvoidDeathPits`, `AvoidMines`, `AvoidSteepSlopes`),
  how far to keep away and how long a detour may be.

## Install

Download the zip from the [releases page](https://github.com/9-7-8/LC_TrailLines/releases) and import it in your mod
manager (r2modman or Gale: import local mod), or copy the zip's `BepInEx` folder into the game folder.

## Known limits

- A line is a snapshot from where you scanned. Scan again after you move.
- The dropship lines go to the dropship's landing spot, landed or not. On moons with no dropship they draw nothing.
- On a moon with gaps in its walking map, a line may end where walking ends.

## Testing

Tested with automated game runs on v81, alone and in a large modpack: several moons, rain (quicksand), water, steep
ground, inside and outside, the store, the monitor, and two game copies over LAN. Not yet played by two people; it stays
a pre-release until then. Modded moons and the mineshaft elevator have not been tested.

## Licence

[GPL-3.0](https://github.com/9-7-8/LC_TrailLines/blob/HEAD/LICENSE). Our own code and art; nothing is taken from another
mod.

Developers: see [DEVELOPERS.md](https://github.com/9-7-8/LC_TrailLines/blob/HEAD/DEVELOPERS.md).
