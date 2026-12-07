# Changelog

## 0.1.1
- New defaults: the way back. Inside, a line from you to the main entrance and on from the main entrance to the ship; outside, a line from you to the ship. Every other line (ship to fire exits, you to the main entrance outside, you to the door you came in, you to every exit) is still a setting, off by default.
- New colours by where a line leads: to the main entrance green, to the ship blue, to a fire exit red (all settings).
- Settings renamed (section Routes is now Lines), so settings from 0.1.0 move to the new defaults.
- A line is never nearer hazards than the game's own path (two fire exit lines on March touched 3 m more).

## 0.1.0
- First release (GitHub pre-release). Scan: glowing dotted lines on the ground from the ship to the main entrance and each fire exit, from you to the main entrance outside, and from you to the door you came in through inside (or every exit). They show a few seconds, then fade. Outdoor lines go around quicksand, deep water, death pits and landmines. Every setting in LethalConfig; everyone in the lobby needs it (network marker, LobbyCompatibility).
