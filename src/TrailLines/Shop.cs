using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using LethalLib.Modules;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TrailLinesMod
{
    /// <summary>How one line is had: always on (Enabled), bought in the terminal store (Store), or not at all (Disabled).
    /// Enabled and Disabled lines are never in the store.</summary>
    public enum LineAccess { Enabled, Store, Disabled }

    /// <summary>The routes. Outside (scans made outside): the ship, the main entrance, the fire exits, the dropship and you.
    /// Inside the facility: only you to the main entrance and you to the fire exits.</summary>
    internal enum Route { ShipToMain, MainToShip, ShipToFire, FireToShip, PlayerToShip, PlayerToFire, PlayerToMain, PlayerToDropship, ShipToDropship, DropshipToShip }

    /// <summary>One store purchase: a route, outside or inside.</summary>
    internal sealed class LineDef
    {
        public Route Route; public bool Inside; public int Index;
        public string Key, Title, Text;
        public ConfigEntry<LineAccess> Mode;
        public ConfigEntry<int> Price;
        /// <summary>The store line, as the page shows it and Store Sections finds it ("* name  //  Price: $n").</summary>
        public string Name => $"{Title} ({(Inside ? "inside" : "outside")})";
        public string SaveName => (Inside ? "Inside/" : "Outside/") + Key;
    }

    /// <summary>The lines are sold one by one. Each line (10 outside, 2 inside) has a setting, Enabled, Store or
    /// Disabled, and a price; only the host's count. A Store line works once the crew has bought it at the terminal: a
    /// ship-wide purchase, made by the host, saved with the ship, sent to every player, and lost when the crew is fired, like
    /// the game's own ship upgrades. The lines for sale are listed in the store's item list, in their own TRAIL LINES section
    /// when Store Sections is installed (as Pegasus does). LethalLib's unlockables aren't used for them: they're
    /// registered at start-up, so a player whose own settings differed from the host's would have a different list of ship
    /// unlockables, and the game matches those by their place in the list. 0.4.x's single "Trail Lines" unlockable stays
    /// registered (never for sale) so that list keeps its length for saves made with it.</summary>
    [HarmonyPatch]
    internal static class Shop
    {
        internal const string SectionsGuid = "nine78.storesections", Section = "TRAIL LINES", OldName = "Trail Lines";
        const string AskMsg = Plugin.Guid + ".ask", SettingsMsg = Plugin.Guid + ".lines", BuyMsg = Plugin.Guid + ".buy";
        const string SaveKey = "TrailLines_BoughtLines";

        internal static readonly List<LineDef> All = new List<LineDef>();
        static readonly Dictionary<(Route, bool), LineDef> byRoute = new Dictionary<(Route, bool), LineDef>();
        static bool[] bought = new bool[0];
        static LineAccess[] hostMode = new LineAccess[0];
        static int[] hostPrice = new int[0];
        static bool heard;

        static bool IsHost => NetworkManager.Singleton == null || NetworkManager.Singleton.IsServer;
        static bool UseHost => !IsHost && heard;

        /// <summary>The line for a route on that side, or null when that route isn't sold there (most routes are outside only).</summary>
        internal static LineDef Get(Route r, bool inside) => byRoute.TryGetValue((r, inside), out var d) ? d : null;
        internal static LineAccess Mode(LineDef d) => UseHost ? hostMode[d.Index] : d.Mode.Value;
        internal static int Price(LineDef d) => Mathf.Clamp(UseHost ? hostPrice[d.Index] : d.Price.Value, 0, 10000);
        internal static bool Bought(LineDef d) => bought[d.Index];
        internal static bool ForSale(LineDef d) => Mode(d) == LineAccess.Store && !Bought(d);
        /// <summary>Does the crew have this line now?</summary>
        internal static bool Has(Route r, bool inside)
        {
            var d = Get(r, inside);
            if (d == null) return false;
            return Mode(d) == LineAccess.Enabled || Mode(d) == LineAccess.Store && Bought(d);
        }

        // ---------------- settings ----------------
        static readonly (Route r, bool inside, string key, string title, int price, string text)[] Table =
        {
            (Route.ShipToMain, false, "ShipToMainEntrance", "Ship -> Main entrance", 40,
                "When you scan outside, draws a glowing line from the ship to the facility's main entrance. Its arrows point to the main entrance. Also on the ship's monitor."),
            (Route.MainToShip, false, "MainEntranceToShip", "Main entrance -> Ship", 60,
                "When you scan outside, draws a glowing line from the facility's main entrance to the ship. Its arrows point to the ship. Also on the ship's monitor."),
            (Route.ShipToFire, false, "ShipToFireExits", "Ship -> Fire exits", 80,
                "When you scan outside, draws a glowing line from the ship to each fire exit. Its arrows point to the fire exit. Also on the ship's monitor."),
            (Route.FireToShip, false, "FireExitsToShip", "Fire exits -> Ship", 100,
                "When you scan outside, draws a glowing line from each fire exit to the ship. Its arrows point to the ship. Also on the ship's monitor."),
            (Route.ShipToDropship, false, "ShipToDropship", "Ship -> Dropship", 50,
                "When you scan outside, draws a glowing line from the ship to where the dropship lands with the crew's order. Its arrows point to the dropship. Only on moons that have a dropship."),
            (Route.DropshipToShip, false, "DropshipToShip", "Dropship -> Ship", 70,
                "When you scan outside, draws a glowing line from where the dropship lands to the ship, to carry the order home. Its arrows point to the ship. Only on moons that have a dropship."),
            (Route.PlayerToShip, false, "PlayerToShip", "Player -> Ship", 150,
                "When you scan outside, draws a glowing line from where you stand to the ship. On the ship's monitor it follows the player the monitor is watching."),
            (Route.PlayerToMain, false, "PlayerToMainEntrance", "Player -> Main entrance", 150,
                "When you scan outside, draws a glowing line from where you stand to the facility's main entrance."),
            (Route.PlayerToFire, false, "PlayerToFireExits", "Player -> Fire exits", 150,
                "When you scan outside, draws a glowing line from where you stand to each fire exit's outside door."),
            (Route.PlayerToDropship, false, "PlayerToDropship", "Player -> Dropship", 150,
                "When you scan outside, draws a glowing line from where you stand to where the dropship lands with the crew's order. Only on moons that have a dropship."),
            (Route.PlayerToMain, true, "PlayerToMainEntrance", "Player -> Main entrance", 175,
                "When you scan inside the facility, draws a glowing line from where you stand to the main entrance's inside door: the way out."),
            (Route.PlayerToFire, true, "PlayerToFireExits", "Player -> Fire exits", 175,
                "When you scan inside the facility, draws a glowing line from where you stand to each fire exit's inside door."),
        };

        /// <summary>Plugin.Awake: one Enabled / Store / Disabled setting and one price per line.</summary>
        internal static void Bind(ConfigFile cfg, List<string> live)
        {
            foreach (var t in Table)
            {
                {
                    bool inside = t.inside;
                    string section = inside ? "Inside lines" : "Outside lines";
                    var d = new LineDef { Route = t.r, Inside = inside, Index = All.Count, Key = t.key, Title = t.title, Text = t.text };
                    d.Mode = cfg.Bind(section, t.key, LineAccess.Store,
                        $"{d.Name}: {d.Text}\nEnabled: always on, not in the store. Store: bought once in the terminal store (TRAIL LINES), kept with the ship until the crew is fired. Disabled: off, not in the store. The host's setting applies to everyone.");
                    d.Price = cfg.Bind(section, t.key + "Price", t.price, new ConfigDescription(
                        $"What {d.Name} costs in the store when it is set to Store. The host's price applies to everyone.", new AcceptableValueRange<int>(0, 10000)));
                    All.Add(d); byRoute[(t.r, inside)] = d;
                    live.Add(section + "/" + t.key); live.Add(section + "/" + t.key + "Price");
                    d.Mode.SettingChanged += (_, __) => SendToAll();
                    d.Price.SettingChanged += (_, __) => SendToAll();
                }
            }
            bought = new bool[All.Count]; hostMode = new LineAccess[All.Count]; hostPrice = new int[All.Count];
        }

        static UnlockableItem oldItem;
        static TerminalNode node;

        /// <summary>0.4.x's unlockable, kept registered and never for sale (see the class notes); and the TRAIL LINES section.</summary>
        internal static void Register()
        {
            oldItem = new UnlockableItem { unlockableName = OldName, unlockableType = 1, spawnPrefab = false, prefabObject = null, IsPlaceable = false, alwaysInStock = true, canBeStored = false, maxNumber = 1 };
            var b1 = Node("trailBuyNode1", ""); var b2 = Node("trailBuyNode2", ""); var info = Node("trailInfoNode", "");
            Unlockables.RegisterUnlockable(oldItem, StoreType.ShipUpgrade, b1, b2, info, 0);
            var reg = Unlockables.registeredUnlockables.FirstOrDefault(r => r.unlockable == oldItem);
            if (reg != null) reg.disabled = true;
            if (!Chainloader.PluginInfos.TryGetValue(SectionsGuid, out var sections) || sections.Instance == null) return;
            try
            {
                // from Store Sections' own assembly (it loads first: a soft dependency), not AccessTools.TypeByName's walk over every loaded type
                var api = sections.Instance.GetType().Assembly.GetType("StoreSectionsMod.Api");
                var add = AccessTools.Method(api, "AddSection", new[] { typeof(string), typeof(string), typeof(int) });
                var set = AccessTools.Method(api, "SetSection", new[] { typeof(string), typeof(string) });
                if (add == null || set == null) { Plugin.Log.LogInfo("Store Sections is older than 0.2.0: the lines stay in its usual sections"); return; }
                add.Invoke(null, new object[] { Section, Section, 630 }); // after Pegasus (610) and Silver Bars (620)
                foreach (var d in All) set.Invoke(null, new object[] { d.Name, Section });
            }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't give Trail Lines its Store Sections section: " + e.Message); }
        }

        static TerminalNode Node(string name, string text)
        {
            var n = ScriptableObject.CreateInstance<TerminalNode>();
            n.name = name; n.displayText = text; n.clearPreviousText = true; n.maxCharactersToType = 35; n.hideFlags = HideFlags.HideAndDontSave;
            return n;
        }

        // ---------------- the terminal ----------------
        static readonly HashSet<string> Filler = new HashSet<string> { "line", "lines", "trail", "to", "from", "the", "entrance", "entrances", "exit", "exits", "door", "doors", "of", "a" };

        internal enum Verb { Buy, Info, List }

        /// <summary>What was typed: "buy ship to main outside", "ship main inside", "info player to fire exits inside",
        /// "player -> ship (outside)", or "trail lines" for the list. Only sentences made entirely of these words, naming a
        /// start and an end of one of the routes, are taken; anything else goes on to the game.</summary>
        internal static (Verb verb, Route? route, bool? inside)? Typed(string typed)
        {
            var words = new string((typed ?? "").ToLowerInvariant().Select(ch => char.IsLetter(ch) ? ch : ' ').ToArray())
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            for (int i = words.Count - 2; i >= 0; i--)   // "drop ship" is the dropship
                if (words[i] == "drop" && words[i + 1] == "ship") { words[i] = "dropship"; words.RemoveAt(i + 1); }
            if (words.Count == 0) return null;
            if ((words.Count == 1 && words[0] == "trail") || (words.Count == 2 && words[0] == "trail" && words[1] == "lines")) return (Verb.List, null, null);
            var verb = Verb.Buy;
            if (words[0] == "buy") words.RemoveAt(0);
            else if (words[0] == "info") { verb = Verb.Info; words.RemoveAt(0); }
            var places = new List<DoorKind?>();   // null = the player
            bool? inside = null;
            foreach (var w in words)
            {
                switch (w)
                {
                    case "ship": places.Add(DoorKind.Ship); break;
                    case "dropship": places.Add(DoorKind.Dropship); break;
                    case "main": places.Add(DoorKind.Main); break;
                    case "fire": places.Add(DoorKind.Fire); break;
                    case "player": case "you": case "me": places.Add(null); break;
                    case "inside": case "in": case "indoors": case "facility": inside = true; break;
                    case "outside": case "out": case "outdoors": inside = false; break;
                    default: if (!Filler.Contains(w)) return null; break;
                }
            }
            if (places.Count != 2) return null;
            Route? r = null;
            var (a, b) = (places[0], places[1]);
            if (a == DoorKind.Ship && b == DoorKind.Main) r = Route.ShipToMain;
            else if (a == DoorKind.Main && b == DoorKind.Ship) r = Route.MainToShip;
            else if (a == DoorKind.Ship && b == DoorKind.Fire) r = Route.ShipToFire;
            else if (a == DoorKind.Fire && b == DoorKind.Ship) r = Route.FireToShip;
            else if (a == null && b == DoorKind.Ship) r = Route.PlayerToShip;
            else if (a == null && b == DoorKind.Fire) r = Route.PlayerToFire;
            else if (a == null && b == DoorKind.Main) r = Route.PlayerToMain;
            else if (a == null && b == DoorKind.Dropship) r = Route.PlayerToDropship;
            else if (a == DoorKind.Ship && b == DoorKind.Dropship) r = Route.ShipToDropship;
            else if (a == DoorKind.Dropship && b == DoorKind.Ship) r = Route.DropshipToShip;
            if (r == null) return null;
            return (verb, r, inside);
        }

        static string Status(LineDef d) =>
            Mode(d) == LineAccess.Enabled ? "always on" : Mode(d) == LineAccess.Disabled ? "not on this ship" : Bought(d) ? "bought" : $"${Price(d)} in the store";

        internal static string Answer(Terminal term, (Verb verb, Route? route, bool? inside) t)
        {
            if (t.verb == Verb.List)
                return "TRAIL LINES\nScan to see them. Type the name to buy one, or info and the name.\nOutside lines show when you scan outside; inside lines when you scan inside the facility.\n\n" +
                    string.Join("\n", All.Select(d => $"* {d.Name}: {Status(d)}"));
            var onlyOut = Get(t.route.Value, true) == null;
            if (onlyOut && t.inside == true)
            {
                var od = Get(t.route.Value, false);
                return $"{od.Title} is sold for outside only: {od.Name}, {Status(od)}.\n\n{od.Text}\n\nInside the facility the lines are Player -> Main entrance and Player -> Fire exits.";
            }
            if (onlyOut) t.inside = false;
            if (t.inside == null)
            {
                var o = Get(t.route.Value, false); var i = Get(t.route.Value, true);
                string w = t.verb == Verb.Info ? "info " : "";
                return $"Which one, outside or inside?\n\n* {o.Name}: {Status(o)}\n  type: {w}{o.Title.ToLowerInvariant().Replace("->", "to")} outside\n* {i.Name}: {Status(i)}\n  type: {w}{i.Title.ToLowerInvariant().Replace("->", "to")} inside";
            }
            var d = Get(t.route.Value, t.inside.Value);
            int price = Price(d);
            if (t.verb == Verb.Info)
                return $"{d.Name.ToUpperInvariant()}\n\n{d.Text}\n\n{(Mode(d) == LineAccess.Store && !Bought(d) ? $"Price: ${price}. Bought once, kept with the ship until the crew is fired." : Status(d) + ".")}";
            if (Mode(d) == LineAccess.Enabled) return $"No need: {d.Name} already works on this ship.\n\n{d.Text}";
            if (Mode(d) == LineAccess.Disabled) return $"{d.Name} isn't sold on this ship.";
            if (Bought(d)) return $"You already have {d.Name}.\n\n{d.Text}";
            if (term.groupCredits < price) return $"You don't have enough credits. {d.Name} costs ${price}, and you have ${term.groupCredits}.";
            AskToBuy(d);
            return $"Bought {d.Name} for ${price}.\n\n{d.Text}\n\nIt stays with the ship.";
        }

        [HarmonyPatch(typeof(Terminal))]
        internal static class TerminalPatches
        {
            /// <summary>The terminal's words for the lines: answered here, before the game's own parser guesses another word.</summary>
            [HarmonyPrefix, HarmonyPatch("ParsePlayerSentence"), HarmonyPriority(Priority.High)]
            static bool Parse(Terminal __instance, ref TerminalNode __result)
            {
                if (!Plugin.On) return true;
                if (__instance.currentNode != null && __instance.currentNode.overrideOptions) return true; // it's asking them to confirm something else
                string all = __instance.screenText.text;
                if (__instance.textAdded <= 0 || __instance.textAdded > all.Length) return true;
                var t = Typed(all.Substring(all.Length - __instance.textAdded));
                if (t == null) return true;
                if (node == null) node = Node("TrailLinesStore", "");
                node.displayText = "\n\n\n" + Answer(__instance, t.Value) + "\n\n";
                __result = node;
                return false;
            }

            /// <summary>The lines for sale, straight after the store's item list (where Store Sections looks for other mods' lines).</summary>
            [HarmonyPrefix, HarmonyPatch("TextPostProcess")]
            static void List(ref string modifiedDisplayText)
            {
                const string items = "[buyableItemsList]";
                if (!Plugin.On || modifiedDisplayText == null) return;
                int at = modifiedDisplayText.IndexOf(items, StringComparison.Ordinal);
                if (at < 0) return;
                string add = string.Concat(All.Where(ForSale).Select(d => $"\n* {d.Name}  //  Price: ${Price(d)}"));
                if (add.Length > 0) modifiedDisplayText = modifiedDisplayText.Insert(at + items.Length, add);
            }

            /// <summary>0.4.x's unlockable is never for sale; typing its name says where the lines went.</summary>
            [HarmonyPrefix, HarmonyPatch("LoadNewNodeIfAffordable")]
            static bool OldUnlockable(Terminal __instance, TerminalNode node)
            {
                if (node == null || node.shipUnlockableID < 0) return true;
                var list = StartOfRound.Instance?.unlockablesList?.unlockables;
                if (list == null || node.shipUnlockableID >= list.Count || list[node.shipUnlockableID]?.unlockableName != OldName) return true;
                var n = Node("trailNotSoldNode", "\n\nTrail Lines are sold line by line now: see TRAIL LINES in the store, or type trail lines.\n\n");
                __instance.LoadNewNode(n);
                return false;
            }
        }

        // ---------------- buying, saving, being fired ----------------
        static void AskToBuy(LineDef d)
        {
            if (IsHost) { Buy(d.Index); return; }
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            if (msg == null) return;
            using (var w = new FastBufferWriter(4, Allocator.Temp))
            {
                w.WriteValueSafe(d.Index);
                msg.SendNamedMessage(BuyMsg, NetworkManager.ServerClientId, w);
            }
        }

        /// <summary>Host: someone has bought a line at the terminal.</summary>
        static void Buy(int i)
        {
            if (i < 0 || i >= All.Count) return;
            var d = All[i];
            var term = Object.FindObjectOfType<Terminal>();
            int price = Price(d);
            if (term == null || !ForSale(d) || term.groupCredits < price) return;
            term.groupCredits -= price;
            term.SyncGroupCreditsClientRpc(term.groupCredits, term.numberOfItemsInDropship);
            bought[i] = true;
            Plugin.Log.LogInfo($"{d.Name} was bought for ${price}");
            SendToAll();
        }

        /// <summary>The game saved: the host keeps the bought lines in the same save file.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(GameNetworkManager), "SaveGame")]
        static void Save()
        {
            if (!IsHost || StartOfRound.Instance == null || bought.Length == 0) return;
            try { ES3.Save(SaveKey, string.Join(",", All.Where(Bought).Select(d => d.SaveName)), GameNetworkManager.Instance.currentSaveFileName); }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't save the bought lines: " + e.Message); }
        }

        static void Load()
        {
            for (int i = 0; i < bought.Length; i++) bought[i] = false;
            if (!IsHost) return;
            try
            {
                var names = new HashSet<string>((ES3.Load(SaveKey, GameNetworkManager.Instance.currentSaveFileName, "") ?? "").Split(','));
                foreach (var d in All) bought[d.Index] = names.Contains(d.SaveName);
                if (bought.Any(b => b)) Plugin.Log.LogInfo("Loaded from the save, bought: " + string.Join(", ", All.Where(Bought).Select(d => d.Name)));
            }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't load the bought lines: " + e.Message); }
        }

        /// <summary>Everyone, when the crew is fired: the bought lines go with the rest of the ship's things.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), "ResetShip")]
        static void Fired()
        {
            if (bought.Any(b => b)) Plugin.Log.LogInfo("Fired: the bought lines were lost");
            for (int i = 0; i < bought.Length; i++) bought[i] = false;
            if (IsHost) { SendToAll(); Save(); }
        }

        // ---------------- the host's settings and purchases to every player ----------------
        /// <summary>A lobby has started: forget the last host's answers, and listen for (host: answer) this one's.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), "Start")]
        static void Hook()
        {
            heard = false;
            Load();
            var nm = NetworkManager.Singleton;
            var msg = nm?.CustomMessagingManager;
            if (msg == null) return;
            if (nm.IsServer)
            {
                msg.RegisterNamedMessageHandler(AskMsg, (client, _) => SendTo(client));
                msg.RegisterNamedMessageHandler(BuyMsg, (client, reader) => { reader.ReadValueSafe(out int i); Buy(i); });
            }
            else
            {
                msg.RegisterNamedMessageHandler(SettingsMsg, (_, reader) =>
                {
                    reader.ReadValueSafe(out int n);
                    for (int i = 0; i < n; i++)
                    {
                        reader.ReadValueSafe(out byte mode); reader.ReadValueSafe(out int price); reader.ReadValueSafe(out bool b);
                        if (i >= All.Count) continue;
                        hostMode[i] = (LineAccess)mode; hostPrice[i] = price; bought[i] = b;
                    }
                    if (!heard) Plugin.Log.LogInfo("Host's lines: " + string.Join(", ", All.Select(d => $"{d.Name} {Status(d)}")));
                    heard = true;
                });
                using (var w = new FastBufferWriter(4, Allocator.Temp))
                    msg.SendNamedMessage(AskMsg, NetworkManager.ServerClientId, w);
            }
        }

        /// <summary>The lobby is closing: stop listening, so the next lobby's handlers are the only ones.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(StartOfRound), "OnDestroy")]
        static void Unhook()
        {
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            msg?.UnregisterNamedMessageHandler(AskMsg);
            msg?.UnregisterNamedMessageHandler(BuyMsg);
            msg?.UnregisterNamedMessageHandler(SettingsMsg);
            heard = false;
        }

        static void SendTo(ulong client)
        {
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            if (msg == null || client == NetworkManager.ServerClientId) return;
            using (var w = new FastBufferWriter(8 + All.Count * 8, Allocator.Temp))
            {
                w.WriteValueSafe(All.Count);
                foreach (var d in All) { w.WriteValueSafe((byte)d.Mode.Value); w.WriteValueSafe(Mathf.Clamp(d.Price.Value, 0, 10000)); w.WriteValueSafe(bought[d.Index]); }
                msg.SendNamedMessage(SettingsMsg, client, w, NetworkDelivery.ReliableSequenced);
            }
        }

        static void SendToAll()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening || StartOfRound.Instance == null) return;
            foreach (var c in nm.ConnectedClientsIds.ToList()) SendTo(c);
        }

#if DEBUG
        /// <summary>The game test: buy or forget a line without the terminal.</summary>
        internal static void SetBought(LineDef d, bool b) => bought[d.Index] = b;
#endif
    }
}
