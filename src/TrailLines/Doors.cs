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
        /// <summary>The doors are looked for again after this long (a mod may add one after landing).</summary>
        const float DoorsStaleSeconds = 10f;
        /// <summary>The game's number for the mineshaft interior (RoundManager.currentDungeonType).</summary>
        const int MineshaftDungeon = 4;
        static float foundAt = -999f;
        static int foundLevel = -1;

        /// <summary>The local player went through a facility door: remember which, for the line back to it.</summary>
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
            bool stale = all == null || level != foundLevel || Time.time - foundAt > DoorsStaleSeconds;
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
        /// <summary>How far the landing spot is from the walking map (for the game test).</summary>
        internal static string DropshipSnap = "";
        /// <summary>Where the dropship lands, on the ground, or null on a moon without one. ItemDropship sits on the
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
            // Onto the walking map: the routes snap their ends to it within 6 m, and the landing spot can be further away
            // than that (Vow; the landed dropship carves its own NavMesh obstacle into it too).
            // Looked for in wider circles, up to 20 m.
            DropshipSnap = "not on the walking map within 20 m";
            foreach (float r in new[] { 2f, 6f, 12f, 20f })
                if (UnityEngine.AI.NavMesh.SamplePosition(at, out var nh, r, UnityEngine.AI.NavMesh.AllAreas))
                {
                    DropshipSnap = $"walking map {(nh.position - at).magnitude:F1} m from the landing spot";
                    at = nh.position;
                    break;
                }
            return Reachable(at);
        }

        static Vector3 reachFrom, reachTo, reachAt;
        static string reachNote = "";
        static readonly UnityEngine.AI.NavMeshPath reachPath = new UnityEngine.AI.NavMeshPath();

        /// <summary>A spot by the landing spot that the walking map joins to the ship. On Vow the landing spot is on the
        /// walking map and still no path leads to it from the ship (a piece of the walking map of its own; the game test's
        /// dropship_route fact says). Tried: the spot; else the nearest point in rings 3 to 15 m around it with a whole path from the
        /// ship; else the end of a part-way path if it ends within 20 m; else the spot as it is. Worked out again only when
        /// the ship or the spot moves.</summary>
        static Vector3 Reachable(Vector3 at)
        {
            var ship = ShipDoor();
            if (ship == null) return at;
            if ((ship.Value - reachFrom).sqrMagnitude < 0.01f && (at - reachTo).sqrMagnitude < 0.01f) { DropshipSnap += reachNote; return reachAt; }
            reachFrom = ship.Value; reachTo = at;
            reachAt = Find(ship.Value, at, out reachNote);
            DropshipSnap += reachNote;
            return reachAt;
        }

        static Vector3 Find(Vector3 shipAt, Vector3 at, out string note)
        {
            note = "";
            const int all = UnityEngine.AI.NavMesh.AllAreas;
            if (!UnityEngine.AI.NavMesh.SamplePosition(shipAt, out var sh, 6f, all)) { note = "; the ship isn't on the walking map"; return at; }
            bool Whole(Vector3 p) => UnityEngine.AI.NavMesh.CalculatePath(sh.position, p, all, reachPath)
                && reachPath.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
            if (Whole(at)) { note = "; the ship's walking map reaches it"; return at; }
            foreach (float r in new[] { 3f, 6f, 10f, 15f })
                for (int k = 0; k < 12; k++)
                {
                    float a = k * Mathf.PI / 6f;
                    var p = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var ph, 4f, all) || !Whole(ph.position)) continue;
                    note = $"; not joined to the ship's walking map there, so moved {(ph.position - at).magnitude:F1} m to where it is";
                    return ph.position;
                }
            if (UnityEngine.AI.NavMesh.CalculatePath(sh.position, at, all, reachPath) && reachPath.corners.Length > 1
                && (reachPath.corners[reachPath.corners.Length - 1] - at).magnitude < 20f)
            {
                var end = reachPath.corners[reachPath.corners.Length - 1];
                note = $"; the ship's walking map gets within {(end - at).magnitude:F1} m ({reachPath.status}), the line ends there";
                return end;
            }
            note = $"; no path from the ship ({reachPath.status}) within 15 m of it";
            return at;
        }

        static MineshaftElevatorController elevator;
        /// <summary>In the mineshaft, the walking map doesn't connect the elevator's bottom and top: while you're well
        /// below the top, a line to a door ends at the elevator's bottom instead.</summary>
        internal static Vector3 ThroughElevator(Vector3 you, Vector3 door)
        {
            var rm = RoundManager.Instance;
            if (rm == null || rm.currentDungeonType != MineshaftDungeon) return door;
            if (elevator == null) elevator = Object.FindObjectOfType<MineshaftElevatorController>();
            if (elevator == null || elevator.elevatorTopPoint == null || elevator.elevatorBottomPoint == null) return door;
            float top = elevator.elevatorTopPoint.position.y;
            return top - you.y > 10f && door.y > top - 5f ? elevator.elevatorBottomPoint.position : door;
        }
    }
}
