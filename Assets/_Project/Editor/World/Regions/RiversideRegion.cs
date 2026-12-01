using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Pont-yr-Alcan ("tinplate bridge"): an original Tawe-valley village on the tile north of Morriston (remaster,
    /// 2026-11-30). Grey Pennant-stone terraces with slate roofs along a high street, a big nonconformist chapel whose
    /// wedding reception went wrong, the River Tawe with a three-arch stone bridge, a weir and a steel footbridge, the
    /// rugby club, allotments, a playground, the ruins of the tinplate works under its tall chimney, and the old valley
    /// railway (now a cycle path) on a shelf along the east hillside, crossing a side cwm on a viaduct.
    ///
    /// Local coordinates: x east, z north, metres from the tile centre; the flat pad is y = 0 (WorldLayout.PadHeight).
    /// The river runs north to south (it flows south, towards Morriston and Swansea) east of the high street.
    /// Files: this one (layout, ground, build order, photos), .Kit (materials, textures, signs, mesh helpers),
    /// .Town (roads, terraces, shops, pub, chapel, manse), .Valley (river, bridges, weir, viaduct, works, rugby,
    /// allotments, playground, trees), .Life (wedding, props, cars, lights, loot, zombies, zones, grade).
    /// </summary>
    public partial class RiversideRegion : IRegionBuilder
    {
        public string Id => "riverside";
        public string DisplayName => "Pont-yr-Alcan";
        public IGroundShaper Ground => new Shape();

        // ------------------------------------------------------------------ layout constants (local metres)
        public const float WeirZ = 10f;              // the weir across the Tawe, south of the stone bridge
        public const float WaterUp = -1.3f, WaterDown = -2.4f;   // water level above / below the weir
        public const float RiverHalf = 15f;           // half the water width (30 m river)
        public const float BridgeZ = 60f;             // the stone road bridge (east-west)
        public const float FootbridgeZ = -282f;       // the steel footbridge (allotments to the rugby club)
        public const float RailX = 382f, RailY = 15f; // the old railway shelf on the east hillside
        public const float CwmZ = 70f;                // the side cwm the viaduct crosses
        public const float ViaductHalf = 38f;         // viaduct runs CwmZ +- this
        public const float ChapelZ = 98f;             // chapel centre (front faces the main road, east)
        public const float QuarryY = 11f;             // floor of the old quarry on the west hillside (the horde's sleep site)
        public const float HighStreetZ0 = -215f, HighStreetZ1 = 58f;

        /// <summary>Centre line of the river (local x) at local z.</summary>
        public static float RiverX(float z) => 86f + 18f * Mathf.Sin((z + 100f) / 170f) + 7f * Mathf.Sin(z / 63f);

        /// <summary>Water surface height (local y) at z: a step at the weir.</summary>
        public static float WaterAt(float z) => Mathf.Lerp(WaterDown, WaterUp, Mathf.SmoothStep(0f, 1f, (z - WeirZ + 1.5f) / 3f));

        /// <summary>Where the river has stone walls on both banks (the village reach) instead of grassy banks.</summary>
        public static bool Walled(float z) => z > -170f && z < 205f;

        static float S01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>The valley: flat floor, wooded hills either side, the river channel, the cwm and the railway shelf.</summary>
        public static float GroundAt(float x, float z)
        {
            float xw = -238f + 10f * Mathf.Sin(z / 97f), xe = 272f + 12f * Mathf.Sin(z / 121f + 1f);
            float h = 0f;
            if (x < xw) h = 50f * Mathf.Pow(S01((xw - x) / 255f), 1.2f);
            else if (x > xe) h = 46f * Mathf.Pow(S01((x - xe) / 235f), 1.25f);
            if (h > 0f) h += (Mathf.PerlinNoise(x * 0.011f + 7f, z * 0.011f + 3f) - 0.5f) * 9f * Mathf.Clamp01(h / 8f);
            // the side cwm on the east hillside: a V-shaped dingle running down to the valley floor
            if (x > xe - 30f)
            {
                float floor = Mathf.Max(0f, x - 300f) * 0.045f;
                float side = floor + Mathf.Abs(z - CwmZ - (x - 300f) * 0.08f) * 0.42f;
                h = Mathf.Min(h, Mathf.Max(side, 0f));
            }
            // the old quarry on the west hillside: a level floor cut into the slope, sheer faces behind it
            if (x < -320f && x > -420f && z > -255f && z < -165f)
            {
                float inX = Mathf.Min(x + 420f, -320f - x), inZ = Mathf.Min(z + 255f, -165f - z);
                float k = S01(Mathf.Min(inX, inZ) / 4f);
                h = Mathf.Lerp(h, Mathf.Min(h, QuarryY), k);
            }
            // the railway shelf: level at RailY, cut into the hill (or built up) except across the cwm (the viaduct)
            float dr = Mathf.Abs(x - RailX);
            if (dr < 16f)
            {
                float span = Mathf.Abs(z - CwmZ);
                float w = S01((dr - 4.5f) / 11f);
                float shelf = Mathf.Lerp(RailY, h, w);
                if (span > ViaductHalf + 4f) h = shelf;
                else if (span > ViaductHalf - 6f) h = Mathf.Lerp(h, shelf, S01((span - ViaductHalf + 6f) / 10f));
            }
            // the river channel
            float d = Mathf.Abs(x - RiverX(z));
            float bank = Walled(z) ? 2.2f : 8f;
            if (d < RiverHalf + bank)
            {
                float water = WaterAt(z);
                float bed;
                if (d < RiverHalf)
                {
                    float k = d / RiverHalf;
                    bed = water - 0.3f - 1.5f * (1f - k * k) + (Mathf.PerlinNoise(x * 0.09f, z * 0.09f) - 0.5f) * 0.5f;
                }
                else bed = Mathf.Lerp(water - 0.3f, h, S01((d - RiverHalf) / bank));
                h = Mathf.Min(h, bed);
            }
            return h;
        }

        sealed class Shape : IGroundShaper
        {
            public float Offset(float localX, float localZ) => GroundAt(localX, localZ);
        }

        // ------------------------------------------------------------------ build
        RegionContext C;
        BuildCtx B;
        Transform root, town, valley, life, statics;

        /// <summary>World position of a local point on the real ground (terrain sample) plus up.</summary>
        Vector3 W(float x, float z, float up = 0f) => C.W(x, z, up);
        /// <summary>World position of a local point on the designed ground (the shaper's height) plus up.</summary>
        Vector3 G(float x, float z, float up = 0f) => new Vector3(C.origin.x + x, C.origin.y + GroundAt(x, z) + up, C.origin.z + z);
        Vector3 L(float x, float y, float z) => new Vector3(C.origin.x + x, C.origin.y + y, C.origin.z + z);

        public void Build(RegionContext ctx)
        {
            C = ctx; B = ctx.build;
            var t0 = System.DateTime.Now;
            root = ctx.root;
            // everything below is laid out in world coordinates under nodes at the origin
            root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.localScale = Vector3.one;
            town =BuildKit.Node(root, "Town", Vector3.zero).transform;
            valley = BuildKit.Node(root, "Valley", Vector3.zero).transform;
            life = BuildKit.Node(root, "Life", Vector3.zero).transform;
            statics = BuildKit.Node(root, "Static", Vector3.zero).transform;
            buildingsPlaced.Clear(); doorLanes.Clear(); shops.Clear(); kitStyle.Clear();

            PrepareKit();                 // materials, textures, signs, kit prefabs
            Log("kit ready");
            PaintTerrain();
            Log("terrain painted");
            BuildRoads();
            Log("roads");
            BuildHighStreet();
            BuildTerraces();
            Log("terraces");
            BuildChapel();
            Log("chapel");
            BuildGraveyard();
            BuildManse();
            Log("town");
            BuildRiver();
            BuildStoneBridge();
            BuildFootbridge();
            BuildRailwayAndViaduct();
            BuildWorks();
            BuildRugbyClub();
            BuildAllotments();
            BuildPark();
            Log("valley");
            BuildRestCentre();
            BuildStreetLife();
            BuildStreetDressing();
            BuildNorthBarricade();
            PlantTrees();
            Log("life");
            Gameplay();
            Grade();
            Finish();
            Debug.Log($"[Riverside] built in {(System.DateTime.Now - t0).TotalSeconds:0.0}s");
        }

        // timestamped (lead, 13:40): build11 and the buildings stream's full3 both stalled 25-29 minutes after the
        // Siswrn Hair sign; a future stall names its own place
        void Log(string what) => Debug.Log($"[Riverside] {System.DateTime.Now:HH:mm:ss} {what}");

        /// <summary>Material pass, mesh merge per 64 m cell, tangents for the normal maps, static flags.</summary>
        void Finish()
        {
            DetailFacades();
            // any shared-kit material whose shader failed (a magenta car in the sandbox photos) gets a plain paint
            // (URP draws built-in shaders such as Standard in magenta although the shader itself is "supported")
            var broken = new HashSet<string>();
            var converted = new Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    var src = ms[i];
                    if (!src) continue;
                    string sn = src.shader ? src.shader.name : "";
                    bool bad = !src.shader || !src.shader.isSupported || sn.Contains("InternalErrorShader") || sn == "Standard" || sn.StartsWith("Legacy Shaders/") || sn.StartsWith("Autodesk") || sn.StartsWith("Standard (");
                    if (!bad) continue;
                    if (!converted.TryGetValue(src, out var m))
                    {
                        m = new Material(lit) { name = "Riv_fix_" + src.name };
                        if (src.HasProperty("_MainTex") && src.GetTexture("_MainTex")) m.SetTexture("_BaseMap", src.GetTexture("_MainTex"));
                        m.SetColor("_BaseColor", src.HasProperty("_Color") ? src.GetColor("_Color") : new Color(0.24f, 0.25f, 0.27f));
                        m.SetFloat("_Smoothness", 0.5f);
                        converted[src] = m = SaveMat(m);
                    }
                    broken.Add(src.name + " (" + (sn.Length > 0 ? sn : "none") + ")");
                    ms[i] = m; changed = true;
                }
                if (changed) r.sharedMaterials = ms;
            }
            if (broken.Count > 0) Debug.LogWarning("[Riverside] replaced materials with broken shaders: " + string.Join(", ", broken));
            MergeStaticKit();
            RetextureKitParts(root);
            // everything built from parts merges into one mesh per material per cell; trees, Poly Haven props with
            // their own LODs, lights, water and the grade stay as they are
            foreach (var t in new[] { town, valley, life, statics })
            {
                MeshCombiner.Context = t == life ? "Props" : "Buildings";
                MeshCombiner.CombineCells(t, 128f, "Riverside_" + t.name);   // 128 m cells: about 1500 renderers instead of 2900
            }
            MeshCombiner.Context = "Buildings";
            int tangents = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                if (!m || AssetDatabase.Contains(m)) continue;
                if (m.tangents == null || m.tangents.Length != m.vertexCount) { if (m.normals.Length == m.vertexCount && m.uv.Length == m.vertexCount) { m.RecalculateTangents(); tangents++; } }
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.GetComponentInParent<LODGroup>() || t.GetComponent<Light>() || t.name.StartsWith("Water") || t.name.StartsWith("Mist")) continue;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            }
            int renderers = root.GetComponentsInChildren<Renderer>(true).Length;
            var parts = new System.Text.StringBuilder();
            foreach (Transform c in root) parts.Append($"{c.name} {c.GetComponentsInChildren<Renderer>(true).Length}, ");
            Debug.Log("[Riverside] renderers by group: " + parts);
            int lights = root.GetComponentsInChildren<Light>(true).Length;
            Debug.Log($"[Riverside] finished: {renderers} renderers, {lights} lights, {tangents} meshes given tangents, {B.lootPoints.Count} loot points, {B.containers.Count} containers");
        }

        // ------------------------------------------------------------------ photos
        public IEnumerable<(string name, Vector3 cam, Vector3 target)> PhotoSpots(RegionContext ctx)
        {
            C = ctx;
            const float eye = 1.7f;
            yield return ("01_south_entry", G(-3f, -330f, eye), G(2f, -150f, 6f));
            yield return ("02_high_street", G(-3.5f, -175f, eye), G(1f, -40f, 4f));
            yield return ("03_chapel_tower", G(7f, 70f, eye), G(-22f, ChapelZ, 7f));
            yield return ("04_bus_queue_rest_centre", G(-6f, 168f, eye), G(-14f, ChapelZ + 4f, 2.5f));
            yield return ("05_bridge_from_park", G(58f, 18f, eye), G(104f, BridgeZ, 0.5f));
            yield return ("06_weir_mist", G(RiverX(-24f) - RiverHalf - 1.2f, -24f, 1.05f + eye), G(RiverX(WeirZ) + 4f, WeirZ, -2f));
            yield return ("07_works_chimney", G(150f, 120f, eye), G(225f, 255f, 14f));
            yield return ("08_rugby_pitch", G(150f, -265f, eye + 1.2f), G(205f, -150f, 3f));
            yield return ("09_viaduct", G(250f, 20f, eye), G(RailX, CwmZ, 10f));
            yield return ("10_footbridge_allotments", G(20f, -305f, eye), G(RiverX(FootbridgeZ), FootbridgeZ, 1f));
            yield return ("11_teras_alcan", G(-60.2f, -238f, eye), G(-63f, -140f, 3.5f));
            yield return ("12_pub_interior", PubCam(), PubTarget());
            yield return ("13_north_barricade", G(-12f, 318f, eye), G(-22f, 340f, 1.2f));
            yield return ("14_safehouse", SafeCam(), SafeTarget());
            yield return ("20_aerial_south", G(-260f, -470f, 150f), G(20f, 20f, 0f));
            yield return ("21_aerial_north_east", G(330f, 430f, 130f), G(0f, -20f, 0f));
            yield return ("22_aerial_village", G(140f, -120f, 70f), G(-30f, 60f, 0f));
        }
    }
}
