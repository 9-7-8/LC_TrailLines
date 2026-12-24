using System;
using System.Collections.Generic;
using UnityEngine;

namespace TrailLinesMod
{
    internal enum HazardKind { Quicksand, Water, DeathPit, Mine, Steep }

    internal sealed class Hazard
    {
        public HazardKind Kind;
        public Collider Col;      // null for a mine or a steep slope (a point with a radius)
        public bool Convex;       // ClosestPoint works; otherwise a downward ray finds the surface
        public Vector3 Point;
        public float Radius;
        public Bounds Area;       // world bounds, already grown by the margin

        public Vector3 Center => Col != null ? Area.center : Point;
        /// <summary>Half the widest horizontal size, margin included.</summary>
        public float HalfWidth => Mathf.Max(Area.extents.x, Area.extents.z);
    }

    /// <summary>Every outdoor hazard the trail should keep away from, gathered once per scan, with a coarse grid so a point
    /// test only looks at the hazards nearby. Quicksand and water are both the game's QuicksandTrigger (isWater tells them
    /// apart; indoor water, isInsideWater, is skipped). Death pits are KillLocalPlayer triggers. Mines are Landmines not yet
    /// gone off. The game's walking map (NavMesh) has no special area for any of them: rain's quicksand is even spawned
    /// on a random walkable spot (RoundManager.SpawnOutsideHazards), so a plain path walks straight through.</summary>
    internal sealed class HazardSet
    {
        const float Cell = 8f;
        internal const float DeepWater = 1.6f;   // eyes are about 2 m up: deeper than this and you're close to drowning
        const int MaxCellsPerHazard = 900;
        internal readonly List<Hazard> All = new List<Hazard>();
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
        readonly List<int> big = new List<int>();
        internal readonly float Margin;

        internal HazardSet(float margin) { Margin = margin; }

        internal int Count(HazardKind k) { int n = 0; foreach (var h in All) if (h.Kind == k) n++; return n; }

        internal static HazardSet Collect(float margin)
        {
            var set = new HazardSet(margin);
            if (Plugin.AvoidQuicksand.Value || Plugin.AvoidWater.Value)
                foreach (var q in UnityEngine.Object.FindObjectsOfType<QuicksandTrigger>())
                {
                    if (q == null || q.isInsideWater) continue;
                    if (q.isWater ? !Plugin.AvoidWater.Value : !Plugin.AvoidQuicksand.Value) continue;
                    foreach (var c in q.GetComponents<Collider>()) set.AddCollider(c, q.isWater ? HazardKind.Water : HazardKind.Quicksand);
                }
            if (Plugin.AvoidDeathPits.Value)
                foreach (var k in UnityEngine.Object.FindObjectsOfType<KillLocalPlayer>())
                    if (k != null) foreach (var c in k.GetComponents<Collider>()) set.AddCollider(c, HazardKind.DeathPit);
            if (Plugin.AvoidMines.Value)
                foreach (var m in UnityEngine.Object.FindObjectsOfType<Landmine>())
                {
                    if (m == null || m.hasExploded || !m.gameObject.activeInHierarchy) continue;
                    var p = m.transform.position;
                    set.Add(new Hazard { Kind = HazardKind.Mine, Point = p, Radius = 1f, Area = new Bounds(p, Vector3.one * 2f * (1f + margin)) });
                }
            return set;
        }

