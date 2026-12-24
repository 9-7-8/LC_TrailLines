using System;
using System.Collections.Generic;
using UnityEngine;

namespace TrailLinesMod
{
    /// <summary>Lines on the ship's monitor (her ask, 2026-12-08: "add our lines to the ships show monitor too"), so the player
    /// on the ship can talk people out. While the ship is landed, the radar map shows: the main entrance to the ship (blue),
    /// the ship to each fire exit (red), and, while the player or radar booster the monitor follows is outside, the way from them to
    /// the ship (blue, worked out again every couple of seconds). Inside the facility the game already draws its own line from the
    /// followed player to the main entrance, so this adds nothing there. Same routes as the scan lines (around quicksand, water,
    /// death pits and mines). The lines are copies of the game's own radar line (its dotted material, width and layer), tinted, so
    /// only the radar camera sees them; nothing is drawn in the world and nothing is sent.
    /// 0.4.1 (her ask 2026-12-12: "arrows showing which way is to the facility and which is to the ship"): arrowheads lie along
    /// each line every few metres, sized by the radar camera's zoom. Towards the facility: a single v in the door's colour;
    /// towards the ship: a double v in the ship's colour. A line between the ship and a door alternates the two. They are two
    /// meshes per line (one per look), rebuilt only when the line or the zoom changes.</summary>
    internal sealed class Monitor : MonoBehaviour
    {
        const float LiftOnMap = 1.25f;      // as the game lifts its radar line
        const float FollowEvery = 2f;
        const float StoodStill = 1f;         // the followed player moved less than this: their line is kept as it is
        const float Wider = 1.6f;            // a little wider than the game's line, to read on a small screen
        const float Bright = 2.5f;           // the radar screen is dim: lift the colour (HDR) so red and blue read like the game's line
        const float ArrowWidth = 0.075f;     // arrow width as a share of the radar camera's orthographic size (1.5 m at the game's ~20)
        const float ArrowGap = 0.4f;         // distance between arrows, likewise (8 m at ~20)
        const float ArrowLift = 0.3f;        // above the line, so the arrows draw over it
        const float Pale = 0.35f;            // arrows are this much paler than their colour, so they read over a line of the same colour
        const int MaxArrows = 120;           // per line

        /// <summary>Ship: +1 when the line ends at the ship, -1 when it starts there. Door: the facility door at its other end, if any.</summary>
        sealed class Job { public Vector3 From, To; public DoorKind Kind; public string Key; public int Ship; public DoorKind? Door; }
        sealed class Arrows { public MeshFilter ToDoor, ToShip; public Vector3[] Corners; public int Ship; public DoorKind? Door; public int DoorCount, ShipCount; }

        internal static Monitor Instance;
        LineRenderer template;
        int layer = -1;
        bool unusable;
        float offset, followAt, errorAt = -999f;
        int landing = int.MinValue;
        HazardSet hazards;
        readonly List<Job> jobs = new List<Job>();
        readonly Dictionary<string, LineRenderer> lines = new Dictionary<string, LineRenderer>();
        readonly Dictionary<DoorKind, Material> mats = new Dictionary<DoorKind, Material>();
        readonly Dictionary<string, Arrows> arrows = new Dictionary<string, Arrows>();
        readonly Dictionary<DoorKind, Material> arrowMats = new Dictionary<DoorKind, Material>();
        static readonly List<Vector3> vDoor = new List<Vector3>(), vShip = new List<Vector3>();
        static readonly List<int> tDoor = new List<int>(), tShip = new List<int>();
        float arrowsFor;
        (bool, bool, bool, bool, bool, bool, string, string, string, bool) settingsSeen;
        Vector3? followedFrom;   // where the followed line drawn now starts

        internal int LineCount { get { int n = 0; foreach (var l in lines.Values) if (l != null && l.enabled) n++; return n; } }
        internal IEnumerable<KeyValuePair<string, LineRenderer>> Lines => lines;
        internal int Layer => layer;
        /// <summary>Arrows on the monitor now: (towards a door, towards the ship), over the lines shown.</summary>
        internal (int toDoor, int toShip) ArrowCounts
        {
            get
            {
                int d = 0, s = 0;
                foreach (var kv in arrows)
                    if (lines.TryGetValue(kv.Key, out var l) && l != null && l.enabled) { d += kv.Value.DoorCount; s += kv.Value.ShipCount; }
                return (d, s);
            }
        }

        void Awake() => Instance = this;

        void Update()
        {
            try { Tick(); }
            catch (Exception e)
            {
                ClearAll();
                if (Time.unscaledTime > errorAt) { errorAt = Time.unscaledTime + 10f; Plugin.Log.LogError("Trail lines on the ship's monitor failed this time: " + e); }
            }
        }

