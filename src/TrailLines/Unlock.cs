using System;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using LethalLib.Modules;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrailLinesMod
{
    internal enum UnlockBy { Free, Store, CompanyRnD }

    /// <summary>How the crew gets the lines (her answer, 2026-12-08, Q37: "Yes, and 150 credits, but the cost can also be
    /// changed in the config"): Free (the default: they just work), bought once in the store as a ship upgrade, or
    /// researched with Company R&amp;D (a project of its own, through CompanyRnD.Api; without Company R&amp;D it works as Free
    /// and says so once in the log). The host's choice and price count; clients ask for them on joining.</summary>
    [HarmonyPatch]
    internal static class Unlock
    {
        internal const string CrdGuid = "nine78.companyrnd", Name = "Trail Lines", ResearchId = "traillines";
        const string AskMsg = Plugin.Guid + ".ask", SettingsMsg = Plugin.Guid + ".settings";
        static UnlockableItem item;
        static TerminalNode buy1, buy2, info, notSold;
        static UnlockBy? hostBy;
        static int? hostPrice;
        static Func<string, bool> researched;
        static bool warned;

        static bool IsHost => NetworkManager.Singleton == null || NetworkManager.Singleton.IsServer;
        internal static UnlockBy By => IsHost ? Plugin.UnlockedBy.Value : hostBy ?? Plugin.UnlockedBy.Value;
        static int Price => IsHost ? Plugin.StorePrice.Value : hostPrice ?? Plugin.StorePrice.Value;

        /// <summary>Can the crew see the lines now?</summary>
        internal static bool Ready
        {
            get
            {
                switch (By)
                {
                    case UnlockBy.Store: return Bought;
                    case UnlockBy.CompanyRnD:
                        if (researched == null)
                        {
                            if (!warned) { warned = true; Plugin.Log.LogWarning("UnlockedBy is CompanyRnD, but Company R&D isn't installed: the lines work for free. Set UnlockedBy to Free or Store if you don't plan to run Company R&D."); }
                            return true;
                        }
                        try { return researched(ResearchId); } catch { return true; }
                    default: return true;
                }
            }
        }

        static bool Bought
        {
            get
            {
                var list = StartOfRound.Instance?.unlockablesList?.unlockables;
                var u = list?.FirstOrDefault(x => x != null && x.unlockableName == Name);
                return u != null && u.hasBeenUnlockedByPlayer;
            }
        }

        internal static void Register()
        {
            item = new UnlockableItem { unlockableName = Name, unlockableType = 1, spawnPrefab = false, prefabObject = null, IsPlaceable = false, alwaysInStock = true, canBeStored = false, maxNumber = 1 };
            buy1 = Node("trailBuyNode1", $"You have requested to order {Name} for the ship.\nTotal cost: [totalCost].\n\nPlease CONFIRM or DENY.\n\n", 35);
            buy2 = Node("trailBuyNode2", $"Ordered {Name}! Your new balance is [playerCredits].\n\nScan to see glowing lines showing the way back to the ship.\n\n", 15);
            info = Node("trailInfoNode", $"{Name.ToUpperInvariant()}\n\nScan to see glowing dotted lines on the ground showing the way back: to the main entrance, then to the ship. The ship's monitor shows them too.\n\nKept until the crew is fired.\n\n", 25);
            notSold = Node("trailNotSoldNode", "", 25);
            Unlockables.RegisterUnlockable(item, StoreType.ShipUpgrade, buy1, buy2, info, Plugin.StorePrice.Value);
            if (Chainloader.PluginInfos.ContainsKey(CrdGuid))
            {
                try
                {
                    var api = AccessTools.TypeByName("CompanyRnD.Api");
                    AccessTools.Method(api, "AddUnlock").Invoke(null, new object[] { ResearchId, Name, "Scan to see glowing lines showing the way back to the ship.", new[] { "navigation", "light" }, null });
                    researched = AccessTools.MethodDelegate<Func<string, bool>>(AccessTools.Method(api, "IsResearched"));
                }
                catch (Exception e) { Plugin.Log.LogWarning("Couldn't add Trail Lines to Company R&D's research (so UnlockedBy CompanyRnD works as Free): " + e.Message); }
            }
            Plugin.UnlockedBy.SettingChanged += (_, __) => { Apply(); SendToAll(); };
            Plugin.StorePrice.SettingChanged += (_, __) => { Apply(); SendToAll(); };
        }

        static TerminalNode Node(string name, string text, int chars)
        {
            var n = ScriptableObject.CreateInstance<TerminalNode>();
            n.name = name; n.displayText = text; n.clearPreviousText = true; n.maxCharactersToType = chars;
            return n;
        }

        /// <summary>The host's price on the store, and the store entry hidden unless the lines are sold.</summary>
        internal static void Apply()
        {
            buy1.itemCost = buy2.itemCost = Price;
            var reg = Unlockables.registeredUnlockables.FirstOrDefault(r => r.unlockable == item);
            if (reg != null) { reg.price = Price; reg.disabled = By != UnlockBy.Store; }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Terminal), "Start")]
        static void TerminalStart() => Apply();

        /// <summary>Not sold on this ship: buying it only says why (nothing is charged).</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(Terminal), "LoadNewNodeIfAffordable")]
        static bool NotSold(Terminal __instance, TerminalNode node)
        {
            if (node == null || node.shipUnlockableID < 0 || By == UnlockBy.Store) return true;
            var list = StartOfRound.Instance?.unlockablesList?.unlockables;
            if (list == null || node.shipUnlockableID >= list.Count || list[node.shipUnlockableID]?.unlockableName != Name) return true;
            notSold.displayText = By == UnlockBy.CompanyRnD ? $"{Name} isn't sold on this ship: research it with Company R&D.\n\n" : $"No need: {Name} already works on this ship.\n\n";
            __instance.LoadNewNode(notSold);
            return false;
        }

        // ---------------- the host's settings to every client ----------------
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), "Start")]
        static void Hook()
        {
            hostBy = null; hostPrice = null;
            var nm = NetworkManager.Singleton;
            var msg = nm?.CustomMessagingManager;
            if (msg == null) return;
            if (nm.IsServer) msg.RegisterNamedMessageHandler(AskMsg, (client, _) => SendTo(client));
            else
            {
                msg.RegisterNamedMessageHandler(SettingsMsg, (_, reader) =>
                {
                    reader.ReadValueSafe(out int by);
                    reader.ReadValueSafe(out int price);
                    hostBy = (UnlockBy)by; hostPrice = price;
                    Plugin.Log.LogInfo($"Host's settings: lines unlocked by {hostBy}, store price {hostPrice}");
                    Apply();
                });
                using (var w = new FastBufferWriter(4, Allocator.Temp))
                    msg.SendNamedMessage(AskMsg, NetworkManager.ServerClientId, w);
            }
            Apply();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(StartOfRound), "OnDestroy")]
        static void Unhook()
        {
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            msg?.UnregisterNamedMessageHandler(AskMsg);
            msg?.UnregisterNamedMessageHandler(SettingsMsg);
        }

        static void SendTo(ulong client)
        {
            var msg = NetworkManager.Singleton?.CustomMessagingManager;
            if (msg == null || client == NetworkManager.ServerClientId) return;
            using (var w = new FastBufferWriter(8, Allocator.Temp))
            {
                w.WriteValueSafe((int)Plugin.UnlockedBy.Value);
                w.WriteValueSafe(Plugin.StorePrice.Value);
                msg.SendNamedMessage(SettingsMsg, client, w);
            }
        }

        static void SendToAll()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            foreach (var c in nm.ConnectedClientsIds) SendTo(c);
        }
    }
}
