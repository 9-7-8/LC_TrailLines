using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.AI;

namespace TrailLinesMod
{
    /// <summary>A walking route over the moon's NavMesh (the map outdoor monsters walk) that keeps away from hazards.
    /// Unity's NavMesh can't be told to avoid them (they're not NavMesh areas), so the route is built from ordinary
    /// NavMesh paths: take the direct path; at the first hazard it crosses, try waypoints in two rings around that
    /// hazard and keep the one whose two legs cost least (length, plus a heavy charge for every metre inside a hazard);
    /// repeat for the next hazard. A hazard nothing goes around (no waypoint helps, or the detour is longer than
    /// MaxDetour times the direct path) is crossed the short way and not looked at again.</summary>
    internal static class Router
    {
        const float Step = 0.5f;
        const int MaxRounds = 10, Angles = 10;

        internal sealed class Result
        {
            public List<Vector3> Corners;
            public float Length, HazardMeters, DirectLength, DirectHazardMeters;
            public int Detours, Unavoidable, PathQueries, SteepFound;
            public bool Partial;
            public double Ms;
        }

        static readonly NavMeshPath scratch = new NavMeshPath();
        const float WaterAreaCost = 30f;
        const double TimeCapMs = 60.0;

        /// <summary>Some moons mark the NavMesh under water with the "Water" area (March: about a sixth of it). When
        /// AvoidWater is on, that area costs 30 times as much to cross, so Unity's own search goes around it.</summary>
        static bool useFilter;
        static NavMeshQueryFilter filter;
        static void SetupFilter()
        {
            int water = NavMesh.GetAreaFromName("Water");
            useFilter = Plugin.AvoidWater.Value && water >= 0;
            if (!useFilter) return;
            filter = new NavMeshQueryFilter { areaMask = NavMesh.AllAreas, agentTypeID = 0 };
            for (int i = 0; i < 32; i++) filter.SetAreaCost(i, NavMesh.GetAreaCost(i));
            filter.SetAreaCost(water, Mathf.Max(WaterAreaCost, NavMesh.GetAreaCost(water)));
        }

