using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZS
{
    /// <summary>
    /// Dev tool: start a build with "-perfprobe" to measure frame time standing, sprinting through town, at night,
    /// and with different systems switched off (writes Shots/perf_breakdown.txt next to the exe, then quits).
    /// The frame cap is lifted while measuring, so the numbers show the real headroom; the game's default is 60.
    /// </summary>
    public class DevPerfProbe : MonoBehaviour
    {
        public static bool Requested => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-perfprobe") >= 0;

        readonly StringBuilder log = new StringBuilder();
        readonly StringBuilder hitches = new StringBuilder();
        readonly FrameTiming[] timing = new FrameTiming[1];
        double mainMs, renderMs, gpuMs; int timingFrames;
        int hitchNotes;

        /// <summary>One line: average, 1% low, worst frame, and how many frames were long enough to feel.</summary>
        void Report(string label, List<float> dts)
        {
            if (dts.Count == 0) return;
            float total = dts.Sum();
            var sorted = dts.OrderBy(x => x).ToList();
            float p99 = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Count * 0.99f) - 1, 0, sorted.Count - 1)];
            int over33 = dts.Count(x => x > 1f / 30f), over100 = dts.Count(x => x > 0.1f);
            string split = timingFrames > 0 ? $"  cpu main {mainMs / timingFrames,4:0.0} render {renderMs / timingFrames,4:0.0} gpu {gpuMs / timingFrames,4:0.0} ms" : "";
            log.AppendLine($"{label,-30} avg {total / dts.Count * 1000f,5:0.0} ms ({dts.Count / total,4:0} fps)  1% low {1f / p99,4:0} fps  worst {sorted[sorted.Count - 1] * 1000f,4:0} ms  >33ms {over33,3}  >100ms {over100,2}  zombies {Zombie.All.Count}{split}");
        }

        /// <summary>What kind of thing a renderer belongs to, across the whole map (furniture, building shells, bins...).</summary>
        static string KindKey(Renderer r)
        {
            string Clean(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"[\d#]+", "").Replace("__", "_").Trim('_', ' ');
            var chain = new List<Transform>();
            for (var x = r.transform; x; x = x.parent) chain.Add(x);
            chain.Reverse();
            if (chain.Any(x => x.name == "Furniture")) return "furniture (inside buildings)";
            if (r is SkinnedMeshRenderer) return "skinned (zombies, characters)";
            if (r.GetComponentInParent<Vehicle>()) return "cars (driveable)";
            if (r.name.StartsWith("Graffiti")) return "graffiti";
            string container = chain.Count > 1 ? Clean(chain[1].name) : Clean(chain[0].name);
            string instance = chain.Count > 3 ? Clean(chain[3].name) : chain.Count > 2 ? Clean(chain[2].name) : "";
            if (container == "Buildings") return instance.StartsWith("Shop") ? "building shells: shops" : instance.StartsWith("Terrace") ? "building shells: terraces" : "building shells: other";
            if (container == "Props") return "props: " + instance.Split(' ')[0];
            return container;
        }

        /// <summary>Scene container, the instance in it and the part, with numbers folded ("Buildings>Terrace_#>Furniture").</summary>
        static string GroupKey(Transform t)
        {
            var chain = new List<Transform>();
            for (var x = t; x; x = x.parent) chain.Add(x);
            chain.Reverse();
            string Clean(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"\d+", "#").Trim();
            var parts = chain.Take(Mathf.Min(3, chain.Count)).Select(x => Clean(x.name)).ToList();
            if (chain.Count > 3) parts.Add(Clean(chain[3].name));
            return string.Join(">", parts);
        }

        /// <summary>Records frame times. step, if given, runs every frame (it moves the player for the walk).</summary>
        IEnumerator Measure(string label, float seconds = 3f, float settle = 1f, System.Action<float> step = null)
        {
            if (settle > 0f) yield return new WaitForSeconds(settle);
            var dts = new List<float>(1024);
            float t = 0f;
            mainMs = renderMs = gpuMs = 0; timingFrames = 0;
            int gc = System.GC.CollectionCount(0), zombies = Zombie.All.Count;
            while (t < seconds)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                t += dt;
                dts.Add(dt);
                step?.Invoke(dt);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0 && timing[0].gpuFrameTime < 1000)
                {
                    mainMs += timing[0].cpuMainThreadFrameTime; renderMs += timing[0].cpuRenderThreadFrameTime; gpuMs += timing[0].gpuFrameTime; timingFrames++;
                }
                // what else happened on a frame long enough to notice
                int gcNow = System.GC.CollectionCount(0), zNow = Zombie.All.Count;
                if (dt > 0.05f && hitchNotes < 25)
                {
                    hitchNotes++;
                    hitches.AppendLine($"  {label}: t={t:0.0}s {dt * 1000f:0} ms  gc {(gcNow > gc ? "YES" : "no")}  zombies {zombies}->{zNow}  ragdolls simulating {ZombieRagdoll.ActiveCount}");
                }
                gc = gcNow; zombies = zNow;
            }
            Report(label, dts);
        }

        int tourStops;

        /// <summary>A long route that visits the spawn areas one after another (nearest next), as far as the length allows.</summary>
        List<Vector3> Tour(Vector3 from, float length)
        {
            var gm = GameManager.I;
            if (!NavMesh.SamplePosition(from, out var start, 3f, NavMesh.AllAreas)) return null;
            var targets = new List<Vector3>();
            if (gm.spawnPoints != null) foreach (var s in gm.spawnPoints) if (s) targets.Add(s.position);
            if (gm.regions != null) foreach (var r in gm.regions) if (r) targets.Add(r.transform.position);
            var pts = new List<Vector3> { start.position };
            Vector3 at = start.position; float total = 0f;
            while (targets.Count > 0 && total < length)
            {
                // nearest target that has a complete path from here
                targets.Sort((a, b) => (a - at).sqrMagnitude.CompareTo((b - at).sqrMagnitude));
                NavMeshPath found = null; int idx = -1;
                for (int i = 0; i < targets.Count && i < 8; i++)
                {
                    if ((targets[i] - at).sqrMagnitude < 25f * 25f) continue;
                    if (!NavMesh.SamplePosition(targets[i], out var h, 6f, NavMesh.AllAreas)) continue;
                    var path = new NavMeshPath();
                    if (NavMesh.CalculatePath(at, h.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) { found = path; idx = i; break; }
                }
                if (found == null) break;
                targets.RemoveAt(idx);
                for (int i = 1; i < found.corners.Length; i++) { total += Vector3.Distance(found.corners[i - 1], found.corners[i]); pts.Add(found.corners[i]); }
                at = found.corners[found.corners.Length - 1];
                tourStops++;
            }
            return pts.Count > 1 ? pts : null;
        }

        /// <summary>A walking route from the street spawn: the longest complete navmesh path that fits the time, walked there and back.</summary>
        List<Vector3> Route(Vector3 from, float length)
        {
            var gm = GameManager.I;
            if (!NavMesh.SamplePosition(from, out var start, 3f, NavMesh.AllAreas)) return null;
            var candidates = new List<Vector3>();
            if (gm.spawnPoints != null) foreach (var s in gm.spawnPoints) if (s) candidates.Add(s.position);
            for (int ring = 1; ring <= 3; ring++)
                for (int a = 0; a < 16; a++) candidates.Add(start.position + Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward * (60f * ring));
            NavMeshPath best = null; float bestLen = 0f;
            foreach (var c in candidates)
            {
                if (!NavMesh.SamplePosition(c, out var h, 6f, NavMesh.AllAreas)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(start.position, h.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                float len = 0f;
                for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                if (len > bestLen && len <= length) { bestLen = len; best = path; }
            }
            if (best == null) return null;
            var pts = new List<Vector3>(best.corners);
            for (int i = best.corners.Length - 2; i >= 0; i--) pts.Add(best.corners[i]);
            log.AppendLine($"walk route: {bestLen:0} m out and back");
            return pts;
        }

        IEnumerator Start()
        {
            var gm = GameManager.I;
            gm.Stats.GodMode = true;
            yield return new WaitForSeconds(4f);
            if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
            var cam = Camera.main;

            // scene census
            var renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            int near = renderers.Count(r => r.enabled && (r.bounds.center - cam.transform.position).sqrMagnitude < cam.farClipPlane * cam.farClipPlane);
            log.AppendLine($"renderers {renderers.Length} (within far clip {near}), colliders {FindObjectsByType<Collider>(FindObjectsSortMode.None).Length}");
            var behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            foreach (var g in behaviours.GroupBy(b => b.GetType().Name).OrderByDescending(g => g.Count()).Take(10))
                log.AppendLine($"  {g.Key,-22} {g.Count()}");
            // is the GPU Resident Drawer running? (read by reflection so a renamed API can't break the build)
            {
                var urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                string Prop(string name) { try { return urpAsset ? urpAsset.GetType().GetProperty(name)?.GetValue(urpAsset)?.ToString() ?? "?" : "?"; } catch { return "?"; } }
                var sbGrd = new StringBuilder($"GPU Resident Drawer: asset mode {Prop("gpuResidentDrawerMode")}, gpu occlusion {Prop("gpuResidentDrawerEnableOcclusionCullingInCameras")}");
                var grdType = System.AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine.Rendering.GPUResidentDrawer", false)).FirstOrDefault(t => t != null);
                if (grdType != null)
                    foreach (var m in grdType.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                        if (m.ReturnType == typeof(bool) && m.GetParameters().Length == 0 && m.Name.StartsWith("Is"))
                            try { sbGrd.Append($", {m.Name}={m.Invoke(null, null)}"); } catch { }
                log.AppendLine(sbGrd.ToString());
            }
            log.AppendLine($"lights {FindObjectsByType<Light>(FindObjectsSortMode.None).Length}, particle systems {FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length}, agents {FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None).Length}");
            log.AppendLine();

            // the default view first and again at the end, so drift over the run (background load, warm-up) shows up
            {
                Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
                var terr0 = Terrain.activeTerrain;
                float far0 = cam.farClipPlane, fov0 = gm.Player.baseFov, det0 = terr0 ? terr0.detailObjectDistance : 0f, den0 = terr0 ? terr0.detailObjectDensity : 0f;
                gm.Player.baseFov = 68f; cam.farClipPlane = 175f;
                if (terr0) { terr0.detailObjectDistance = 55f; terr0.detailObjectDensity = 0.75f; }
                yield return Measure("DEFAULTS at start (fov 68, Normal)", 5f, 1.5f);
                gm.Player.baseFov = fov0; cam.farClipPlane = far0;
                if (terr0) { terr0.detailObjectDistance = det0; terr0.detailObjectDensity = den0; }
            }

            // the game's own setting first: how often does a frame miss the 60 FPS budget?
            GameSettings.Apply();
            log.AppendLine($"game default: cap {GameSettings.FrameLimits[GameSettings.FrameLimit]} fps, vsync {(GameSettings.VSync ? "on" : "off")}");
            yield return Measure("default cap, standing", 6f);

            // everything else uncapped
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            log.AppendLine("uncapped from here on");
            log.AppendLine($"saved settings: view {GameSettings.ViewNames[GameSettings.ViewDistance]} ({cam.farClipPlane:0} m), grass {GameSettings.GrassNames[GameSettings.Grass]}, shadows {(GameSettings.Shadows ? "on" : "off")}, fov {GameSettings.Fov:0}");
            yield return Measure("standing (street spawn)", 6f);

            // the view distance setting, without touching the saved settings
            {
                float saved = cam.farClipPlane;
                var terr = Terrain.activeTerrain;
                float savedDetail = terr ? terr.detailObjectDistance : 0f, savedDensity = terr ? terr.detailObjectDensity : 0f;
                foreach (var (name, scale) in new[] { ("Short", 0.7f), ("Normal", 1f), ("Far", 1.35f) })
                {
                    cam.farClipPlane = 175f * scale;
                    yield return Measure($"view {name} ({175f * scale:0} m)", 4f, 1f);
                }
                if (terr) { terr.detailObjectDistance = 55f; terr.detailObjectDensity = 0.75f; }
                // field of view against view distance (the player's base FOV is what the camera eases towards)
                float savedFov = gm.Player.baseFov;
                foreach (var fov in new[] { 68f, 95f })
                    foreach (var (name, scale) in new[] { ("Normal", 1f), ("Far", 1.35f) })
                    {
                        gm.Player.baseFov = fov;
                        cam.farClipPlane = 175f * scale;
                        yield return Measure($"fov {fov:0}, view {name}, grass Medium", 4f, 1.2f);
                    }
                gm.Player.baseFov = savedFov;
                cam.farClipPlane = saved;
                if (terr) { terr.detailObjectDistance = savedDetail; terr.detailObjectDensity = savedDensity; }
            }

            // a long run through town, shooting the nearest zombie every second and a half: spawners waking up as you
            // arrive, kills, ragdolls, torn limbs, blood, more of the map coming into view (the third playtest's freezes)
            var route = Tour(gm.Player.transform.position, 5.3f * 75f);
            var shotgun = gm.database ? gm.database.Get<WeaponDefinition>("pump_shotgun") : null;
            float nextShot = 1f, clock = 0f;
            int kills = 0;
            if (route != null)
            {
                float along = 0f;
                var cum = new List<float> { 0f };
                for (int i = 1; i < route.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(route[i - 1], route[i]));
                log.AppendLine($"tour: {cum[cum.Count - 1]:0} m through {tourStops} spawn areas");
                yield return Measure("running through town, fighting", 75f, 0f, dt =>
                {
                    clock += dt;
                    if (clock > nextShot && shotgun)
                    {
                        nextShot = clock + 1.5f;
                        Zombie best = null; float bd = 25f * 25f;
                        foreach (var zz in Zombie.All) { if (!zz || zz.IsDead) continue; float d2 = (zz.transform.position - gm.Player.transform.position).sqrMagnitude; if (d2 < bd) { bd = d2; best = zz; } }
                        if (best)
                        {
                            Vector3 aim = (best.transform.position + Vector3.up - gm.Player.transform.position).normalized;
                            if (best.TakeDamage(new DamageInfo { amount = 400f, point = best.transform.position + Vector3.up * 1.2f, direction = aim, headshot = Random.value < 0.4f, weapon = shotgun, knockback = 0.15f })) kills++;
                        }
                    }
                    along = Mathf.Min(along + 5.3f * dt, cum[cum.Count - 1]);
                    int i = 1; while (i < cum.Count - 1 && cum[i] < along) i++;
                    float seg = Mathf.Max(0.001f, cum[i] - cum[i - 1]);
                    Vector3 p = Vector3.Lerp(route[i - 1], route[i], (along - cum[i - 1]) / seg);
                    Vector3 d = route[i] - route[i - 1]; d.y = 0f;
                    gm.Player.Teleport(p, d.sqrMagnitude > 0.001f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : gm.Player.transform.eulerAngles.y);
                });
            }
            else log.AppendLine("tour: no route found");
            log.AppendLine($"tour: {kills} zombies killed on the way");
            if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);

            // night: more zombies allowed, the flashlight's shadows
            if (DayNightCycle.I)
            {
                DayNightCycle.I.SetHour(23f);
                Flashlight.DevAlwaysAvailable = true;
                if (Flashlight.I && !Flashlight.I.On) Flashlight.I.Toggle();
                yield return Measure("night, flashlight on", 8f, 3f);
                if (Flashlight.I && Flashlight.I.On) Flashlight.I.Toggle();
                DayNightCycle.I.SetHour(12f);
            }
            log.AppendLine();

            // the default view again (compare with the first line)
            {
                var terr1 = Terrain.activeTerrain;
                float far1 = cam.farClipPlane, fov1 = gm.Player.baseFov, det1 = terr1 ? terr1.detailObjectDistance : 0f, den1 = terr1 ? terr1.detailObjectDensity : 0f;
                if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
                gm.Player.baseFov = 68f; cam.farClipPlane = 175f;
                if (terr1) { terr1.detailObjectDistance = 55f; terr1.detailObjectDensity = 0.75f; }
                yield return Measure("DEFAULTS again (fov 68, Normal)", 5f, 1.5f);
                gm.Player.baseFov = fov1; cam.farClipPlane = far1;
                if (terr1) { terr1.detailObjectDistance = det1; terr1.detailObjectDensity = den1; }
            }

            // what costs what
            yield return Measure("baseline (noon)");

            int mask = cam.cullingMask;
            cam.cullingMask = 0;
            yield return Measure("nothing rendered (scripts+post)");
            cam.cullingMask = mask;

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float shadowDist = urp ? urp.shadowDistance : 0f;
            if (urp) urp.shadowDistance = 0f;
            yield return Measure("shadows off");
            if (urp) urp.shadowDistance = shadowDist;

            float far = cam.farClipPlane;
            cam.farClipPlane = 90f;
            yield return Measure("far clip 90 m");
            cam.farClipPlane = far;

            foreach (var s in FindObjectsByType<ZombieSpawner>(FindObjectsSortMode.None)) s.enabled = false;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            yield return Measure("no zombies");

            cam.cullingMask = 0;
            yield return Measure("no zombies, nothing rendered");
            cam.cullingMask = mask;

            // which kind of object costs what: switch each big group off in turn
            log.AppendLine();
            log.AppendLine("each group switched off in turn (no zombies, noon, street spawn):");
            if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
            yield return Measure("  reference", 3f, 1f);
            var groups = new Dictionary<string, List<Renderer>>();
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                string k = KindKey(r);
                if (!groups.TryGetValue(k, out var list)) groups[k] = list = new List<Renderer>();
                list.Add(r);
            }
            foreach (var g in groups.OrderByDescending(g => g.Value.Count(r => GeometryUtility.TestPlanesAABB(planes, r.bounds))).Take(14))
            {
                int inView = g.Value.Count(r => GeometryUtility.TestPlanesAABB(planes, r.bounds));
                foreach (var r in g.Value) r.enabled = false;
                yield return Measure($"  off: {g.Key} ({g.Value.Count}, {inView} in view)", 2.5f, 0.8f);
                foreach (var r in g.Value) if (r) r.enabled = true;
            }
            // furniture beyond 50 m should already be culled by its LOD group; is it?
            {
                var lodCulledFar = 0; var lodVisibleFar = 0;
                foreach (var lg in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
                {
                    float d = Vector3.Distance(cam.transform.position, lg.transform.TransformPoint(lg.localReferencePoint));
                    if (d < 60f || d > far) continue;
                    var lods = lg.GetLODs();
                    if (lods.Length == 0 || lods[0].renderers.Length == 0 || !lods[0].renderers[0]) continue;
                    if (lods[0].renderers[0].isVisible) lodVisibleFar++; else lodCulledFar++;
                }
                log.AppendLine($"  LOD groups 60-{far:0} m away: {lodVisibleFar} drawn, {lodCulledFar} not drawn");
            }
            var terrain = Terrain.activeTerrain;
            if (terrain)
            {
                terrain.drawHeightmap = false;
                yield return Measure("  off: terrain ground", 2.5f, 0.8f);
                terrain.drawHeightmap = true;
                terrain.drawTreesAndFoliage = false;
                yield return Measure("  off: terrain grass and trees", 2.5f, 0.8f);
                terrain.drawTreesAndFoliage = true;
            }
            var transparent = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.sharedMaterials.Any(m => m && m.renderQueue >= 3000)).ToList();
            foreach (var r in transparent) r.enabled = false;
            yield return Measure($"  off: all transparent ({transparent.Count})", 2.5f, 0.8f);
            foreach (var r in transparent) if (r) r.enabled = true;

            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Shots");
            Directory.CreateDirectory(dir);
            log.AppendLine();
            log.AppendLine($"gpu {SystemInfo.graphicsDeviceName}, cpu {SystemInfo.processorType}, {Screen.width}x{Screen.height}, shadowDistance {shadowDist}");
            log.AppendLine(hitchNotes == 0 ? "no frame over 50 ms" : "frames over 50 ms:\n" + hitches);
            File.WriteAllText(Path.Combine(dir, "perf_breakdown.txt"), log.ToString());
            Application.Quit();
        }
    }
}
