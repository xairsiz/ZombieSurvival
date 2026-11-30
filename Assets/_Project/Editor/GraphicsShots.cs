using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ZS.EditorTools
{
    /// <summary>
    /// The graphics remaster's review photos: the same Morriston camera spots at day, dusk and night (the game's own
    /// DayNightCycle drives the light), plus a render-cost probe that times the spawn and street views.
    /// Batch: -executeMethod ZS.EditorTools.GraphicsShots.Batch [-shotTag before]   (photos of the built scene)
    ///        -executeMethod ZS.EditorTools.GraphicsShots.BatchBuild [-shotTag after]  (map build + world photos + these)
    /// Writes Logs/Shots/graphics/&lt;tag&gt;/*.png and Logs/Shots/graphics/&lt;tag&gt;/render_cost.txt.
    /// </summary>
    public static class GraphicsShots
    {
        static string Tag
        {
            get
            {
                var args = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(args, "-shotTag");
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : "latest";
            }
        }

        static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots/graphics/" + Tag));

        public static void Batch()
        {
            try
            {
                EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath);
                CaptureTimesOfDay();
                Audit();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void BatchBuild()
        {
            try
            {
                PrototypeBuilder.Build(true);
                Screenshots.CaptureAll();
                CaptureTimesOfDay();
                Audit();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>The same-camera photos of the open scene, then the style audit (rework 2 look-dev rounds).</summary>
        public static void CaptureAndAudit()
        {
            CaptureTimesOfDay();
            Audit();
        }

        /// <summary>The style audit of the same scene, copied next to the photos (rework 2, ART008).</summary>
        static void Audit()
        {
            StyleAudit.Run();
            Directory.CreateDirectory(Dir);
            foreach (var f in new[] { "style-audit.txt", "style-audit.json" })
                if (File.Exists("Logs/" + f)) File.Copy("Logs/" + f, Path.Combine(Dir, f), true);
        }

        /// <summary>Debug: renders the street at night with the torch in four set-ups and logs the light it adds.</summary>
        public static void TorchTest()
        {
            try
            {
                EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath);
                Directory.CreateDirectory(Dir);
                ShaderUtil.allowAsyncCompilation = false;
                var spots = Spots();
                var s = spots.Find(x => x.name == "b_street");
                var dn = StartCycle();
                dn.SetHour(23f);
                Render(s, 64, 36, null);
                var log = new StringBuilder();
                foreach (var variant in new[] { "none", "game", "plain", "twice", "root", "point" })
                {
                    var cam = MakeCam(s, 800, 450, out var rt);
                    if (variant == "root" || variant == "point")
                    {
                        // a light that is not a child of the camera, created before it renders
                        var go = new GameObject("RootLight");
                        go.transform.SetPositionAndRotation(cam.transform.position + cam.transform.forward * 0.8f, cam.transform.rotation);
                        var l = go.AddComponent<Light>();
                        l.type = variant == "point" ? LightType.Point : LightType.Spot; l.range = 30f; l.spotAngle = 55f; l.intensity = 4.5f;
                    }
                    Light beam = null;
                    if (variant != "none" && variant != "plain")
                    {
                        var fl = cam.gameObject.AddComponent<Flashlight>();
                        typeof(Flashlight).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(fl, null);
                        beam = typeof(Flashlight).GetField("beam", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(fl) as Light;
                        if (beam) beam.enabled = true;
                        if (beam && variant == "nocookie") beam.cookie = null;
                        if (beam && variant == "noshadow") beam.shadows = LightShadows.None;
                    }
                    if (variant == "plain" || variant == "twice")
                    {
                        var go = new GameObject("PlainSpot");
                        go.transform.SetParent(cam.transform, false);
                        beam = go.AddComponent<Light>();
                        beam.type = LightType.Spot; beam.range = 30f; beam.spotAngle = 55f; beam.intensity = 4.5f;
                    }
                    cam.Render();
                    if (variant == "twice") cam.Render();
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(800, 450, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 800, 450), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(Dir, $"torchtest_{variant}.png"), tex.EncodeToPNG());
                    float sum = 0f; int n = 0;
                    for (int y = 40; y < 200; y += 4) for (int x = 300; x < 500; x += 4) { var c = tex.GetPixel(x, y); sum += c.r + c.g + c.b; n++; }
                    log.AppendLine($"{variant,-9} mean {sum / n:0.0000}  beam {(beam ? $"{beam.type} enabled {beam.enabled} active {beam.isActiveAndEnabled} intensity {beam.intensity} range {beam.range} shadows {beam.shadows} cookie {(beam.cookie ? beam.cookie.name : "none")}" : "none")}");
                    Object.DestroyImmediate(tex);
                    cam.targetTexture = null;
                    Object.DestroyImmediate(rt);
                    Object.DestroyImmediate(cam.gameObject);
                    var rootLight = GameObject.Find("RootLight");
                    if (rootLight) Object.DestroyImmediate(rootLight);
                }
                File.WriteAllText(Path.Combine(Dir, "torchtest.txt"), log.ToString());
                Debug.Log("[TorchTest]\n" + log);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        struct Spot { public string name; public Vector3 pos, target; public float fov; }

        static Vector3 Ground(float x, float z)
        {
            var t = Terrain.activeTerrain;
            float y = t ? t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y : 0f;
            if (Physics.Raycast(new Vector3(x, y + 60f, z), Vector3.down, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore)) y = Mathf.Max(y, hit.point.y);
            return new Vector3(x, y, z);
        }

        static List<Spot> Spots()
        {
            var list = new List<Spot>();
            var gm = Object.FindFirstObjectByType<GameManager>();
            Transform first = gm ? gm.firstSpawn : null;
            Transform street = gm && gm.spawnPoints != null && gm.spawnPoints.Length > 1 ? gm.spawnPoints[1] : null;
            if (first) list.Add(new Spot { name = "a_spawn_view", pos = first.position + Vector3.up * 1.66f, target = first.position + Vector3.up * 1.4f + first.forward * 30f, fov = 68 });
            if (street)
            {
                list.Add(new Spot { name = "b_street", pos = street.position + Vector3.up * 1.66f, target = street.position + Vector3.up * 1.4f + street.forward * 30f, fov = 68 });
                list.Add(new Spot { name = "c_street_back", pos = street.position + Vector3.up * 1.66f, target = street.position + Vector3.up * 1.5f - street.forward * 30f, fov = 68 });
            }
            var safe = GameObject.Find("Safehouse");
            if (safe) list.Add(new Spot { name = "d_safehouse_front", pos = safe.transform.position + safe.transform.forward * 9f + safe.transform.right * 3f + Vector3.up * 1.7f, target = safe.transform.position + Vector3.up * 2.2f, fov = 64 });
            list.Add(new Spot { name = "e_town_aerial", pos = Ground(-120, -300) + Vector3.up * 120f, target = Ground(60, -60), fov = 55 });
            foreach (var (shot, region, dist, h) in new[] { ("f_petrol", "Region_Petrol Station", 24f, 9f), ("g_park", "Region_Morriston Park", 60f, 35f), ("h_scrapyard", "Region_Scrapyard", 32f, 16f) })
            {
                var go = GameObject.Find(region);
                if (!go) continue;
                var c = go.transform.position;
                var p = Ground(c.x, c.z);
                var cam = Ground(c.x + dist * 0.7f, c.z - dist * 0.7f);
                cam.y = Mathf.Max(cam.y, p.y) + h;
                list.Add(new Spot { name = shot, pos = cam, target = p + Vector3.up * 2f, fov = 60 });
            }
            var tab = GameObject.Find("Tabernacle");
            if (tab) list.Add(new Spot { name = "i_tabernacle", pos = tab.transform.position + tab.transform.forward * 34f + tab.transform.right * 12f + Vector3.up * 9f, target = tab.transform.position + Vector3.up * 10f, fov = 62 });
            // rework 2 (art stream): street level and aerial in every built section, so one look can be judged
            // across the whole map (each spot is lit by its own section's atmosphere box, see AtmosphereAt)
            foreach (var kv in World.WorldLayout.Centres)
            {
                if (kv.Key == "morriston" || !GameObject.Find("Region_" + kv.Key)) continue;
                var c = new Vector3(kv.Value.x, World.WorldLayout.PadHeight.TryGetValue(kv.Key, out var pad) ? pad : 6f, kv.Value.y);
                if (StreetSpot(c, 260f, out var st)) { st.name = $"s_{kv.Key}_street"; list.Add(st); }
                else Debug.LogWarning($"[GraphicsShots] {kv.Key}: no street spot found");
                var g = Ground(c.x, c.z);
                list.Add(new Spot { name = $"t_{kv.Key}_aerial", pos = g + new Vector3(-170f, 120f, -170f), target = g, fov = 55 });
            }
            return list;
        }

        static bool IsStreet(Transform t)
        {
            for (int i = 0; t && i < 4; i++, t = t.parent)
            {
                string n = t.name.ToLowerInvariant();
                foreach (var k in new[] { "road", "street", "lane", "pavement", "tarmac", "carriageway", "square", "car park", "carpark", "promenade", "plaza", "parade", "quay", "path" })
                    if (n.Contains(k)) return true;
            }
            return false;
        }

        /// <summary>
        /// An eye-level spot on a street near the centre with a long free view (30-70 m): rings of candidates every
        /// 12 m, a ray down for the ground, nothing within 0.5 m of the eye, then the longest of 16 sight lines.
        /// First pass only on things named like a street; second pass on any ground.
        /// </summary>
        static bool StreetSpot(Vector3 centre, float radius, out Spot spot)
        {
            spot = default;
            for (int pass = 0; pass < 2; pass++)
                for (float r = 0f; r <= radius; r += 12f)
                {
                    int n = Mathf.Max(1, Mathf.RoundToInt(2f * Mathf.PI * r / 12f));
                    for (int k = 0; k < n; k++)
                    {
                        float a = k * 2f * Mathf.PI / n;
                        var p = centre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                        if (!Physics.Raycast(new Vector3(p.x, centre.y + 150f, p.z), Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (hit.normal.y < 0.94f || hit.point.y < World.WorldLayout.SeaLevel + 0.4f) continue;
                        if (pass == 0 && !IsStreet(hit.collider.transform)) continue;
                        var eye = hit.point + Vector3.up * 1.66f;
                        if (Physics.CheckSphere(eye, 0.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        float best = 0f; Vector3 dir = Vector3.forward;
                        for (int d = 0; d < 16; d++)
                        {
                            var v = Quaternion.Euler(0f, d * 22.5f, 0f) * Vector3.forward;
                            float dist = Physics.Raycast(eye, v, out var h2, 70f, ~0, QueryTriggerInteraction.Ignore) ? h2.distance : 70f;
                            if (dist > best) { best = dist; dir = v; }
                        }
                        if (best < 30f) continue;
                        spot = new Spot { pos = eye, target = eye + dir * 30f - Vector3.up * 0.25f, fov = 68 };
                        Debug.Log($"[GraphicsShots] street spot near {centre}: {eye} on {hit.collider.name}, view {best:0} m (pass {pass})");
                        return true;
                    }
                }
            return false;
        }

        /// <summary>
        /// DayNightCycle blends the section atmosphere boxes at Camera.main (the player). For a photo, put that camera
        /// at the shot's position and re-apply the clock, so each spot is lit by the section it is in. Restored after.
        /// </summary>
        static void AtmosphereAt(DayNightCycle dn, Vector3 p, float hour, float far = 0f)
        {
            var main = Camera.main;
            if (!main)
            {
                var go = new GameObject("GraphicsShots_MainProxy") { tag = "MainCamera" };
                main = go.AddComponent<Camera>();
                main.enabled = false;
                main.farClipPlane = 175f;
            }
            if (!proxyHome.HasValue) { proxyHome = (main, main.transform.position); proxyFar = main.farClipPlane; }
            main.transform.position = p;
            main.farClipPlane = far > 0f ? Mathf.Max(far, proxyFar) : proxyFar;
            dn.SetHour(hour);
        }

        static (Camera cam, Vector3 pos)? proxyHome;
        static float proxyFar = 175f;

        static void RestoreMain()
        {
            if (proxyHome.HasValue && proxyHome.Value.cam) { proxyHome.Value.cam.transform.position = proxyHome.Value.pos; proxyHome.Value.cam.farClipPlane = proxyFar; }
            proxyHome = null;
            var proxy = GameObject.Find("GraphicsShots_MainProxy");
            if (proxy) Object.DestroyImmediate(proxy);
        }

        /// <summary>The player camera's far plane (what the player really sees); aerial photos see further.</summary>
        static float FarFor(Spot s)
        {
            bool aerial = s.pos.y - Ground(s.pos.x, s.pos.z).y > 30f;
            if (aerial) return 1200f;
            return proxyHome.HasValue ? Mathf.Max(proxyFar, 100f) : Camera.main ? Mathf.Max(Camera.main.farClipPlane, 100f) : 175f;
        }

        /// <summary>Runs the game's DayNightCycle in edit mode (its Awake/Start by reflection) and jumps the clock.</summary>
        static DayNightCycle StartCycle()
        {
            var go = new GameObject("GraphicsShots_Clock");
            var dn = go.AddComponent<DayNightCycle>();
            foreach (var name in new[] { "Awake", "Start" })
                typeof(DayNightCycle).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(dn, null);
            return dn;
        }

        public static void CaptureTimesOfDay()
        {
            Directory.CreateDirectory(Dir);
            ShaderUtil.allowAsyncCompilation = false;
            var spots = Spots();
            var dn = StartCycle();
            var cost = new StringBuilder();
            cost.AppendLine($"render cost probe ({Tag}), 1600x900, editor batch mode, {SystemInfo.graphicsDeviceName}; ms per frame = CPU render submit + GPU, synced every frame");
            foreach (var (label, hour) in new[] { ("day", 13f), ("dusk", 20.25f), ("night", 23f) })
            {
                dn.SetHour(hour);
                DynamicGI.UpdateEnvironment();
                // throw the first render away (stale globals after a domain reload or a sky change)
                if (spots.Count > 0) Render(spots[0], 64, 36, null);
                foreach (var s in spots)
                {
                    AtmosphereAt(dn, s.pos, hour, FarFor(s) > 1000f ? FarFor(s) : 0f);
                    Render(s, 1600, 900, Path.Combine(Dir, $"{s.name}_{label}.png"));
                    // night at street level: also with the player's torch on
                    if (label == "night" && s.pos.y - Ground(s.pos.x, s.pos.z).y < 3f)
                        Render(s, 1600, 900, Path.Combine(Dir, $"{s.name}_{label}_torch.png"), true);
                    if (s.name == "a_spawn_view" || s.name == "b_street")
                        cost.AppendLine($"  {label,-6} {s.name,-14} {Time(s, 30, 3):0.00} ms");
                }
                Debug.Log($"[GraphicsShots] {label} done ({spots.Count} spots)");
            }
            RestoreMain();
            dn.SetHour(13f);
            // the section atmosphere presets tried on the Morriston street (only with -shotPresets: the sections now
            // have their own street and aerial photos above)
            var presetSpot = spots.Find(x => x.name == "b_street");
            if (presetSpot.name != null && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-shotPresets") >= 0)
            {
                foreach (var section in new[] { "riverside", "funfair", "bog", "city" })
                {
                    var g = Ground(presetSpot.pos.x, presetSpot.pos.z);
                    // a box over the whole map: DayNightCycle weighs zones at Camera.main (the player), not the shot camera
                    var zone = DVSectionAtmosphere.CreateForSection(null, section, g, g.y, 3000f, 50f);
                    foreach (var (label, hour) in new[] { ("day", 13f), ("night", 23f) })
                    {
                        dn.SetHour(hour);
                        Render(presetSpot, 1600, 900, Path.Combine(Dir, $"preset_{section}_{label}.png"));
                    }
                    Object.DestroyImmediate(zone.gameObject);
                }
                dn.SetHour(13f);
                Debug.Log("[GraphicsShots] section presets done");
            }

            // a passing shower at noon (wet streets, puddles, thicker fog)
            dn.SetHour(13f);
            dn.SetRain(1f);
            dn.SetHour(13f);
            foreach (var s in spots)
                if (s.name == "b_street" || s.name == "d_safehouse_front" || s.name == "c_street_back")
                    Render(s, 1600, 900, Path.Combine(Dir, $"{s.name}_rain.png"));
            dn.SetRain(0f);
            dn.SetHour(13f);

            // what each graphics feature costs, at noon on the street (art bible budget: post + fog + AO <= 2.5 ms)
            var street = spots.Find(x => x.name == "b_street");
            if (street.name != null)
            {
                dn.SetHour(13f);
                cost.AppendLine("feature budget at noon on the street (best of 3 rounds of 30 frames):");
                double all = Time(street, 30, 3);
                cost.AppendLine($"  everything on           {all:0.00} ms");
                var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
                var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                // A/B interleaved four times (on, off, on, off...), best of each: the other Unity jobs on this PC add
                // 1-3 ms of noise to any single measurement
                void Feature(string label, System.Func<ScriptableRendererFeature, bool> pick)
                {
                    if (!rd) return;
                    var f = rd.rendererFeatures.Find(x => x && pick(x));
                    if (!f) { cost.AppendLine($"  ({label}: feature not found)"); return; }
                    bool was = f.isActive;
                    double on = double.MaxValue, off = double.MaxValue;
                    for (int k = 0; k < 4; k++)
                    {
                        f.SetActive(true); on = System.Math.Min(on, Time(street, 20));
                        f.SetActive(false); off = System.Math.Min(off, Time(street, 20));
                    }
                    f.SetActive(was);
                    cost.AppendLine($"  {label,-18} on {on:0.00} ms, off {off:0.00} ms: costs {on - off:0.00} ms");
                }
                Feature("SSAO", f => f.GetType().Name.Contains("AmbientOcclusion"));
                Feature("height fog", f => f.name == "DV Height Fog");
                Feature("decals (DBuffer)", f => f is DecalRendererFeature);
                {
                    double on = double.MaxValue, off = double.MaxValue;
                    for (int k = 0; k < 4; k++) { on = System.Math.Min(on, Time(street, 20)); off = System.Math.Min(off, Time(street, 20, 1, noPost: true)); }
                    cost.AppendLine($"  {"post-processing",-18} on {on:0.00} ms, off {off:0.00} ms: costs {on - off:0.00} ms");
                }
                if (urp)
                {
                    float sd = urp.shadowDistance;
                    double on = double.MaxValue, off = double.MaxValue;
                    for (int k = 0; k < 4; k++)
                    {
                        urp.shadowDistance = sd; on = System.Math.Min(on, Time(street, 20));
                        urp.shadowDistance = 0f; off = System.Math.Min(off, Time(street, 20));
                    }
                    urp.shadowDistance = sd;
                    cost.AppendLine($"  {"sun shadows " + sd + " m",-18} on {on:0.00} ms, off {off:0.00} ms: costs {on - off:0.00} ms");
                }
            }
            File.WriteAllText(Path.Combine(Dir, "render_cost.txt"), cost.ToString());
            // value structure of every photo (research P0-3: darks, lights, saturation), next to the photos
            StyleAudit.Histograms(Dir);
            Debug.Log("[GraphicsShots] " + cost);
            Object.DestroyImmediate(dn.gameObject);
        }

        static Camera MakeCam(Spot s, int w, int h, out RenderTexture rt)
        {
            var go = new GameObject("GraphicsShotCamera");
            var cam = go.AddComponent<Camera>();
            go.transform.position = s.pos;
            go.transform.LookAt(s.target);
            cam.fieldOfView = s.fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = FarFor(s);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            // the player camera's volume mask: Default and Ignore Raycast (the sections' grade volumes sit on it)
            data.volumeLayerMask = (1 << 0) | (1 << 2);
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            return cam;
        }

        static void Render(Spot s, int w, int h, string file, bool torch = false)
        {
            var cam = MakeCam(s, w, h, out var rt);
            if (torch)
            {
                // the game's own Flashlight component (its Awake builds the beam), switched on
                var fl = cam.gameObject.AddComponent<Flashlight>();
                typeof(Flashlight).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(fl, null);
                var beam = typeof(Flashlight).GetField("beam", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(fl) as Light;
                if (beam) beam.enabled = true;
            }
            cam.Render();
            if (file != null)
            {
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(file, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(cam.gameObject);
        }

        /// <summary>Average ms per frame over n renders of the spot, each one waited for on the GPU; with rounds > 1, the
        /// best round (other Unity jobs share this PC, so the minimum is the least disturbed number).</summary>
        static double Time(Spot s, int n, int rounds = 1, bool noPost = false)
        {
            var cam = MakeCam(s, 1600, 900, out var rt);
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            if (noPost) data.renderPostProcessing = false;
            rt.Release(); rt.antiAliasing = 1; rt.Create();   // no MSAA on the target: the 1-pixel GPU readback needs a resolved texture
            for (int i = 0; i < 5; i++) { cam.Render(); AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion(); }
            double ms = double.MaxValue;
            for (int r = 0; r < Mathf.Max(1, rounds); r++)
            {
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < n; i++) { cam.Render(); AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion(); }
                ms = System.Math.Min(ms, sw.Elapsed.TotalMilliseconds / n);
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(cam.gameObject);
            return ms;
        }
    }
}