        internal static Result Route(Vector3 from, Vector3 to, HazardSet hz, float maxDetour)
        {
            var sw = Stopwatch.StartNew();
            var r = new Result();
            SetupFilter();
            if (!Snap(from, 6f, out var s) || !Snap(to, 6f, out var t)) return null;
            var direct = Leg(s, t, r, out bool partial);
            if (direct == null) return null;
            r.Partial = partial;
            var skip = new HashSet<int>();
            // a hazard at the start or the door can't be avoided
            int a = hz.HitAt(s), b = hz.HitAt(t);
            if (a >= 0) skip.Add(a);
            if (b >= 0) skip.Add(b);
            Measure(direct, hz, null, out r.DirectLength, out r.DirectHazardMeters);
            var legs = new List<List<Vector3>> { direct };
            float budget = r.DirectLength * maxDetour + 10f;

            for (int round = 0; round < MaxRounds; round++)
            {
                if (sw.Elapsed.TotalMilliseconds > TimeCapMs) break;   // never stall the game for one line
                if (Plugin.AvoidSteep.Value) foreach (var l in legs) FindSteep(l, hz, skip, r);
                int legIndex = -1, hazard = -1;
                Vector3 at = Vector3.zero, dir = Vector3.forward;
                for (int i = 0; i < legs.Count && hazard < 0; i++)
                {
                    hazard = FirstHit(legs[i], hz, skip, out at, out dir);
                    if (hazard >= 0) legIndex = i;
                }
                if (hazard < 0) break;
                var leg = legs[legIndex];
                Vector3 ls = leg[0], le = leg[leg.Count - 1];
                float current = Cost(leg, hz, out float curLen);
                float others = TotalLength(legs) - curLen;
                var h = hz.All[hazard];
                List<Vector3> bestA = null, bestB = null;
                float best = current - 0.5f;
                var cands = new List<Vector3>();
                if (h.HalfWidth < 30f)
                {
                    float r0 = h.HalfWidth + 1f;
                    foreach (float radius in new[] { r0, r0 * 1.6f + 3f })
                        for (int k = 0; k < Angles; k++)
                        {
                            float ang = (k + (radius == r0 ? 0f : 0.5f)) * Mathf.PI * 2f / Angles;
                            var c = h.Center + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * radius;
                            c.y = h.Col != null ? at.y : h.Point.y;
                            cands.Add(c);
                        }
                }
                // big hazards (a lake): step sideways from where the path meets it, and a little back
                var side = new Vector3(-dir.z, 0f, dir.x);
                foreach (float d in new[] { 5f, 10f, 18f, 30f, 45f })
                    foreach (float sgn in new[] { 1f, -1f })
                        cands.Add(at + side * (d * sgn) - dir * 3f);
                foreach (var c0 in cands)
                {
                    var c = c0;
                    // the ground near the hazard first, then halfway up the leg (hills)
                    NavMeshHit hit;
                    if (!NavMesh.SamplePosition(c, out hit, 4f, NavMesh.AllAreas))
                    {
                        c.y = Mathf.Lerp(ls.y, le.y, 0.5f);
                        if (!NavMesh.SamplePosition(c, out hit, 4f, NavMesh.AllAreas)) continue;
                    }
                    var v = hit.position;
                    if (hz.HitAt(v) >= 0) continue;
                    var A = Leg(ls, v, r, out bool pa);
                    if (A == null || pa) continue;
                    var B = Leg(v, le, r, out bool pb);
                    if (B == null || (pb && !partial)) continue;
                    float cost = Cost(A, hz, out float la) + Cost(B, hz, out float lb);
                    if (cost < best && others + la + lb <= budget) { best = cost; bestA = A; bestB = B; }
                }
                if (bestA == null) { skip.Add(hazard); r.Unavoidable++; continue; }
                legs[legIndex] = bestA;
                legs.Insert(legIndex + 1, bestB);
                r.Detours++;
            }

            var corners = new List<Vector3>();
            foreach (var leg in legs)
                foreach (var p in leg)
                    if (corners.Count == 0 || (corners[corners.Count - 1] - p).sqrMagnitude > 0.0025f) corners.Add(p);
            // can't reach the door (a gap in the moon's NavMesh): finish with a straight bit if it's short
            if (partial && (corners[corners.Count - 1] - t).magnitude < 15f) corners.Add(t);
            r.Corners = corners;
            Measure(corners, hz, null, out r.Length, out r.HazardMeters);
            // never worse than the game's own path: when detours ran out of time or room, the plain path can touch less hazard
            if (r.HazardMeters > 0.5f && NavMesh.CalculatePath(s, t, NavMesh.AllAreas, scratch) && scratch.status == NavMeshPathStatus.PathComplete)
            {
                var plain = new List<Vector3>(scratch.corners);
                r.PathQueries++;
                Measure(plain, hz, null, out float pl, out float ph);
                if (ph < r.HazardMeters - 0.5f) { r.Corners = plain; r.Length = pl; r.HazardMeters = ph; r.Partial = false; }
            }
            r.Ms = sw.Elapsed.TotalMilliseconds;
            return r;
        }

