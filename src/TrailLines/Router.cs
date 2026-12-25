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
            /// <summary>The walking map doesn't join the two ends (NavMesh.CalculatePath gave PathPartial).</summary>
            public bool Partial;
            /// <summary>How a partial route was finished: null when it wasn't partial; "next to the end", "next to the
            /// start", "bridged" (a gap between two pieces of the walking map), or "short" (it stops where the walking
            /// map ends, with a straight bit only when that's within 15 m of the door).</summary>
            public string Finish;
            /// <summary>Segments not on the walking map, by the index of their end corner (corners[i-1] to corners[i]), and
            /// their length. Drawn with a different look.</summary>
            public readonly HashSet<int> Gaps = new HashSet<int>();
            public float GapMeters;
            /// <summary>The game's own paths over the same walked pieces (no detours), measured with the final hazards.</summary>
            public float PlainLength, PlainHazardMeters;
            /// <summary>For the log: where the ends snapped to and where the walking map ran out.</summary>
            public string Why;
            public double Ms;
        }

        static readonly NavMeshPath scratch = new NavMeshPath();
        const float WaterAreaCost = 30f;
        const double TimeCapMs = 60.0;
        /// <summary>A partial route that ends this near the door is finished with a straight bit; past this the two pieces of
        /// the walking map are joined (MaxGap) or, past that, left as they are.</summary>
        const float NearEnd = 8f, MaxGap = 40f;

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

        /// <summary>Why the last Route gave no line (for the game test), or null.</summary>
        internal static string LastFail;

        /// <summary>A line from one spot to another. When the walking map doesn't join them (Experimentation's main
        /// entrance in a big pack: every route to it partial), the line is
        /// finished: if the walking map gets within NearEnd of the far end, a straight bit to it; likewise at the start;
        /// otherwise the two pieces of the walking map are joined where they come nearest (up to MaxGap apart), each piece
        /// routed around hazards on its own. The straight bits are kept in Gaps.</summary>
        internal static Result Route(Vector3 from, Vector3 to, HazardSet hz, float maxDetour) => Route(from, to, hz, maxDetour, true);

        /// <summary>A start on a sliver of the walking map. On Experimentation a spot by the ship sometimes snaps onto
        /// a piece a couple of metres across, 1 to 2 m from the ground's big piece (seen at (-64,-30) and (-25,7); in other
        /// runs the same spots routed whole). Without this the line to the main entrance was then a 2 m stub ending in the open
        /// ("short") or a 35 m straight bit through the air ("bridged"). When the start's piece doesn't get within NearEnd
        /// of the end, points up to 8 m round the start are tried; the one whose own walking map gets nearest the end (by
        /// more than 10 m) starts the line instead, after a short straight bit from the start.</summary>
        static Vector3? BetterStart(Vector3 s, Vector3 t, float probeMiss)
        {
            Vector3? best = null;
            float bestMiss = probeMiss - 10f;
            var path = new NavMeshPath();
            foreach (float rad in new[] { 2f, 4f, 6f, 8f })
            {
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4f;
                    if (!NavMesh.SamplePosition(s + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rad, out var h, 2f, NavMesh.AllAreas)) continue;
                    if ((h.position - s).magnitude < 0.5f || (h.position - s).magnitude > 9f) continue;
                    if (!NavMesh.CalculatePath(h.position, t, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid || path.corners.Length < 2) continue;
                    float miss = path.status == NavMeshPathStatus.PathComplete ? 0f : (path.corners[path.corners.Length - 1] - t).magnitude;
                    if (miss < bestMiss) { bestMiss = miss; best = h.position; }
                }
                if (best != null && bestMiss <= NearEnd) break;
            }
            return best;
        }

        static Result Route(Vector3 from, Vector3 to, HazardSet hz, float maxDetour, bool hop)
        {
            var sw = Stopwatch.StartNew();
            var r = new Result();
            SetupFilter();
            LastFail = null;
            if (!Snap(from, 6f, out var s) || !Snap(to, 6f, out var t)) { LastFail = "an end isn't within 6 m of the walking map"; return null; }
            var probe = Leg(s, t, r, out bool partial);
            if (probe == null) { LastFail = $"no path at all ({scratch.status})"; return null; }
            if (hop && partial && (probe[probe.Count - 1] - t).magnitude > NearEnd)
            {
                var better = BetterStart(s, t, (probe[probe.Count - 1] - t).magnitude);
                var rest = better != null ? Route(better.Value, to, hz, maxDetour, false) : null;
                if (rest != null && rest.Finish != "short")
                {
                    var h = new Result
                    {
                        Corners = new List<Vector3> { s },
                        Partial = true,
                        Finish = rest.Partial ? "hopped, then " + rest.Finish : "hopped",
                        Detours = rest.Detours,
                        Unavoidable = rest.Unavoidable,
                        PathQueries = rest.PathQueries + r.PathQueries,
                        SteepFound = rest.SteepFound,
                        HazardMeters = rest.HazardMeters,
                        DirectLength = rest.DirectLength,
                        DirectHazardMeters = rest.DirectHazardMeters,
                        PlainLength = rest.PlainLength,
                        PlainHazardMeters = rest.PlainHazardMeters,
                        Why = $"the start's piece gets within {(probe[probe.Count - 1] - t).magnitude:F1} m of the end; started {(better.Value - s).magnitude:F1} m away on a better-joined piece" + (rest.Why != null ? "; " + rest.Why : ""),
                    };
                    h.Corners.AddRange(rest.Corners);
                    h.Gaps.Add(1);
                    foreach (var g in rest.Gaps) h.Gaps.Add(g + 1);
                    float hopLen = (rest.Corners[0] - s).magnitude;
                    h.Length = rest.Length + hopLen; h.GapMeters = rest.GapMeters + hopLen;
                    h.Ms = sw.Elapsed.TotalMilliseconds;
                    return h;
                }
            }
            var parts = new List<(Vector3 a, Vector3 b, bool gap)>();
            if (!partial) parts.Add((s, t, false));
            else
            {
                r.Partial = true;
                Vector3 a = probe[probe.Count - 1];   // the start's piece, nearest the end
                r.Why = $"start {(s - from).magnitude:F1} m from the walking map, end {(t - to).magnitude:F1} m (height {t.y - to.y:+0.0;-0.0}); the start's piece gets within {(a - to).magnitude:F1} m of the end";
                var back = Leg(t, s, r, out _);
                Vector3 c = back != null ? back[back.Count - 1] : t;   // the end's piece, nearest the start
                if ((a - to).magnitude <= NearEnd)
                {
                    r.Finish = "next to the end";
                    parts.Add((s, a, false)); parts.Add((a, to, true));
                }
                else if (back != null && (c - from).magnitude <= NearEnd)
                {
                    r.Finish = "next to the start";
                    r.Why += $"; the end's piece gets within {(c - from).magnitude:F1} m of the start";
                    parts.Add((from, c, true)); parts.Add((c, t, false));
                }
                else
                {
                    // where the two pieces come nearest: the end's piece nearest a, then the start's piece nearest that
                    var toB = Leg(t, a, r, out _);
                    Vector3 b = toB != null ? toB[toB.Count - 1] : c;
                    var toA = Leg(s, b, r, out _);
                    Vector3 a2 = toA != null ? toA[toA.Count - 1] : a;
                    float gap = (a2 - b).magnitude;
                    r.Why += $"; the pieces come nearest at ({a2.x:F0},{a2.y:F0},{a2.z:F0}) and ({b.x:F0},{b.y:F0},{b.z:F0}), {gap:F1} m apart (height {b.y - a2.y:+0.0;-0.0})";
                    if (gap <= MaxGap)
                    {
                        r.Finish = "bridged";
                        parts.Add((s, a2, false)); parts.Add((a2, b, true)); parts.Add((b, t, false));
                    }
                    else
                    {
                        r.Finish = "short";
                        parts.Add((s, a, false));
                        if ((a - t).magnitude < 15f) parts.Add((a, t, true));
                    }
                }
            }

            int walks = 0;
            foreach (var p in parts) if (!p.gap) walks++;
            var corners = new List<Vector3>();
            foreach (var (pa, pb, gap) in parts)
            {
                List<Vector3> piece;
                if (gap) piece = new List<Vector3> { pa, pb };
                else
                {
                    double deadline = sw.Elapsed.TotalMilliseconds + Mathf.Max(20f, (float)(TimeCapMs / walks));
                    piece = Walk(pa, pb, hz, maxDetour, r, sw, deadline, partial && parts.Count == 1);
                    if (piece == null) piece = new List<Vector3> { pa, pb };
                }
                foreach (var p in piece)
                    if (corners.Count == 0 || (corners[corners.Count - 1] - p).sqrMagnitude > 0.0025f)
                    {
                        corners.Add(p);
                        if (gap && corners.Count > 1) r.Gaps.Add(corners.Count - 1);
                    }
            }
            if (corners.Count < 2) { LastFail = "a line of one point"; return null; }
            r.Corners = corners;
            r.Length = 0f; r.HazardMeters = 0f; r.GapMeters = 0f;
            for (int i = 1; i < corners.Count; i++)
            {
                float len = Vector3.Distance(corners[i - 1], corners[i]);
                r.Length += len;
                if (r.Gaps.Contains(i)) { r.GapMeters += len; continue; }   // not walked on the map: not counted as near hazards
                Measure(new List<Vector3> { corners[i - 1], corners[i] }, hz, null, out _, out float h);
                r.HazardMeters += h;
            }
            r.Ms = sw.Elapsed.TotalMilliseconds;
            return r;
        }

        /// <summary>One piece on the walking map, around hazards: take the direct path; at the first hazard it crosses, try
        /// waypoints in two rings around it and keep the one whose two legs cost least; repeat. Never worse than the game's own
        /// path. allowPartial: the piece itself doesn't reach its end (for a gap too wide to join).</summary>
        static List<Vector3> Walk(Vector3 s, Vector3 t, HazardSet hz, float maxDetour, Result r, Stopwatch sw, double deadline, bool allowPartial)
        {
            var direct = Leg(s, t, r, out bool partial);
            if (direct == null) return null;
            if (partial && !allowPartial) { t = direct[direct.Count - 1]; }
            var skip = new HashSet<int>();
            // a hazard at the start or the door can't be avoided
            int ha = hz.HitAt(s), hb = hz.HitAt(t);
            if (ha >= 0) skip.Add(ha);
            if (hb >= 0) skip.Add(hb);
            Measure(direct, hz, null, out float dl, out float dh);
            r.DirectLength += dl; r.DirectHazardMeters += dh;
            var legs = new List<List<Vector3>> { direct };
            float budget = dl * maxDetour + 10f;

            for (int round = 0; round < MaxRounds; round++)
            {
                if (sw.Elapsed.TotalMilliseconds > deadline) break;   // never stall the game for one line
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
            Measure(corners, hz, null, out _, out float hm);
            // the game's own path, with the hazards as they are now (steep stretches are found along the way)
            Measure(direct, hz, null, out float pl, out float ph);
            r.PlainLength += pl; r.PlainHazardMeters += ph;
            // never worse than the game's own path: when detours ran out of time or room, the plain path can touch less hazard
            if (ph < hm - 0.5f) return direct;
            return corners;
        }

        /// <summary>Walks a leg every metre on the real ground (Trails.Ground) and marks each stretch steeper than
        /// SteepSlopeAngle, at least 2 m long, as a steep-slope hazard, unless a hazard already covers it. Stairs are
        /// gentler than the default 45 degrees, so they stay usable. A stretch already marked is never marked again, also
        /// when it is in skip: one judged unavoidable would otherwise be added again on every round and every re-route, so
        /// the monitor's hazard set would grow all landing and each round be spent on the same stretch.</summary>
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
                    if (len >= 2f && hz.HitAt(mid, skip) < 0 && !hz.SteepAt(mid)) { hz.AddSteep(mid, len * 0.5f + 0.5f); r.SteepFound++; }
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
