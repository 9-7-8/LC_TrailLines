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
    /// with the plain NavMesh path; then scans in the ship, outside at the spot with the most hazard on the plain path,
    /// and inside the facility (entered by the main door), checking the right lines, colours and fade, with screenshots.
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
                        plainHaz += ph; routeHaz += r.HazardMeters; plainLen += pl; routeLen += r.Length;
                        maxMs = Math.Max(maxMs, r.Ms); sumMs += r.Ms;
                        if (r.HazardMeters > ph + 0.5f) worse++;
                        if (name == "main" && s != starts[0] && ph - r.HazardMeters > worstGain) { worstGain = ph - r.HazardMeters; worst = s; }
                        Plugin.Log.LogInfo($"TL route {name} from ({s.x:F0},{s.z:F0}): plain {pl:F0} m / {ph:F1} m in hazards -> line {r.Length:F0} m / {r.HazardMeters:F1} m, " +
                            $"{r.Detours} detours, {r.Unavoidable} unavoidable, {r.PathQueries} queries, {r.Ms:F1} ms{(r.Partial ? ", partial" : "")}");
                    }
                Fact("plain_in_hazards_by_kind", string.Join(", ", perKind.Select(kv => $"{kv.Key} {kv.Value:F0} m")));
                Fact("routes", $"{routes} routed, {noRoute} without a NavMesh path");
                Fact("in_hazard_m", $"plain {plainHaz:F1} -> lines {routeHaz:F1}");
                Fact("length_m", $"plain {plainLen:F0} -> lines {routeLen:F0} (+{(plainLen > 0 ? (routeLen / plainLen - 1) * 100 : 0):F0}%)");
                Fact("ms", $"avg {(routes > 0 ? sumMs / routes : 0):F1}, max {maxMs:F1}");
                Check("routes_found", routes > 0, $"{routes} routes");
                Check("never_worse", worse == 0, $"{worse} lines nearer hazards than the plain path");
                Check("fast_enough", maxMs < 120, $"slowest line {maxMs:F0} ms (one line per frame)");

                string shots = Path.Combine(Paths.BepInExRootPath, "traillines-shots");
                Directory.CreateDirectory(shots);
                float life = 0.5f + Plugin.ShowSeconds.Value + Plugin.FadeSeconds.Value;

                // 1. in the ship: ship to the main entrance and to each fire exit
                p.TeleportPlayer(sor.playerSpawnPositions[0].position);
                p.isInHangarShipRoom = true; p.isInsideFactory = false;
                yield return new WaitForSeconds(1f);
                yield return Scan();
                Check("ship_lines", tr.LineCount == 1 + fires, $"{tr.LineCount} lines (expected main + {fires} fire exits): {Names(tr)}");
                var mm = tr.MaterialFor(DoorKind.Main);
                Fact("dot_material", mm == null ? "none" : $"{mm.shader.name}, queue {mm.renderQueue}, transparent {mm.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")}, fog {mm.IsKeywordEnabled("_ENABLE_FOG_ON_TRANSPARENT")}");
                Check("colours", Hex(tr.MaterialFor(DoorKind.Main)) != Hex(tr.MaterialFor(DoorKind.Fire)), $"main {Hex(tr.MaterialFor(DoorKind.Main))}, fire {Hex(tr.MaterialFor(DoorKind.Fire))}");

                // 2. outside, where the plain path meets the most hazard
                p.TeleportPlayer(worst);
                p.isInElevator = false; p.isInHangarShipRoom = false; p.isInsideFactory = false;
                yield return new WaitForSeconds(life + 0.5f);
                Check("faded", tr.LineCount == 0 && tr.ActiveDots == 0, "nothing left once the show and fade time is over");
                yield return Scan();
                var mine = tr.LastRoutes.FirstOrDefault(x => x.name == "you to the main entrance").route;
                Check("outside_lines", tr.LineCount == 2 + fires && mine != null, $"{tr.LineCount} lines: {Names(tr)}");
                if (mine != null) { Face(p, mine.Corners); yield return new WaitForSeconds(0.4f); }
                Check("dots_drawn", tr.ActiveDots > 20, $"{tr.ActiveDots} dots lit");
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"{moon}-1-outside.png"));
                yield return new WaitForSeconds(life);

                // 3. inside, in through the main entrance, then scan from deep inside
                var mainDoor = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(d => d.isEntranceToBuilding && d.entranceId == 0);
                if (mainDoor == null) { Check("inside", false, "no main entrance"); yield break; }
                mainDoor.TeleportPlayer();
                yield return new WaitForSeconds(1.5f);
                Check("entered_main", Doors.LastEnteredId == 0 && p.isInsideFactory, $"last door {Doors.LastEnteredId}, inside {p.isInsideFactory}");
                var ins = GameObject.FindGameObjectsWithTag("AINode").Select(n => n.transform.position).OrderByDescending(v => (v - p.transform.position).sqrMagnitude).ToList();
                if (ins.Count > 0) { p.TeleportPlayer(ins[ins.Count / 3]); p.isInsideFactory = true; }
                yield return new WaitForSeconds(1f);
                yield return Scan();
                var back = tr.LastRoutes.FirstOrDefault().route;
                Check("inside_entered_door", tr.LineCount == 1 && tr.LastRoutes[0].name == "you to the door you came in", $"{tr.LineCount} lines: {Names(tr)}");
                if (back != null) { Face(p, back.Corners); yield return new WaitForSeconds(0.4f); }
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"{moon}-2-inside.png"));
                yield return new WaitForSeconds(life);
                Plugin.YouToEveryExit.Value = true;
                yield return Scan();
                Check("inside_every_exit", tr.LineCount == inside.Count, $"{tr.LineCount} lines for {inside.Count} exits: {Names(tr)}");
                Plugin.YouToEveryExit.Value = false;
                yield return new WaitForSeconds(life);

                // back out by the same door, for the smoke test to carry on
                var inDoor = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(d => !d.isEntranceToBuilding && d.entranceId == 0);
                if (inDoor != null) inDoor.TeleportPlayer();
                yield return new WaitForSeconds(1f);
                Check("back_outside", !p.isInsideFactory, "left by the main entrance");
            }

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
