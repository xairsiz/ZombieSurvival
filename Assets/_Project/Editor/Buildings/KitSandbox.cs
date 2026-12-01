using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The building kit's test street (rework 2, MAP007): a terraced street on a slope with every house variant, a row of
    /// shops, the chapel and a pub, lit like the game, photographed from street level and from the air into
    /// Logs/Shots/Kit_*.png. For fast iteration on the kit without the 12-minute map build.
    /// Batch: -executeMethod ZS.EditorTools.KitSandbox.Batch
    /// </summary>
    public static class KitSandbox
    {
        const float Slope = 0.035f;     // the street climbs 3.5% to the east, so the rooflines step
        static float Y(float x) => x * Slope;

        public static void Batch()
        {
            try
            {
                Build();
                // MAP010: the building audit over the sandbox street (the containers' colliders, the doorways)
                var roots = new System.Collections.Generic.List<Transform>();
                foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) roots.Add(go.transform);
                var rep = BuildingAudit.Run(roots, 0, 60);
                Debug.Log($"[KitSandbox] building audit: {rep.Summary()}");
                foreach (var n in rep.notes) Debug.Log($"[KitSandbox] building audit: {n}");
                Photos();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static BuildCtx ctx;
        static readonly List<Transform> north = new List<Transform>(), south = new List<Transform>();
        public static Transform Chapel, Pub, ShopRow;

        public static void Build()
        {
            var t0 = DateTime.Now;
            ProjectSetup.Apply();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string gen = PrototypeBuilder.GenDir;
            PrototypeBuilder.EnsureFolder(gen);
            MaterialLibrary.ClearCache();
            MeshFactory.ClearCache();
            KitMeshes.Reset();
            var toonBase = Resources.Load<Material>("ZS_ToonBase");
            if (toonBase && toonBase.HasProperty("_GrimeMap") && !toonBase.GetTexture("_GrimeMap")) toonBase.SetTexture("_GrimeMap", DetailTextures.EnsureGrimeMap());
            MeshCombiner.DetailArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>(gen + "/DetailArray.asset");
            if (!MeshCombiner.DetailArray) MeshCombiner.DetailArray = DetailTextures.BuildDetailArray(gen);
            MeshCombiner.DetailNormalArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>(gen + "/DetailNormalArray.asset");
            if (!MeshCombiner.DetailNormalArray) MeshCombiner.DetailNormalArray = DetailTextures.BuildNormalArray(gen);
            var cat = ItemCatalogBuilder.Build(false);
            ctx = new BuildCtx { cat = cat, font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") };
            var world = new GameObject("World").transform;
            Transform Child(string n) { var g = new GameObject(n); g.transform.SetParent(world, false); return g.transform; }
            ctx.roads = Child("Roads"); ctx.buildings = Child("Buildings"); ctx.props = Child("Props");
            ctx.vegetation = Child("Vegetation"); ctx.loot = Child("LootSpawns"); ctx.spawners = Child("Spawners"); ctx.regions = Child("Regions");
            PrototypeBuilder.SetupLightingForSandbox();
            GraffitiKit.Bake(gen);
            MeshFactory.DefaultBevelSteps = 1;
            try
            {
                Ground(ctx.roads);
                Terraces();
                ExtraBuildings();
            }
            finally { MeshFactory.DefaultBevelSteps = 2; }
            PrototypeBuilder.CreatePostProcessingForSandbox();
            int renderers = world.GetComponentsInChildren<Renderer>().Length;
            int tris = 0;
            foreach (var mf in world.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh) tris += mf.sharedMesh.triangles.Length / 3;
            Debug.Log($"[KitSandbox] built in {(DateTime.Now - t0).TotalSeconds:0.0}s: {renderers} renderers, {tris} triangles (all LODs)");
            foreach (var b in north) LogLods(b);
        }

        static void LogLods(Transform b)
        {
            var lg = b.GetComponentInChildren<LODGroup>();
            if (!lg) { Debug.LogWarning($"[KitSandbox] {b.name}: no LOD group"); return; }
            var lods = lg.GetLODs();
            var parts = new List<string>();
            for (int i = 0; i < lods.Length; i++)
            {
                int t = 0;
                foreach (var r in lods[i].renderers) if (r && r.GetComponent<MeshFilter>()) t += r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
                parts.Add($"LOD{i} {lods[i].renderers.Length} renderers {t} tris");
            }
            Debug.Log($"[KitSandbox] {b.name}: {string.Join(", ", parts)}");
        }

        // ---------------------------------------------------------------------------------------------- ground
        static void Ground(Transform roads)
        {
            float len = 160f, ang = Mathf.Atan(Slope) * Mathf.Rad2Deg;
            void Strip(string name, string tag, float z0, float z1, float y, Color c)
            {
                var go = ModelBuilder.Box(roads, name + "#" + tag, new Vector3(0, y - 0.25f, (z0 + z1) * 0.5f), new Vector3(len, 0.5f, z1 - z0), c, new Vector3(0, 0, ang), 0.01f);
                go.AddComponent<BoxCollider>().size = new Vector3(len, 0.5f, z1 - z0);
            }
            Strip("Road", "asphalt", -3.6f, 3.6f, -0.12f, new Color(0.36f, 0.36f, 0.37f));
            foreach (float s in new[] { -1f, 1f })
            {
                Strip("Pavement", "concrete", s > 0 ? 3.6f : -6.4f, s > 0 ? 6.4f : -3.6f, 0.0f, new Color(0.6f, 0.6f, 0.58f));
                Strip("Kerb", "kerb", s > 0 ? 3.45f : -3.75f, s > 0 ? 3.75f : -3.45f, 0.02f, new Color(0.62f, 0.62f, 0.6f));
                Strip("Backland", "grass", s > 0 ? 6.4f : -40f, s > 0 ? 40f : -6.4f, -0.05f, new Color(0.4f, 0.45f, 0.3f));
            }
            // the yard north of the backs: the fire station, a trading-estate unit, the petrol station, a turned house
            Strip("Yard", "concrete", 40f, 100f, -0.05f, new Color(0.55f, 0.55f, 0.53f));
            MeshCombiner.Context = "Roads";
            MeshCombiner.CombineExcluding(roads, null);
            MeshCombiner.Context = "Buildings";
        }

        // ---------------------------------------------------------------------------------------------- terraces
        static Transform Place(string name, Vector3 pos, float yaw, Action<Transform> build)
        {
            var go = new GameObject(name);
            go.transform.SetParent(ctx.buildings, false);
            build(go.transform);
            // the map bakes every building as a prefab: run the same merge here
            PrefabBaker.CombineForPrefab(go.transform);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            return go.transform;
        }

        static void Terraces()
        {
            var trims = new[] { UrbanKit.Stone, new Color(0.9f, 0.88f, 0.82f) };
            float x = -48f;
            int i = 0;
            // north side, facing the street (-Z): plain fronts, two gardens, open houses, a gap (an end-of-terrace gable)
            while (x < 46f)
            {
                bool garden = i == 4 || i == 5 || i == 6;
                bool open = i % 5 == 2;
                if (i == 9) { x += 6f; i++; continue; }      // a gap: the next house shows its gable end
                float w = UrbanKit.TerraceWidth, d = UrbanKit.TerraceDepth;
                float setback = garden ? 1.75f : 0f;
                float cz = 6.4f + 0.3f + setback + d * 0.5f;
                var wall = UrbanKit.Renders[i % UrbanKit.Renders.Length];
                int k = i;
                var t = Place($"Terrace_{(open ? "Open_" : "")}{i:00}{(garden ? "_Garden" : "")}", new Vector3(x + w * 0.5f, Y(x + w * 0.5f), cz), 180f,
                    r => UrbanKit.TerraceHouse(r, ctx, wall, trims[k % 2], open, garden, k % UrbanKit.InteriorStyles, k % 3));
                north.Add(t);
                x += w; i++;
            }
            // south side: houses then the shop row
            x = -48f;
            for (int j = 0; j < 8; j++)
            {
                float w = UrbanKit.TerraceWidth, d = UrbanKit.TerraceDepth;
                float cz = -(6.4f + 0.3f + d * 0.5f);
                var wall = UrbanKit.Renders[(j * 3 + 1) % UrbanKit.Renders.Length];
                int k = j;
                south.Add(Place($"Terrace_S{j:00}", new Vector3(x + w * 0.5f, Y(x + w * 0.5f), cz), 0f,
                    r => UrbanKit.TerraceHouse(r, ctx, wall, UrbanKit.Stone, k == 3, false, 0, k % 3)));
                x += w;
            }
        }

        /// <summary>Shops, the pub and the chapel (filled in as the kit grows).</summary>
        static void ExtraBuildings()
        {
            float x = -48f + 8 * UrbanKit.TerraceWidth + 2f;
            int n = 0;
            for (int j = 0; j < UrbanKit.ShopTypes.Length && x < 40f; j++)
            {
                float w = UrbanKit.ShopWidth, d = UrbanKit.ShopDepth;
                var type = UrbanKit.ShopTypes[j];
                var wall = UrbanKit.Renders[(j * 7 + 2) % UrbanKit.Renders.Length];
                var t = Place("Shop_" + type.sign.Replace(' ', '_'), new Vector3(x + w * 0.5f, Y(x + w * 0.5f), -(6.4f + 0.3f + d * 0.5f)), 0f,
                    r => UrbanKit.ShopUnit(r, ctx, type, wall, UrbanKit.Stone));
                if (n++ == 0) ShopRow = t;
                if (type.sign == "PUB") Pub = t;
                x += w;
            }
            // the chapels: the grand one past the north terrace, a plain one past the shops
            Chapel = Place("Tabernacle", new Vector3(66f, Y(66f), 6.7f + 15f), 180f, r => UrbanKit.Chapel(r, ctx, 21f, 30f, "TABERNACLE", true));
            PlainChapel = Place("Chapel", new Vector3(60f, Y(60f), -(6.7f + 9.5f)), 0f, r => UrbanKit.Chapel(r, ctx, 12f, 19f, "SALEM", false));
            // a supermarket from a real footprint (its OSM name is replaced by an invented one) and a seaside kiosk
            Store = Place("Iceland", new Vector3(-66f, Y(-66f), -(6.7f + 8f)), 0f, r => UrbanKit.Commercial(r, ctx, 18f, 16f, "ICELAND", new Color(0.2f, 0.35f, 0.6f), UrbanKit.Renders[7], "lt_store", 1, true));
            var kiosk = new GameObject("Kiosk_CHIPS").transform;
            kiosk.SetParent(ctx.buildings, false);
            kiosk.SetPositionAndRotation(new Vector3(-62f, Y(-62f), 5.4f), Quaternion.Euler(0, 0, 0));
            HouseKit.Kiosk(kiosk, 3.4f, 2.6f, 2.7f, new Color(0.55f, 0.72f, 0.66f), new Color(0.55f, 0.12f, 0.1f), 7);
            Kiosk = kiosk;
            // the yard (facing south, to the street): fire station, a unit, the petrol station, and a house turned 25
            // degrees (its brick courses and slate rows must follow it: UVs, not world-space triplanar)
            FireStation = Place("Morriston_Fire_Station", new Vector3(-45f, Y(-45f), 58f), 180f, r => UrbanKit.FireStation(r, ctx, 20f, 16f));
            Warehouse = Place("Warehouse_A", new Vector3(-8f, Y(-8f), 60f), 180f, r => UrbanKit.Warehouse(r, ctx, 16f, 22f, "UNIT 1", new Color(0.42f, 0.48f, 0.54f)));
            Petrol = Place("PetrolStation", new Vector3(30f, Y(30f), 62f), 180f, r => UrbanKit.PetrolStation(r, ctx));
            Turned = Place("Terrace_Turned", new Vector3(62f, Y(62f), 55f), 205f, r => UrbanKit.TerraceHouse(r, ctx, UrbanKit.Renders[3], UrbanKit.Stone, false, false, 0, 1));
            // rework 3b: the safehouse (where the game starts) as the map bakes it, so the audit sees its interior here
            Safehouse = Place("Safehouse", new Vector3(-70f, Y(-70f), 55f), 180f, r => UrbanKit.TerraceHouse(r, ctx, UrbanKit.Renders[7], UrbanKit.Stone, true, false, UrbanKit.SafehouseStyle, 2));
            // shipping containers by the unit: two side by side, one stacked, turned a little (as the map stacks them)
            var cc = new[] { new Color(0.55f, 0.25f, 0.2f), new Color(0.25f, 0.4f, 0.55f), new Color(0.62f, 0.5f, 0.18f) };
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(12f, Y(12f) + (i == 2 ? 2.62f : 0f), 48f + (i == 1 ? 2.8f : 0f));
                var box = Buildings.ShippingContainer(ctx, p, 90f + (i - 1) * 3f, cc[i], i == 0);
                if (i == 0) Containers = box;
            }
            LogLods(FireStation); LogLods(Warehouse); LogLods(Turned); LogLods(Containers);
            LogLods(Chapel); LogLods(PlainChapel); LogLods(Store);
            if (ShopRow) LogLods(ShopRow);
            if (Pub) LogLods(Pub);
        }

        public static Transform PlainChapel, Store, Kiosk, FireStation, Warehouse, Petrol, Turned, Containers, Safehouse;

        // ---------------------------------------------------------------------------------------------- photos
        public static void Photos()
        {
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Logs/Shots"));
            System.IO.Directory.CreateDirectory(dir);
            void Shot(string n, Vector3 cam, Vector3 at, float fov = 62f) => Screenshots.Shot("Kit_" + n, cam, at, fov);
            float eye = 1.7f;
            // the first render after a domain reload has stale lighting and fog globals (it came out white): throw it away
            Shot("00_warmup", new Vector3(0f, 3f, 0f), new Vector3(10f, 3f, 10f));
            System.IO.File.Delete(System.IO.Path.Combine(dir, "Kit_00_warmup.png"));
            // along the north terrace from the far pavement (the "street" read)
            Shot("01_street_north", new Vector3(-30f, Y(-30f) + eye, -5.2f), new Vector3(10f, Y(10f) + 3.2f, 7.5f));
            Shot("02_street_up_the_hill", new Vector3(-44f, Y(-44f) + eye, 0.5f), new Vector3(0f, Y(0f) + 3.5f, 4f));
            Shot("03_street_south", new Vector3(30f, Y(30f) + eye, 5.0f), new Vector3(-10f, Y(-10f) + 3f, -8f));
            if (north.Count > 3)
            {
                var h = north[3];
                Shot("04_house_front", h.position + h.forward * 7.5f + h.right * 3f + Vector3.up * eye, h.position + h.forward * 4f + Vector3.up * 3.2f, 60f);
                Shot("05_window_close", h.position + h.forward * 6.6f + h.right * -1.2f + Vector3.up * 1.6f, h.TransformPoint(new Vector3(0.95f, 1.6f, 4.3f)), 50f);
                Shot("06_rooftops", h.position + h.forward * 14f + Vector3.up * 11f, h.position + Vector3.up * 6.5f, 60f);
                Shot("07_backs", h.position - h.forward * 14f + h.right * 4f + Vector3.up * 3f, h.position + Vector3.up * 3f, 62f);
            }
            if (north.Count > 6)
            {
                var g = north[5];
                Shot("08_bay_and_garden", g.position + g.forward * 9f + g.right * -2f + Vector3.up * eye, g.position + g.forward * 4.5f + Vector3.up * 2f, 58f);
            }
            if (north.Count > 9)
            {
                var e = north[8];
                Shot("09_gable_end", e.position + e.forward * 9f + e.right * -9f + Vector3.up * eye, e.position + e.right * -2.7f + Vector3.up * 4f, 60f);
            }
            Shot("10_aerial", new Vector3(-20f, 38f, -36f), new Vector3(0f, 0f, 2f), 55f);
            Shot("11_far_lod", new Vector3(-95f, Y(-60f) + 6f, -40f), new Vector3(-10f, 3f, 8f), 40f);
            if (north.Count > 2)
            {
                var o = north[2];
                Shot("12_open_house_inside", o.TransformPoint(new Vector3(-1.9f, 1.7f, -0.2f)), o.TransformPoint(new Vector3(1.2f, 0.8f, 3.4f)), 84f);
                Shot("13_open_house_front", o.position + o.forward * 6f + o.right * 1.5f + Vector3.up * eye, o.TransformPoint(new Vector3(-1.65f, 1.4f, 4.3f)), 60f);
            }
            if (ShopRow)
                Shot("14_shops", ShopRow.position + ShopRow.forward * 10f + ShopRow.right * -6f + Vector3.up * eye, ShopRow.position + ShopRow.right * 6f + Vector3.up * 3f, 62f);
            if (Chapel)
            {
                Shot("15_chapel", Chapel.position + Chapel.forward * 34f + Chapel.right * -12f + Vector3.up * 2f, Chapel.position + Vector3.up * 11f, 64f);
                Shot("15b_chapel_far", Chapel.position + Chapel.forward * 120f + Chapel.right * -60f + Vector3.up * 4f, Chapel.position + Vector3.up * 14f, 40f);
                Shot("15c_chapel_columns", Chapel.position + Chapel.forward * 20f + Chapel.right * 2f + Vector3.up * eye, Chapel.position + Chapel.forward * 14f + Vector3.up * 6f, 60f);
            }
            if (PlainChapel) Shot("17_plain_chapel", PlainChapel.position + PlainChapel.forward * 22f + PlainChapel.right * 7f + Vector3.up * eye, PlainChapel.position + Vector3.up * 6f, 60f);
            if (Store) Shot("18_store", Store.position + Store.forward * 18f + Store.right * 6f + Vector3.up * eye, Store.position + Store.forward * 8f + Vector3.up * 3f, 62f);
            if (Kiosk) Shot("19_kiosk", Kiosk.position + Kiosk.forward * -6f + Kiosk.right * 2.5f + Vector3.up * eye, Kiosk.position + Vector3.up * 1.8f, 60f);
            if (Pub) Shot("16_pub", Pub.position + Pub.forward * 12f + Pub.right * 5f + Vector3.up * eye, Pub.position + Pub.forward * 6f + Vector3.up * 3.5f, 60f);
            if (north.Count > 9)
            {
                // the end of the row from the other side and closer: verge, quoins, base course, windows, sign
                var e = north[9];          // the first house past the gap: its west gable
                Shot("09b_gable_end_close", e.position + e.forward * 6f + e.right * 7f + Vector3.up * eye, e.position + e.right * 2.7f + Vector3.up * 3.5f, 62f);
            }
            void Front(string n, Transform b, float dist, float side, float lookUp)
            {
                if (b) Shot(n, b.position + b.forward * dist + b.right * side + Vector3.up * eye, b.position + b.forward * (dist * 0.3f) + Vector3.up * lookUp, 62f);
            }
            Front("20_fire_station", FireStation, 24f, -9f, 4f);
            Front("20b_fire_station_tower", FireStation, 30f, 14f, 9f);
            Front("21_warehouse", Warehouse, 22f, 8f, 3.5f);
            Front("21b_warehouse_back", Warehouse, -24f, -10f, 3.5f);
            Front("22_petrol_station", Petrol, 22f, -10f, 3f);
            Front("22b_petrol_pumps", Petrol, 14f, 3f, 1.6f);
            Front("23_turned_house", Turned, 9f, 4f, 3.5f);
            Front("23b_turned_house_gable", Turned, 6f, 9f, 4f);
            if (Containers) Shot("24_containers", Containers.position + new Vector3(-4f, eye, -9f), Containers.position + new Vector3(1.5f, 1.6f, 0f), 60f);
            UvCheck();
            if (Turned) Shot("uv_01_turned_house", Turned.position + Turned.forward * 9f + Turned.right * 4f + Vector3.up * eye, Turned.position + Turned.forward * 2.7f + Vector3.up * 3.5f, 62f);
            if (Turned) Shot("uv_02_turned_roof", Turned.position + Turned.forward * 10f + Turned.right * -3f + Vector3.up * 9f, Turned.position + Vector3.up * 6.5f, 60f);
            Shot("uv_03_street_north", new Vector3(-30f, Y(-30f) + eye, -5.2f), new Vector3(10f, Y(10f) + 3.2f, 7.5f));
            if (Chapel) Shot("uv_04_chapel", Chapel.position + Chapel.forward * 34f + Chapel.right * -12f + Vector3.up * 2f, Chapel.position + Vector3.up * 11f, 64f);
            if (Warehouse) Shot("uv_05_warehouse", Warehouse.position + Warehouse.forward * 22f + Warehouse.right * 8f + Vector3.up * eye, Warehouse.position + Vector3.up * 3.5f, 62f);
        }

        /// <summary>
        /// The UV check (lead: diagonal brick and slate): the kit's merged meshes drawn with a 1 m course pattern from
        /// their own UV0 (red line every metre along u, blue every metre along v, courses every 12.5 cm), so the shots show
        /// whether the courses run level along every wall and down every roof slope, at any rotation.
        /// </summary>
        static void UvCheck()
        {
            var tex = new Texture2D(256, 256, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            var px = new Color32[256 * 256];
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    int course = y / 32;
                    bool joint = y % 32 < 2 || ((x + (course % 2) * 32) % 64) < 2;
                    var c = joint ? new Color32(60, 60, 60, 255) : new Color32(175, 165, 150, 255);
                    if (y < 5) c = new Color32(205, 30, 30, 255);
                    if (x < 5) c = new Color32(30, 60, 205, 255);
                    px[y * 256 + x] = c;
                }
            tex.SetPixels32(px); tex.Apply(true);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Kit_UvCheck" };
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white); mat.SetFloat("_Smoothness", 0.15f);
            int n = 0;
            foreach (var mr in ctx.buildings.GetComponentsInChildren<MeshRenderer>(true))
            {
                var p = mr.transform.parent;
                if (!p || p.name != "_Combined" || !p.parent || !p.parent.name.StartsWith("LOD")) continue;
                var mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] && mats[i].shader && mats[i].shader.name == "ZS/Toon") { mats[i] = mat; n++; }
                mr.sharedMaterials = mats;
            }
            Debug.Log($"[KitSandbox] UV check material on {n} merged kit meshes");
        }
    }
}
