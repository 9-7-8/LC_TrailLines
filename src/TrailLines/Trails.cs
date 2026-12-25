using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace TrailLinesMod
{
    /// <summary>Scan, then lines. Watches the game's scan (HUDManager.playerPingingScan jumps up when a scan starts),
    /// works out which lines the crew has from where you are (inside the facility: you to the main entrance and the
    /// fire exits; outside: the ship, the doors, the dropship and you), finds each route (one per frame, so a scan never
    /// stalls the game), then lays glowing dots along them on the ground. The dots run out from the start towards the
    /// door in half a second, glow for ShowSeconds, then dim and shrink away over FadeSeconds. The lines are a snapshot
    /// from where you scanned. Lines between fixed points (main entrance to ship, ship to fire exits, ship to the dropship) are worked out once per landing and reused.</summary>
    internal sealed class Trails : MonoBehaviour
    {
        internal const int MaxDots = 500;
        const float Reveal = 0.5f;

        /// <summary>Inside: drawn inside the facility (InsideMarkers). Back: the line starts at the entrance (main entrance to
        /// the ship), so its arrows point back along it, towards the entrance. Ship: +1 when the line ends at the ship, -1 when
        /// it starts there, 0 otherwise; Door: the facility door at its other end, if any (for the two arrow looks).</summary>
        sealed class Job { public Vector3 From, To; public DoorKind Kind; public string Key; public string Name; public bool Inside, Back; public int Ship; public DoorKind? Door; }
        sealed class Line { public GameObject Root; public readonly List<Transform> Dots = new List<Transform>(); public readonly List<bool> Gap = new List<bool>(); public DoorKind Kind; public bool Arrows; }

        internal static Trails Instance;
        readonly List<Job> jobs = new List<Job>();
        readonly List<(Job job, Router.Result route)> done = new List<(Job, Router.Result)>();
        readonly List<Line> lines = new List<Line>();
        readonly Dictionary<string, Router.Result> shipRoutes = new Dictionary<string, Router.Result>();
        HazardSet hazards;
        float lastPing, shownAt = -999f, errorAt = -999f;
        int shipRoutesFor = int.MinValue;
        static Mesh quad, arrow, twinArrow;
        static Material mainMat, fireMat, shipMat, dropMat;
        Color mainColor, fireColor, shipColor, dropColor;
        int layer = -1;

        internal bool Showing => lines.Count > 0;
        internal int ActiveDots { get { int n = 0; foreach (var l in lines) foreach (var d in l.Dots) if (d.gameObject.activeSelf) n++; return n; } }
        internal int LineCount => lines.Count;
        internal readonly List<(string name, Router.Result route)> LastRoutes = new List<(string, Router.Result)>();
        /// <summary>The lines the last scan left out and why (for the game test).</summary>
        internal readonly List<string> LeftOut = new List<string>();
        internal HazardSet LastHazards => hazards;
        internal Material MaterialFor(DoorKind k) => k == DoorKind.Main ? mainMat : k == DoorKind.Ship ? shipMat : k == DoorKind.Dropship ? dropMat : fireMat;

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
            if (p == null || sor == null || hud == null || !Plugin.On || !Plugin.OnScan.Value) { Clear(); jobs.Clear(); return; }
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
                        $"(direct {r.DirectLength:F0} m, {r.DirectHazardMeters:F1} m), {r.PathQueries} path queries, {r.Ms:F1} ms" +
                        (r.Partial ? $"; the walking map doesn't reach: finished {r.Finish}, {r.GapMeters:F1} m straight ({r.Why})" : ""));
                }
                if (r != null && r.Corners.Count > 1) done.Add((j, r));
                else LeftOut.Add($"{j.Name}: no route ({(r == null ? Router.LastFail ?? "cached" : "one point")})");
                if (jobs.Count == 0) Show();
            }
            if (lines.Count > 0) Animate(p);
        }

        void OnScan(PlayerControllerB p, StartOfRound sor)
        {
            jobs.Clear(); done.Clear(); LeftOut.Clear();
            hazards = null;   // gathered again for this scan (mines go off, the ship leaves)
            if (p.isPlayerDead || !p.isPlayerControlled || sor.inShipPhase || !sor.shipHasLanded) return;
            Vector3 you = p.transform.position;
            var outsideDoors = Doors.Get(outside: true);
            var ship = Doors.ShipDoor();
            Spot? mainOut = null;
            foreach (var d in outsideDoors) if (d.Kind == DoorKind.Main) mainOut = d;
            int landing = sor.randomMapSeed * 31 + sor.currentLevelID;
            if (landing != shipRoutesFor) { shipRoutes.Clear(); shipRoutesFor = landing; }
            // Each route is a line of its own (Shop); the host's settings and the crew's purchases decide.
            // Inside the facility only you to the main entrance and you to the fire exits; the ship and dropship lines
            // are outside lines only.
            if (p.isInsideFactory)
            {
                var doors = Doors.Get(outside: false);
                var added = new HashSet<int>();
                if (Shop.Has(Route.PlayerToMain, true))
                    foreach (var d in doors) if (d.Kind == DoorKind.Main && added.Add(d.Id)) Add(you, d, null, "you to the main entrance", inside: true);
                if (Shop.Has(Route.PlayerToFire, true))
                    foreach (var d in doors) if (d.Kind == DoorKind.Fire && added.Add(d.Id)) Add(you, d, null, $"you to exit {d.Id}", inside: true);
                return;
            }
            bool H(Route r) => Shop.Has(r, false);
            bool toShip = H(Route.MainToShip), toMain = H(Route.ShipToMain);
            bool atShip = ship != null && (p.isInHangarShipRoom || (ship.Value - you).magnitude < 20f);
            bool atMain = mainOut != null && (mainOut.Value.Position - you).magnitude < 20f;
            bool mainLine = (toShip || toMain) && mainOut != null && ship != null;
            if (mainLine) MainShip(mainOut.Value.Position, ship.Value, toShip, toMain);
            if (ship != null)
            {
                bool toFire = H(Route.ShipToFire), fireToShip = H(Route.FireToShip);
                if (toFire || fireToShip)
                    foreach (var d in outsideDoors) if (d.Kind == DoorKind.Fire) ShipAnd(ship.Value, d, toFire, fireToShip, "ship-" + d.Id, $"fire exit {d.Id}");
            }
            if (H(Route.PlayerToShip) && ship != null && !atShip && !(atMain && mainLine))
                AddTo(you, ship.Value, DoorKind.Ship, null, "you to the ship");
            else if (H(Route.PlayerToShip))
                LeftOut.Add("you to the ship: " + (ship == null ? "no ship" : atShip ? $"at the ship ({(ship.Value - you).magnitude:F0} m)" : "at the main entrance, with its line drawn"));
            if (H(Route.PlayerToMain) && mainOut != null && !atMain && !(atShip && mainLine))
                Add(you, mainOut.Value, null, "you to the main entrance");
            if (H(Route.PlayerToFire))
                foreach (var d in outsideDoors)
                    if (d.Kind == DoorKind.Fire && (d.Position - you).magnitude >= 20f) Add(you, d, null, $"you to fire exit {d.Id}");
            // the dropship's landing spot, on moons that have one (whether it has landed or not)
            bool toDrop = H(Route.ShipToDropship), dropToShip = H(Route.DropshipToShip), youToDrop = H(Route.PlayerToDropship);
            if (toDrop || dropToShip || youToDrop)
            {
                var spot = Doors.DropshipSpot();
                if (spot != null)
                {
                    var drop = new Spot { Kind = DoorKind.Dropship, Id = -1, Position = spot.Value };
                    bool dropLine = ship != null && (toDrop || dropToShip);
                    if (dropLine) ShipAnd(ship.Value, drop, toDrop, dropToShip, "ship-dropship", "the dropship");
                    if (youToDrop && (spot.Value - you).magnitude >= 20f && !(atShip && dropLine))
                        Add(you, drop, null, "you to the dropship");
                }
            }
        }

        /// <summary>The main entrance to the ship (worked out once per landing). Both ways bought: one line, arrows of both
        /// looks alternating; one way: blue to the ship, or green to the main entrance.</summary>
        void MainShip(Vector3 main, Vector3 ship, bool toShip, bool toMain)
        {
            if (toShip && toMain) AddTo(main, ship, DoorKind.Ship, "main-ship", "main entrance to the ship", back: true, door: DoorKind.Main);
            else if (toShip) AddTo(main, ship, DoorKind.Ship, "main-ship", "main entrance to the ship");
            else jobs.Add(new Job { From = main, To = ship, Kind = DoorKind.Main, Key = "main-ship", Name = "ship to the main entrance", Back = true });
        }

        /// <summary>The ship to a fire exit or the dropship's landing spot (worked out once per landing). Both ways: one line with both
        /// looks; one way: to the place in its colour (red, or the dropship's amber), or blue to the ship.</summary>
        void ShipAnd(Vector3 ship, Spot place, bool toPlace, bool toShip, string key, string name)
        {
            if (toPlace && toShip) Add(ship, place, key, $"ship to {name}", fromShip: true);
            else if (toPlace) jobs.Add(new Job { From = ship, To = place.Position, Kind = place.Kind, Key = key, Name = $"ship to {name}" });
            else jobs.Add(new Job { From = ship, To = place.Position, Kind = DoorKind.Ship, Key = key, Name = $"{name} to the ship", Back = true, Ship = -1 });
        }

        void Add(Vector3 from, Spot to, string key, string name, bool inside = false, bool fromShip = false) =>
            jobs.Add(new Job
            {
                From = from,
                To = Doors.ThroughElevator(from, to.Position),
                Kind = to.Kind,
                Key = key,
                Name = name,
                Inside = inside,
                Ship = fromShip ? -1 : 0,
                Door = fromShip ? to.Kind : (DoorKind?)null
            });

        /// <summary>A line to the ship (kind Ship): from a door (door) or from you.</summary>
        void AddTo(Vector3 from, Vector3 to, DoorKind kind, string key, string name, bool back = false, DoorKind? door = null) =>
            jobs.Add(new Job { From = from, To = to, Kind = kind, Key = key, Name = name, Back = back, Ship = kind == DoorKind.Ship ? 1 : 0, Door = door });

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
                bool twoWay = shape == MarkerShape.Arrows && !job.Inside && job.Ship != 0 && Plugin.TwoWayArrows.Value;
                lines.Add(Build(route.Corners, route.Gaps, job.Kind, shape == MarkerShape.Arrows, job.Back, twoWay ? job.Ship : 0, job.Door));
            }
            done.Clear();
            // the colour settings are read once per scan, not on every frame the lines show
            mainColor = Plugin.ParseColor(Plugin.MainColor, new Color(0.118f, 1f, 0f));
            fireColor = Plugin.ParseColor(Plugin.FireColor, new Color(1f, 0.1f, 0.1f));
            shipColor = Plugin.ParseColor(Plugin.ShipColor, new Color(0.31f, 0.72f, 1f));
            dropColor = Plugin.ParseColor(Plugin.DropshipColor, new Color(1f, 0.69f, 0f));
            shownAt = Time.time;
        }

        /// <param name="ship">The two looks, when not 0: arrows towards the ship (+1: it's at the line's end, -1: at its start)
        /// are double v's in the ship's colour; on a line that joins the ship and a door, every other arrow is a single v
        /// pointing to that door, in the door's colour.</param>
        /// <param name="gaps">Segments off the walking map (a partial route's straight finish or bridge): small dots, twice
        /// as close, in the line's colour, left where they are unless a floor is right under them (stairs).</param>
        Line Build(List<Vector3> corners, HashSet<int> gaps, DoorKind kind, bool arrows, bool back, int ship = 0, DoorKind? door = null)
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
                bool gap = gaps != null && gaps.Contains(i);
                while (next <= walked + len && line.Dots.Count < MaxDots)
                {
                    var pos = Vector3.Lerp(a, b, len > 0f ? (next - walked) / len : 0f);
                    if (gap)
                    {
                        if (Physics.Raycast(pos + Vector3.up * 0.4f, Vector3.down, out var gh, 0.8f, mask, QueryTriggerInteraction.Ignore)) pos = gh.point;
                        var g = new GameObject("Gap dot") { layer = layer };
                        g.transform.SetParent(line.Root.transform, false);
                        g.transform.position = pos + Vector3.up * (Plugin.DotSize.Value * 0.3f + 0.04f);
                        g.AddComponent<MeshFilter>().sharedMesh = quad;
                        var gr = g.AddComponent<MeshRenderer>();
                        gr.sharedMaterial = mat; gr.shadowCastingMode = ShadowCastingMode.Off; gr.receiveShadows = false;
                        g.SetActive(false);
                        line.Dots.Add(g.transform); line.Gap.Add(true);
                        next += spacing * 0.5f;
                        continue;
                    }
                    // sit on the ground: the walking map's straight segments cut through bumps, dips and steep slopes
                    Ground(pos, mask, out pos, out var normal, out var skip);
                    if (skip) { next += spacing; continue; }   // every spot near here is inside something solid
                    var dot = new GameObject(arrows ? "Arrow" : "Dot") { layer = layer };
                    dot.transform.SetParent(line.Root.transform, false);
                    dot.transform.position = pos + normal * lift;
                    var mesh = arrows ? arrow : quad;
                    var look = mat;
                    if (arrows)
                    {
                        // lying on the ground, pointing along the line (back along it on a line that starts at the entrance)
                        bool backwards = back;
                        if (ship != 0)
                        {
                            bool toDoor = door != null && line.Dots.Count % 2 == 0;
                            backwards = toDoor ? ship > 0 : ship < 0;
                            if (toDoor) look = MaterialFor(door.Value);
                            else { look = shipMat; mesh = twinArrow; }
                        }
                        var dir = Vector3.ProjectOnPlane(backwards ? a - b : b - a, normal);
                        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.ProjectOnPlane(backwards ? Vector3.back : Vector3.forward, normal);
                        dot.transform.rotation = Quaternion.LookRotation(dir.normalized, normal);
                    }
                    dot.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = dot.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = look;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    dot.SetActive(false);
                    line.Dots.Add(dot.transform); line.Gap.Add(false);
                    next += spacing;
                }
                walked += len;
            }
            return line;
        }

        /// <summary>Ground, for callers that don't need to know a marker was left out.</summary>
        internal static bool Ground(Vector3 pos, int mask, out Vector3 at, out Vector3 normal) => Ground(pos, mask, out at, out normal, out _);

        /// <summary>Where a marker sits: on the walking map near the point first (it follows the ground, also on slopes too
        /// steep for a short ray straight down, which leaves dots buried in hills or floating over dips), then on the real
        /// floor just under that. Falls back on the short ray. The normal is the floor's slope (up when nothing was hit).
        /// - The walking map can reach under solid things (Experimentation's NavMesh runs on the ground inside the solid end
        ///   of the raised railway bridge, 1.7 m under its top), so a spot with something solid over it and nothing open in
        ///   between is not used: the floor straight under the line, else the top of what it is in.
        /// - The top is looked for over the walking-map spot first (Experimentation's NavMesh there lies on an invisible
        ///   box, navObstacle, inside the bridge, while the line between its corners runs in the air beside the bridge's
        ///   wall); when nothing works the marker is left out (skip), a gap in the line rather than a buried marker.
        /// - A third ray, 2 m down from the walking-map spot: on slopes of 40 to 50 degrees next to the ship the NavMesh
        ///   lies up to 1 m over the terrain, past the 0.6 m the first ray reaches.
        /// - Where a line goes straight down into a dip and up the other side (Vow's ravine), the walking map's corners are
        ///   on the two rims and the straight bit between them runs through the air, more than 6 m over the ground in the
        ///   middle, out of reach of the walking-map snap and the short rays. With nothing within 6 m, a long ray (40 m)
        ///   down finds the ground under the line.</summary>
        internal static bool Ground(Vector3 pos, int mask, out Vector3 at, out Vector3 normal, out bool skip)
        {
            at = pos; normal = Vector3.up; skip = false;
            var start = pos;
            if (NavMesh.SamplePosition(pos, out var nh, 6f, NavMesh.AllAreas)) start = nh.position;
            if (Physics.Raycast(start + Vector3.up * 0.6f, Vector3.down, out var hit, 1.2f, mask, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(pos + Vector3.up * 1.2f, Vector3.down, out hit, 2.6f, mask, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(start + Vector3.up * 0.6f, Vector3.down, out hit, 2.6f, mask, QueryTriggerInteraction.Ignore)
                || (start == pos && Physics.Raycast(pos + Vector3.up * 1.2f, Vector3.down, out hit, 40f, mask, QueryTriggerInteraction.Ignore)))
            {
                if (Inside(hit.point, mask))
                {
                    if (Floor(pos + Vector3.up * 1.2f, 2.6f, mask, out var under)
                        || (Floor(hit.point + Vector3.up * 2.5f, 2.5f, mask, out under, true) && under.point.y > hit.point.y + 0.4f)
                        || Floor(pos + Vector3.up * 2.5f, 3.9f, mask, out under, true))
                    { hit = under; InsideMoved++; }
                    else { at = hit.point; skip = true; InsideSkipped++; return false; }
                }
                at = hit.point;
                if (hit.normal.y > 0.3f) normal = hit.normal;
                return true;
            }
            at = start;
            return start != pos;
        }

        /// <summary>Spots the walking map put inside something solid and Ground moved (counted for the game test).</summary>
        internal static int InsideMoved, InsideSkipped;

        static readonly RaycastHit[] overhead = new RaycastHit[64];   // far more than 2.6 m of air can hold

        /// <summary>Something solid within 3 m over the spot and a ray up from the spot hits nothing on the way to it: the
        /// spot is inside it (rays don't hit a mesh from inside), not under a roof or a bridge.</summary>
        internal static bool Inside(Vector3 v, int mask)
        {
            // into a buffer kept for this: Ground asks for every metre of every route and every marker (RaycastAll made an array each time)
            int n = Physics.RaycastNonAlloc(v + Vector3.up * 3f, Vector3.down, overhead, 2.6f, mask, QueryTriggerInteraction.Ignore);
            if (n == 0) return false;
            float low = float.MaxValue;
            for (int i = 0; i < n; i++) low = Mathf.Min(low, overhead[i].point.y);
            return !Physics.Raycast(v + Vector3.up * 0.02f, Vector3.up, low - v.y + 0.03f, mask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>The first floor down from a point that isn't inside something itself (top: the first hit, which nothing is over).</summary>
        static bool Floor(Vector3 from, float length, int mask, out RaycastHit hit, bool top = false) =>
            Physics.Raycast(from, Vector3.down, out hit, length, mask, QueryTriggerInteraction.Ignore) && (top || !Inside(hit.point, mask));

        /// <summary>The plain short ray, kept for the self-test's before/after count.</summary>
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
            SetColour(mainMat, mainColor, glow);
            SetColour(fireMat, fireColor, glow);
            SetColour(shipMat, shipColor, glow);
            SetColour(dropMat, dropColor, glow);
            float shrink = Mathf.Lerp(0.3f, 1f, level);
            var size = Vector3.one * (Plugin.DotSize.Value * shrink);
            var arrowSize = Vector3.one * (Plugin.ArrowSize.Value * shrink);
            var face = p.gameplayCamera != null ? p.gameplayCamera.transform.rotation : Quaternion.identity;
#if DEBUG
            if (TestEye != null) face = TestEye.rotation;   // the game test's own camera (Debug builds only)
#endif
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
                    if (l.Gap[i]) { d.rotation = face; d.localScale = size * 0.6f; }   // off the walking map: small dots
                    else if (l.Arrows) d.localScale = arrowSize;   // arrows keep lying on the ground, pointing their way
                    else { d.rotation = face; d.localScale = size; }   // a flat square always facing you
                }
            }
        }

#if DEBUG
        /// <summary>The game test's fixed camera: dots face it while it takes a picture.</summary>
        internal static Transform TestEye;
#endif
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
            if (arrow == null) arrow = Chevron.Make("TrailLines arrow", twin: false);
            if (twinArrow == null) twinArrow = Chevron.Make("TrailLines arrow to the ship", twin: true);
            if (mainMat == null || fireMat == null || shipMat == null || dropMat == null)
            {
                var shader = Shader.Find("HDRP/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) { Plugin.Log.LogWarning("No shader for the trail dots; no lines this time."); return false; }
                mainMat = Unlit(shader, "TrailLines main entrance");
                fireMat = Unlit(shader, "TrailLines fire exit");
                shipMat = Unlit(shader, "TrailLines ship");
                dropMat = Unlit(shader, "TrailLines dropship");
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
