using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Swansea city centre on the night it fell (remaster 2026-11-30). An original layout inspired by the real centre:
    /// a 1970s covered shopping centre beside a bus interchange (the Quadrant), a wide dual carriageway across the
    /// middle (the Kingsway), a pedestrian high street, a square by the old castle wall (Castle Square) and a hotel
    /// tower burning at the far end of the view (the Meridian Tower's place on the skyline). All names are made up.
    ///
    /// Tile (0, -1024). Local x east, z north, metres from the tile centre; the pad is flat at y = 6.
    /// Roads: Cambrian Way (E-W, z 0, dual carriageway from the west entry), Gower Street (z +170), Picton Street
    /// (z -160); High Street (N-S, x 0, from the north entry down to Owain Square), Mansel Road (x -230), Tawe Road (x +230).
    /// Core interior: Tawe Gate Shopping Centre (x 16..150, z -100..-16). Landmark: Harbourlight Hotel (x 0, z -322).
    /// </summary>
    public partial class CityRegion : IRegionBuilder
    {
        public string Id => "city";
        public string DisplayName => "Swansea City Centre";
        public IGroundShaper Ground => null;

        RegionContext ctx;
        BuildCtx bc;
        System.Random rng;
        Transform root, props, lightsRoot, fxRoot;
        Vector3 O;           // tile centre at pad height
        float G;             // pad height

        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        int Ri(int a, int b) => rng.Next(a, b);
        bool Chance(float p) => rng.NextDouble() < p;
        T Pick<T>(IList<T> l) => l[rng.Next(l.Count)];
        /// <summary>World position from local section coordinates (y above the pad).</summary>
        Vector3 L(float x, float y, float z) => new Vector3(O.x + x, G + y, O.z + z);

        // ------------------------------------------------------------------ street plan
        public const float Pave = 4.5f;                                   // pavement width
        static readonly (string name, float z, float w, float x0, float x1)[] EW =
        {
            ("Gower Street", 170f, 11f, -380f, 380f),
            ("Cambrian Way", 0f, 20f, -420f, 380f),     // dual carriageway, runs out to the west entry
            ("Picton Street", -160f, 11f, -380f, 380f),
        };
        static readonly (string name, float x, float w, float z0, float z1)[] NS =
        {
            ("Mansel Road", -230f, 11f, -380f, 380f),
            ("High Street", 0f, 12f, -196f, 420f),       // from the north entry to Owain Square
            ("Tawe Road", 230f, 11f, -380f, 380f),
        };
        public const float Edge = 372f;                                   // outer face of the outermost blocks

        public void Build(RegionContext context)
        {
            ctx = context; bc = ctx.build; rng = new System.Random(1846);
            O = ctx.origin; G = O.y;
            CityKit.Begin(ctx.genDir, bc.font ? bc.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            root = ctx.root;
            props = Node(root, "Props");
            lightsRoot = Node(root, "Lights");
            fxRoot = Node(root, "Fires");
            var t0 = System.DateTime.Now;

            BuildStreets();
            BuildBlocks();
            BuildMall();
            BuildBusStation();
            BuildCarPark();
            BuildSquareAndHotel();
            BuildCheckpoint();
            BuildIncidents();
            BuildStreetDressing();
            // rework 2 (MAP008): the shared street layer on every street: leaf drifts and silt in the gutters,
            // litter and posters, bag piles, the odd quiet story (decals and collider-free props only)
            var dressing = new List<StreetDressing.Street>();
            foreach (var r in EW)
                dressing.Add(new StreetDressing.Street { a = new Vector2(O.x + r.x0, O.z + r.z), b = new Vector2(O.x + r.x1, O.z + r.z), width = r.w, pave = Pave, shops = true });
            foreach (var r in NS)
                dressing.Add(new StreetDressing.Street { a = new Vector2(O.x + r.x, O.z + r.z0), b = new Vector2(O.x + r.x, O.z + r.z1), width = r.w, pave = Pave, shops = true });
            // (the city stands on a pad above the terrain: the dressing takes the floor at street level G)
            StreetDressing.Dress(props, dressing, 1846, $"{ctx.genDir}/Meshes/Dressing/City.asset", G);
            BuildGameplay();
            BuildGrade();

            CityKit.SaveAll(root);
            int renderers = root.GetComponentsInChildren<Renderer>(true).Length;
            int lights = root.GetComponentsInChildren<Light>(true).Length;
            Debug.Log($"[City] built in {(System.DateTime.Now - t0).TotalSeconds:0.0}s: {renderers} renderers, {lights} lights ({CityKit.LightCount} placed by the city, {CityKit.ShadowLights} with shadows), " +
                      $"{spawners} spawners, {regions} regions, {lootPoints} loot points");
            if (lights > 30) Debug.LogError($"[City] {lights} realtime lights: over the section's budget of ~24");
        }

        /// <summary>A mesh batch whose default frame is the section's own coordinates; its meshes sit at local (x, z).</summary>
        MeshBatch Batch(float x, float z) => new MeshBatch(L(x, 0f, z), Matrix4x4.Translate(L(0f, 0f, 0f)));

        static Transform Node(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // ------------------------------------------------------------------ gameplay hooks
        int spawners, regions, lootPoints;

        void Region(string name, float x, float z, float radius, int priority, string flavor)
        {
            var go = new GameObject("Region_" + name);
            go.transform.SetParent(bc.regions ? bc.regions : root, false);
            go.transform.position = L(x, 0f, z);
            var r = go.AddComponent<RegionZone>();
            r.regionName = name; r.radius = radius; r.priority = priority; r.flavor = flavor;
            regions++;
        }

        ZombieSpawner Spawner(float x, float z, float radius, int max, ZombieVariant special = ZombieVariant.Walker, float weight = 0f)
        {
            var go = new GameObject("ZombieSpawner");
            go.transform.SetParent(bc.spawners ? bc.spawners : root, false);
            go.transform.position = L(x, 0.15f, z);
            var s = go.AddComponent<ZombieSpawner>();
            s.radius = radius; s.maxAlive = max;
            s.walkerWeight = 1f; s.runnerWeight = 0.08f; s.bruteWeight = 0.07f;   // the city is the worst place on the map
            s.soldierWeight = special == ZombieVariant.Soldier ? weight : 0f;
            s.policeWeight = special == ZombieVariant.Police ? weight : 0f;
            s.firefighterWeight = special == ZombieVariant.Firefighter ? weight : 0f;
            spawners++;
            return s;
        }

        void Loot(Transform parent, Vector3 world, string table, float chance = 0.65f)
        {
            var lp = BuildKit.LootPoint(bc, parent, parent.InverseTransformPoint(world), table, chance);
            lootPoints++;
        }

        void BuildGameplay()
        {
            Region("Swansea City Centre", 0f, 0f, 400f, 0, "The city fell in one night. It is still burning.");
            Region("Cambrian Way", -150f, 0f, 120f, 1, "Four lanes, all of them blocked.");
            Region("High Street", 0f, 110f, 90f, 1, "The shops were boarded up by Tuesday. It didn't help.");
            Region("Tawe Gate Shopping Centre", 83f, -58f, 75f, 3, "Everything must go.");
            Region("Food Court", 134f, -40f, 20f, 4, "Last orders were a long time ago.");
            Region("Security Office", 40f, -75f, 7f, 5, "Steel door, CCTV, a kettle. Home, for now.");
            Region("Tawe Interchange", -100f, -75f, 70f, 3, "Bring the shutters down and it's the safest place in the city. Bringing them down is loud.");
            Region("Holdouts' Corner", -172f, -28f, 10f, 5, "Somebody sealed this place once. The chalk cross says it worked.");
            Region("Mariners Car Park", 172f, 80f, 50f, 3, "Four floors of cars, and something sleeping on every one.");
            Region("Cambrian Way Checkpoint", -10f, 262f, 45f, 4, "The army held the line here for six hours.");
            Region("Owain Square", 0f, -250f, 65f, 3, "The fountain still runs. It runs red.");
            Region("Assembly Point", 53f, -218f, 22f, 4, "They told everyone to come here.");
            Region("Castle Wall", -86f, -232f, 20f, 4, "Seven hundred years of keeping people out.");
            Region("Harbourlight Hotel", 0f, -322f, 35f, 4, "Seven floors of fire above a lobby nobody left.");
            Region("Fire on Cambrian Way", 88f, 12f, 30f, 2, "The crews ran out of water before they ran out of fire.");
            Region("Gower Street Pile-up", 0f, 168f, 25f, 2, "Three ambulances, one junction.");
            Region("Gower Street", 0f, 170f, 150f, 1, "");
            Region("Picton Street", 0f, -160f, 150f, 1, "");
            Region("Mansel Road", -230f, 0f, 150f, 1, "");
            Region("Tawe Road", 230f, 0f, 150f, 1, "");

            // spawners: dense everywhere, denser where people ran to
            for (float x = -330f; x <= 330f; x += 95f)
            for (float z = -330f; z <= 330f; z += 95f)
                Spawner(x, z, 42f, Ri(5, 9));
            var ss = Spawner(83f, -40f, 30f, 10); ss.runnerWeight = 0.15f;                 // mall atrium
            Spawner(134f, -40f, 14f, 6);                                                   // food court
            Spawner(115f, -125f, 20f, 6);                                                  // loading yard
            var bus = Spawner(-100f, -80f, 40f, 12); bus.crawlerWeight = 0.25f;            // the evacuation queue
            Spawner(0f, 262f, 35f, 10, ZombieVariant.Soldier, 0.6f);                       // the checkpoint
            Spawner(-60f, 0f, 30f, 8, ZombieVariant.Police, 0.5f);                         // police cordon on Cambrian Way
            Spawner(70f, 4f, 30f, 8, ZombieVariant.Firefighter, 0.4f);                     // the fire crews
            var sq = Spawner(0f, -250f, 45f, 12); sq.bruteWeight = 0.15f;                  // Owain Square
            var ht = Spawner(0f, -300f, 25f, 8); ht.firefighterWeight = 0.25f;             // the hotel forecourt
            Spawner(172f, 80f, 30f, 7);                                                    // car park
        }

        // ------------------------------------------------------------------ the grade (art direction: smoky evening)
        void BuildGrade()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ctx.genDir + "/CityGrade.asset");
            // the art bible's "The Tower Burns": the fire is warm and the streets cool through light colour alone (WB 0),
            // split toning teal shadows / amber highlights, hard contrast, strong bloom on the fire, grain in the darks
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(GradeExposure); ca.contrast.Override(14f); ca.saturation.Override(-5f); ca.colorFilter.Override(Color.white);
            var lgg = profile.Add<LiftGammaGain>(true); lgg.lift.Override(new Vector4(1f, 1f, 1.02f, 0.035f));   // no crushed blacks
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(0f); wb.tint.Override(0f);
            var split = profile.Add<SplitToning>(true);
            split.shadows.Override(new Color(0.118f, 0.165f, 0.227f)); split.highlights.Override(new Color(1f, 0.69f, 0.44f)); split.balance.Override(10f);
            var curves = profile.Add<ColorCurves>(true);
            curves.lumVsSat.Override(new TextureCurve(new[] { new Keyframe(0f, 0.3f), new Keyframe(0.12f, 0.38f), new Keyframe(0.3f, 0.5f), new Keyframe(1f, 0.5f) }, 0.5f, false, new Vector2(0f, 1f)));
            curves.satVsSat.Override(new TextureCurve(new[] { new Keyframe(0f, 0.3f), new Keyframe(0.2f, 0.32f), new Keyframe(0.4f, 0.42f), new Keyframe(0.55f, 0.5f), new Keyframe(0.75f, 0.56f), new Keyframe(1f, 0.58f) }, 0.5f, false, new Vector2(0f, 1f)));
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(1f); bloom.intensity.Override(0.6f); bloom.scatter.Override(0.7f);
            var grain = profile.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin2); grain.intensity.Override(0.4f); grain.response.Override(0.85f);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.26f); vig.smoothness.Override(0.45f); vig.center.Override(new Vector2(0.5f, 0.42f)); vig.color.Override(Color.black);
            var chroma = profile.Add<ChromaticAberration>(true); chroma.intensity.Override(0f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var go = new GameObject("CityGradeVolume");
            go.transform.SetParent(root, false);
            go.transform.position = L(0f, 100f, 0f);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(820f, 340f, 820f);
            go.layer = Layers.IgnoreRaycast;
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = false;
            vol.blendDistance = 60f;
            vol.priority = 10f;
            vol.sharedProfile = profile;

            // wet streets: box-projected reflection probes over the main streets pick up the fires and the beacons
            foreach (var (x, z, sx, sz) in new[] { (0f, 60f, 40f, 200f), (-60f, 0f, 200f, 40f), (83f, -40f, 140f, 50f), (0f, -250f, 160f, 120f) })
            {
                var pg = new GameObject("ReflectionProbe");
                pg.transform.SetParent(lightsRoot, false);
                pg.transform.position = L(x, 4f, z);
                var p = pg.AddComponent<ReflectionProbe>();
                p.mode = ReflectionProbeMode.Baked;
                p.boxProjection = true;
                p.size = new Vector3(sx, 30f, sz);
                p.center = new Vector3(0f, 11f, 0f);
                p.resolution = 256;
                p.intensity = 1f;
                probes.Add(p);
            }
        }
        readonly List<ReflectionProbe> probes = new List<ReflectionProbe>();
        bool probesBaked;
        public const float GradeExposure = 1.1f;    // 0.6 left the facades unreadable; the night ambient carries the darkness

        /// <summary>
        /// The city's night atmosphere from the art bible ("The Tower Burns": no moon, a fire-lit cloud base, fog lighter
        /// than the ambient). Global lighting belongs to the graphics stream's section-atmosphere blend; the sandbox calls
        /// this so the section can be judged in its own light, and the integration pass can feed the same numbers to it.
        /// </summary>
        public static void ApplyNightAtmosphere()
        {
            // the key: the fire-lit cloud base over the burning tower, a low warm light from the south with soft shadows
            // (the bible: "the burning tower is the key light ... lighting the streets from 30-60 degrees above"). Without
            // it the lead's review read every facade as an untextured black box.
            var sun = RenderSettings.sun;
            if (sun)
            {
                sun.intensity = 0.34f; sun.color = new Color(1f, 0.6f, 0.36f);
                sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.75f;
                sun.transform.rotation = Quaternion.Euler(30f, 12f, 0f);   // travelling north, away from the tower
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // the bible's ambient (#2A1E1A / #1B1B22 / #0C0C0E) lifted about 2.5x: facades, kerbs and a zombie at 30 m must
            // read without a torch; the darkness comes from the grade's contrast, not from crushed blacks
            RenderSettings.ambientSkyColor = new Color(0.44f, 0.33f, 0.28f);
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.29f, 0.34f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.11f, 0.12f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.34f, 0.27f, 0.24f);                // lighter than the ambient (bible rule): silhouettes read against it
            RenderSettings.fogDensity = 0.0042f;                                     // 95% at ~410 m (the bible's 0.0108 is ~160 m): the tower must read from any street until the Skyline layer exists
            // the night sky: a cloud base lit orange-brown by the fires at the horizon, cold and dark overhead. The same cube is
            // the default reflection, so no daylight is left in the wet streets (the first photos mirrored the day sky in them).
            const int N = 64;
            var cube = new Cubemap(N, TextureFormat.RGBAHalf, false) { name = "CityNightSky" };
            var px = new Color[N * N];
            Color zenith = new Color(0.018f, 0.02f, 0.03f), cloud = new Color(0.09f, 0.055f, 0.04f), glow = new Color(0.22f, 0.1f, 0.05f), ground = new Color(0.015f, 0.014f, 0.016f);
            foreach (CubemapFace face in System.Enum.GetValues(typeof(CubemapFace)))
            {
                if (face == CubemapFace.Unknown) continue;
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // cube face texel -> direction; elevation decides the colour (row 0 is the top of a side face)
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    Vector3 d;
                    switch (face)
                    {
                        case CubemapFace.PositiveX: d = new Vector3(1f, -v, -u); break;
                        case CubemapFace.NegativeX: d = new Vector3(-1f, -v, u); break;
                        case CubemapFace.PositiveY: d = new Vector3(u, 1f, v); break;
                        case CubemapFace.NegativeY: d = new Vector3(u, -1f, -v); break;
                        case CubemapFace.PositiveZ: d = new Vector3(u, -v, 1f); break;
                        default: d = new Vector3(-u, -v, -1f); break;
                    }
                    float e = d.normalized.y;
                    Color c = e < 0f ? Color.Lerp(cloud * 0.6f, ground, Mathf.Clamp01(-e * 4f))
                        : e < 0.12f ? Color.Lerp(glow, cloud, e / 0.12f) : Color.Lerp(cloud, zenith, Mathf.Clamp01((e - 0.12f) / 0.5f));
                    // the burning tower's glow on the cloud base to the south
                    float south = Mathf.Clamp01(-d.normalized.z);
                    c += new Color(0.12f, 0.045f, 0.01f) * south * south * Mathf.Clamp01(1f - Mathf.Abs(e - 0.15f) * 3f);
                    px[y * N + x] = c;
                }
                cube.SetPixels(px, face);
            }
            cube.Apply();
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
            var sky = new Material(Shader.Find("Skybox/Cubemap")) { name = "CityNightSky" };
            sky.SetTexture("_Tex", cube);
            sky.SetFloat("_Exposure", 1f);
            sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
            RenderSettings.skybox = sky;
            DynamicGI.UpdateEnvironment();
        }

        void BakeProbes()
        {
            if (probesBaked) return;
            probesBaked = true;
            int i = 0;
            foreach (var p in probes)
            {
                if (!p) continue;
                string path = $"{ctx.genDir}/ReflectionProbe_{i++}.exr";
                try
                {
                    if (!Lightmapping.BakeReflectionProbe(p, path)) { Debug.LogWarning("[City] reflection probe bake failed: " + path); continue; }
                    // a probe baked this way is not hooked up to the probe: use it as the probe's custom cubemap
                    var tex = AssetDatabase.LoadAssetAtPath<Texture>(path);
                    if (tex) { p.mode = ReflectionProbeMode.Custom; p.customBakedTexture = tex; }
                }
                catch (System.Exception e) { Debug.LogWarning("[City] reflection probe bake: " + e.Message); }
            }
        }

        // ------------------------------------------------------------------ photos
        public IEnumerable<(string name, Vector3 cam, Vector3 target)> PhotoSpots(RegionContext c)
        {
            ctx = c; O = c.origin; G = O.y;
            // Screenshots.Shot writes into Logs/Shots but only CaptureAll creates that folder
            System.IO.Directory.CreateDirectory(System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Logs/Shots")));
            if (root)
            {
                ShaderUtil.allowAsyncCompilation = false;
                // only in the section's own sandbox (its terrain is called SandboxTerrain): the world build keeps its global light
                if (GameObject.Find("SandboxTerrain")) ApplyNightAtmosphere();
                CityKit.WarmParticles(root, 9f);
                BakeProbes();
            }
            // the first render after a build can have stale lighting globals: one throwaway frame
            yield return ("00_warmup", L(0, 30, 300), L(0, 0, 0));
            yield return ("01_aerial_north", L(-60f, 130f, 120f), L(20f, 0f, -170f));
            yield return ("02_aerial_mall_hotel", L(220f, 110f, -20f), L(30f, 0f, -200f));
            yield return ("03_high_street_south", L(-3f, 1.7f, 120f), L(0f, 12f, -300f));
            yield return ("04_checkpoint", L(5f, 1.7f, 312f), L(-15f, 2f, 255f));
            yield return ("05_cambrian_way", L(-150f, 1.7f, -4f), L(40f, 3f, 2f));
            yield return ("06_mall_entrance", L(-12f, 1.7f, -50f), L(30f, 4f, -40f));
            yield return ("07_mall_atrium", L(24f, 1.7f, -38f), L(118f, 5f, -42f));
            yield return ("08_mall_gallery", L(110f, 7.85f, -34f), L(30f, 5f, -44f));
            yield return ("09_food_court", L(120f, 1.7f, -30f), L(145f, 2f, -55f));
            yield return ("10_safehouse", L(37.5f, 1.7f, -71.6f), L(41f, 1.0f, -79f));
            yield return ("11_bus_station", L(-20f, 1.7f, -30f), L(-120f, 2f, -95f));
            yield return ("11b_bus_station_seal", L(-150f, 1.7f, -95f), L(-186f, 3f, -114f));
            yield return ("12_owain_square_hotel", L(-30f, 1.7f, -205f), L(0f, 25f, -322f));
            yield return ("13_hotel_lobby", L(-16f, 1.7f, -311f), L(14f, 1.5f, -326f));
            yield return ("14_hotel_corridor", L(-13f, 7.85f, -322f), L(8f, 7.4f, -322f));
            yield return ("15_car_park", L(146f, 4.9f, 46f), L(190f, 3.5f, 110f));
            yield return ("16_street_west", L(-300f, 1.7f, 90f), L(-230f, 4f, 170f));
            yield return ("17_tower_from_cambrian_way", L(-4f, 1.7f, 8f), L(0f, 45f, -322f));
        }
    }
}
