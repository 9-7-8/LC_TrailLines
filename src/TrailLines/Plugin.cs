using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TrailLinesMod
{
    /// <summary>Trail Lines: scan, and glowing dotted lines along the ground show the way back: inside from you to the main
    /// entrance (green) and on from there to the ship (blue); outside from you to the ship. Lines to fire exits (red), to
    /// the door you came in or to every exit are settings, off by default. They stay a couple of seconds, then fade. Outdoor routes go around quicksand, deep water,
    /// death pits and mines. Everything is drawn on your own screen; everyone in the lobby needs the mod.</summary>
    /// <summary>What a line is drawn with (0.4.0, her ask 2026-12-12: v shapes instead of dots, inside and outside separately).</summary>
    public enum MarkerShape { Arrows, Dots }

    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("evaisa.lethallib")]
    [BepInDependency(Unlock.CrdGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LethalConfigSupport.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LobbyCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nine78.traillines", Name = "Trail Lines", Version = "0.4.6";
        internal const string Description = "Scan to see glowing dotted lines on the ground showing the way back: inside to the main entrance (green), then to the ship (blue); outside straight to the ship. The ship's monitor shows the ways to the ship and the fire exits too. Arrows tell the two ways apart: a single v in the door's colour (green main entrance, red fire exit) points to the facility; a double v in the ship's blue points to the ship. Routes avoid quicksand and water.";
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled, OnScan, OnMonitor, MonitorMainToShip, MonitorFireExits, MonitorFollowed, YouToMainInside, MainToShip, YouToShip, YouToMainOutside, ShipToFireExits,
            YouToEnteredDoor, YouToEveryExit, AvoidQuicksand, AvoidWater, AvoidDeathPits, AvoidMines, AvoidSteep, TwoWayArrows;
        internal static ConfigEntry<string> MainColor, ShipColor, FireColor;
        internal static ConfigEntry<UnlockBy> UnlockedBy;
        internal static ConfigEntry<MarkerShape> InsideMarkers, OutsideMarkers;
        internal static ConfigEntry<int> StorePrice;
        internal static ConfigEntry<float> ShowSeconds, FadeSeconds, DotSize, ArrowSize, DotSpacing, Glow, HazardMargin, MaxDetour, SteepAngle;

        internal static bool On => Enabled == null || Enabled.Value;

        void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("General", "Enabled", true,
                "Turn Trail Lines on or off completely. The two switches below turn its two places on or off one by one.");
            UnlockedBy = Config.Bind("General", "UnlockedBy", UnlockBy.Free,
                "How the crew gets the lines. Free: they just work. Store: bought once in the store (a ship upgrade, kept until the crew is fired). CompanyRnD: researched with Company R&D (if it isn't installed, they work for free and the log says so once). The host's choice applies to everyone.");
            StorePrice = Config.Bind("General", "StorePrice", 150, new ConfigDescription(
                "What the lines cost in the store when UnlockedBy is Store. The host's price applies to everyone.", new AcceptableValueRange<int>(0, 10000)));
            OnScan = Config.Bind("General", "ShowWhenScanning", true,
                "When you scan (the scan button), the lines switched on under [Lines] glow on the ground for a few seconds. Off: scanning shows no lines (the ship's monitor still can).");
            OnMonitor = Config.Bind("General", "ShowOnShipMonitor", true,
                "While the ship is landed, the radar map on the ship's monitor shows the lines switched on under [Monitor], so whoever stays on the ship can guide people. Off: nothing on the monitor (scanning still can).");
            MonitorMainToShip = Config.Bind("Monitor", "MainEntranceToShip", true,
                "On the ship's monitor: the way from the main entrance to the ship (blue).");
            MonitorFireExits = Config.Bind("Monitor", "ShipToFireExits", true,
                "On the ship's monitor: the way from the ship to each fire exit (red).");
            MonitorFollowed = Config.Bind("Monitor", "FollowedToShip", true,
                "On the ship's monitor: while the player (or radar booster) the monitor follows is outside, the way from them to the ship (blue), updated every couple of seconds. Inside the facility the game already draws its own line to the main entrance.");

            // 0.1.1: new section and key names, so a 0.1.0 settings file gets the new defaults (old keys are dropped below)
            YouToMainInside = Config.Bind("Lines", "YouToMainEntranceInside", true,
                "Inside the facility: a line from where you stand to the main entrance (the way out by the main door). Together with MainEntranceToShip it shows the whole way back.");
            MainToShip = Config.Bind("Lines", "MainEntranceToShip", true,
                "A line from the main entrance to the ship's door. Shown outside, and when you scan inside (it waits outside for you).");
            YouToShip = Config.Bind("Lines", "YouToShip", true,
                "Outside: a line from where you stand to the ship. Left out at the ship, and near the main entrance while MainEntranceToShip is on (it would be the same line).");
            YouToMainOutside = Config.Bind("Lines", "YouToMainEntranceOutside", false,
                "Outside: a line from where you stand to the main entrance. Left out at the main entrance, and at the ship while MainEntranceToShip is on (it would be the same line).");
            ShipToFireExits = Config.Bind("Lines", "ShipToFireExits", false,
                "Outside (and in the ship): a line from the ship's door to each fire exit.");
            YouToEnteredDoor = Config.Bind("Lines", "YouToEnteredDoor", false,
                "Inside the facility: a line from where you stand to the door you came in through (the nearest exit if the game doesn't know, for example after a teleport). Skipped when that is the main entrance and YouToMainEntranceInside is on.");
            YouToEveryExit = Config.Bind("Lines", "YouToEveryExit", false,
                "Inside the facility: a line from where you stand to every exit (main entrance and each fire exit).");

            MainColor = Config.Bind("Look", "MainEntranceLineColor", "1EFF00",
                "Colour of every line to the main entrance, as an RGB hex value (green by default).");
            ShipColor = Config.Bind("Look", "ShipLineColor", "4FB8FF",
                "Colour of every line to the ship, as an RGB hex value (blue by default).");
            FireColor = Config.Bind("Look", "FireExitLineColor", "FF1A1A",
                "Colour of every line to a fire exit, as an RGB hex value (red by default).");
            DropOldKeys();
            ShowSeconds = Config.Bind("Look", "ShowSeconds", 3f, new ConfigDescription(
                "How long the lines stay at full glow after a scan, in seconds, before they fade.", new AcceptableValueRange<float>(0.5f, 20f)));
            FadeSeconds = Config.Bind("Look", "FadeSeconds", 1.2f, new ConfigDescription(
                "How long the fade-out takes, in seconds.", new AcceptableValueRange<float>(0.1f, 5f)));
            DotSize = Config.Bind("Look", "DotSize", 0.1f, new ConfigDescription(
                "Size of each dot, in metres.", new AcceptableValueRange<float>(0.02f, 0.5f)));
            InsideMarkers = Config.Bind("Look", "InsideMarkers", MarkerShape.Arrows,
                "What the lines inside the facility are made of: Arrows (small v shapes lying on the floor, pointing towards the exit the line leads to) or Dots (the round dots of 0.3.1).");
            OutsideMarkers = Config.Bind("Look", "OutsideMarkers", MarkerShape.Arrows,
                "What the lines outside are made of: Arrows (small v shapes lying on the ground, pointing towards the facility's entrance: the main entrance or a fire exit; on a line to the ship that doesn't touch an entrance, towards the ship) or Dots.");
            TwoWayArrows = Config.Bind("Look", "ShipAndFacilityArrows", true,
                "Arrows that tell the two ways apart, on the ship's monitor and on the scan lines outside. Towards the facility (the main entrance or a fire exit): a single v in that door's colour (green or red). Towards the ship: a double v in the ship's colour (blue). On the monitor they sit along every line, sized for the radar's zoom; a line between the ship and a door gets both kinds, alternating. Off: plain lines on the monitor, and the scan arrows of 0.4.0 (all pointing to the entrance).");
            ArrowSize = Config.Bind("Look", "ArrowSize", 0.3f, new ConfigDescription(
                "Width of each arrow, in metres.", new AcceptableValueRange<float>(0.1f, 1f)));
            DotSpacing = Config.Bind("Look", "DotSpacing", 0.9f, new ConfigDescription(
                "Distance between dots, in metres. Very long lines space their dots out further so no line has more than 500.", new AcceptableValueRange<float>(0.2f, 5f)));
            Glow = Config.Bind("Look", "Glow", 1f, new ConfigDescription(
                "How brightly the dots glow. 1 = the plain colour; higher is brighter in the dark but turns orange towards yellow.", new AcceptableValueRange<float>(0.5f, 8f)));

            AvoidQuicksand = Config.Bind("Safety", "AvoidQuicksand", true,
                "Lines go around quicksand (the mud pits rain leaves on any moon). The game's walking map runs straight through them.");
            AvoidWater = Config.Bind("Safety", "AvoidWater", true,
                "Lines go around water deep enough to drown in, over a bridge or along the shore when there is one.");
            AvoidDeathPits = Config.Bind("Safety", "AvoidDeathPits", true,
                "Lines go around places that kill on touch (pits and drops the moon marks as deadly).");
            AvoidMines = Config.Bind("Safety", "AvoidMines", true,
                "Lines go around landmines, outside and inside.");
            AvoidSteep = Config.Bind("Safety", "AvoidSteepSlopes", true,
                "Lines go around very steep slopes (steeper than SteepSlopeAngle for 2 m or more) instead of climbing them. Stairs are gentler and stay in.");
            SteepAngle = Config.Bind("Safety", "SteepSlopeAngle", 45f, new ConfigDescription(
                "How steep, in degrees, a slope must be for AvoidSteepSlopes to go around it.", new AcceptableValueRange<float>(30f, 70f)));
            HazardMargin = Config.Bind("Safety", "HazardMargin", 1.5f, new ConfigDescription(
                "How far, in metres, a line keeps from the edge of a hazard.", new AcceptableValueRange<float>(0.5f, 5f)));
            MaxDetour = Config.Bind("Safety", "MaxDetour", 3f, new ConfigDescription(
                "The longest detour a line will take to stay safe, as a multiple of the direct route's length. Past that it crosses the hazard the short way.",
                new AcceptableValueRange<float>(1.2f, 10f)));

            LethalConfigSupport.TryRegister(Config, Description, Logger,
                "General/Enabled", "General/UnlockedBy", "General/StorePrice", "General/ShowWhenScanning", "General/ShowOnShipMonitor", "Monitor/MainEntranceToShip", "Monitor/ShipToFireExits",
                "Monitor/FollowedToShip", "Lines/YouToMainEntranceInside", "Lines/MainEntranceToShip", "Lines/YouToShip", "Lines/YouToMainEntranceOutside",
                "Lines/ShipToFireExits", "Lines/YouToEnteredDoor", "Lines/YouToEveryExit", "Look/MainEntranceLineColor", "Look/ShipLineColor",
                "Look/FireExitLineColor", "Look/ShowSeconds", "Look/FadeSeconds", "Look/InsideMarkers", "Look/OutsideMarkers", "Look/ShipAndFacilityArrows", "Look/ArrowSize", "Look/DotSize",
                "Look/DotSpacing", "Look/Glow", "Safety/AvoidQuicksand", "Safety/AvoidWater", "Safety/AvoidDeathPits", "Safety/AvoidMines", "Safety/AvoidSteepSlopes", "Safety/SteepSlopeAngle",
                "Safety/HazardMargin", "Safety/MaxDetour");
            LobbyCompat.TryRegister(Logger);

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(NetworkMarker));
            harmony.PatchAll(typeof(Doors));
            Unlock.Register();
            harmony.PatchAll(typeof(Unlock));
            var go = new GameObject("TrailLines") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Trails>();
            go.AddComponent<Monitor>();
#if DEBUG
            SelfTest.Start(harmony);
#endif
            Log.LogInfo($"{Name} {Version} loaded{(On ? "" : "; it's turned off in the settings")}");
        }

        /// <summary>0.1.0's [Routes] section and colour keys: dropped from the settings file, so they don't linger there unused.</summary>
        void DropOldKeys()
        {
            try
            {
                var orphans = Traverse.Create(Config).Property("OrphanedEntries").GetValue<System.Collections.Generic.Dictionary<ConfigDefinition, string>>();
                if (orphans == null) return;
                int n = 0;
                foreach (var d in new System.Collections.Generic.List<ConfigDefinition>(orphans.Keys))
                    if (d.Section == "Routes" || (d.Section == "Look" && (d.Key == "MainEntranceColor" || d.Key == "FireExitColor"))) { orphans.Remove(d); n++; }
                if (n > 0) { Config.Save(); Logger.LogInfo($"Settings from 0.1.0 replaced by 0.1.1's ({n} old keys dropped; the lines are on their new defaults)"); }
            }
            catch (System.Exception e) { Logger.LogWarning("Couldn't tidy 0.1.0's old settings keys (harmless, they're unused): " + e.Message); }
        }

        internal static Color ParseColor(ConfigEntry<string> e, Color fallback)
        {
            string s = e.Value ?? "";
            return ColorUtility.TryParseHtmlString(s.StartsWith("#") ? s : "#" + s, out var c) ? c : fallback;
        }
    }
}
