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
    /// only the radar camera sees them; nothing is drawn in the world and nothing is sent.</summary>
    internal sealed class Monitor : MonoBehaviour
    {
        const float LiftOnMap = 1.25f;      // as the game lifts its radar line
        const float FollowEvery = 2f;
        const float Wider = 1.6f;            // a little wider than the game's line, to read on a small screen
        const float Bright = 2.5f;           // the radar screen is dim: lift the colour (HDR) so red and blue read like the game's line

        sealed class Job { public Vector3 From, To; public DoorKind Kind; public string Key; }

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
        string settingsSeen;

        internal int LineCount { get { int n = 0; foreach (var l in lines.Values) if (l != null && l.enabled) n++; return n; } }
        internal IEnumerable<KeyValuePair<string, LineRenderer>> Lines => lines;
        internal int Layer => layer;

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
            if (!Plugin.On || !Plugin.OnMonitor.Value || !Unlock.Ready || sor == null || screen == null || screen.mapCamera == null
                || sor.inShipPhase || !sor.shipHasLanded || sor.shipIsLeaving)
            { ClearAll(); return; }
            if (!Ready(screen)) { ClearAll(); return; }

            int now = sor.randomMapSeed * 31 + sor.currentLevelID;
            string settings = $"{Plugin.MonitorMainToShip.Value}{Plugin.MonitorFireExits.Value}{Plugin.MonitorFollowed.Value}{Plugin.MainColor.Value}{Plugin.ShipColor.Value}{Plugin.FireColor.Value}";
            if (now != landing || settings != settingsSeen)
            {
                ClearAll();
                landing = now; settingsSeen = settings;
                hazards = HazardSet.Collect(Plugin.HazardMargin.Value);
                var ship = Doors.ShipDoor();
                if (ship != null)
                    foreach (var d in Doors.Get(outside: true))
                    {
                        if (d.Kind == DoorKind.Main && Plugin.MonitorMainToShip.Value)
                            jobs.Add(new Job { From = d.Position, To = ship.Value, Kind = DoorKind.Ship, Key = "main-ship" });
                        if (d.Kind == DoorKind.Fire && Plugin.MonitorFireExits.Value)
                            jobs.Add(new Job { From = ship.Value, To = d.Position, Kind = DoorKind.Fire, Key = "ship-" + d.Id });
                    }
            }

            if (Plugin.MonitorFollowed.Value && Time.time >= followAt)
            {
                followAt = Time.time + FollowEvery;
                var from = FollowedOutside(screen, sor);
                var ship = Doors.ShipDoor();
                if (from != null && ship != null && (ship.Value - from.Value).magnitude > 12f)
                    jobs.Add(new Job { From = from.Value, To = ship.Value, Kind = DoorKind.Ship, Key = "followed" });
                else Hide("followed");
            }
            else if (!Plugin.MonitorFollowed.Value) Hide("followed");

            if (jobs.Count > 0)   // one route a frame, so the monitor never stalls the game
            {
                var j = jobs[0]; jobs.RemoveAt(0);
                var r = Router.Route(j.From, j.To, hazards, Plugin.MaxDetour.Value);
                if (r != null && r.Corners.Count > 1) Draw(j.Key, r.Corners, j.Kind); else Hide(j.Key);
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

        void Draw(string key, List<Vector3> corners, DoorKind kind)
        {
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
        }

        Material MaterialFor(DoorKind kind)
        {
            if (mats.TryGetValue(kind, out var m) && m != null) return m;
            m = new Material(template.sharedMaterial) { name = "TrailLines monitor " + kind };
            var c = kind == DoorKind.Main ? Plugin.ParseColor(Plugin.MainColor, new Color(0.118f, 1f, 0f))
                  : kind == DoorKind.Ship ? Plugin.ParseColor(Plugin.ShipColor, new Color(0.31f, 0.72f, 1f))
                  : Plugin.ParseColor(Plugin.FireColor, new Color(1f, 0.1f, 0.1f));
            c = new Color(c.r * Bright, c.g * Bright, c.b * Bright, 1f);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c); else m.color = c;
            return mats[kind] = m;
        }

        void Hide(string key) { if (lines.TryGetValue(key, out var lr) && lr != null) lr.enabled = false; }

        void ClearAll()
        {
            foreach (var lr in lines.Values) if (lr != null) Destroy(lr.gameObject);
            lines.Clear();
            foreach (var m in mats.Values) if (m != null) Destroy(m);
            mats.Clear();
            jobs.Clear();
            landing = int.MinValue; settingsSeen = null; hazards = null;
        }
    }
}