        void Tick()
        {
            var sor = StartOfRound.Instance;
            var screen = sor != null ? sor.mapScreen : null;
            if (!Plugin.On || !Plugin.OnMonitor.Value || sor == null || screen == null || screen.mapCamera == null
                || sor.inShipPhase || !sor.shipHasLanded || sor.shipIsLeaving)
            { ClearAll(); return; }
            if (!Ready(screen)) { ClearAll(); return; }

            int now = sor.randomMapSeed * 31 + sor.currentLevelID;
            // 0.5.0: each monitor line goes with the outside line(s) the crew has (Shop)
            bool mainShip = Plugin.MonitorMainToShip.Value && (Shop.Has(Route.MainToShip, false) || Shop.Has(Route.ShipToMain, false));
            bool fireShip = Plugin.MonitorFireExits.Value && (Shop.Has(Route.ShipToFire, false) || Shop.Has(Route.FireToShip, false));
            bool followed = Plugin.MonitorFollowed.Value && Shop.Has(Route.PlayerToShip, false);
            // a tuple, compared value by value: nothing is built each frame (0.6.7 made a string of these every frame)
            var settings = (mainShip, fireShip, followed, Plugin.MonitorMainToShip.Value, Plugin.MonitorFireExits.Value, Plugin.MonitorFollowed.Value,
                Plugin.MainColor.Value, Plugin.ShipColor.Value, Plugin.FireColor.Value, Plugin.TwoWayArrows.Value);
            if (now != landing || settings != settingsSeen)
            {
                ClearAll();
                landing = now; settingsSeen = settings;
                followAt = 0f;   // 0.6.1: the followed player's line comes back at once, not up to 2 s later
                hazards = HazardSet.Collect(Plugin.HazardMargin.Value);
                var ship = Doors.ShipDoor();
                if (ship != null)
                    foreach (var d in Doors.Get(outside: true))
                    {
                        if (d.Kind == DoorKind.Main && mainShip)
                            jobs.Add(new Job { From = d.Position, To = ship.Value, Kind = DoorKind.Ship, Key = "main-ship", Ship = 1, Door = DoorKind.Main });
                        if (d.Kind == DoorKind.Fire && fireShip)
                            jobs.Add(new Job { From = ship.Value, To = d.Position, Kind = DoorKind.Fire, Key = "ship-" + d.Id, Ship = -1, Door = DoorKind.Fire });
                    }
            }

            if (followed && Time.time >= followAt)
            {
                followAt = Time.time + FollowEvery;
                var from = FollowedOutside(screen, sor);
                var ship = Doors.ShipDoor();
                if (from == null || ship == null || (ship.Value - from.Value).magnitude <= 12f) HideFollowed();
                else if (followedFrom == null || (from.Value - followedFrom.Value).sqrMagnitude > StoodStill * StoodStill)
                {
                    // someone standing still keeps the line they have: the same route isn't worked out again every 2 s
                    followedFrom = from;
                    jobs.Add(new Job { From = from.Value, To = ship.Value, Kind = DoorKind.Ship, Key = "followed", Ship = 1 });
                }
            }
            else if (!followed) HideFollowed();

            if (jobs.Count > 0)   // one route a frame, so the monitor never stalls the game
            {
                var j = jobs[0]; jobs.RemoveAt(0);
                var r = Router.Route(j.From, j.To, hazards, Plugin.MaxDetour.Value);
                if (r != null && r.Corners.Count > 1) Draw(j.Key, r.Corners, j);
                else if (j.Key == "followed") HideFollowed();   // and tried again at the next turn
                else Hide(j.Key);
            }

            // the arrows follow the radar's zoom (vanilla never changes it; a mod might)
            if (Plugin.TwoWayArrows.Value)
            {
                float zoom = Zoom(screen.mapCamera);
                if (Mathf.Abs(zoom - arrowsFor) > arrowsFor * 0.05f) { arrowsFor = zoom; foreach (var kv in arrows) Build(kv.Value); }
            }

            // the dots march along, as on the game's own radar line
            offset -= Time.deltaTime;
            foreach (var m in mats.Values) if (m != null && m.HasProperty("_UnlitColorMap")) m.SetTextureOffset("_UnlitColorMap", new Vector2(offset, 0f));
        }

