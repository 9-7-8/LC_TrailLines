using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;

namespace TrailLinesMod
{
    /// <summary>Scan, then lines. Watches the game's scan (HUDManager.playerPingingScan jumps up when a scan starts),
    /// works out which lines the settings want from where you are, finds each route (one per frame, so a scan never
    /// stalls the game), then lays glowing dots along them on the ground. The dots run out from the start towards the
    /// door in half a second, glow for ShowSeconds, then dim and shrink away over FadeSeconds. The lines are a snapshot
    /// from where you scanned. Lines from the ship are worked out once per landing and reused.</summary>
    internal sealed class Trails : MonoBehaviour
    {
        internal const int MaxDots = 500;
        const float Reveal = 0.5f;

        sealed class Job { public Vector3 From, To; public DoorKind Kind; public string Key; public string Name; }
        sealed class Line { public GameObject Root; public readonly List<Transform> Dots = new List<Transform>(); public DoorKind Kind; }

        internal static Trails Instance;
        readonly List<Job> jobs = new List<Job>();
        readonly List<(Job job, Router.Result route)> done = new List<(Job, Router.Result)>();
        readonly List<Line> lines = new List<Line>();
        readonly Dictionary<string, Router.Result> shipRoutes = new Dictionary<string, Router.Result>();
        HazardSet hazards;
        float lastPing, shownAt = -999f, errorAt = -999f;
        int shipRoutesFor = int.MinValue;
        static Mesh quad;
        static Material mainMat, fireMat;
        int layer = -1;

        internal bool Showing => lines.Count > 0;
        internal int ActiveDots { get { int n = 0; foreach (var l in lines) foreach (var d in l.Dots) if (d.gameObject.activeSelf) n++; return n; } }
        internal int LineCount => lines.Count;
        internal readonly List<(string name, Router.Result route)> LastRoutes = new List<(string, Router.Result)>();
        internal HazardSet LastHazards => hazards;
        internal Material MaterialFor(DoorKind k) => k == DoorKind.Main ? mainMat : fireMat;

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
            if (p == null || sor == null || hud == null || !Plugin.On) { Clear(); jobs.Clear(); return; }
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
            if (p.isInsideFactory)
            {
                var doors = Doors.Get(outside: false);
                if (doors.Count == 0) return;
                var added = new HashSet<int>();
                if (Plugin.YouToEnteredDoor.Value)
                {
                    Spot? pick = null;
                    foreach (var d in doors) if (d.Id == Doors.LastEnteredId) pick = d;
                    if (pick == null)
                    {
                        float best = float.MaxValue;
                        foreach (var d in doors) { float dist = (d.Position - you).sqrMagnitude; if (dist < best) { best = dist; pick = d; } }
                    }
                    Add(you, pick.Value, null, "you to the door you came in");
                    added.Add(pick.Value.Id);
                }
                if (Plugin.YouToEveryExit.Value)
                    foreach (var d in doors) if (added.Add(d.Id)) Add(you, d, null, $"you to exit {d.Id}");
            }
            else
            {
                var doors = Doors.Get(outside: true);
                var ship = Doors.ShipDoor();
                int landing = sor.randomMapSeed * 31 + sor.currentLevelID;
                if (landing != shipRoutesFor) { shipRoutes.Clear(); shipRoutesFor = landing; }
                bool atShip = ship != null && (p.isInHangarShipRoom || (ship.Value - you).magnitude < 20f);
                foreach (var d in doors)
                {
                    if (ship != null && (d.Kind == DoorKind.Main ? Plugin.ShipToMain.Value : Plugin.ShipToFireExits.Value))
                        Add(ship.Value, d, "ship-" + d.Id, d.Kind == DoorKind.Main ? "ship to the main entrance" : $"ship to fire exit {d.Id}");
                    if (d.Kind == DoorKind.Main && Plugin.YouToMain.Value && !(atShip && Plugin.ShipToMain.Value))
                        Add(you, d, null, "you to the main entrance");
                }
            }
        }

        void Add(Vector3 from, Spot to, string key, string name) =>
            jobs.Add(new Job { From = from, To = Doors.ThroughElevator(from, to.Position), Kind = to.Kind, Key = key, Name = name });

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
                lines.Add(Build(route.Corners, job.Kind));
            }
            done.Clear();
            shownAt = Time.time;
        }

        Line Build(List<Vector3> corners, DoorKind kind)
        {
            var line = new Line { Kind = kind, Root = new GameObject("TrailLine") { layer = layer } };
            line.Root.transform.SetParent(transform, false);
            float total = 0f;
            for (int i = 1; i < corners.Count; i++) total += Vector3.Distance(corners[i - 1], corners[i]);
            float spacing = Mathf.Max(Plugin.DotSpacing.Value, total / MaxDots);
            int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
            float lift = Plugin.DotSize.Value * 0.5f + 0.04f;
            var mat = MaterialFor(kind);
            float walked = 0f, next = spacing * 0.5f;
            for (int i = 1; i < corners.Count; i++)
            {
                Vector3 a = corners[i - 1], b = corners[i];
                float len = Vector3.Distance(a, b);
                while (next <= walked + len && line.Dots.Count < MaxDots)
                {
                    var pos = Vector3.Lerp(a, b, len > 0f ? (next - walked) / len : 0f);
                    // sit on the ground: the walking map's straight segments cut through bumps and dips
                    if (Physics.Raycast(pos + Vector3.up * 1.2f, Vector3.down, out var hit, 2.6f, mask, QueryTriggerInteraction.Ignore)) pos = hit.point;
                    var dot = new GameObject("Dot") { layer = layer };
                    dot.transform.SetParent(line.Root.transform, false);
                    dot.transform.position = pos + Vector3.up * lift;
                    dot.AddComponent<MeshFilter>().sharedMesh = quad;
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

        void Animate(PlayerControllerB p)
        {
            float age = Time.time - shownAt;
            float show = Plugin.ShowSeconds.Value, fade = Plugin.FadeSeconds.Value;
            if (age > Reveal + show + fade || p.isPlayerDead) { Clear(); return; }
            float level = age < Reveal + show ? 1f : 1f - (age - Reveal - show) / fade;   // 1 -> 0 while fading
            // a gentle shimmer while lit, a brief flare as the dots arrive
            fadeAlpha = level;
            float glow = Plugin.Glow.Value * (1f + 0.15f * Mathf.Sin(Time.time * 5f)) * (age < Reveal ? 1.4f : 1f) * level;
            SetColour(mainMat, Plugin.ParseColor(Plugin.MainColor, new Color(1f, 0.416f, 0f)), glow);
            SetColour(fireMat, Plugin.ParseColor(Plugin.FireColor, new Color(1f, 0.1f, 0.1f)), glow);
            var size = Vector3.one * (Plugin.DotSize.Value * Mathf.Lerp(0.3f, 1f, level));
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
                    d.rotation = face;   // a flat square always facing you
                    d.localScale = size;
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
            if (mainMat == null || fireMat == null)
            {
                var shader = Shader.Find("HDRP/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) { Plugin.Log.LogWarning("No shader for the trail dots; no lines this time."); return false; }
                mainMat = Unlit(shader, "TrailLines main entrance");
                fireMat = Unlit(shader, "TrailLines fire exit");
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

        void Clear()
        {
            foreach (var l in lines) if (l.Root != null) Destroy(l.Root);
            lines.Clear();
        }
    }
}
