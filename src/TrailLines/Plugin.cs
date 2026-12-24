using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TrailLinesMod
{
    /// <summary>Trail Lines: scan, and glowing lines along the ground show the way: outside between the ship, the main
    /// entrance, the fire exits, the dropship and you; inside the facility from you to the main entrance and the fire exits.
    /// Each of the 12 lines (10 outside, 2 inside, 0.6.0) is Enabled, sold in the terminal store (the default) or Disabled. They stay a couple of seconds, then fade. Outdoor routes
    /// go around quicksand, deep water, death pits and mines. Everything is drawn on your own screen; everyone in the lobby
    /// needs the mod.</summary>
    /// <summary>What a line is drawn with (0.4.0, her ask 2026-12-12: v shapes instead of dots, inside and outside separately).</summary>
    public enum MarkerShape { Arrows, Dots }

    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("evaisa.lethallib")]
    [BepInDependency(Shop.SectionsGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LethalConfigSupport.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LobbyCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nine78.traillines", Name = "Trail Lines", Version = "0.6.8";
        internal const string Description = "Scan to see glowing lines on the ground: outside between the ship, the main entrance, the fire exits, the dropship and you; inside from you to the exits. Each of the 12 lines is Enabled, sold in the terminal store (TRAIL LINES, the default) or Disabled; the host's settings count. Arrows show the way: a single v to the facility, a double v to the ship. Routes avoid quicksand and water.";
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled, OnScan, OnMonitor, MonitorMainToShip, MonitorFireExits, MonitorFollowed, AvoidQuicksand, AvoidWater, AvoidDeathPits, AvoidMines, AvoidSteep, TwoWayArrows;
        internal static ConfigEntry<string> MainColor, ShipColor, FireColor, DropshipColor;
        internal static ConfigEntry<MarkerShape> InsideMarkers, OutsideMarkers;
        internal static ConfigEntry<float> ShowSeconds, FadeSeconds, DotSize, ArrowSize, DotSpacing, Glow, HazardMargin, MaxDetour, SteepAngle;

        internal static bool On => Enabled == null || Enabled.Value;

        void Awake()
        {
            Log = Logger;
            Config.SaveOnConfigSet = false;   // 51 settings: the file is written once below, not once per Bind
            Enabled = Config.Bind("General", "Enabled", true,
                "Turn Trail Lines on or off completely. The two switches below turn its two places on or off one by one.");
            OnScan = Config.Bind("General", "ShowWhenScanning", true,
                "When you scan (the scan button), the lines the crew has (Enabled, or bought in the store: [Outside lines] and [Inside lines]) glow on the ground for a few seconds. Off: scanning shows no lines (the ship's monitor still can).");
            OnMonitor = Config.Bind("General", "ShowOnShipMonitor", true,
                "While the ship is landed, the radar map on the ship's monitor shows the lines switched on under [Monitor] (each only once the crew has that outside line), so whoever stays on the ship can guide people. Off: nothing on the monitor (scanning still can).");
            MonitorMainToShip = Config.Bind("Monitor", "MainEntranceToShip", true,
                "On the ship's monitor: the way between the main entrance and the ship, once the crew has Ship -> Main entrance or Main entrance -> Ship (outside).");
            MonitorFireExits = Config.Bind("Monitor", "ShipToFireExits", true,
                "On the ship's monitor: the way between the ship and each fire exit, once the crew has Ship -> Fire exits or Fire exits -> Ship (outside).");
            MonitorFollowed = Config.Bind("Monitor", "FollowedToShip", true,
                "On the ship's monitor, once the crew has Player -> Ship (outside): while the player (or radar booster) the monitor follows is outside, the way from them to the ship (blue), updated every couple of seconds. Inside the facility the game already draws its own line to the main entrance.");

            // 0.5.0: one Enabled / Store / Disabled setting and a price for each line, in [Outside lines] and [Inside lines]
            // (they replace 0.4.x's [Lines] switches and UnlockedBy / StorePrice, whose keys are dropped below)
            var live = new System.Collections.Generic.List<string>();
            Shop.Bind(Config, live);

            MainColor = Config.Bind("Look", "MainEntranceLineColor", "1EFF00",
                "Colour of every line to the main entrance, as an RGB hex value (green by default).");
            ShipColor = Config.Bind("Look", "ShipLineColor", "4FB8FF",
                "Colour of every line to the ship, as an RGB hex value (blue by default).");
            FireColor = Config.Bind("Look", "FireExitLineColor", "FF1A1A",
                "Colour of every line to a fire exit, as an RGB hex value (red by default).");
            DropshipColor = Config.Bind("Look", "DropshipLineColor", "FFB000",
                "Colour of every line to the dropship's landing spot, as an RGB hex value (amber by default).");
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
                "What the lines outside are made of: Arrows (small v shapes lying on the ground, pointing the way the line leads: towards the main entrance, a fire exit, the dropship or the ship) or Dots.");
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

            Config.Save();
            Config.SaveOnConfigSet = true;

            live.AddRange(new[] { "General/Enabled", "General/ShowWhenScanning", "General/ShowOnShipMonitor", "Monitor/MainEntranceToShip", "Monitor/ShipToFireExits",
                "Monitor/FollowedToShip", "Look/MainEntranceLineColor", "Look/ShipLineColor",
                "Look/FireExitLineColor", "Look/DropshipLineColor", "Look/ShowSeconds", "Look/FadeSeconds", "Look/InsideMarkers", "Look/OutsideMarkers", "Look/ShipAndFacilityArrows", "Look/ArrowSize", "Look/DotSize",
                "Look/DotSpacing", "Look/Glow", "Safety/AvoidQuicksand", "Safety/AvoidWater", "Safety/AvoidDeathPits", "Safety/AvoidMines", "Safety/AvoidSteepSlopes", "Safety/SteepSlopeAngle",
                "Safety/HazardMargin", "Safety/MaxDetour" });
            LethalConfigSupport.TryRegister(Config, Description, Logger, live.ToArray());
            LobbyCompat.TryRegister(Logger);

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(NetworkMarker));
            harmony.PatchAll(typeof(Doors));
            Shop.Register();
            harmony.PatchAll(typeof(Shop));
            harmony.PatchAll(typeof(Shop.TerminalPatches));
            var go = new GameObject("TrailLines") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Trails>();
            go.AddComponent<Monitor>();
#if DEBUG
            SelfTest.Start(harmony);
#endif
            Log.LogInfo($"{Name} {Version} loaded{(On ? "" : "; it's turned off in the settings")}");
        }

        /// <summary>0.1.0's [Routes] section and colour keys, 0.4.x's [Lines], UnlockedBy and StorePrice, and 0.5.0's inside
        /// ship lines (Ship / Main entrance / Fire exits / Player -> Ship inside, and their prices): dropped from the settings
        /// file, so they don't linger there unused. Every key the mod still uses in [Inside lines] / [Outside lines] is bound
        /// before this runs, so only gone ones are orphans there.</summary>
        void DropOldKeys()
        {
            try
            {
                var orphans = Traverse.Create(Config).Property("OrphanedEntries").GetValue<System.Collections.Generic.Dictionary<ConfigDefinition, string>>();
                if (orphans == null) return;
                int n = 0;
                foreach (var d in new System.Collections.Generic.List<ConfigDefinition>(orphans.Keys))
                    if (d.Section == "Routes" || d.Section == "Lines" || d.Section == "Inside lines" || d.Section == "Outside lines" || (d.Section == "General" && (d.Key == "UnlockedBy" || d.Key == "StorePrice"))
                        || (d.Section == "Look" && (d.Key == "MainEntranceColor" || d.Key == "FireExitColor"))) { orphans.Remove(d); n++; }
                if (n > 0) { Config.Save(); Logger.LogInfo($"Old settings dropped ({n} keys no longer used: 0.4.x's [Lines] switches, UnlockedBy / StorePrice, and 0.5.0's inside ship lines)"); }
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
