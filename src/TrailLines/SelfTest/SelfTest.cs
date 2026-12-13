#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace TrailLinesMod
{
    /// <summary>Game test (Debug builds only; the Release build leaves this folder out). Runs only with --traillines-test on
    /// the command line, next to Modpack Builder's smoke test (which hosts, lands and later dies). Once landed: lists the
    /// moon's NavMesh areas and hazards; routes from up to 15 outdoor AI nodes to every door and the ship and compares each
    /// with the plain NavMesh path; then scans in the ship, outside at the spot with the most hazard on the plain path
    /// (defaults, then every outdoor line), and inside the facility (entered by the main door), checking the right lines,
    /// colours (main green, ship blue, fire red) and fade, with screenshots.
    /// --tl-weather=Rainy makes the host's moon rainy (rain spawns quicksand). Lines start "TL FACT" / "TL PASS|FAIL".</summary>
    internal static class SelfTest
    {
        static string Arg(string name) => Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(name))?.Substring(name.Length);

        internal static void Start(Harmony harmony)
        {
            if (!Environment.GetCommandLineArgs().Contains("--traillines-test")) return;
            harmony.Patch(AccessTools.Method(typeof(StartOfRound), "StartGame"), prefix: new HarmonyMethod(typeof(SelfTest), nameof(BeforeStartGame)));
            var go = new GameObject("TrailLinesSelfTest") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            Plugin.Log.LogInfo("TL game test armed");
        }

        static void BeforeStartGame(StartOfRound __instance)
        {
            string w = Arg("--tl-weather=");
            if (w == null || __instance.currentLevel == null) return;
            if (Enum.TryParse<LevelWeatherType>(w, out var weather)) { __instance.currentLevel.currentWeather = weather; Fact("weather_forced", weather); }
        }

        static int facts, fails;
        static void Fact(string key, object value) { facts++; Plugin.Log.LogInfo($"TL FACT {key} = {value}"); }
        static void Check(string key, bool ok, string detail)
        {
            if (!ok) fails++;
            Plugin.Log.LogInfo($"TL {(ok ? "PASS" : "FAIL")} {key}: {detail}");
        }

        class Runner : MonoBehaviour
        {
            void Start() => StartCoroutine(Run());

            IEnumerator Run()
            {
                while (true)
                {
                    var sor = StartOfRound.Instance;
                    var p = GameNetworkManager.Instance?.localPlayerController;
                    if (sor != null && p != null && sor.shipHasLanded && !sor.inShipPhase && RoundManager.Instance != null) break;
                    yield return new WaitForSeconds(1f);
                }
                yield return new WaitForSeconds(5f);
                IEnumerator body = null;
                try { body = Body(); }
                catch (Exception e) { Check("setup", false, e.ToString()); }
                if (body != null)
                    while (true)
                    {
                        bool more;
                        try { more = body.MoveNext(); }
                        catch (Exception e) { Check("run", false, e.ToString()); break; }
                        if (!more) break;
                        yield return body.Current;
                    }
                Plugin.Log.LogInfo($"TL RESULT {(fails == 0 ? "PASSED" : "FAILED")}: {fails} failed checks, {facts} facts");
            }

            IEnumerator Body()
            {
                var sor = StartOfRound.Instance;
                var p = GameNetworkManager.Instance.localPlayerController;
                var tr = Trails.Instance;
                string moon = sor.currentLevel.PlanetName.Replace(" ", "");
                Fact("moon", moon);
                Fact("weather", TimeOfDay.Instance.currentLevelWeather);
                Fact("is_host", Unity.Netcode.NetworkManager.Singleton.IsHost);
                Check("marker", NetworkMarker.Active, "this lobby carries Trail Lines' network marker");

                var tri = NavMesh.CalculateTriangulation();
                Fact("navmesh_areas", string.Join(" ", tri.areas.GroupBy(a => a).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}(cost {NavMesh.GetAreaCost(g.Key)})")));
                Fact("water_area", NavMesh.GetAreaFromName("Water"));
                var hz = HazardSet.Collect(Plugin.HazardMargin.Value);
                Fact("hazards", $"quicksand {hz.Count(HazardKind.Quicksand)}, water {hz.Count(HazardKind.Water)}, death {hz.Count(HazardKind.DeathPit)}, mines {hz.Count(HazardKind.Mine)}");
                var outside = Doors.Get(outside: true);
                var inside = Doors.Get(outside: false);
                int fires = outside.Count(d => d.Kind == DoorKind.Fire);
                Fact("doors", $"outside {outside.Count} (fire exits {fires}), inside {inside.Count}");
                var ship = Doors.ShipDoor();

                // the sweep
                var targets = outside.Select(d => (d.Kind == DoorKind.Main ? "main" : "fire" + d.Id, d.Position)).ToList();
                if (ship != null) targets.Add(("ship", ship.Value));
                var nodes = GameObject.FindGameObjectsWithTag("OutsideAINode").Select(n => n.transform.position).OrderBy(v => v.x * 7919 + v.z).ToList();
                var starts = new List<Vector3>();
                if (ship != null) starts.Add(ship.Value);
                int step = Math.Max(1, nodes.Count / 14);
                for (int i = 0; i < nodes.Count && starts.Count < 15; i += step) starts.Add(nodes[i]);
                var gt = new GroundTally();
                float plainHaz = 0, routeHaz = 0, plainLen = 0, routeLen = 0; double maxMs = 0, sumMs = 0; int routes = 0, noRoute = 0, worse = 0;
                var perKind = new Dictionary<HazardKind, float>();
                var raw = new NavMeshPath();
                Vector3 worst = starts.Count > 1 ? starts[1] : p.transform.position; float worstGain = -1f;
                foreach (var s in starts)
                    foreach (var (name, t) in targets)
                    {
                        if ((s - t).magnitude < 8f) continue;
                        var r = Router.Route(s, t, hz, Plugin.MaxDetour.Value);
                        if (r == null) { noRoute++; continue; }
                        // the plain path, as the game's own pathing would walk it
                        float pl = 0, ph = 0;
                        if (Router.Snap(s, 6f, out var a) && Router.Snap(t, 6f, out var b) && NavMesh.CalculatePath(a, b, NavMesh.AllAreas, raw))
                        {
                            var c = raw.corners.ToList();
                            Router.Measure(c, hz, null, out pl, out ph);
                            for (int i = 1; i < c.Count; i++)
                            {
                                float len = Vector3.Distance(c[i - 1], c[i]); int n = Mathf.Max(1, Mathf.CeilToInt(len / 0.5f));
                                for (int j = 0; j < n; j++) { int h = hz.HitAt(Vector3.Lerp(c[i - 1], c[i], (j + 0.5f) / n)); if (h >= 0) { perKind.TryGetValue(hz.All[h].Kind, out var m); perKind[hz.All[h].Kind] = m + len / n; } }
                            }
                        }
                        routes++;
                        GroundCount(r.Corners, r.Partial, $"{name} from ({s.x:F0},{s.z:F0})", gt);
                        plainHaz += ph; routeHaz += r.HazardMeters; plainLen += pl; routeLen += r.Length;
                        maxMs = Math.Max(maxMs, r.Ms); sumMs += r.Ms;
                        if (r.HazardMeters > ph + 0.5f) worse++;
                        if (name == "main" && s != starts[0] && Dry(s, hz) && ph - r.HazardMeters > worstGain) { worstGain = ph - r.HazardMeters; worst = s; }
                        Plugin.Log.LogInfo($"TL route {name} from ({s.x:F0},{s.z:F0}): plain {pl:F0} m / {ph:F1} m in hazards -> line {r.Length:F0} m / {r.HazardMeters:F1} m, " +
                            $"{r.Detours} detours, {r.Unavoidable} unavoidable, {r.PathQueries} queries, {r.Ms:F1} ms{(r.Partial ? ", partial" : "")}");
                    }
                Fact("plain_in_hazards_by_kind", string.Join(", ", perKind.Select(kv => $"{kv.Key} {kv.Value:F0} m")));
                Fact("routes", $"{routes} routed, {noRoute} without a NavMesh path");
                Fact("steep_slopes", $"{hz.Count(HazardKind.Steep)} very steep stretches found (steeper than {Plugin.SteepAngle.Value:F0} degrees)");
                Fact("in_hazard_m", $"plain {plainHaz:F1} -> lines {routeHaz:F1}");
                Fact("length_m", $"plain {plainLen:F0} -> lines {routeLen:F0} (+{(plainLen > 0 ? (routeLen / plainLen - 1) * 100 : 0):F0}%)");
                Fact("ms", $"avg {(routes > 0 ? sumMs / routes : 0):F1}, max {maxMs:F1}");
                Fact("ground", $"{gt.N} marker spots on the swept lines; more than 0.4 m off the ground: 0.3.1's ray {gt.OldOff} (worst {gt.OldMax:F1} m), now {gt.NewOff} (worst {gt.NewMax:F1} m): " +
                    $"{gt.Floating} floating, {gt.Buried} buried, {gt.Nothing} with no floor within 3 m; {gt.Covered} on a floor under something (0.4.1's check counted those as off)");
                foreach (var w in gt.Worst.OrderByDescending(x => x.off))
                    Plugin.Log.LogDebug($"TL ground worst: {w.off:F2} m off at ({w.at.x:F1},{w.at.y:F1},{w.at.z:F1}) on {w.line}, moved {w.shift:F1} m sideways from the line{(w.tail ? ", on a partial route's straight end" : "")}: {w.what}");
                Check("on_the_ground", gt.NewOff <= gt.OldOff && gt.NewOff <= Math.Max(2, gt.N / 100), $"{gt.NewOff} of {gt.N} markers off the ground (0.3.1: {gt.OldOff})");
                Check("routes_found", routes > 0, $"{routes} routes");
                Check("never_worse", worse == 0, $"{worse} lines nearer hazards than the plain path");
                Check("fast_enough", maxMs < 120, $"slowest line {maxMs:F0} ms (one line per frame)");

                string shots = Path.Combine(Paths.BepInExRootPath, "traillines-shots");
                Directory.CreateDirectory(shots);
                float life = 0.5f + Plugin.ShowSeconds.Value + Plugin.FadeSeconds.Value;

                // 1. in the ship: by default only the main entrance to the ship (you to the ship is left out at the ship)
                p.TeleportPlayer(sor.playerSpawnPositions[0].position);
                p.isInHangarShipRoom = true; p.isInsideFactory = false;
                yield return new WaitForSeconds(1f);
                yield return Scan();
                Check("ship_lines", tr.LineCount == 1 && tr.LastRoutes[0].name == "main entrance to the ship", $"{tr.LineCount} lines (expected main entrance to the ship): {Names(tr)}");
                var mm = tr.MaterialFor(DoorKind.Main);
                Fact("dot_material", mm == null ? "none" : $"{mm.shader.name}, queue {mm.renderQueue}, transparent {mm.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")}, fog {mm.IsKeywordEnabled("_ENABLE_FOG_ON_TRANSPARENT")}");
                string hm = Hex(tr.MaterialFor(DoorKind.Main)), hs = Hex(tr.MaterialFor(DoorKind.Ship)), hf = Hex(tr.MaterialFor(DoorKind.Fire));
                Check("colours", Top(tr.MaterialFor(DoorKind.Main)) == 1 && Top(tr.MaterialFor(DoorKind.Ship)) == 2 && Top(tr.MaterialFor(DoorKind.Fire)) == 0,
                    $"main {hm} (green), ship {hs} (blue), fire {hf} (red)");

                // 2. outside, where the plain path meets the most hazard: you to the ship + main entrance to the ship
                p.TeleportPlayer(worst);
                p.isInElevator = false; p.isInHangarShipRoom = false; p.isInsideFactory = false;
                yield return new WaitForSeconds(life + 0.5f);
                Check("faded", tr.LineCount == 0 && tr.ActiveDots == 0, "nothing left once the show and fade time is over");
                var mainOut = outside.FirstOrDefault(d => d.Kind == DoorKind.Main);
                bool nearMain = (mainOut.Position - p.transform.position).magnitude < 20f;
                yield return Scan();
                var toShip = tr.LastRoutes.FirstOrDefault(x => x.name == "you to the ship").route;
                Check("outside_lines", nearMain ? tr.LineCount == 1 : tr.LineCount == 2 && toShip != null, $"{tr.LineCount} lines{(nearMain ? " (at the main entrance)" : "")}: {Names(tr)}");
                if (toShip != null) { Face(p, toShip.Corners); yield return new WaitForSeconds(0.4f); }
                Check("dots_drawn", tr.ActiveDots > 20, $"{tr.ActiveDots} dots lit");
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"{moon}-1-outside.png"));
                yield return new WaitForSeconds(life);

                // 2a. the ship's monitor (0.2.0): main entrance to the ship, the ship to each fire exit, and the followed player (us) to the ship
                var screen = sor.mapScreen;
                Fact("monitor_target", screen.targetedPlayer == p ? "us" : screen.targetedPlayer?.playerUsername ?? "a radar booster");
                if (screen.targetedPlayer != p) { screen.SwitchRadarTargetAndSync((int)p.playerClientId); yield return new WaitForSeconds(1f); }
                yield return new WaitForSeconds(5f);   // one route a frame, the followed line every 2 s
                var mon = Monitor.Instance;
                bool farFromShip = ship != null && (ship.Value - p.transform.position).magnitude > 12f;
                int wantMon = 1 + fires + (farFromShip ? 1 : 0);
                Check("monitor_lines", mon.LineCount == wantMon, $"{mon.LineCount} lines on the monitor (expected {wantMon}: main to ship, {fires} fire exits{(farFromShip ? ", us to the ship" : "")}): {string.Join(", ", mon.Lines.Where(x => x.Value != null && x.Value.enabled).Select(x => $"{x.Key} {x.Value.positionCount} points"))}");
                // 0.4.1: arrows along the monitor lines, both looks (single v to a door, double v to the ship)
                var (arrowsToDoor, arrowsToShip) = mon.ArrowCounts;
                Check("monitor_arrows", arrowsToDoor > 0 && arrowsToShip > 0, $"{arrowsToDoor} arrows towards a door, {arrowsToShip} towards the ship, at radar size {screen.mapCamera.orthographicSize:F1}");
                var eyes = p.gameplayCamera;
                Check("monitor_only", mon.Layer >= 0 && (eyes.cullingMask & (1 << mon.Layer)) == 0 && (screen.mapCamera.cullingMask & (1 << mon.Layer)) != 0,
                    $"layer {mon.Layer} ({LayerMask.LayerToName(mon.Layer)}): radar camera draws it, your own camera doesn't");
                MapShot(screen.mapCamera, Path.Combine(shots, $"{moon}-0-monitor.png"), 1f);
                MapShot(screen.mapCamera, Path.Combine(shots, $"{moon}-0-monitor-wide.png"), 4f);
                // each place has its own switch
                Plugin.OnScan.Value = false;
                yield return Scan();
                Check("scan_off", tr.LineCount == 0 && mon.LineCount == wantMon, $"scan switched off: {tr.LineCount} scan lines, {mon.LineCount} monitor lines");
                Plugin.OnScan.Value = true;
                Plugin.OnMonitor.Value = false;
                yield return null; yield return null;
                yield return Scan();
                Check("monitor_off", mon.LineCount == 0 && tr.LineCount > 0, $"monitor switched off: {mon.LineCount} monitor lines, {tr.LineCount} scan lines");
                Plugin.OnMonitor.Value = true;
                yield return new WaitForSeconds(life);

                // 2a. how the crew gets the lines (5gx, her answer Q37): Store = only once bought; CompanyRnD without it = free
                var reg = LethalLib.Modules.Unlockables.registeredUnlockables.FirstOrDefault(r => r.unlockable.unlockableName == Unlock.Name);
                Check("store_hidden_when_free", reg != null && reg.disabled, reg == null ? "not registered" : $"disabled={reg.disabled}");
                var u = sor.unlockablesList.unlockables.FirstOrDefault(x => x.unlockableName == Unlock.Name);
                Plugin.UnlockedBy.Value = UnlockBy.Store;
                yield return null; yield return null;
                yield return Scan();
                Check("store_not_bought", tr.LineCount == 0 && mon.LineCount == 0 && reg != null && !reg.disabled && reg.price == Plugin.StorePrice.Value,
                    $"not bought: {tr.LineCount} scan lines, {mon.LineCount} monitor lines, in the store {reg != null && !reg.disabled} at {reg?.price}");
                yield return new WaitForSeconds(life);
                if (u != null) u.hasBeenUnlockedByPlayer = true;
                yield return null; yield return null;
                yield return Scan();
                Check("store_bought", tr.LineCount > 0 && mon.LineCount == wantMon, $"bought: {tr.LineCount} scan lines, {mon.LineCount} monitor lines");
                if (u != null) u.hasBeenUnlockedByPlayer = false;
                yield return new WaitForSeconds(life);
                bool crd = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(Unlock.CrdGuid);
                Plugin.UnlockedBy.Value = UnlockBy.CompanyRnD;
                yield return null; yield return null;
                yield return Scan();
                Check(crd ? "crd_not_researched" : "crd_missing_free", crd ? tr.LineCount == 0 : tr.LineCount > 0, $"{(crd ? "Company R&D installed, not researched" : "no Company R&D")}: {tr.LineCount} scan lines");
                Plugin.UnlockedBy.Value = UnlockBy.Free;
                yield return new WaitForSeconds(life);

                // 2b. every outdoor line switched on, for all three colours in one picture
                Plugin.ShipToFireExits.Value = true; Plugin.YouToMainOutside.Value = true;
                yield return Scan();
                int want = (nearMain ? 1 : 3) + fires;
                Check("outside_all_lines", tr.LineCount == want, $"{tr.LineCount} lines (expected {want}): {Names(tr)}");
                var toMain = tr.LastRoutes.FirstOrDefault(x => x.name == "you to the main entrance").route;
                if (toMain != null) { Face(p, toMain.Corners); yield return new WaitForSeconds(0.4f); }
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"{moon}-1b-outside-all.png"));
                Plugin.ShipToFireExits.Value = false; Plugin.YouToMainOutside.Value = false;
                yield return new WaitForSeconds(life);

                // 3. inside, in through the main entrance, then scan from deep inside: you to the main entrance + on to the ship
                var mainDoor = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(d => d.isEntranceToBuilding && d.entranceId == 0);
                if (mainDoor == null) { Check("inside", false, "no main entrance"); yield break; }
                mainDoor.TeleportPlayer();
                yield return new WaitForSeconds(1.5f);
                Check("entered_main", Doors.LastEnteredId == 0 && p.isInsideFactory, $"last door {Doors.LastEnteredId}, inside {p.isInsideFactory}");
                var ins = GameObject.FindGameObjectsWithTag("AINode").Select(n => n.transform.position).OrderByDescending(v => (v - p.transform.position).sqrMagnitude).ToList();
                if (ins.Count > 0) { p.TeleportPlayer(ins[ins.Count / 3]); p.isInsideFactory = true; }
                yield return new WaitForSeconds(1f);
                yield return Scan();
                var back = tr.LastRoutes.FirstOrDefault(x => x.name == "you to the main entrance").route;
                Check("inside_lines", tr.LineCount == 2 && back != null && tr.LastRoutes.Any(x => x.name == "main entrance to the ship"), $"{tr.LineCount} lines: {Names(tr)}");
                if (back != null) { Face(p, back.Corners); yield return new WaitForSeconds(0.4f); }
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"{moon}-2-inside.png"));
                yield return new WaitForSeconds(life);
                Plugin.YouToEnteredDoor.Value = true;
                yield return Scan();
                Check("inside_entered_door_same", tr.LineCount == 2, $"came in by the main door, so no extra line: {tr.LineCount} lines: {Names(tr)}");
                Plugin.YouToEnteredDoor.Value = false;
                yield return new WaitForSeconds(life);
                Plugin.YouToEveryExit.Value = true;
                yield return Scan();
                Check("inside_every_exit", tr.LineCount == inside.Count + 1, $"{tr.LineCount} lines for {inside.Count} exits + main entrance to the ship: {Names(tr)}");
                Plugin.YouToEveryExit.Value = false;
                yield return new WaitForSeconds(life);

                // back out by the same door, for the smoke test to carry on
                var inDoor = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(d => !d.isEntranceToBuilding && d.entranceId == 0);
                if (inDoor != null) inDoor.TeleportPlayer();
                yield return new WaitForSeconds(1f);
                Check("back_outside", !p.isInsideFactory, "left by the main entrance");
            }

            /// <summary>What the radar camera sees, to a PNG (zoom > 1 widens the view for one frame).</summary>
            static void MapShot(Camera cam, string file, float zoom)
            {
                try
                {
                    var rt = cam.targetTexture;
                    if (rt == null) { Plugin.Log.LogInfo("TL map shot: the radar camera has no texture"); return; }
                    float size = cam.orthographicSize; bool was = cam.enabled;
                    cam.orthographicSize = size * zoom; cam.Render(); cam.orthographicSize = size;
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(file, tex.EncodeToPNG());
                    UnityEngine.Object.Destroy(tex);
                    Plugin.Log.LogInfo($"TL map shot {Path.GetFileName(file)} ({rt.width}x{rt.height}, zoom {zoom})");
                }
                catch (Exception e) { Plugin.Log.LogInfo("TL map shot failed: " + e.Message); }
            }

            /// <summary>Steep moons (her report 2026-12-12): every DotSpacing metres along a line, where 0.3.1's short ray and
            /// the new walking-map snap put a marker, against the real ground there.</summary>
            sealed class GroundTally
            {
                public int N, OldOff, NewOff, Covered, Floating, Buried, Nothing;
                public float OldMax, NewMax;
                public readonly List<(float off, string line, Vector3 at, float shift, bool tail, string what)> Worst = new List<(float, string, Vector3, float, bool, string)>();
            }

            static void GroundCount(List<Vector3> corners, bool partial, string line, GroundTally t)
            {
                int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
                float step = Plugin.DotSpacing.Value, walked = 0f, next = step * 0.5f;
                for (int i = 1; i < corners.Count; i++)
                {
                    Vector3 a = corners[i - 1], b = corners[i];
                    float len = Vector3.Distance(a, b);
                    for (; next <= walked + len; next += step)
                    {
                        var pos = Vector3.Lerp(a, b, len > 0f ? (next - walked) / len : 0f);
                        var o = Trails.OldGround(pos, mask);
                        Trails.Ground(pos, mask, out var g, out _);
                        float eo = Off(o, mask, out _, out _), en = Off(g, mask, out var kind, out var what);
                        if (float.IsNaN(eo) || float.IsNaN(en)) continue;
                        t.N++;
                        if (eo > 0.4f) t.OldOff++;
                        if (TopDown(g, mask) > 0.4f && en <= 0.4f) t.Covered++;
                        if (en > 0.4f)
                        {
                            t.NewOff++;
                            if (kind == 1) t.Floating++; else if (kind == 2) t.Buried++; else t.Nothing++;
                            var shift = new Vector2(g.x - pos.x, g.z - pos.z).magnitude;
                            // the straight bit a partial route ends with (Router: up to 15 m to the door, off the walking map)
                            t.Worst.Add((en, line, g, shift, partial && i == corners.Count - 1, what));
                            if (t.Worst.Count > 8) { t.Worst.Sort((x, y) => y.off.CompareTo(x.off)); t.Worst.RemoveAt(8); }
                        }
                        t.OldMax = Mathf.Max(t.OldMax, eo); t.NewMax = Mathf.Max(t.NewMax, en);
                    }
                    walked += len;
                }
            }

            /// <summary>How far a marker is from the floor it lies on, in the column 3 m above to 3 m below it. 0.4.2: the
            /// nearest floor in that column, not the first one from the top: a marker on the ground under a catwalk, a pipe, the
            /// facility's stairs or the ship's hull was counted as floating by the height of whatever was over it. A floor above
            /// the marker still counts against it when nothing is open between them (the marker is inside a rock or a hill:
            /// a ray up from it hits no underside). kind: 0 on a floor, 1 floating over the nearest floor, 2 buried, 3 nothing.</summary>
            static float Off(Vector3 v, int mask, out int kind, out string what)
            {
                kind = 3; what = "nothing within 3 m";
                var hits = Physics.RaycastAll(new Vector3(v.x, v.y + 3f, v.z), Vector3.down, 6f, mask, QueryTriggerInteraction.Ignore);
                if (hits.Length == 0) return 3f;
                RaycastHit? near = null, above = null;
                foreach (var h in hits)
                {
                    if (near == null || Mathf.Abs(h.point.y - v.y) < Mathf.Abs(near.Value.point.y - v.y)) near = h;
                    if (h.point.y > v.y + 0.4f && (above == null || h.point.y < above.Value.point.y)) above = h;
                }
                if (above != null)
                {
                    float up = above.Value.point.y - v.y;
                    if (!Physics.Raycast(v + Vector3.up * 0.02f, Vector3.up, up + 0.05f, mask, QueryTriggerInteraction.Ignore))
                    { kind = 2; what = "buried under " + Name(above.Value.collider); return up; }
                }
                float d = Mathf.Abs(near.Value.point.y - v.y);
                kind = d > 0.4f ? 1 : 0;
                what = (d > 0.4f ? "over " : "on ") + Name(near.Value.collider) + (above != null ? ", under " + Name(above.Value.collider) : "");
                return d;
            }

            /// <summary>0.4.1's measure: the first floor from 3 m above (kept to count the markers it called floating that lie on a floor under cover).</summary>
            static float TopDown(Vector3 v, int mask) =>
                Physics.Raycast(new Vector3(v.x, v.y + 3f, v.z), Vector3.down, out var hit, 6f, mask, QueryTriggerInteraction.Ignore) ? Mathf.Abs(v.y - hit.point.y) : 3f;

            static string Name(Collider c) => c == null ? "?" : $"{c.name} ({LayerMask.LayerToName(c.gameObject.layer)}{(c.transform.parent != null ? ", in " + c.transform.parent.name : "")})";

            static IEnumerator Scan()
            {
                HUDManager.Instance.playerPingingScan = 0.3f;
                // routes are worked out one per frame; then the dots run out in half a second
                for (int i = 0; i < 40 && !Trails.Instance.Showing; i++) yield return null;
                yield return new WaitForSeconds(0.9f);
            }

            static string Names(Trails tr) => string.Join("; ", tr.LastRoutes.Select(x => $"{x.name} {x.route.Length:F0} m"));

            static string Hex(Material m)
            {
                if (m == null) return "none";
                var c = m.HasProperty("_UnlitColor") ? m.GetColor("_UnlitColor") : m.color;
                float max = Mathf.Max(c.r, c.g, c.b, 0.0001f);
                return ColorUtility.ToHtmlStringRGB(new Color(c.r / max, c.g / max, c.b / max));
            }

            /// <summary>A spot to stand on for the outside scan: not in a hazard, and head not in water (0.1.1's first March
            /// run teleported into the lake and drowned there).</summary>
            static bool Dry(Vector3 v, HazardSet hz)
            {
                if (hz.HitAt(v) >= 0) return false;
                foreach (var q in UnityEngine.Object.FindObjectsOfType<QuicksandTrigger>())
                {
                    var c = q.GetComponent<Collider>();
                    if (c != null && (c.bounds.Contains(v + Vector3.up * 0.3f) || c.bounds.Contains(v + Vector3.up * 1.6f))) return false;
                }
                return true;
            }

            /// <summary>Which channel is strongest: 0 red, 1 green, 2 blue.</summary>
            static int Top(Material m)
            {
                if (m == null) return -1;
                var c = m.HasProperty("_UnlitColor") ? m.GetColor("_UnlitColor") : m.color;
                return c.g >= c.r && c.g >= c.b ? 1 : c.b >= c.r ? 2 : 0;
            }

            static void Face(GameNetcodeStuff.PlayerControllerB p, List<Vector3> corners)
            {
                // look along the line, at a point about 8 m ahead of the nearest part
                int near = 0; float best = float.MaxValue;
                for (int i = 0; i < corners.Count; i++) { float d = (corners[i] - p.transform.position).sqrMagnitude; if (d < best) { best = d; near = i; } }
                Vector3 to = corners[corners.Count - 1]; float walked = 0f;
                for (int i = near + 1; i < corners.Count; i++) { walked += Vector3.Distance(corners[i - 1], corners[i]); if (walked >= 8f) { to = corners[i]; break; } }
                var dir = to - p.transform.position; dir.y = 0;
                if (dir.sqrMagnitude > 0.01f) p.transform.rotation = Quaternion.LookRotation(dir);
                p.cameraUp = 25f;
                p.gameplayCamera.transform.localEulerAngles = new Vector3(25f, 0f, 0f);
            }
        }
    }
}
#endif
