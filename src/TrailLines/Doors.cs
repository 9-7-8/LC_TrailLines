using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TrailLinesMod
{
    internal enum DoorKind { Main, Fire, Ship, Dropship }

    internal struct Spot
    {
        public DoorKind Kind;
        public int Id;
        public Vector3 Position;
    }

    /// <summary>Where the doors are. Each facility door is a pair of EntranceTeleports: the outside one
    /// (isEntranceToBuilding) and the inside one, with the same entranceId (0 = main entrance, others = fire exits).
    /// Remembers which door the local player last went in through (EntranceTeleport.TeleportPlayer runs only for the
    /// player using the door). It counts for that landing only: the day's map seed is noted with it, and a new landing
    /// has a new seed.</summary>
    internal static class Doors
    {
        static int lastId = -1, lastSeed;
        internal static int LastEnteredId =>
            lastId >= 0 && StartOfRound.Instance != null && StartOfRound.Instance.randomMapSeed == lastSeed ? lastId : -1;
        static EntranceTeleport[] all;
        static float foundAt = -999f;
        static int foundLevel = -1;

        [HarmonyPostfix, HarmonyPatch(typeof(EntranceTeleport), nameof(EntranceTeleport.TeleportPlayer))]
        static void Used(EntranceTeleport __instance)
        {
            if (__instance == null || !__instance.isEntranceToBuilding || StartOfRound.Instance == null) return;
            lastId = __instance.entranceId;
            lastSeed = StartOfRound.Instance.randomMapSeed;
        }

        static void Refresh()
        {
            int level = StartOfRound.Instance != null ? StartOfRound.Instance.currentLevelID : -1;
            bool stale = all == null || level != foundLevel || Time.time - foundAt > 10f;
            if (!stale) foreach (var d in all) if (d == null) { stale = true; break; }
            if (!stale) return;
            all = Object.FindObjectsOfType<EntranceTeleport>();
            foundLevel = level;
            foundAt = Time.time;
        }

        /// <summary>The outside doors (outside = true) or the inside ones.</summary>
        internal static List<Spot> Get(bool outside)
        {
            Refresh();
            var list = new List<Spot>();
            foreach (var d in all)
            {
                if (d == null || d.isEntranceToBuilding != outside) continue;
                var pos = d.entrancePoint != null ? d.entrancePoint.position : d.transform.position;
                list.Add(new Spot { Kind = d.entranceId == 0 ? DoorKind.Main : DoorKind.Fire, Id = d.entranceId, Position = pos });
            }
            return list;
        }

        /// <summary>The ship's door, outside, or null before landing.</summary>
        internal static Vector3? ShipDoor()
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return null;
            var t = sor.shipDoorNode != null ? sor.shipDoorNode : sor.outsideShipSpawnPosition;
            return t != null ? t.position : (Vector3?)null;
        }

        static ItemDropship dropship;
        /// <summary>0.6.2: how far the landing spot is from the walking map (for the game test).</summary>
        internal static string DropshipSnap = "";
        /// <summary>Where the dropship lands, on the ground, or null on a moon without one (0.6.0). ItemDropship sits on the
        /// animated "ItemShip", which flies in and out; its parent ("ItemShipAnimContainer", read from Experimentation's level
        /// file) stays at the landing spot, so that is used whether the dropship has landed or not. Without a parent, only a
        /// landed dropship's own place counts.</summary>
        internal static Vector3? DropshipSpot()
        {
            if (dropship == null) dropship = Object.FindObjectOfType<ItemDropship>();
            if (dropship == null) return null;
            Vector3 at;
            if (dropship.transform.parent != null) at = dropship.transform.parent.position;
            else if (dropship.shipLanded) at = dropship.transform.position;
            else return null;
            var sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : Physics.DefaultRaycastLayers;
            // the first ground under it, skipping the dropship's own colliders (hit first while it has landed)
            float best = float.MinValue;
            foreach (var h in Physics.RaycastAll(at + Vector3.up * 3f, Vector3.down, 60f, mask, QueryTriggerInteraction.Ignore))
                if (!h.transform.IsChildOf(dropship.transform) && h.point.y > best) best = h.point.y;
            if (best > float.MinValue) at.y = best;
            // 0.6.2: onto the walking map. On Vow no line was drawn: the routes snap their ends to it within 6 m, and
            // the landing spot was further away from it (the landed dropship carves its own NavMesh obstacle into it too).
            // Looked for in wider circles, up to 20 m.
            DropshipSnap = "not on the walking map within 20 m";
            foreach (float r in new[] { 2f, 6f, 12f, 20f })
                if (UnityEngine.AI.NavMesh.SamplePosition(at, out var nh, r, UnityEngine.AI.NavMesh.AllAreas))
                {
                    DropshipSnap = $"walking map {(nh.position - at).magnitude:F1} m from the landing spot";
                    at = nh.position;
                    break;
                }
            return at;
        }

        static MineshaftElevatorController elevator;
        /// <summary>In the mineshaft, the walking map doesn't connect the elevator's bottom and top: while you're well
        /// below the top, a line to a door ends at the elevator's bottom instead.</summary>
        internal static Vector3 ThroughElevator(Vector3 you, Vector3 door)
        {
            var rm = RoundManager.Instance;
            if (rm == null || rm.currentDungeonType != 4) return door;
            if (elevator == null) elevator = Object.FindObjectOfType<MineshaftElevatorController>();
            if (elevator == null || elevator.elevatorTopPoint == null || elevator.elevatorBottomPoint == null) return door;
            float top = elevator.elevatorTopPoint.position.y;
            return top - you.y > 10f && door.y > top - 5f ? elevator.elevatorBottomPoint.position : door;
        }
    }
}