        void AddCollider(Collider c, HazardKind kind)
        {
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) return;
            bool convex = c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider mc && mc.convex);
            var b = c.bounds;
            b.Expand(2f * Margin + 1f);
            Add(new Hazard { Kind = kind, Col = c, Convex = convex, Area = b });
        }

        /// <summary>A very steep stretch of ground a line would climb (her ask 2026-12-12: "avoid very steep slopes
        /// entirely"), found by Router while it routes. A circle over the stretch, so the usual detours go around it.</summary>
        internal void AddSteep(Vector3 center, float radius)
        {
            float r = Mathf.Clamp(radius, 1.5f, 15f);
            Add(new Hazard { Kind = HazardKind.Steep, Point = center, Radius = r, Area = new Bounds(center, new Vector3(2f * (r + Margin), 2f * (r + 3f), 2f * (r + Margin))) });
        }

        void Add(Hazard h)
        {
            int i = All.Count;
            All.Add(h);
            int x0 = Mathf.FloorToInt(h.Area.min.x / Cell), x1 = Mathf.FloorToInt(h.Area.max.x / Cell);
            int z0 = Mathf.FloorToInt(h.Area.min.z / Cell), z1 = Mathf.FloorToInt(h.Area.max.z / Cell);
            if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > MaxCellsPerHazard) { big.Add(i); return; }
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    long key = ((long)x << 32) ^ (uint)z;
                    if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
                    l.Add(i);
                }
        }

        /// <summary>The hazard a walker at <paramref name="p"/> (a point on the ground) would be in or within the margin
        /// of, or -1. <paramref name="skip"/> holds hazards already judged unavoidable.</summary>
        internal int HitAt(Vector3 p, HashSet<int> skip = null)
        {
            long key = ((long)Mathf.FloorToInt(p.x / Cell) << 32) ^ (uint)Mathf.FloorToInt(p.z / Cell);
            if (grid.TryGetValue(key, out var l))
                foreach (int i in l) if ((skip == null || !skip.Contains(i)) && Hits(All[i], p)) return i;
            foreach (int i in big) if ((skip == null || !skip.Contains(i)) && Hits(All[i], p)) return i;
            return -1;
        }

        /// <summary>Is <paramref name="p"/> on a steep stretch that is already marked (AddSteep)? HitAt with a skip list
        /// can't tell: it passes over the stretches judged unavoidable, which are still marked.</summary>
        internal bool SteepAt(Vector3 p)
        {
            long key = ((long)Mathf.FloorToInt(p.x / Cell) << 32) ^ (uint)Mathf.FloorToInt(p.z / Cell);
            if (grid.TryGetValue(key, out var l))
                foreach (int i in l) if (All[i].Kind == HazardKind.Steep && Hits(All[i], p)) return true;
            foreach (int i in big) if (All[i].Kind == HazardKind.Steep && Hits(All[i], p)) return true;
            return false;
        }

        bool Hits(Hazard h, Vector3 p)
        {
            if (!h.Area.Contains(p)) return false;
            if (h.Col == null)
            {
                var d = p - h.Point;
                float r = h.Radius + Margin;
                // a steep slope rises or falls across its own circle, so its height check grows with it
                return d.x * d.x + d.z * d.z < r * r && Mathf.Abs(d.y) < (h.Kind == HazardKind.Steep ? h.Radius + 3f : 3f);
            }
            if (h.Col == null || !h.Col) return false;
            if (h.Kind == HazardKind.Water)
            {
                // only water you can drown in: the game drowns you when your eyes are inside the water's bounds
                // (PlayerControllerB: underwaterCollider.bounds.Contains(camera)), so shallow wading water doesn't count
                if (h.Col.bounds.max.y - p.y < DeepWater) return false;
                return Under(h.Col, p) || Under(h.Col, p + new Vector3(Margin, 0, 0)) || Under(h.Col, p - new Vector3(Margin, 0, 0))
                    || Under(h.Col, p + new Vector3(0, 0, Margin)) || Under(h.Col, p - new Vector3(0, 0, Margin));
            }
            var body = p + Vector3.up * 0.5f;   // waist height: a trigger lying on the ground still counts
            if (h.Convex) return (h.Col.ClosestPoint(body) - body).sqrMagnitude < Margin * Margin;
            // a non-convex volume (a lake's mesh): its surface straight above or just under the feet, here or a margin away
            return Under(h.Col, p) || Under(h.Col, p + new Vector3(Margin, 0, 0)) || Under(h.Col, p - new Vector3(Margin, 0, 0))
                || Under(h.Col, p + new Vector3(0, 0, Margin)) || Under(h.Col, p - new Vector3(0, 0, Margin));
        }

        static bool Under(Collider c, Vector3 p) =>
            c.Raycast(new Ray(p + Vector3.up * 25f, Vector3.down), out var hit, 25.6f) && hit.point.y >= p.y - 0.6f;

        internal static float Weight(HazardKind k)
        {
            switch (k)
            {
                case HazardKind.DeathPit: return 1000f;
                case HazardKind.Mine: return 300f;
                case HazardKind.Water: return 30f;
                case HazardKind.Steep: return 20f;
                default: return 30f;
            }
        }
    }
}