        /// <summary>Where the player or radar booster the monitor follows stands, when that's outside and away from the ship;
        /// otherwise null (inside, the game draws its own line).</summary>
        static Vector3? FollowedOutside(ManualCameraRenderer screen, StartOfRound sor)
        {
            var p = screen.targetedPlayer;
            if (p != null)
            {
                if (p.isPlayerDead || !p.isPlayerControlled || p.isInsideFactory || p.isInHangarShipRoom) return null;
                return p.transform.position;
            }
            int i = screen.targetTransformIndex;
            if (i < 0 || i >= screen.radarTargets.Count || screen.radarTargets[i]?.transform == null) return null;
            var item = screen.radarTargets[i].transform.GetComponent<GrabbableObject>();
            if (item != null && (item.isInFactory || item.isInShipRoom)) return null;
            return screen.radarTargets[i].transform.position;
        }

        /// <summary>Takes the game's radar line as the pattern. Refuses (once, with a log line) if the player's own camera
        /// would see that layer: the lines would then float in the world.</summary>
        bool Ready(ManualCameraRenderer screen)
        {
            if (unusable) return false;
            if (template != null) return true;
            template = screen.lineFromRadarTargetToExit;
            var cam = GameNetworkManager.Instance?.localPlayerController?.gameplayCamera;
            if (template == null || cam == null) { template = null; return false; }
            layer = template.gameObject.layer;
            if ((cam.cullingMask & (1 << layer)) != 0 || (screen.mapCamera.cullingMask & (1 << layer)) == 0)
            {
                unusable = true;
                Plugin.Log.LogWarning($"The game's radar line is on layer {layer} ({LayerMask.LayerToName(layer)}), which the radar camera doesn't draw or your own camera does; no lines on the ship's monitor.");
                return false;
            }
            var tm = template.sharedMaterial;
            Plugin.Log.LogInfo($"Ship's monitor lines use the game's radar line (layer {layer}, {LayerMask.LayerToName(layer)}; width {template.widthMultiplier:F2}, colour {(tm != null && tm.HasProperty("_UnlitColor") ? tm.GetColor("_UnlitColor").ToString() : "?")}).");
            return true;
        }

        void Draw(string key, List<Vector3> corners, Job job)
        {
            var kind = job.Kind;
            if (!lines.TryGetValue(key, out var lr) || lr == null)
            {
                var go = new GameObject("TrailLinesMonitor " + key) { layer = layer };
                go.transform.SetParent(transform, false);
                lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.alignment = template.alignment;
                lr.textureMode = template.textureMode;
                lr.widthCurve = template.widthCurve;
                lr.widthMultiplier = template.widthMultiplier * Wider;
                lr.numCornerVertices = template.numCornerVertices;
                lr.numCapVertices = template.numCapVertices;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lines[key] = lr;
            }
            lr.sharedMaterial = MaterialFor(kind);
            lr.positionCount = corners.Count;
            for (int i = 0; i < corners.Count; i++) lr.SetPosition(i, corners[i] + Vector3.up * LiftOnMap);
            lr.enabled = true;
            if (Plugin.TwoWayArrows.Value) DrawArrows(key, corners, job);
        }

        static float Zoom(Camera cam) => cam != null && cam.orthographic && cam.orthographicSize > 1f ? cam.orthographicSize : 20f;

        void DrawArrows(string key, List<Vector3> corners, Job job)
        {
            if (!arrows.TryGetValue(key, out var a) || a.ToDoor == null || a.ToShip == null)
            {
                a = new Arrows { ToDoor = ArrowRenderer(key + " to the facility"), ToShip = ArrowRenderer(key + " to the ship") };
                arrows[key] = a;
            }
            a.Ship = job.Ship; a.Door = job.Door;
            a.Corners = corners.ToArray();
            a.ToDoor.GetComponent<MeshRenderer>().sharedMaterial = job.Door != null ? ArrowMaterial(job.Door.Value) : null;
            a.ToShip.GetComponent<MeshRenderer>().sharedMaterial = ArrowMaterial(DoorKind.Ship);
            if (arrowsFor <= 0f) arrowsFor = Zoom(StartOfRound.Instance.mapScreen.mapCamera);
            Build(a);
        }

        MeshFilter ArrowRenderer(string name)
        {
            var go = new GameObject("TrailLinesMonitor " + name) { layer = layer };
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = new Mesh { name = go.name };
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mf;
        }

