using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace TrailLinesMod
{
    /// <summary>Scan, then lines. Watches the game's scan (HUDManager.playerPingingScan jumps up when a scan starts),
    /// works out which lines the settings want from where you are (by default: inside, you to the main entrance and the
    /// main entrance to the ship; outside, you to the ship and the main entrance to the ship), finds each route (one per frame, so a scan never
    /// stalls the game), then lays glowing dots along them on the ground. The dots run out from the start towards the
    /// door in half a second, glow for ShowSeconds, then dim and shrink away over FadeSeconds. The lines are a snapshot
    /// from where you scanned. Lines between fixed points (main entrance to ship, ship to fire exits) are worked out once per landing and reused.</summary>
    internal sealed class Trails : MonoBehaviour
    {
        internal const int MaxDots = 500;
        const float Reveal = 0.5f;

        /// <summary>Inside: drawn inside the facility (InsideMarkers). Back: the line starts at the entrance (main entrance to
        /// the ship), so its arrows point back along it, towards the entrance.</summary>
        sealed class Job { public Vector3 From, To; public DoorKind Kind; public string Key; public string Name; public bool Inside, Back; }
        sealed class Line { public GameObject Root; public readonly List<Transform> Dots = new List<Transform>(); public DoorKind Kind; public bool Arrows; }

        internal static Trails Instance;
        readonly List<Job> jobs = new List<Job>();
        readonly List<(Job job, Router.Result route)> done = new List<(Job, Router.Result)>();
        readonly List<Line> lines = new List<Line>();
        readonly Dictionary<string, Router.Result> shipRoutes = new Dictionary<string, Router.Result>();
        HazardSet hazards;
        float lastPing, shownAt = -999f, errorAt = -999f;
        int shipRoutesFor = int.MinValue;
        static Mesh quad, arrow;
        static Material mainMat, fireMat, shipMat;
        int layer = -1;

        internal bool Showing => lines.Count > 0;
        internal int ActiveDots { get { int n = 0; foreach (var l in lines) foreach (var d in l.Dots) if (d.gameObject.activeSelf) n++; return n; } }
        internal int LineCount => lines.Count;
        internal readonly List<(string name, Router.Result route)> LastRoutes = new List<(string, Router.Result)>();
        internal HazardSet LastHazards => hazards;
        internal Material MaterialFor(DoorKind k) => k == DoorKind.Main ? mainMat : k == DoorKind.Ship ? shipMat : fireMat;

        void Awake() => Instance = this;

        void Update()
        {
            try { Tick(); }
            catch (Exception e)
            {
                Clear();
                jobs.Clear();
                if (Time.unscaledTime > errorAt) { errorAt = Time.unscaledTime + 10f; Plugin.Log.LogError("Trail lines failed this time: " + e); }
            }
        }

        void Tick()
        {
            var p = GameNetworkManager.Instance?.localPlayerController;
            var sor = StartOfRound.Instance;
            var hud = HUDManager.Instance;
            if (p == null || sor == null || hud == null || !Plugin.On || !Plugin.OnScan.Value || !Unlock.Ready) { Clear(); jobs.Clear(); return; }
            if (!sor.shipHasLanded && shipRoutes.Count > 0) { shipRoutes.Clear(); shipRoutesFor = int.MinValue; }

            float ping = hud.playerPingingScan;
            if (ping > 0f && lastPing <= 0f) OnScan(p, sor);
            lastPing = ping;

            if (jobs.Count > 0)
            {
                var j = jobs[0];
                jobs.RemoveAt(0);
                Router.Result r = null;
                if (j.Key != null && shipRoutes.TryGetValue(j.Key, out var cached)) r = cached;
                else
                {
                    if (hazards == null) hazards = HazardSet.Collect(Plugin.HazardMargin.Value);
                    r = Router.Route(j.From, j.To, hazards, Plugin.MaxDetour.Value);
                    if (j.Key != null && r != null) shipRoutes[j.Key] = r;
                    if (r != null) Plugin.Log.LogDebug($"{j.Name}: {r.Length:F0} m, {r.Detours} detours, {r.HazardMeters:F1} m near hazards " +
                        $"(direct {r.DirectLength:F0} m, {r.DirectHazardMeters:F1} m), {r.PathQueries} path queries, {r.Ms:F1} ms");
                }
                if (r != null && r.Corners.Count > 1) done.Add((j, r));
                if (jobs.Count == 0) Show();
            }
            if (lines.Count > 0) Animate(p);
        }

        void OnScan(PlayerControllerB p, StartOfRound sor)
        {
            jobs.Clear(); done.Clear();
            hazards = null;   // gathered again for this scan (mines go off, the ship leaves)
            if (p.isPlayerDead || !p.isPlayerControlled || sor.inShipPhase || !sor.shipHasLanded) return;
            Vector3 you = p.transform.position;
            var outsideDoors = Doors.Get(outside: true);
            var ship = Doors.ShipDoor();
            Spot? mainOut = null;
            foreach (var d in outsideDoors) if (d.Kind == DoorKind.Main) mainOut = d;
            int landing = sor.randomMapSeed * 31 + sor.currentLevelID;
            if (landing != shipRoutesFor) { shipRoutes.Clear(); shipRoutesFor = landing; }
            if (p.isInsideFactory)
            {
                var doors = Doors.Get(outside: false);
                if (doors.Count == 0) return;
                var added = new HashSet<int>();
                if (Plugin.YouToMainInside.Value)
                    foreach (var d in doors) if (d.Kind == DoorKind.Main && added.Add(d.Id)) Add(you, d, null, "you to the main entrance", inside: true);
                if (Plugin.YouToEnteredDoor.Value)
                {
                    Spot? pick = null;
                    foreach (var d in doors) if (d.Id == Doors.LastEnteredId) pick = d;
                    if (pick == null)
                    {
                        float best = float.MaxValue;
                        foreach (var d in doors) { float dist = (d.Position - you).sqrMagnitude; if (dist < best) { best = dist; pick = d; } }
                    }
                    if (added.Add(pick.Value.Id)) Add(you, pick.Value, null, "you to the door you came in", inside: true);
                }
                if (Plugin.YouToEveryExit.Value)
                    foreach (var d in doors) if (added.Add(d.Id)) Add(you, d, null, $"you to exit {d.Id}", inside: true);
                // the rest of the way: it waits outside the main door for when you come out
                if (Plugin.MainToShip.Value && mainOut != null && ship != null)
                    AddTo(mainOut.Value.Position, ship.Value, DoorKind.Ship, "main-ship", "main entrance to the ship", back: true);
            }
            else
            {
                bool atShip = ship != null && (p.isInHangarShipRoom || (ship.Value - you).magnitude < 20f);
                bool atMain = mainOut != null && (mainOut.Value.Position - you).magnitude < 20f;
                if (Plugin.MainToShip.Value && mainOut != null && ship != null)
                    AddTo(mainOut.Value.Position, ship.Value, DoorKind.Ship, "main-ship", "main entrance to the ship", back: true);
                if (Plugin.YouToShip.Value && ship != null && !atShip && !(atMain && Plugin.MainToShip.Value))
                    AddTo(you, ship.Value, DoorKind.Ship, null, "you to the ship");
                if (Plugin.YouToMainOutside.Value && mainOut != null && !atMain && !(atShip && Plugin.MainToShip.Value))
                    Add(you, mainOut.Value, null, "you to the main entrance");
                if (Plugin.ShipToFireExits.Value && ship != null)
                    foreach (var d in outsideDoors) if (d.Kind == DoorKind.Fire) Add(ship.Value, d, "ship-" + d.Id, $"ship to fire exit {d.Id}");
            }
        }

        void Add(Vector3 from, Spot to, string key, string name, bool inside = false) =>
            jobs.Add(new Job { From = from, To = Doors.ThroughElevator(from, to.Position), Kind = to.Kind, Key = key, Name = name, Inside = inside });

        void AddTo(Vector3 from, Vector3 to, DoorKind kind, string key, string name, bool back = false) =>
            jobs.Add(new Job { From = from, To = to, Kind = kind, Key = key, Name = name, Back = back });

        void Show()
        {
            Clear();
            LastRoutes.Clear();
            if (done.Count == 0) return;
            var cam = GameNetworkManager.Instance.localPlayerController.gameplayCamera;
            if (!Assets(cam)) return;
            foreach (var (job, route) in done)
            {
                LastRoutes.Add((job.Name, route));
                var shape = job.Inside ? Plugin.InsideMarkers.Value : Plugin.OutsideMarkers.Value;
                lines.Add(Build(route.Corners, job.Kind, shape == MarkerShape.Arrows, job.Back));
            }
            done.Clear();
            shownAt = Time.time;
        }

        Line Build(List<Vector3> corners, DoorKind kind, bool arrows, bool back)
        {
            var line = new Line { Kind = kind, Arrows = arrows, Root = new GameObject("TrailLine") { layer = layer } };
            line.Root.transform.SetParent(transform, false);
            float total = 0f;
            for (int i = 1; i < corners.Count; i++) total += Vector3.Distance(corners[i - 1], corners[i]);
            float spacing = Mathf.Max(Plugin.DotSpacing.Value, total / MaxDots);
            int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
            float lift = arrows ? 0.05f : Plugin.DotSize.Value * 0.5f + 0.04f;
            var mat = MaterialFor(kind);
            float walked = 0f, next = spacing * 0.5f;
            for (int i = 1; i < corners.Count; i++)
            {
                Vector3 a = corners[i - 1], b = corners[i];
                float len = Vector3.Distance(a, b);
                while (next <= walked + len && line.Dots.Count < MaxDots)
                {
                    var pos = Vector3.Lerp(a, b, len > 0f ? (next - walked) / len : 0f);
                    // sit on the ground: the walking map's straight segments cut through bumps, dips and steep slopes
                    Ground(pos, mask, out pos, out var normal);
                    var dot = new GameObject(arrows ? "Arrow" : "Dot") { layer = layer };
                    dot.transform.SetParent(line.Root.transform, false);
                    dot.transform.position = pos + normal * lift;
                    if (arrows)
                    {
                        // lying on the ground, pointing along the line (back along it on a line that starts at the entrance)
                        var dir = Vector3.ProjectOnPlane(back ? a - b : b - a, normal);
                        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.ProjectOnPlane(back ? Vector3.back : Vector3.forward, normal);
                        dot.transform.rotation = Quaternion.LookRotation(dir.normalized, normal);
                    }
                    dot.AddComponent<MeshFilter>().sharedMesh = arrows ? arrow : quad;
                    var mr = dot.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    dot.SetActive(false);
                    line.Dots.Add(dot.transform);
                    next += spacing;
                }
                walked += len;
            }
            return line;
        }

        /// <summary>Where a marker sits: on the walking map near the point first (it follows the ground, also on slopes too
        /// steep for 0.3.1's short ray, which left dots buried in hills or floating over dips), then on the real floor just
        /// under that. Falls back on 0.3.1's ray. The normal is the floor's slope (up when nothing was hit).</summary>
        internal static bool Ground(Vector3 pos, int mask, out Vector3 at, out Vector3 normal)
        {
            at = pos; normal = Vector3.up;
            var start = pos;
            if (NavMesh.SamplePosition(pos, out var nh, 6f, NavMesh.AllAreas)) start = nh.position;
            if (Physics.Raycast(start + Vector3.up * 0.6f, Vector3.down, out var hit, 1.2f, mask, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(pos + Vector3.up * 1.2f, Vector3.down, out hit, 2.6f, mask, QueryTriggerInteraction.Ignore))
            {
                at = hit.point;
                if (hit.normal.y > 0.3f) normal = hit.normal;
                return true;
            }
            at = start;
            return start != pos;
        }

        /// <summary>0.3.1's way, kept for the self-test's before/after count.</summary>
        internal static Vector3 OldGround(Vector3 pos, int mask) =>
            Physics.Raycast(pos + Vector3.up * 1.2f, Vector3.down, out var hit, 2.6f, mask, QueryTriggerInteraction.Ignore) ? hit.point : pos;

        void Animate(PlayerControllerB p)
        {
            float age = Time.time - shownAt;
            float show = Plugin.ShowSeconds.Value, fade = Plugin.FadeSeconds.Value;
            if (age > Reveal + show + fade || p.isPlayerDead) { Clear(); return; }
            float level = age < Reveal + show ? 1f : 1f - (age - Reveal - show) / fade;   // 1 -> 0 while fading
            // a gentle shimmer while lit, a brief flare as the dots arrive
            fadeAlpha = level;
            float glow = Plugin.Glow.Value * (1f + 0.15f * Mathf.Sin(Time.time * 5f)) * (age < Reveal ? 1.4f : 1f) * level;
            SetColour(mainMat, Plugin.ParseColor(Plugin.MainColor, new Color(0.118f, 1f, 0f)), glow);
            SetColour(fireMat, Plugin.ParseColor(Plugin.FireColor, new Color(1f, 0.1f, 0.1f)), glow);
            SetColour(shipMat, Plugin.ParseColor(Plugin.ShipColor, new Color(0.31f, 0.72f, 1f)), glow);
            float shrink = Mathf.Lerp(0.3f, 1f, level);
            var size = Vector3.one * (Plugin.DotSize.Value * shrink);
            var arrowSize = Vector3.one * (Plugin.ArrowSize.Value * shrink);
            var face = p.gameplayCamera != null ? p.gameplayCamera.transform.rotation : Quaternion.identity;
            float reveal = Mathf.Clamp01(age / Reveal);
            foreach (var l in lines)
            {
                int visible = Mathf.CeilToInt(l.Dots.Count * reveal);
                for (int i = 0; i < l.Dots.Count; i++)
                {
                    var d = l.Dots[i];
                    bool on = i < visible;
                    if (d.gameObject.activeSelf != on) d.gameObject.SetActive(on);
                    if (!on) continue;
                    if (l.Arrows) d.localScale = arrowSize;   // arrows keep lying on the ground, pointing their way
                    else { d.rotation = face; d.localScale = size; }   // a flat square always facing you
                }
            }
        }

        static float fadeAlpha = 1f;
        static void SetColour(Material m, Color c, float glow)
        {
            var v = new Color(c.r * glow, c.g * glow, c.b * glow, Mathf.Clamp01(fadeAlpha));
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", v); else m.color = v;
        }

        bool Assets(Camera cam)
        {
            if (layer < 0 && cam != null)
            {
                // a layer the player's camera draws (Default, unless a mod changed it)
                layer = 0;
                if ((cam.cullingMask & 1) == 0)
                    for (int i = 0; i < 32; i++) if ((cam.cullingMask & (1 << i)) != 0 && i != 5) { layer = i; break; }
            }
            if (quad == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (arrow == null) arrow = ArrowMesh();
            if (mainMat == null || fireMat == null || shipMat == null)
            {
                var shader = Shader.Find("HDRP/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) { Plugin.Log.LogWarning("No shader for the trail dots; no lines this time."); return false; }
                mainMat = Unlit(shader, "TrailLines main entrance");
                fireMat = Unlit(shader, "TrailLines fire exit");
                shipMat = Unlit(shader, "TrailLines ship");
            }
            return layer >= 0;
        }

        /// <summary>An unlit material. On the game's HDRP: transparent and not fogged, so the dots keep their colour and
        /// glow through fog and rain (an opaque one takes the moon's fog colour a few metres away), and can fade out.</summary>
        static Material Unlit(Shader s, string name)
        {
            var m = new Material(s) { name = name };
            if (s.name == "HDRP/Unlit")
                try
                {
                    UnityEngine.Rendering.HighDefinition.HDMaterial.SetSurfaceType(m, true);
                    if (m.HasProperty("_EnableFogOnTransparent")) m.SetFloat("_EnableFogOnTransparent", 0f);
                    UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m);
                }
                catch (Exception e) { Plugin.Log.LogWarning("Couldn't make the dots fog-free, they'll take the fog's colour: " + e.Message); }
            if (m.HasProperty("_CullMode")) m.SetFloat("_CullMode", 0f);
            return m;
        }

        /// <summary>A flat v pointing forward (+Z), 1 wide, lying in the XZ plane: two arms meeting at the tip.</summary>
        static Mesh ArrowMesh()
        {
            const float w = 0.5f, back = -0.25f, tip = 0.25f, thick = 0.22f;
            var v = new[]
            {
                new Vector3(-w, 0f, back), new Vector3(0f, 0f, tip), new Vector3(0f, 0f, tip - thick), new Vector3(-w, 0f, back - thick),
                new Vector3(w, 0f, back), new Vector3(0f, 0f, tip), new Vector3(0f, 0f, tip - thick), new Vector3(w, 0f, back - thick),
            };
            var m = new Mesh { name = "TrailLines arrow", vertices = v, triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 } };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        void Clear()
        {
            foreach (var l in lines) if (l.Root != null) Destroy(l.Root);
            lines.Clear();
        }
    }
}
