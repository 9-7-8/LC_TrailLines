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

        static int facts, fails, voids;
        static bool deathSeen;
        static void Fact(string key, object value) { facts++; Plugin.Log.LogInfo($"TL FACT {key} = {value}"); }
        /// <summary>0.4.6: a dead player gets no lines (Trails clears them and ignores scans), so a check made while dead says
        /// nothing about Trail Lines: it is logged as VOID, not FAIL (the 0.4.5 run: a spark tower killed the player at the
        /// outside spot and nine checks failed for that alone).</summary>
        static void Check(string key, bool ok, string detail)
        {
            var p = GameNetworkManager.Instance?.localPlayerController;
            if (p != null && p.isPlayerDead)
            {
                if (!deathSeen)
                {
                    deathSeen = true;
                    var at = p.placeOfDeath;
                    Fact("player_died", $"dead before {key} (cause {p.causeOfDeath}, at ({at.x:F0},{at.y:F0},{at.z:F0})); the checks from here on are void");
                }
                voids++;
                Plugin.Log.LogInfo($"TL VOID {key}: the player is dead ({(ok ? "would pass" : "would fail")}: {detail})");
                return;
            }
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
                // 0.4.6: nothing on the moon may kill the player while the test runs (StartOfRound.allowLocalPlayerDeath, the
                // game's own switch, read by PlayerControllerB.AllowPlayerDeath for KillPlayer and DamagePlayer); put back after
                var sorNow = StartOfRound.Instance;
                bool allowDeath = sorNow.allowLocalPlayerDeath;
                sorNow.allowLocalPlayerDeath = false;
                Fact("player_kept_alive", $"for the test (deaths were {(allowDeath ? "on" : "off")} before)");
                // 0.5.0: the test starts from 0.4.x's default lines, each set to Enabled, the rest Disabled; put back after
                var modes = Shop.All.Select(d => d.Mode.Value).ToList();
                foreach (var d in Shop.All) d.Mode.Value = LineAccess.Disabled;
                Line(Route.MainToShip, false, LineAccess.Enabled); Line(Route.PlayerToShip, false, LineAccess.Enabled);
                Line(Route.PlayerToMain, true, LineAccess.Enabled);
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
                if (StartOfRound.Instance != null) StartOfRound.Instance.allowLocalPlayerDeath = allowDeath;
                for (int i = 0; i < modes.Count; i++) { Shop.All[i].Mode.Value = modes[i]; Shop.SetBought(Shop.All[i], false); }
                Plugin.Log.LogInfo($"TL RESULT {(fails > 0 ? "FAILED" : voids > 0 ? "VOID" : "PASSED")}: {fails} failed checks, {voids} void (player dead), {facts} facts");
            }

            static void Line(Route r, bool inside, LineAccess m) => Shop.Get(r, inside).Mode.Value = m;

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
                MainEntranceFacts(outside, ship);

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
                var finishes = new Dictionary<string, int>(); int shortOnes = 0; var shortList = new List<string>(); float gapMax = 0f;
                var perKind = new Dictionary<HazardKind, float>();
                var raw = new NavMeshPath();
                var mainAt = outside.Where(d => d.Kind == DoorKind.Main).Select(d => (Vector3?)d.Position).FirstOrDefault();
                bool FarFromBoth(Vector3 v) => (ship == null || (v - ship.Value).magnitude > 25f) && (mainAt == null || (v - mainAt.Value).magnitude > 25f);
                var cands = new List<(Vector3 at, float gain)>();   // 0.6.5: picked after the sweep, see Standing
                Vector3 worst = p.transform.position; float worstGain = -1f;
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
                        // 0.4.3: a partial route is finished off the walking map; compare it with the game's own paths over the same walked pieces
                        if (r.Partial) { pl = r.PlainLength; ph = r.PlainHazardMeters; finishes.TryGetValue(r.Finish, out var fc); finishes[r.Finish] = fc + 1; gapMax = Mathf.Max(gapMax, r.GapMeters); }
                        if (r.Partial && r.Finish == "short") { shortOnes++; if (shortList.Count < 5) shortList.Add($"{name} from ({s.x:F0},{s.y:F0},{s.z:F0}): {r.Length:F0} m, ends {(r.Corners[r.Corners.Count - 1] - t).magnitude:F1} m from the target ({r.Why})"); }
                        routes++;
                        GroundCount(r.Corners, r.Gaps, $"{name} from ({s.x:F0},{s.z:F0})", gt);
                        plainHaz += ph; routeHaz += r.HazardMeters; plainLen += pl; routeLen += r.Length;
                        maxMs = Math.Max(maxMs, r.Ms); sumMs += r.Ms;
                        if (r.HazardMeters > ph + 0.5f) worse++;
                        // 0.6.4: the outside checks expect you to the ship, which is left out within 20 m of the ship (and near the
                        // main entrance): only spots more than 25 m from both are picked. On Vow 0.6.3's changed ground (the steep
                        // stretches it finds) moved the pick, and the spot it took had no you-to-the-ship line.
                        if (name == "main" && s != starts[0] && Dry(s, hz)) cands.Add((s, ph - r.HazardMeters));
                        Plugin.Log.LogInfo($"TL route {name} from ({s.x:F0},{s.z:F0}): plain {pl:F0} m / {ph:F1} m in hazards -> line {r.Length:F0} m / {r.HazardMeters:F1} m, " +
                            $"{r.Detours} detours, {r.Unavoidable} unavoidable, {r.PathQueries} queries, {r.Ms:F1} ms" +
                            (r.Partial ? $", partial: finished {r.Finish}, {r.GapMeters:F1} m straight, ends {(r.Corners[r.Corners.Count - 1] - t).magnitude:F1} m from the target ({r.Why})" : ""));
                    }
                Fact("plain_in_hazards_by_kind", string.Join(", ", perKind.Select(kv => $"{kv.Key} {kv.Value:F0} m")));
                Fact("routes", $"{routes} routed, {noRoute} without a NavMesh path");
                Fact("partial_routes", finishes.Count == 0 ? "none" : string.Join(", ", finishes.Select(kv => $"{kv.Value} finished {kv.Key}")) + $"; longest straight bit {gapMax:F1} m");
                Fact("steep_slopes", $"{hz.Count(HazardKind.Steep)} very steep stretches found (steeper than {Plugin.SteepAngle.Value:F0} degrees)");
                Fact("in_hazard_m", $"plain {plainHaz:F1} -> lines {routeHaz:F1}");
                Fact("length_m", $"plain {plainLen:F0} -> lines {routeLen:F0} (+{(plainLen > 0 ? (routeLen / plainLen - 1) * 100 : 0):F0}%)");
                Fact("ms", $"avg {(routes > 0 ? sumMs / routes : 0):F1}, max {maxMs:F1}");
                Fact("ground", $"{gt.N} marker spots on the swept lines; more than 0.4 m off the ground: 0.3.1's ray {gt.OldOff} (worst {gt.OldMax:F1} m), now {gt.NewOff} (worst {gt.NewMax:F1} m): " +
                    $"{gt.Floating} floating, {gt.Buried} buried, {gt.Nothing} with no floor within 3 m; {gt.Covered} on a floor under something (0.4.1's check counted those as off); " +
                    $"{gt.GapDots} more on straight bits off the walking map, not counted; {gt.Moved} moved off a walking-map spot inside something solid, {gt.Skipped} left out (no spot near them outside it)");
                foreach (var w in gt.Worst.OrderByDescending(x => x.off))
                    Plugin.Log.LogInfo($"TL ground worst: {w.off:F2} m off at ({w.at.x:F1},{w.at.y:F1},{w.at.z:F1}) on {w.line}{(w.lines > 1 ? $" and {w.lines - 1} more lines" : "")}, moved {w.shift:F1} m sideways from the line: {w.what}");
                Check("on_the_ground", gt.NewOff <= gt.OldOff && gt.NewOff <= Math.Max(2, gt.N / 100), $"{gt.NewOff} of {gt.N} markers off the ground (0.3.1: {gt.OldOff}): " +
                    $"{gt.Floating} floating, {gt.Buried} buried, {gt.Nothing} with no floor within 3 m; most: " +
                    string.Join(", ", gt.OffBy.OrderByDescending(kv => kv.Value).Take(6).Select(kv => $"{kv.Key} {kv.Value}")));
                Check("routes_found", routes > 0, $"{routes} routes");
                Check("routes_reach", shortOnes == 0, $"{shortOnes} routes stop where the walking map ends, short of their door or the ship" + (shortList.Count > 0 ? ": " + string.Join("; ", shortList) : ""));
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
                // 0.6.5: the spot must be somewhere to stand. On Vow 0.6.4 took an AI node at y -1.0 over the ravine and the
                // player fell 37 m. Tried in order of hazard saved (then the other sweep starts): more than 25 m from the
                // ship and the main entrance, on the walking map within 2 m, a whole path from the ship, ground within 1 m
                // under it, not on the collapsing bridge (BridgeTrigger), and dry.
                var tried = new List<string>();
                bool picked = false;
                foreach (var (at, gain) in cands.OrderByDescending(c => c.gain).Concat(starts.Skip(1).Select(v => (v, -1f))))
                {
                    if (!FarFromBoth(at)) continue;
                    if (!Standing(at, ship, hz, out var stand, out var why)) { if (tried.Count < 6) tried.Add($"({at.x:F0},{at.y:F0},{at.z:F0}) {why}"); continue; }
                    worst = stand; worstGain = gain; picked = true; break;
                }
                Fact("test_spot_rejected", tried.Count == 0 ? "none" : string.Join("; ", tried));
                Check("test_spot_found", picked, picked ? "a spot to stand on, 25 m from the ship and the main entrance" : "no sweep start is somewhere to stand 25 m from the ship and the main entrance");
                Fact("test_spot", $"({worst.x:F1},{worst.y:F1},{worst.z:F1}): {(ship != null ? (worst - ship.Value).magnitude : -1f):F0} m from the ship, {(mainAt != null ? (worst - mainAt.Value).magnitude : -1f):F0} m from the main entrance, {worstGain:F1} m less hazard on its line" + (FarFromBoth(worst) ? "" : " (no spot 25 m from both)"));
                p.TeleportPlayer(worst);
                p.isInElevator = false; p.isInHangarShipRoom = false; p.isInsideFactory = false;
                yield return new WaitForSeconds(life + 0.5f);
                // 0.6.5: still there? (a fall or a push shows here, not as missing lines later)
                float drift = (p.transform.position - worst).magnitude;
                Check("test_spot_stable", drift <= 2f, drift <= 2f ? $"{drift:F1} m from the spot after {life + 0.5f:F1} s"
                    : $"test spot not stable: the player moved {drift:F1} m, to ({p.transform.position.x:F1},{p.transform.position.y:F1},{p.transform.position.z:F1})");
                Check("faded", tr.LineCount == 0 && tr.ActiveDots == 0, "nothing left once the show and fade time is over");
                var mainOut = outside.FirstOrDefault(d => d.Kind == DoorKind.Main);
                bool nearMain = (mainOut.Position - p.transform.position).magnitude < 20f;
                yield return Scan();
                var toShip = tr.LastRoutes.FirstOrDefault(x => x.name == "you to the ship").route;
                Fact("you_now", $"({p.transform.position.x:F1},{p.transform.position.y:F1},{p.transform.position.z:F1}), {(ship != null ? (p.transform.position - ship.Value).magnitude : -1f):F0} m from the ship, in the ship room {p.isInHangarShipRoom}; left out: {(tr.LeftOut.Count == 0 ? "nothing" : string.Join("; ", tr.LeftOut))}");
                Check("outside_lines", nearMain ? tr.LineCount == 1 : tr.LineCount == 2 && toShip != null, $"{tr.LineCount} lines{(nearMain ? " (at the main entrance)" : "")}: {Names(tr)}; left out: {(tr.LeftOut.Count == 0 ? "nothing" : string.Join("; ", tr.LeftOut))}");
                if (toShip != null) { Face(p, toShip.Corners); yield return new WaitForSeconds(0.4f); }
                Check("dots_drawn", tr.ActiveDots > 20, $"{tr.ActiveDots} dots lit");
                var mainShip = tr.LastRoutes.FirstOrDefault(x => x.name == "main entrance to the ship").route;
                if (mainShip != null) Fact("main_to_ship", $"{mainShip.Length:F0} m, {(mainShip.Partial ? $"partial, finished {mainShip.Finish}, {mainShip.GapMeters:F1} m straight ({mainShip.Why})" : "complete")}");
                yield return FixedShot(Path.Combine(shots, $"{moon}-1-outside.png"), "outside");
                yield return new WaitForSeconds(life);

                // 2a. the ship's monitor (0.2.0): main entrance to the ship, the ship to each fire exit, and the followed player (us) to the ship
                // 0.6.1: since 0.5.0 a fire exit's monitor line goes with an outside Ship -> Fire exits or Fire exits -> Ship line
                // the crew has; the test's start lines leave both off, so Ship -> Fire exits is switched on for the monitor checks
                Line(Route.ShipToFire, false, LineAccess.Enabled);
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

                // 2a. the store (0.5.0): a Store line isn't drawn until bought, is listed in the store, and goes when bought
                var sm = Shop.Get(Route.ShipToMain, false);
                Line(Route.MainToShip, false, LineAccess.Store);
                Line(Route.ShipToMain, false, LineAccess.Store);
                yield return null; yield return null;
                string page;
                try { var term = UnityEngine.Object.FindObjectOfType<Terminal>(); page = term.TextPostProcess("[buyableItemsList]", ScriptableObject.CreateInstance<TerminalNode>()); }
                catch (Exception e) { page = "store page failed: " + e.Message; }
                bool listed = Shop.ForSale(sm) && page.Contains($"* {sm.Name}  //  Price: ${Shop.Price(sm)}");
                var typed = Shop.Typed("buy ship to main outside");
                Check("store_typed", typed != null && typed.Value.route == Route.ShipToMain && typed.Value.inside == false
                    && Shop.Typed("ship -> main entrance (inside)")?.inside == true && Shop.Typed("buy shovel") == null
                    && Shop.Typed("player to drop ship")?.route == Route.PlayerToDropship && Shop.Typed("dropship -> ship")?.route == Route.DropshipToShip
                    && Shop.Get(Route.ShipToMain, true) == null && Shop.All.Count == 12 && Shop.Typed("moons") == null,
                    $"typed names: {typed}");
                // 0.6.9: back on the test spot first. The smoke test (or a monster) can have moved the player since
                // test_spot_stable, and a player near the ship or off the walking map has no "you to ..." line
                // (1 failed run in 4 on Vow with 0.6.8). The 2.5 s also lets the monitor redraw after a setting change (0.6.1).
                string moved1 = BackOnSpot(p, worst);
                yield return new WaitForSeconds(2.5f);
                yield return Scan();
                Check("store_not_bought", listed && !tr.LastRoutes.Any(x => x.name.Contains("main entrance")) && mon.LineCount == wantMon - 1,
                    $"not bought: for sale {listed}, {tr.LineCount} scan lines ({Names(tr)}), {mon.LineCount} monitor lines; {moved1}; left out: {(tr.LeftOut.Count == 0 ? "nothing" : string.Join("; ", tr.LeftOut))}; store page: {page.Replace("\n", " | ")}");
                yield return new WaitForSeconds(life);
                Shop.SetBought(sm, true);
                yield return null; yield return null;
                yield return new WaitForSeconds(3f);
                yield return Scan();
                Check("store_bought_one_way", tr.LastRoutes.Any(x => x.name == "ship to the main entrance") && !Shop.ForSale(sm) && mon.LineCount == wantMon,
                    $"Ship -> Main entrance bought: {Names(tr)}, {mon.LineCount} monitor lines");
                Shop.SetBought(sm, false);
                Line(Route.ShipToMain, false, LineAccess.Disabled); Line(Route.MainToShip, false, LineAccess.Enabled);
                Line(Route.ShipToFire, false, LineAccess.Disabled);
                yield return new WaitForSeconds(life);

                // 2b. every outdoor line switched on, for all three colours in one picture
                Line(Route.ShipToFire, false, LineAccess.Enabled); Line(Route.PlayerToMain, false, LineAccess.Enabled);
                string moved2 = BackOnSpot(p, worst);
                yield return new WaitForSeconds(1f);
                yield return Scan();
                int want = (nearMain ? 1 : 3) + fires;
                Check("outside_all_lines", tr.LineCount == want, $"{tr.LineCount} lines (expected {want}): {Names(tr)}; {moved2}; left out: {(tr.LeftOut.Count == 0 ? "nothing" : string.Join("; ", tr.LeftOut))}");
                var toMain = tr.LastRoutes.FirstOrDefault(x => x.name == "you to the main entrance").route;
                if (toMain != null) { Face(p, toMain.Corners); yield return new WaitForSeconds(0.4f); }
                yield return FixedShot(Path.Combine(shots, $"{moon}-1b-outside-all.png"), "outside_all");
                Line(Route.ShipToFire, false, LineAccess.Disabled); Line(Route.PlayerToMain, false, LineAccess.Disabled);
                yield return new WaitForSeconds(life);

                // 2c. 0.6.0: the dropship's landing spot (on moons that have one): ship <-> dropship both ways, and you to it
                var dropSpot = Doors.DropshipSpot();
                Fact("dropship_spot", dropSpot == null ? "none on this moon" : $"{dropSpot.Value:F1}, {Doors.DropshipSnap}");
                Line(Route.ShipToDropship, false, LineAccess.Enabled); Line(Route.DropshipToShip, false, LineAccess.Enabled); Line(Route.PlayerToDropship, false, LineAccess.Enabled);
                yield return Scan();
                bool dropOk = dropSpot == null ? !tr.LastRoutes.Any(x => x.name.Contains("dropship"))
                    : tr.LastRoutes.Any(x => x.name == "ship to the dropship");
                if (dropSpot != null && ship != null)
                {
                    var dr = Router.Route(ship.Value, dropSpot.Value, HazardSet.Collect(Plugin.HazardMargin.Value), Plugin.MaxDetour.Value);
                    Fact("dropship_route", dr == null ? "none: " + Router.LastFail : $"{dr.Length:F0} m{(dr.Partial ? $", partial, finished {dr.Finish} ({dr.Why})" : "")}");
                }
                Check("dropship_lines", dropOk, $"dropship at {dropSpot}: {Names(tr)}");
                Line(Route.ShipToDropship, false, LineAccess.Disabled); Line(Route.DropshipToShip, false, LineAccess.Disabled); Line(Route.PlayerToDropship, false, LineAccess.Disabled);
                yield return new WaitForSeconds(life);

                // 3. inside, in through the main entrance, then scan from deep inside: you to the main entrance (0.6.0: no ship lines inside)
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
                Check("inside_lines", tr.LineCount == 1 && back != null, $"{tr.LineCount} lines: {Names(tr)}");
                if (back != null) { Face(p, back.Corners); yield return new WaitForSeconds(0.4f); }
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"{moon}-2-inside.png"));
                yield return new WaitForSeconds(life);
                Line(Route.PlayerToFire, true, LineAccess.Enabled);
                yield return Scan();
                Check("inside_every_exit", tr.LineCount == inside.Count, $"{tr.LineCount} lines for {inside.Count} exits: {Names(tr)}");
                Line(Route.PlayerToFire, true, LineAccess.Disabled);
                yield return new WaitForSeconds(life);

                // back out by the same door, for the smoke test to carry on
                var inDoor = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(d => !d.isEntranceToBuilding && d.entranceId == 0);
                if (inDoor != null) inDoor.TeleportPlayer();
                yield return new WaitForSeconds(1f);
                Check("back_outside", !p.isInsideFactory, "left by the main entrance");
            }

            /// <summary>0.4.3: why a route to the main entrance can come back partial (0.4.1, Experimentation in the full pack:
            /// all 22 were, and the main entrance to the ship was 25 m). Where the door's spot is against the walking map and the
            /// colliders, and the links that could join its piece to the rest.</summary>
            static void MainEntranceFacts(List<Spot> outside, Vector3? ship)
            {
                var main = outside.FirstOrDefault(d => d.Kind == DoorKind.Main);
                if (outside.All(d => d.Kind != DoorKind.Main)) { Fact("main_entrance", "none outside"); return; }
                Vector3 e = main.Position;
                int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
                string snap = NavMesh.SamplePosition(e, out var nh, 6f, NavMesh.AllAreas)
                    ? $"walking map {(nh.position - e).magnitude:F1} m away (height {nh.position.y - e.y:+0.0;-0.0}, area {AreaOf(nh.mask)})" : "no walking map within 6 m";
                var inCols = Physics.OverlapSphere(e + Vector3.up * 0.5f, 0.3f, mask, QueryTriggerInteraction.Ignore);
                string floor = Physics.Raycast(e + Vector3.up * 0.5f, Vector3.down, out var fh, 3f, mask, QueryTriggerInteraction.Ignore) ? $"{e.y - fh.point.y:F2} m over {Name(fh.collider)}" : "no floor within 2.5 m under it";
                int links = 0, near = 0, nearOn = 0;
                foreach (var l in UnityEngine.Object.FindObjectsOfType<OffMeshLink>())
                {
                    links++;
                    var a = l.startTransform != null ? l.startTransform.position : l.transform.position;
                    var b = l.endTransform != null ? l.endTransform.position : l.transform.position;
                    if ((a - e).magnitude < 40f || (b - e).magnitude < 40f) { near++; if (l.activated) nearOn++; }
                }
                var pkgLink = Type.GetType("Unity.AI.Navigation.NavMeshLink, Unity.AI.Navigation");
                int pkgLinks = pkgLink != null ? UnityEngine.Object.FindObjectsOfType(pkgLink).Length : -1;
                string piece = "";
                if (ship != null && NavMesh.SamplePosition(e, out var d0, 6f, NavMesh.AllAreas) && NavMesh.SamplePosition(ship.Value, out var s0, 6f, NavMesh.AllAreas))
                {
                    var path = new NavMeshPath();
                    NavMesh.CalculatePath(d0.position, s0.position, NavMesh.AllAreas, path);
                    float len = 0f; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    var end = path.corners.Length > 0 ? path.corners[path.corners.Length - 1] : d0.position;
                    piece = $"; door to ship on the walking map: {path.status}, {len:F0} m, stops {(end - s0.position).magnitude:F0} m from the ship at ({end.x:F0},{end.y:F0},{end.z:F0})";
                }
                Fact("main_entrance", $"at ({e.x:F1},{e.y:F1},{e.z:F1}): {snap}; {floor}; inside {(inCols.Length == 0 ? "no collider" : string.Join(", ", inCols.Select(Name)))}; " +
                    $"off-mesh links {links} ({near} within 40 m, {nearOn} of them on), NavMeshLinks {(pkgLinks < 0 ? "not in this game" : pkgLinks.ToString())}{piece}");
            }

            static string AreaOf(int areaMask) { for (int i = 0; i < 32; i++) if ((areaMask & (1 << i)) != 0) return i.ToString(); return "?"; }

            /// <summary>0.4.3: the outside picture from a fixed spot (0.4.1's, through your own eyes, came out black apart from
            /// the HUD on Experimentation in the full pack): a camera of its own about 12 m above and 14 m behind the ship,
            /// looking at the main entrance, with your camera's culling, clip planes and HDRP settings (volumes, post), rendering
            /// into its own texture, so no HUD and no screen fade. Waits until the picture isn't black (up to 3 s). Logs where it
            /// stood, what it looked at, the average brightness, and your own camera's for comparison.</summary>
            static IEnumerator FixedShot(string file, string what)
            {
                var sor = StartOfRound.Instance;
                var eyes = GameNetworkManager.Instance.localPlayerController.gameplayCamera;
                var mains = Doors.Get(outside: true).Where(d => d.Kind == DoorKind.Main).ToList();
                if (mains.Count == 0 || eyes == null) { Fact("shot_" + what, "no main entrance or no camera"); yield break; }
                Vector3 shipAt = sor.elevatorTransform != null ? sor.elevatorTransform.position : Doors.ShipDoor() ?? eyes.transform.position;
                Vector3 target = mains[0].Position + Vector3.up;
                var away = target - shipAt; away.y = 0f;
                away = away.sqrMagnitude > 1f ? away.normalized : Vector3.forward;
                Vector3 at = shipAt - away * 14f + Vector3.up * 12f;

                var go = new GameObject("TrailLines test camera");
                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { name = "TrailLines test shot" };
                rt.Create();
                try
                {
                    var cam = go.AddComponent<Camera>();
                    cam.CopyFrom(eyes);   // also copies the transform and target, set below
                    var hdEyes = eyes.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                    var hd = go.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                    if (hd == null) hd = go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                    if (hdEyes != null) hdEyes.CopyTo(hd);
                    go.transform.position = at;
                    go.transform.LookAt(target);
                    cam.farClipPlane = Mathf.Max(cam.farClipPlane, (target - at).magnitude + 60f);
                    cam.aspect = 16f / 9f;
                    cam.targetTexture = rt;
                    cam.enabled = true;
                    Trails.TestEye = go.transform;
                    float avg = 0f, peak = 0f; int tries = 0;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    // a fresh camera's exposure needs a few frames; a black frame waits and tries again
                    for (float t0 = Time.time; ;)
                    {
                        yield return new WaitForSeconds(tries == 0 ? 0.6f : 0.5f);
                        yield return new WaitForEndOfFrame();
                        tries++;
                        (avg, peak) = Read(rt, tex);
                        if (avg >= 0.02f || Time.time - t0 > 3f) break;
                    }
                    File.WriteAllBytes(file, tex.EncodeToPNG());
                    UnityEngine.Object.Destroy(tex);
                    var (eyeAvg, _) = eyes.targetTexture != null ? Read(eyes.targetTexture, null) : (-1f, -1f);
                    bool black = avg < 0.02f;
                    Fact("shot_" + what, $"{Path.GetFileName(file)} from ({at.x:F1},{at.y:F1},{at.z:F1}) looking at the main entrance ({target.x:F1},{target.y:F1},{target.z:F1}), " +
                        $"{(target - at).magnitude:F0} m; average brightness {avg:F3} (brightest {peak:F2}) after {tries} tries: {(black ? "BLACK" : "not black")}; " +
                        $"{Trails.Instance.ActiveDots} markers lit; your own camera's picture {(eyeAvg < 0 ? "has no texture" : eyeAvg.ToString("F3"))} " +
                        $"(at {eyes.transform.position.x:F0},{eyes.transform.position.y:F0},{eyes.transform.position.z:F0}, on {eyes.enabled})");
                    Check("shot_" + what + "_not_black", !black, $"average brightness {avg:F3}");
                }
                finally
                {
                    Trails.TestEye = null;
                    UnityEngine.Object.Destroy(go);
                    rt.Release();
                    UnityEngine.Object.Destroy(rt);
                }
            }

            /// <summary>Average and brightest luminance (0 to 1) of a render texture; into tex when given.</summary>
            static (float avg, float peak) Read(RenderTexture rt, Texture2D tex)
            {
                bool own = tex == null;
                if (own) tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                var px = tex.GetPixels32();
                double sum = 0; float peak = 0f;
                for (int i = 0; i < px.Length; i += 7)
                {
                    float l = (0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b) / 255f;
                    sum += l; if (l > peak) peak = l;
                }
                if (own) UnityEngine.Object.Destroy(tex);
                return ((float)(sum / Math.Max(1, (px.Length + 6) / 7)), peak);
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
                public int N, OldOff, NewOff, Covered, Floating, Buried, Nothing, GapDots, Moved, Skipped;
                public float OldMax, NewMax;
                /// <summary>0.6.2: markers off the ground by what they are over or under ("over Terrain", "buried under Rock (3)"), for the check's line.</summary>
                public readonly Dictionary<string, int> OffBy = new Dictionary<string, int>();
                /// <summary>0.4.4: one entry per spot (within 0.5 m), with how many lines have a marker there.</summary>
                public readonly List<(float off, string line, Vector3 at, float shift, string what, int lines)> Worst = new List<(float, string, Vector3, float, string, int)>();
                public void AddWorst(float off, string line, Vector3 at, float shift, string what)
                {
                    int i = Worst.FindIndex(w => (w.at - at).sqrMagnitude < 0.25f);
                    if (i >= 0) { var w = Worst[i]; Worst[i] = off > w.off ? (off, line, at, shift, what, w.lines + 1) : (w.off, w.line, w.at, w.shift, w.what, w.lines + 1); return; }
                    Worst.Add((off, line, at, shift, what, 1));
                    if (Worst.Count > 8) { Worst.Sort((x, y) => y.off.CompareTo(x.off)); Worst.RemoveAt(8); }
                }
            }

            static void GroundCount(List<Vector3> corners, HashSet<int> gaps, string line, GroundTally t)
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
                        if (gaps.Contains(i)) { t.GapDots++; continue; }   // 0.4.3: off the walking map on purpose (stairs, a gap)
                        var o = Trails.OldGround(pos, mask);
                        int moved = Trails.InsideMoved;
                        Trails.Ground(pos, mask, out var g, out _, out var skip);
                        if (Trails.InsideMoved != moved) t.Moved++;
                        if (skip) { t.Skipped++; continue; }   // 0.4.5: no marker drawn there (inside something solid)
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
                            t.AddWorst(en, line, g, shift, what);
                            string by = System.Text.RegularExpressions.Regex.Replace(what, @" \(\d+\)", "");
                            t.OffBy.TryGetValue(by, out var nb); t.OffBy[by] = nb + 1;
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

            /// <summary>Puts the player back on the test spot if something moved them more than 2 m from it; says what it found.</summary>
            static string BackOnSpot(GameNetcodeStuff.PlayerControllerB p, Vector3 spot)
            {
                float off = (p.transform.position - spot).magnitude;
                if (off <= 2f) return $"player {off:F1} m from the test spot";
                p.TeleportPlayer(spot);
                return $"player was {off:F1} m from the test spot: put back";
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

            /// <summary>A spot to stand on for the outside scan: not in a hazard, and head not in water (0.1.1's first March
            /// run teleported into the lake and drowned there).</summary>
            /// <summary>0.6.5: a place a player can stand at, near v: on the walking map within 2 m, joined to the ship's walking
            /// map by a whole path, with ground (not the collapsing bridge) within 1 m under it and no hazard on it.</summary>
            static bool Standing(Vector3 v, Vector3? ship, HazardSet hz, out Vector3 at, out string why)
            {
                at = v;
                if (!NavMesh.SamplePosition(v, out var nh, 2f, NavMesh.AllAreas)) { why = "not on the walking map within 2 m"; return false; }
                at = nh.position;
                if (ship != null)
                {
                    if (!NavMesh.SamplePosition(ship.Value, out var sh, 6f, NavMesh.AllAreas)) { why = "the ship isn't on the walking map"; return false; }
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(sh.position, at, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) { why = $"no whole path from the ship ({path.status})"; return false; }
                }
                int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
                if (!Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var g, 1.5f, mask, QueryTriggerInteraction.Ignore)) { why = "no ground within 1 m under it"; return false; }
                foreach (var b in UnityEngine.Object.FindObjectsOfType<BridgeTrigger>())
                    if (b != null && b.transform.parent != null && g.collider.transform.IsChildOf(b.transform.parent)) { why = "on the collapsing bridge"; return false; }
                if (!Dry(at, hz)) { why = "in a hazard"; return false; }
                why = null;
                return true;
            }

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