        /// <summary>Walks a leg every metre on the real ground (Trails.Ground) and marks each stretch steeper than
        /// SteepSlopeAngle, at least 2 m long, as a steep-slope hazard, unless a hazard already covers it. Stairs are
        /// gentler than the default 45 degrees, so they stay usable.</summary>
        static void FindSteep(List<Vector3> leg, HazardSet hz, HashSet<int> skip, Result r)
        {
            int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
            float tan = Mathf.Tan(Plugin.SteepAngle.Value * Mathf.Deg2Rad);
            var pts = new List<Vector3>();
            for (int i = 1; i < leg.Count; i++)
            {
                Vector3 a = leg[i - 1], b = leg[i];
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b)));
                for (int j = i == 1 ? 0 : 1; j <= n; j++) { Trails.Ground(Vector3.Lerp(a, b, (float)j / n), mask, out var g, out _); pts.Add(g); }
            }
            int start = -1;
            for (int i = 1; i <= pts.Count; i++)
            {
                bool steep = false;
                if (i < pts.Count)
                {
                    var d = pts[i] - pts[i - 1];
                    float flat = new Vector2(d.x, d.z).magnitude;
                    steep = flat > 0.05f && Mathf.Abs(d.y) / flat > tan;
                }
                if (steep && start < 0) start = i - 1;
                if (!steep && start >= 0)
                {
                    int end = i - 1;
                    Vector3 s0 = pts[start], s1 = pts[end];
                    float len = new Vector2(s1.x - s0.x, s1.z - s0.z).magnitude;
                    var mid = (s0 + s1) * 0.5f;
                    if (len >= 2f && hz.HitAt(mid, skip) < 0) { hz.AddSteep(mid, len * 0.5f + 0.5f); r.SteepFound++; }
                    start = -1;
                }
            }
        }

        internal static bool Snap(Vector3 p, float range, out Vector3 snapped)
        {
            if (NavMesh.SamplePosition(p, out var hit, range, NavMesh.AllAreas)) { snapped = hit.position; return true; }
            snapped = p;
            return false;
        }

        /// <summary>One NavMesh path, or null when there's none at all.</summary>
        static List<Vector3> Leg(Vector3 a, Vector3 b, Result r, out bool partial)
        {
            partial = false;
            r.PathQueries++;
            bool ok = useFilter && NavMesh.CalculatePath(a, b, filter, scratch) && scratch.status != NavMeshPathStatus.PathInvalid;
            if (!ok && (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, scratch) || scratch.status == NavMeshPathStatus.PathInvalid)) return null;
            var c = scratch.corners;
            if (c.Length < 2) return null;
            partial = scratch.status == NavMeshPathStatus.PathPartial;
            return new List<Vector3>(c);
        }

        static int FirstHit(List<Vector3> path, HazardSet hz, HashSet<int> skip) => FirstHit(path, hz, skip, out _, out _);

        static int FirstHit(List<Vector3> path, HazardSet hz, HashSet<int> skip, out Vector3 at, out Vector3 dir)
        {
            at = dir = Vector3.zero;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 a = path[i - 1], b = path[i];
                float len = Vector3.Distance(a, b);
                int n = Mathf.Max(1, Mathf.CeilToInt(len / Step));
                for (int j = 0; j <= n; j++)
                {
                    at = Vector3.Lerp(a, b, (float)j / n);
                    int h = hz.HitAt(at, skip);
                    if (h >= 0) { dir = b - a; dir.y = 0; dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward; return h; }
                }
            }
            return -1;
        }

        static float Cost(List<Vector3> path, HazardSet hz, out float length)
        {
            float cost = 0f;
            length = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 a = path[i - 1], b = path[i];
                float len = Vector3.Distance(a, b);
                length += len;
                cost += len;
                int n = Mathf.Max(1, Mathf.CeilToInt(len / Step));
                float piece = len / n;
                for (int j = 0; j < n; j++)
                {
                    int h = hz.HitAt(Vector3.Lerp(a, b, (j + 0.5f) / n));
                    if (h >= 0) cost += piece * HazardSet.Weight(hz.All[h].Kind);
                }
            }
            return cost;
        }

        /// <summary>Length, and metres inside (or within the margin of) a hazard.</summary>
        internal static void Measure(List<Vector3> path, HazardSet hz, HashSet<int> skip, out float length, out float hazardMeters)
        {
            length = 0f; hazardMeters = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 a = path[i - 1], b = path[i];
                float len = Vector3.Distance(a, b);
                length += len;
                int n = Mathf.Max(1, Mathf.CeilToInt(len / Step));
                for (int j = 0; j < n; j++)
                    if (hz.HitAt(Vector3.Lerp(a, b, (j + 0.5f) / n), skip) >= 0) hazardMeters += len / n;
            }
        }

        static float TotalLength(List<List<Vector3>> legs)
        {
            float t = 0f;
            foreach (var l in legs)
                for (int i = 1; i < l.Count; i++) t += Vector3.Distance(l[i - 1], l[i]);
            return t;
        }
    }
}
