using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Heulwen Pleasure Beach (remaster 2026-11-30): an original Swansea Bay seafront pleasure park at dusk on a
    /// bank-holiday evening, the night it all went wrong. Tile (-1024, -1024), sea to the south and west.
    ///
    /// Everything is laid out in a "seafront frame" turned 24 degrees from the world grid: x runs along the coast
    /// (east-south-east), z runs inland, and z = 0 is the face of the sea wall's top. The sea wall, the promenade,
    /// the pleasure park, the car park and the esplanade road are bands of z; the pier runs out to sea along x = 0,
    /// in line with the main gate and the big wheel behind it.
    ///
    /// Rides are built procedurally (one mesh per ride, a submesh per PBR material, bulbs in a second mesh without
    /// shadows). Real lights are few; the bulbs, neon and screens are emissive and bloom does the rest. A local
    /// volume grades the tile to dusk. Props come from Poly Haven (CC0): see Credits/funfair.md.
    /// </summary>
    public partial class FunfairRegion : IRegionBuilder
    {
        public string Id => "funfair";
        public string DisplayName => "Heulwen Pleasure Beach";
        public IGroundShaper Ground => new Shore();

        public const float FrameYaw = 24f;
        public const float CoastDist = 100f;   // the wall's distance from the tile centre, seaward
        static readonly float S = Mathf.Sin(FrameYaw * Mathf.Deg2Rad), C = Mathf.Cos(FrameYaw * Mathf.Deg2Rad);

        /// <summary>Frame x (along the coast) of a tile-local point.</summary>
        public static float FrameU(float lx, float lz) => C * lx - S * lz;
        /// <summary>Frame z (inland distance from the sea wall) of a tile-local point.</summary>
        public static float FrameV(float lx, float lz) => S * lx + C * lz + CoastDist;
        /// <summary>Tile-local x/z of a frame point.</summary>
        public static Vector2 TileLocal(float u, float v) => new Vector2(-S * CoastDist + u * C + v * S, -C * CoastDist - u * S + v * C);

        /// <summary>
        /// The shore's height below the pad by inland distance v: flat land, a 2.6 m sea wall, a beach falling
        /// 1.4 m more to the waterline 49 m out, then the sea bed shelving away (the sea is at pad height - 4).
        /// </summary>
        public static float ShoreOffset(float v)
        {
            if (v >= 0f) return 0f;
            float d = -v;
            if (d < 2.7f) return -2.6f * d / 2.7f;
            if (d < 49f) return -2.6f - (d - 2.7f) * (1.4f / 46.3f);
            return Mathf.Max(-24f, -4f - (d - 49f) * 0.05f);
        }

        sealed class Shore : IGroundShaper
        {
            public float Offset(float lx, float lz) => ShoreOffset(FrameV(lx, lz));
        }

        // ---------------------------------------------------------------- state
        RegionContext ctx;
        Transform root, front;
        System.Random rng;
        int lightCount, shadowLights;
        bool sandbox;   // built by RegionSandbox (no sea, no Generated materials, day lighting)
        readonly FunMesh fm = new FunMesh(), glow = new FunMesh();
        readonly List<Transform> rotors = new List<Transform>();

        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        int Ri(int a, int bExclusive) => rng.Next(a, bExclusive);
        bool Chance(float p) => rng.NextDouble() < p;
        T Pick<T>(IList<T> l) => l[rng.Next(l.Count)];
        static Material M(string key) => FunMat.Get(key);

        /// <summary>Ground height in the frame's local space at frame (u, v); 0 on the pad.</summary>
        float GY(float u, float v)
        {
            Vector3 w = front.TransformPoint(new Vector3(u, 0f, v));
            return ctx.groundY(w.x, w.z) - front.position.y;
        }
        Vector3 L(float u, float v, float up = 0f) => new Vector3(u, GY(u, v) + up, v);
        Vector3 W(float u, float v, float up = 0f) => front.TransformPoint(L(u, v, up));

        static Transform Node(Transform p, string name, Vector3 localPos, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(p, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go.transform;
        }

        static GameObject Col(Transform p, Vector3 c, Vector3 size, float yaw = 0f, string name = "Col")
        {
            var go = new GameObject(name);
            go.transform.SetParent(p, false);
            go.transform.localPosition = c;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        static GameObject Col(Transform p, Vector3 c, Vector3 size, Quaternion rot, string name = "Col")
        {
            var go = Col(p, c, size, 0f, name);
            go.transform.localRotation = rot;
            return go;
        }

        /// <summary>A real light. The section keeps to ~22 of them (3 with shadows); the rest is emissive.</summary>
        Light AddLight(Transform p, Vector3 localPos, Color c, float intensity, float range, bool shadows = false, float spotAngle = 0f, Vector3 aim = default)
        {
            if (lightCount >= 22) { Debug.LogWarning("[Funfair] light budget reached, skipped a light at " + p.name); return null; }
            if (shadows && shadowLights >= 3) shadows = false;
            var go = new GameObject("Light_" + p.name);
            go.transform.SetParent(p, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = spotAngle > 0f ? LightType.Spot : LightType.Point;
            if (spotAngle > 0f) { l.spotAngle = spotAngle; l.innerSpotAngle = spotAngle * 0.6f; go.transform.localRotation = Quaternion.LookRotation(aim.sqrMagnitude > 0f ? aim : Vector3.down); }
            // the photos showed every light as a faint smudge: URP point lights fall off with distance squared, so the
            // authored values (2-6) were too weak at 5-10 m; scaled here once for all of them
            l.color = c; l.intensity = intensity * 3.5f; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.renderMode = LightRenderMode.Auto;
            lightCount++;
            if (shadows) shadowLights++;
            return l;
        }

        // ---------------------------------------------------------------- gameplay hooks
        void Loot(Transform p, Vector3 local, string table, float chance = 0.65f) => BuildKit.LootPoint(ctx.build, p, local, table, chance);

        void Region(string name, float u, float v, float radius, int priority, string flavor)
        {
            var go = new GameObject("Region_" + name);
            go.transform.SetParent(ctx.build.regions ? ctx.build.regions : root, false);
            go.transform.position = W(u, v);
            var r = go.AddComponent<RegionZone>();
            r.regionName = name; r.radius = radius; r.priority = priority; r.flavor = flavor;
            MorristonBuilder.Regions?.Add(r);
        }

        ZombieSpawner Spawner(float u, float v, float radius, int max, float runners = 0.08f)
        {
            var go = new GameObject("ZombieSpawner_Funfair");
            go.transform.SetParent(ctx.build.spawners ? ctx.build.spawners : root, false);
            go.transform.position = W(u, v);
            var s = go.AddComponent<ZombieSpawner>();
            s.radius = radius; s.maxAlive = max;
            s.walkerWeight = 1f; s.runnerWeight = runners; s.bruteWeight = 0.05f;
            return s;
        }

        // ---------------------------------------------------------------- build
        public void Build(RegionContext context)
        {
            ctx = context;
            rng = new System.Random(1918);
            FunMat.Reset();
            lightCount = 0; shadowLights = 0; rotors.Clear();
            sandbox = GameObject.Find("SandboxTerrain") != null;
            root = ctx.root;
            var f0 = TileLocal(0f, 0f);
            front = new GameObject("Heulwen_Seafront").transform;
            front.SetParent(root, false);
            front.position = new Vector3(ctx.origin.x + f0.x, ctx.origin.y, ctx.origin.z + f0.y);
            front.rotation = Quaternion.Euler(0f, FrameYaw, 0f);
            Physics.SyncTransforms();
            var t0 = System.DateTime.Now;

            Step("beach and sea wall", BuildShore);
            Step("promenade", BuildPromenade);
            Step("pier", BuildPier);
            Step("lifeguard station (safehouse)", BuildLifeguardStation);
            Step("roads and car park", BuildRoads);
            Step("caravans", BuildCaravans);
            Step("park ground, fence and gates", BuildParkFrame);
            Step("big wheel", BuildBigWheel);
            Step("carousel", BuildCarousel);
            Step("waltzer", BuildWaltzer);
            Step("dodgems", BuildDodgems);
            Step("helter-skelter", BuildHelterSkelter);
            Step("rollercoaster", BuildCoaster);
            Step("ghost train", BuildGhostTrain);
            Step("arcades", BuildArcades);
            Step("stalls and kiosks", BuildStallsAndKiosks);
            Step("park dressing", BuildParkDressing);
            Step("pier gate (crescendo)", BuildPierGate);
            Step("showmen's yard", BuildShowmensYard);
            Step("the outbreak (dressing)", BuildOutbreak);
            Step("the promenade's story", BuildPromStory);
            Step("zones and spawners", BuildGameplay);
            Step("horde entries", BuildHordeEntries);
            Step("dusk grade", BuildGrade);
            Step("sandbox sea", SandboxSea);

            // renderer census by part, to keep the section inside its budget
            var census = new List<(string, int)>();
            foreach (Transform t in front) census.Add((t.name, t.GetComponentsInChildren<Renderer>(true).Length));
            census.Sort((a, b) => b.Item2.CompareTo(a.Item2));
            Debug.Log("[Funfair] renderers by part: " + string.Join(", ", census.GetRange(0, Mathf.Min(14, census.Count)).ConvertAll(c => $"{c.Item1} {c.Item2}")));
            int renderers = root.GetComponentsInChildren<Renderer>(true).Length;
            int lights = root.GetComponentsInChildren<Light>(true).Length;
            Debug.Log($"[Funfair] {DisplayName} built in {(System.DateTime.Now - t0).TotalSeconds:0.0}s: {renderers} renderers, {lights} lights ({shadowLights} with shadows), " +
                      $"{rotors.Count} ride rotors, {FunMat.Missing} missing texture sets");
            if (FunMat.Missing > 0) Debug.LogError("[Funfair] texture sets are missing: see the errors above");
        }

        void Step(string name, System.Action a)
        {
            var s = System.DateTime.Now;
            try { a(); }
            catch (System.Exception e) { Debug.LogError($"[Funfair] step '{name}' failed: {e}"); }
            fm.Clear(); glow.Clear();
            Debug.Log($"[Funfair] {name}: {(System.DateTime.Now - s).TotalSeconds:0.0}s");
        }

        // ---------------------------------------------------------------- dusk grade
        void BuildGrade()
        {
            string path = ctx.genDir + "/Funfair_DuskGrade.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            // dusk over the bay: the light drops, cool blue in the shadows, orange and violet in the highlights,
            // and the saturated bulbs carry the colour (bloom wide and warm)
            // art bible "Last Light on the Prom": WB -5; split toning shadows #2A2F5A, highlights #F0B27A, balance -10;
            // contrast +18; bloom 0.5 with scatter 0.75 (threshold 1: only HDR emissives glow); grain 0.3
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.35f); ca.contrast.Override(18f); ca.saturation.Override(-5f);
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(-5f); wb.tint.Override(2f);
            var st = profile.Add<SplitToning>(true);
            st.shadows.Override(new Color(0.165f, 0.184f, 0.353f)); st.highlights.Override(new Color(0.941f, 0.698f, 0.478f)); st.balance.Override(-10f);
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.96f, 0.99f, 1.05f, -0.03f));
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1f); bloom.intensity.Override(0.5f); bloom.scatter.Override(0.75f);
            var grain = profile.Add<FilmGrain>(true); grain.intensity.Override(0.3f); grain.response.Override(0.9f);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.24f); vig.smoothness.Override(0.45f); vig.center.Override(new Vector2(0.5f, 0.42f)); vig.color.Override(Color.black);
            foreach (var comp in profile.components) AssetDatabase.AddObjectToAsset(comp, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            var go = new GameObject("Funfair_DuskGrade");
            go.transform.SetParent(root, false);
            go.transform.position = ctx.origin;
            go.layer = Layers.IgnoreRaycast;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(WorldLayout.Tile - 120f, 420f, WorldLayout.Tile - 120f);
            box.center = new Vector3(0f, 160f, 0f);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = false; vol.priority = 10f; vol.blendDistance = 60f; vol.weight = 1f;
            vol.sharedProfile = profile;
        }

        // ---------------------------------------------------------------- sandbox-only sea
        /// <summary>
        /// The world stream owns the sea. The region sandbox has none, so for the review photos a plain sea plane is
        /// laid at sea level when the sandbox terrain is present (never in the world build).
        /// </summary>
        void SandboxSea()
        {
            if (!GameObject.Find("SandboxTerrain")) return;
            var go = new GameObject("SandboxOnly_Sea");
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(ctx.origin.x, WorldLayout.SeaLevel, ctx.origin.z);
            var m = new FunMesh();
            var mat = new Material(M("water")) { name = "FF_SandboxSea" };
            var n = new Texture2D(256, 256, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[256 * 256];
            for (int y = 0; y < 256; y++)
            for (int x = 0; x < 256; x++)
            {
                float fx = x / 256f * Mathf.PI * 2f, fy = y / 256f * Mathf.PI * 2f;
                float dx = 0.5f * Mathf.Cos(fx * 3f + fy) + 0.3f * Mathf.Cos(fx * 7f - fy * 2f) + 0.2f * Mathf.Cos(fx * 2f + fy * 9f);
                float dy = 0.5f * Mathf.Cos(fy * 4f - fx) + 0.3f * Mathf.Cos(fy * 6f + fx * 3f) + 0.2f * Mathf.Cos(fy * 11f + fx);
                var nn = new Vector3(-dx * 0.22f, -dy * 0.22f, 1f).normalized;
                px[y * 256 + x] = new Color32((byte)((nn.x * 0.5f + 0.5f) * 255), (byte)((nn.y * 0.5f + 0.5f) * 255), (byte)((nn.z * 0.5f + 0.5f) * 255), 255);
            }
            n.SetPixels32(px); n.Apply(true);
            mat.SetTexture("_BumpMap", n); mat.EnableKeyword("_NORMALMAP"); mat.SetFloat("_BumpScale", 0.3f);
            mat.SetTextureScale("_BaseMap", new Vector2(1f / 23f, 1f / 23f));   // 9 m read as a chequer of waves
            m.Face(Vector3.zero, Vector3.up, Vector3.right, 1500f, 1500f, mat);
            var sea = m.Emit(go.transform, "Sea", false);
            sea.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Preview of the art bible's funfair atmosphere ("Last Light on the Prom", blue hour) for the sandbox
            // photos only: the graphics stream's section atmosphere sets these in the game.
            var sun = RenderSettings.sun;
            if (sun)
            {
                sun.color = new Color(1f, 0.62f, 0.38f);          // ~2600 K sky glow from the west
                sun.intensity = 0.42f;
                sun.shadowStrength = 0.5f;
                sun.transform.rotation = Quaternion.Euler(4f, 90f + FrameYaw * 0.5f, 0f);
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.169f, 0.227f, 0.388f);      // #2B3A63
            RenderSettings.ambientEquatorColor = new Color(0.29f, 0.251f, 0.345f);   // #4A4058
            RenderSettings.ambientGroundColor = new Color(0.102f, 0.102f, 0.133f);   // #1A1A22
            RenderSettings.fogColor = new Color(0.361f, 0.416f, 0.525f);            // #5C6A86 sea fret
            // the bible's 0.0072 assumes a height-fog pass keeps the rides clear above the mist; without it the
            // preview uses a thinner base layer
            RenderSettings.fogDensity = 0.0045f;
            // blue-hour sky painted here: indigo zenith, mauve band, an orange glow low in the west, cool east
            const int SW = 1024, SH = 512;
            var skyTex = new Texture2D(SW, SH, TextureFormat.RGBA32, false, false) { wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, name = "FF_SandboxDuskSky" };
            var spx = new Color32[SW * SH];
            // below the horizon and the cool horizon match the fog, so the fogged sea meets the sky without a band
            Color zenith = new Color(0.1f, 0.12f, 0.24f), mid = new Color(0.25f, 0.21f, 0.4f), warm = new Color(0.93f, 0.52f, 0.27f), cool = new Color(0.4f, 0.42f, 0.56f), below = RenderSettings.fogColor;
            for (int y = 0; y < SH; y++)
            {
                float elev = Mathf.Asin(Mathf.Cos((1f - y / (float)(SH - 1)) * Mathf.PI)) * Mathf.Rad2Deg;
                for (int x = 0; x < SW; x++)
                {
                    float theta = (0.5f - x / (float)SW) * Mathf.PI * 2f;
                    float west = Mathf.Max(0f, -Mathf.Cos(theta));
                    Color horizon = Color.Lerp(cool, warm, west * west);
                    Color col;
                    if (elev < 0f) col = Color.Lerp(Color.Lerp(horizon, below, 0.5f), below, Mathf.Clamp01(-elev / 3f));
                    else if (elev < 14f) col = Color.Lerp(horizon, mid, Mathf.Pow(elev / 14f, 0.7f));
                    else col = Color.Lerp(mid, zenith, Mathf.Pow((elev - 14f) / 76f, 0.6f));
                    if (elev > 2f && elev < 30f)
                    {
                        // noise sampled round a circle so the panorama has no seam where it wraps
                        float cx = Mathf.Cos(theta), cz = Mathf.Sin(theta);
                        float cloud = Mathf.PerlinNoise(cx * 9f + 20f, y * 0.09f + cz * 9f) * Mathf.PerlinNoise(cz * 3f + 7f, y * 0.03f + cx * 3f);
                        float band = Mathf.Clamp01(1f - Mathf.Abs(elev - 12f) / 18f);
                        col = Color.Lerp(col, Color.Lerp(new Color(0.18f, 0.15f, 0.27f), new Color(0.6f, 0.32f, 0.3f), west), Mathf.Clamp01((cloud - 0.22f) * 3f) * band * 0.8f);
                    }
                    spx[y * SW + x] = col;
                }
            }
            skyTex.SetPixels32(spx);
            skyTex.Apply(false);
            var sky = new Material(Shader.Find("Skybox/Panoramic")) { name = "FF_SandboxDuskSky" };
            sky.SetTexture("_MainTex", skyTex);
            sky.SetFloat("_Mapping", 1f);
            sky.SetFloat("_ImageType", 0f);
            sky.SetFloat("_Exposure", 1f);
            sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
            RenderSettings.skybox = sky;
            DynamicGI.UpdateEnvironment();
        }

        // ---------------------------------------------------------------- photos
        public IEnumerable<(string name, Vector3 cam, Vector3 target)> PhotoSpots(RegionContext c)
        {
            Vector3 P(float u, float v, float up)
            {
                var t = TileLocal(u, v);
                float x = c.origin.x + t.x, z = c.origin.z + t.y;
                return new Vector3(x, Mathf.Max(c.groundY(x, z), WorldLayout.SeaLevel) + up, z);
            }
            Vector3 A(float u, float v, float y) { var t = TileLocal(u, v); return new Vector3(c.origin.x + t.x, c.origin.y + y, c.origin.z + t.y); }
            // Screenshots.Shot does not create its folder (only CaptureAll does); the sandbox's first shot threw without it
            System.IO.Directory.CreateDirectory(System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Logs/Shots")));
            yield return ("01_aerial_from_sea", A(-95f, -95f, 52f), A(-10f, 80f, 4f));
            yield return ("02_aerial_over_park", A(120f, 205f, 62f), A(-20f, 70f, 0f));
            yield return ("03_dusk_promenade", P(150f, 6f, 1.7f), P(-60f, 30f, 9f));
            yield return ("04_main_gate", P(6f, 2f, 1.7f), P(-20f, 70f, 13f));
            yield return ("05_under_the_wheel", P(-28f, 70f, 1.7f), P(-70f, 98f, 19f));
            yield return ("06_carousel_waltzer", P(68f, 26f, 1.7f), P(40f, 52f, 3.5f));
            yield return ("07_arcade_interior", P(209f, 27.5f, 1.7f), P(181f, 27f, 1.2f));
            yield return ("08_pier_deck", A(1.5f, -40f, 1.85f), A(0f, -270f, 4f));
            yield return ("09_beach_seawall", P(-150f, -32f, 1.7f), P(-70f, 60f, 14f));
            yield return ("10_coaster", P(12f, 108f, 1.7f), P(80f, 140f, 9f));
            yield return ("15_ghost_train", P(-78f, 128f, 1.7f), P(-104f, 145f, 5f));
            yield return ("11_car_park_cordon", P(10f, 255f, 1.7f), P(0f, 160f, 8f));
            yield return ("12_safehouse", P(-246f, 4f, 1.7f), P(-262f, 16f, 2.2f));
            yield return ("13_pier_gate_crescendo", P(9f, 6f, 1.7f), A(0f, -12f, 2.5f));
            yield return ("14_pier_end_lookback", A(8f, -262f, 1.9f), A(-50f, 90f, 18f));
        }
    }
}
