using System;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace TrailLinesMod
{
    /// <summary>Everyone in a lobby needs this mod (Thunderstore's rule for mods that help one player find their way, and
    /// ExitLine's own choice). An empty network prefab with this mod's own ID goes into the game's prefab list, which the
    /// game compares when a player joins, so a player without this mod (or with it, joining a lobby without it) is refused.
    /// The trail only shows once the running lobby carries the marker (<see cref="Active"/>).</summary>
    internal static class NetworkMarker
    {
        // FNV-1a of the GUID: a fixed number no other mod uses
        internal static readonly uint Hash = Fnv(Plugin.Guid);
        static GameObject marker;

        internal static bool Active
        {
            get
            {
                var nm = NetworkManager.Singleton;
                var links = nm?.NetworkConfig?.Prefabs?.NetworkPrefabOverrideLinks;
                return nm != null && nm.IsListening && nm.NetworkConfig.ForceSamePrefabs && links != null && links.ContainsKey(Hash);
            }
        }

        /// <summary>The network manager is ready: add the marker prefab before any lobby is hosted or joined.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(GameNetworkManager), "Start")]
        static void Register()
        {
            try
            {
                var nm = NetworkManager.Singleton;
                if (nm == null || marker != null) return;
                marker = new GameObject("TrailLines network marker");
                marker.SetActive(false);
                marker.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(marker);
                var no = marker.AddComponent<NetworkObject>();
                no.GlobalObjectIdHash = Hash;
                nm.AddNetworkPrefab(marker);
                Plugin.Log.LogInfo($"Network marker {Hash} registered: everyone in the lobby needs Trail Lines.");
            }
            catch (Exception e) { Plugin.Log.LogError("Couldn't register the network marker, so the outdoor trail stays off: " + e); }
        }

        static uint Fnv(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h;
        }
    }
}
