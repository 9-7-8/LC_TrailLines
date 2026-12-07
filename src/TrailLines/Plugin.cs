using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TrailLinesMod
{
    /// <summary>Trail Lines: scan, and glowing dotted lines along the ground show the way: outside from the ship to the
    /// main entrance and to each fire exit, and from you to the main entrance; inside from you to the door you came in
    /// (or to every exit). They stay a couple of seconds, then fade. Outdoor routes go around quicksand, deep water,
    /// death pits and mines. Everything is drawn on your own screen; everyone in the lobby needs the mod.</summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(LethalConfigSupport.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LobbyCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nine78.traillines", Name = "Trail Lines", Version = "0.1.0";
        internal const string Description = "Scan to see glowing dotted lines on the ground: ship to the entrances, you to the entrance outside, you to the door you came in inside. Routes avoid quicksand and water.";
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled, ShipToMain, ShipToFireExits, YouToMain, YouToEnteredDoor, YouToEveryExit,
            AvoidQuicksand, AvoidWater, AvoidDeathPits, AvoidMines;
        internal static ConfigEntry<string> MainColor, FireColor;
        internal static ConfigEntry<float> ShowSeconds, FadeSeconds, DotSize, DotSpacing, Glow, HazardMargin, MaxDetour;

        internal static bool On => Enabled == null || Enabled.Value;

        void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("General", "Enabled", true,
                "Turn the trail lines on or off. When on, every scan (the scan button) shows the lines switched on under [Routes] for a few seconds.");

            ShipToMain = Config.Bind("Routes", "ShipToMainEntrance", true,
                "Outside (and in the ship): a line from the ship's door to the facility's main entrance.");
            ShipToFireExits = Config.Bind("Routes", "ShipToFireExits", true,
                "Outside (and in the ship): a line from the ship's door to each fire exit.");
            YouToMain = Config.Bind("Routes", "YouToMainEntrance", true,
                "Outside: a line from where you stand to the main entrance. Left out while you're at the ship and ShipToMainEntrance is on (it would be the same line).");
            YouToEnteredDoor = Config.Bind("Routes", "YouToEnteredDoor", true,
                "Inside the facility: a line from where you stand to the door you came in through (the nearest exit if the game doesn't know, for example after a teleport).");
            YouToEveryExit = Config.Bind("Routes", "YouToEveryExit", false,
                "Inside the facility: a line from where you stand to every exit (main entrance and each fire exit). Can be on together with YouToEnteredDoor.");

            MainColor = Config.Bind("Look", "MainEntranceColor", "FF6A00",
                "Colour of lines to the main entrance, as an RGB hex value (the game's HUD orange by default).");
            FireColor = Config.Bind("Look", "FireExitColor", "FF1A1A",
                "Colour of lines to a fire exit, as an RGB hex value (warning red by default).");
            ShowSeconds = Config.Bind("Look", "ShowSeconds", 3f, new ConfigDescription(
                "How long the lines stay at full glow after a scan, in seconds, before they fade.", new AcceptableValueRange<float>(0.5f, 20f)));
            FadeSeconds = Config.Bind("Look", "FadeSeconds", 1.2f, new ConfigDescription(
                "How long the fade-out takes, in seconds.", new AcceptableValueRange<float>(0.1f, 5f)));
            DotSize = Config.Bind("Look", "DotSize", 0.1f, new ConfigDescription(
                "Size of each dot, in metres.", new AcceptableValueRange<float>(0.02f, 0.5f)));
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
            HazardMargin = Config.Bind("Safety", "HazardMargin", 1.5f, new ConfigDescription(
                "How far, in metres, a line keeps from the edge of a hazard.", new AcceptableValueRange<float>(0.5f, 5f)));
            MaxDetour = Config.Bind("Safety", "MaxDetour", 3f, new ConfigDescription(
                "The longest detour a line will take to stay safe, as a multiple of the direct route's length. Past that it crosses the hazard the short way.",
                new AcceptableValueRange<float>(1.2f, 10f)));

            LethalConfigSupport.TryRegister(Config, Description, Logger,
                "General/Enabled", "Routes/ShipToMainEntrance", "Routes/ShipToFireExits", "Routes/YouToMainEntrance", "Routes/YouToEnteredDoor",
                "Routes/YouToEveryExit", "Look/MainEntranceColor", "Look/FireExitColor", "Look/ShowSeconds", "Look/FadeSeconds", "Look/DotSize",
                "Look/DotSpacing", "Look/Glow", "Safety/AvoidQuicksand", "Safety/AvoidWater", "Safety/AvoidDeathPits", "Safety/AvoidMines",
                "Safety/HazardMargin", "Safety/MaxDetour");
            LobbyCompat.TryRegister(Logger);

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(NetworkMarker));
            harmony.PatchAll(typeof(Doors));
            var go = new GameObject("TrailLines") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Trails>();
#if DEBUG
            SelfTest.Start(harmony);
#endif
            Log.LogInfo($"{Name} {Version} loaded{(On ? "" : "; it's turned off in the settings")}");
        }

        internal static Color ParseColor(ConfigEntry<string> e, Color fallback)
        {
            string s = e.Value ?? "";
            return ColorUtility.TryParseHtmlString(s.StartsWith("#") ? s : "#" + s, out var c) ? c : fallback;
        }
    }
}