        /// <summary>Lays the arrows along the line, flat (the radar looks straight down), every ArrowGap of the zoom, from half a gap
        /// in to a quarter gap from the end; alternating door / ship on a line with a door at one end.</summary>
        void Build(Arrows a)
        {
            float width = arrowsFor * ArrowWidth, gap = arrowsFor * ArrowGap;
            vDoor.Clear(); tDoor.Clear(); vShip.Clear(); tShip.Clear();
            a.DoorCount = a.ShipCount = 0;
            var c = a.Corners;
            float total = 0f;
            for (int i = 1; i < c.Length; i++) total += Vector3.Distance(c[i - 1], c[i]);
            float walked = 0f, next = gap * 0.5f;
            int k = 0;
            for (int i = 1; i < c.Length && k < MaxArrows; i++)
            {
                Vector3 p = c[i - 1], q = c[i];
                float len = Vector3.Distance(p, q);
                var flat = new Vector3(q.x - p.x, 0f, q.z - p.z);
                while (next <= walked + len && next <= total - gap * 0.25f && k < MaxArrows)
                {
                    if (flat.sqrMagnitude > 0.0001f)
                    {
                        var at = Vector3.Lerp(p, q, len > 0f ? (next - walked) / len : 0f) + Vector3.up * (LiftOnMap + ArrowLift);
                        var toShip = a.Ship < 0 ? -flat : flat;
                        if (a.Door != null && k % 2 == 0) { Chevron.Add(vDoor, tDoor, at, -toShip, Vector3.up, width, twin: false); a.DoorCount++; }
                        else { Chevron.Add(vShip, tShip, at, toShip, Vector3.up, width, twin: true); a.ShipCount++; }
                        k++;
                    }
                    next += gap;
                }
                walked += len;
            }
            Fill(a.ToDoor.sharedMesh, vDoor, tDoor);
            Fill(a.ToShip.sharedMesh, vShip, tShip);
            a.ToDoor.gameObject.SetActive(vDoor.Count > 0);
            a.ToShip.gameObject.SetActive(vShip.Count > 0);
        }

        static void Fill(Mesh m, List<Vector3> v, List<int> t)
        {
            m.Clear();
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
        }

        /// <summary>The arrows' material: the game's radar line material again (so the radar camera draws it like its own line),
        /// with the dotted pattern swapped for plain white, in the paler colour.</summary>
        Material ArrowMaterial(DoorKind kind)
        {
            if (arrowMats.TryGetValue(kind, out var m) && m != null) return m;
            m = new Material(template.sharedMaterial) { name = "TrailLines monitor arrow " + kind };
            if (m.HasProperty("_UnlitColorMap")) { m.SetTexture("_UnlitColorMap", Texture2D.whiteTexture); m.SetTextureOffset("_UnlitColorMap", Vector2.zero); }
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (m.HasProperty("_CullMode")) m.SetFloat("_CullMode", 0f);
            var c = Colour(kind);
            c = Color.Lerp(c, Color.white, Pale);
            c = new Color(c.r * Bright, c.g * Bright, c.b * Bright, 1f);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c); else m.color = c;
            return arrowMats[kind] = m;
        }

        static Color Colour(DoorKind kind) =>
            kind == DoorKind.Main ? Plugin.ParseColor(Plugin.MainColor, new Color(0.118f, 1f, 0f))
            : kind == DoorKind.Ship ? Plugin.ParseColor(Plugin.ShipColor, new Color(0.31f, 0.72f, 1f))
            : Plugin.ParseColor(Plugin.FireColor, new Color(1f, 0.1f, 0.1f));

        Material MaterialFor(DoorKind kind)
        {
            if (mats.TryGetValue(kind, out var m) && m != null) return m;
            m = new Material(template.sharedMaterial) { name = "TrailLines monitor " + kind };
            var c = Colour(kind);
            c = new Color(c.r * Bright, c.g * Bright, c.b * Bright, 1f);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c); else m.color = c;
            return mats[kind] = m;
        }

        void HideFollowed() { Hide("followed"); followedFrom = null; }

        void Hide(string key)
        {
            if (lines.TryGetValue(key, out var lr) && lr != null) lr.enabled = false;
            if (arrows.TryGetValue(key, out var a))
            {
                if (a.ToDoor != null) a.ToDoor.gameObject.SetActive(false);
                if (a.ToShip != null) a.ToShip.gameObject.SetActive(false);
            }
        }

        void ClearAll()
        {
            foreach (var lr in lines.Values) if (lr != null) Destroy(lr.gameObject);
            lines.Clear();
            foreach (var m in mats.Values) if (m != null) Destroy(m);
            mats.Clear();
            foreach (var a in arrows.Values)
                foreach (var mf in new[] { a.ToDoor, a.ToShip })
                    if (mf != null) { Destroy(mf.sharedMesh); Destroy(mf.gameObject); }
            arrows.Clear();
            foreach (var m in arrowMats.Values) if (m != null) Destroy(m);
            arrowMats.Clear();
            arrowsFor = 0f;
            jobs.Clear();
            landing = int.MinValue; settingsSeen = default; followedFrom = null; hazards = null;
        }
    }
}
