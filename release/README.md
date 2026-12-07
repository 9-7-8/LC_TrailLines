# Trail Lines

**Never lose the entrance, the fire exits or the way out again. Press scan and follow the glowing line.**

You land on a moon you don't know, it's dark and foggy, and the facility could be anywhere. Or you're deep inside, arms full of scrap, and every corridor looks the same. Trail Lines turns your scan into directions: a glowing dotted line on the ground, showing the way for a couple of seconds, then fading out.

![Lines from the ship on Experimentation](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/outside-experimentation.png)

## What it shows

- **From the ship to the main entrance** and **to every fire exit**, as soon as you've landed. Scan from the ship and you know where to go.
- **From you to the main entrance** when you're out on the moon and lost.
- **From you to the door you came in through** when you're inside the facility. Optional: lines to every exit.
- Main entrance lines glow in the game's HUD orange, fire exit lines in warning red.

![Back to the door you came in, inside the facility](https://raw.githubusercontent.com/9-7-8/LC_TrailLines/master/docs/inside-march.png)

## It leads you around danger

Plain pathfinding walks you straight into the mud. Trail Lines goes **around quicksand pits** (rain leaves them all over a moon), **around deep water** you could drown in (over the bridge or along the shore), around **death drops** and **landmines**, as long as the detour isn't silly. Where there's no safe way, the line takes the shortest crossing.

## Feels like part of the game

- Only shows when you scan, a couple of seconds, then fades: no clutter on your screen while you play.
- The dots sit on the ground and run out towards the door as they appear.
- Every line can be switched on or off, and the colours, timing, dot size and what to avoid are all in **LethalConfig**.

## Good to know

- **Everyone in the lobby needs it**: it helps you find your way, so the game refuses mixed lobbies. LobbyCompatibility shows it too.
- It does the job of exit-line mods indoors as well, so you can use it instead of one.
- On a modded moon with gaps in its walking map, a line ends where walking ends instead of pointing off a cliff.

## Testing

Tested in game on v81 with the Core essentials of the Modpack Builder list and Blame Finder: solo on several moons, in rain (quicksand) and with water, inside and outside, and with two game copies over LAN. Not yet played by two people; this is a pre-release until then. Details on [GitHub](https://github.com/9-7-8/LC_TrailLines).
