using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using ZS.EditorTools.World;

namespace ZS.EditorTools
{
    /// <summary>
    /// Generates Morriston (Swansea) from OpenStreetMap + real elevation data, as prefab instances on a
    /// normal Unity Terrain. After generation the scene is the source of truth: move/duplicate/delete things
    /// with the mouse, drag more prefabs from Assets/_Project/Prefabs.
    /// </summary>
    public static partial class MorristonBuilder
    {
        public const float OsmLat = 51.66537f;
        public const float Limit = 490f;

        public static Transform FirstSpawn;
        public static List<Transform> SpawnPoints = new List<Transform>();
        public static List<RegionZone> Regions = new List<RegionZone>();
        public static TerrainBuilder Terrain;

        static BuildCtx ctx;
        static TerrainBuilder tb;
        static RoadBuilder rb;
        static OsmData osm;
        static readonly List<Footprint> placed = new List<Footprint>();
        static readonly List<List<Vector2>> noBuild = new List<List<Vector2>>();
        static readonly List<(Footprint fp, Vector2 front, bool open)> houses = new List<(Footprint, Vector2, bool)>();
        static readonly List<GameObject> houseObjs = new List<GameObject>();     // the placed instance of each entry in houses
        // the lane from every front door straight out to the kerb: street props never stand in one (a bus stop and a
        // wheelie bin once shut the safehouse door, and the game starts inside the safehouse)
        static readonly List<(Vector2 a, Vector2 b)> doorways = new List<(Vector2, Vector2)>();
        static Transform safehouse;
        static Dictionary<string, GameObject> P;          // prefab lookup
        static readonly Dictionary<string, List<GameObject>> PL = new Dictionary<string, List<GameObject>>();

        static string Dir(string sub) => $"{PrefabBaker.PrefabDir}/{sub}";

        // =====================================================================================
        public static void Build(BuildCtx context, Transform world)
        {
            ctx = context;
            placed.Clear(); noBuild.Clear(); houses.Clear(); PL.Clear(); houseObjs.Clear(); doorways.Clear(); safehouse = null;
            GraffitiKit.Bake(PrefabBaker.GenDir);
            World.StreetKit.Reset();
            World.DecalKit.Reset();
            SpawnPoints = new List<Transform>();
            Regions = new List<RegionZone>();
            P = new Dictionary<string, GameObject>();

            osm = OsmData.Load();
            var elev = OsmData.LoadElevation(OsmLat);
            tb = new TerrainBuilder(elev);
            Terrain = tb;
            tb.InitHeights();
            groundReady = false;
            rb = new RoadBuilder(tb);
            rb.Collect(osm);
            Debug.Log($"[Morriston] {osm.ways.Count} OSM ways, {rb.roads.Count} roads, elevation {elev.min:0}-{elev.max:0} m");

            PaintLanduse();
            rb.Carve();

            BakeBuildingPrefabs();
            BakePropPrefabs();

            PlaceLandmarks(ctx.buildings);
            PlaceSites();                 // petrol station, trading estate, scrapyard, allotments: claim their ground before the houses fill the streets
            PlaceTerraces(ctx.buildings);
            PlaceSafehouse();
            Debug.Log($"[Morriston] {houses.Count} terraced houses/shops, {placed.Count} buildings total");

            var terrain = tb.Create(PrefabBaker.GenDir);
            terrain.transform.SetParent(world, true);
            // a worn British tarmac grey (0.23 became pure black under the overhaul's grade)
            var roadMat = MaterialLibrary.Toon(new Color(0.36f, 0.355f, 0.35f), 0f);
            var kerbMat = MaterialLibrary.Toon(new Color(0.55f, 0.55f, 0.52f), 0f);
            var whiteMat = MaterialLibrary.Toon(new Color(0.85f, 0.85f, 0.82f), 0f);
            var yellowMat = MaterialLibrary.Toon(new Color(0.85f, 0.72f, 0.2f), 0f);
            rb.BuildMeshes(ctx.roads, roadMat, kerbMat, whiteMat, yellowMat);
            // asphalt and kerbs become one textured mesh per street
            MeshCombiner.Context = "Roads";
            MeshCombiner.CombineEachChild(ctx.roads);
            MeshCombiner.Context = "Buildings";
            // roads are solid: ragdolls, crawlers and props rest on the asphalt, not on the terrain 5-9 cm under it
            foreach (var mf in ctx.roads.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh && !mf.GetComponent<Collider>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            Physics.SyncTransforms();
            groundReady = true;
            LevelDoorsteps();

            PlaceStreetProps();
            PlaceSpecialAreas();
            PlaceNature();
            // rework 2 (MAP008): litter, leaves, drains, posters, bags and stories along every street (own random
            // stream, so the grass, spawners and everything after it stay where they were)
            DressStreets();
            tb.PlantGrass(PrefabBaker.GenDir, p => InBuilding(p, 0.8f));
            PlaceSpawnersAndRegions();
            MapBorder(world);
            FitGraffiti(world);
        }

        // =====================================================================================
        // land use
        static void PaintLanduse()
        {
            foreach (var w in osm.ways)
            {
                if (!w.Closed) continue;
                string lu = w.Tag("landuse"), le = w.Tag("leisure"), am = w.Tag("amenity"), nat = w.Tag("natural");
                if (le == "park" || le == "pitch" || le == "playground" || le == "garden" || lu == "grass" || lu == "meadow" || lu == "recreation_ground" || am == "grave_yard" || nat != null)
                {
                    tb.PaintPolygon(w.pts, TerrainBuilder.Layer.Lawn, 0.9f);
                    noBuild.Add(w.pts);
                }
                else if (am == "parking")
                {
                    tb.PaintPolygon(w.pts, TerrainBuilder.Layer.Pavement, 1f);
                    noBuild.Add(w.pts);
                    // flatten car parks a little
                    var b = TerrainBuilder.Bounds(w.pts);
                    float h = tb.Height(b.center.x, b.center.y);
                    tb.Modify(new Rect(b.xMin - 3, b.yMin - 3, b.width + 6, b.height + 6), p => (h, OsmData.PointInPolygon(p, w.pts) ? 0.7f : 0f));
                }
                else if (am == "school")
                {
                    tb.PaintPolygon(w.pts, TerrainBuilder.Layer.Lawn, 0.6f);
                    noBuild.Add(w.pts);
                }
                else if (lu == "commercial" || lu == "retail")
                    tb.PaintPolygon(w.pts, TerrainBuilder.Layer.Rubble, 0.35f);
            }
        }

        static bool InNoBuild(Vector2 p)
        {
            foreach (var poly in noBuild) if (OsmData.PointInPolygon(p, poly)) return true;
            return false;
        }

        static bool FreeSpot(in Footprint fp, float roadClearance = 1.0f)
        {
            foreach (var c in fp.Corners())
            {
                if (Mathf.Abs(c.x) > Limit || Mathf.Abs(c.y) > Limit) return false;
                if (InNoBuild(c)) return false;
            }
            if (InNoBuild(fp.c)) return false;
            foreach (var o in placed) if ((o.c - fp.c).sqrMagnitude < 2500f && o.Overlaps(fp)) return false;
            // keep off every road surface (incl. paths)
            foreach (var r in rb.roads)
            {
                float clear = r.width * 0.5f + (r.drivable ? 2.4f : 0.6f) + roadClearance;
                for (int i = 0; i < r.pts.Count - 1; i += 1)
                {
                    var a = r.pts[i];
                    if ((a - fp.c).sqrMagnitude > 900f) continue;
                    foreach (var c in fp.Corners())
                        if (OsmData.SegDist(c, a, r.pts[i + 1], out _) < clear) return false;
                    if (OsmData.SegDist(fp.c, a, r.pts[i + 1], out _) < clear) return false;
                }
            }
            return true;
        }

        // =====================================================================================
        // prefabs
        static GameObject BakeOne(string sub, string name, System.Action<Transform> build, bool combine = true)
        {
            var go = new GameObject(name);
            build(go.transform);
            // graffiti is merged into one mesh per building on save, so it is fitted to this building's walls here
            FitGraffiti(go.transform);

            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            var prefab = PrefabBaker.Save(go, $"{Dir(sub)}/{name}.prefab", combine);
            P[name] = prefab;
            return prefab;
        }

        static void AddTo(string list, GameObject prefab)
        {
            if (!PL.TryGetValue(list, out var l)) PL[list] = l = new List<GameObject>();
            l.Add(prefab);
        }

        static void BakeBuildingPrefabs()
        {
            var trims = new[] { UrbanKit.Stone, new Color(0.9f, 0.88f, 0.82f), new Color(0.75f, 0.72f, 0.62f), new Color(0.38f, 0.38f, 0.4f) };
            for (int i = 0; i < 10; i++)
            {
                var wall = UrbanKit.Renders[i % UrbanKit.Renders.Length];
                var trim = trims[i % trims.Length];
                // three kinds of front: plain render, brick dado with a bay window, stone corners with a door canopy
                AddTo("terrace", BakeOne("Buildings/Terraces", $"Terrace_{i + 1:00}", t => UrbanKit.TerraceHouse(t, ctx, wall, trim, false, false, 0, i % 3)));
                AddTo("terraceGarden", BakeOne("Buildings/Terraces", $"Terrace_{i + 1:00}_Garden", t => UrbanKit.TerraceHouse(t, ctx, wall, trim, false, true, 0, (i + 1) % 3)));
            }
            // enterable houses: every interior style in two colourways
            for (int i = 0; i < UrbanKit.InteriorStyles * 2; i++)
            {
                var wall = UrbanKit.Renders[(i * 3 + 1) % UrbanKit.Renders.Length];
                var trim = trims[(i + 1) % trims.Length];
                AddTo("terraceOpen", BakeOne("Buildings/Terraces", $"Terrace_Open_{i + 1:00}", t => UrbanKit.TerraceHouse(t, ctx, wall, trim, true, false, i % UrbanKit.InteriorStyles, i % 3)));
                AddTo("terraceOpenGarden", BakeOne("Buildings/Terraces", $"Terrace_Open_{i + 1:00}_Garden", t => UrbanKit.TerraceHouse(t, ctx, wall, trim, true, true, (i + 2) % UrbanKit.InteriorStyles, (i + 1) % 3)));
            }
            BakeOne("Buildings/Terraces", "Safehouse", t => UrbanKit.TerraceHouse(t, ctx, UrbanKit.Renders[7], UrbanKit.Stone, true, false, UrbanKit.SafehouseStyle, 2));
            var roofs = new[] { new Color(0.45f, 0.26f, 0.2f), new Color(0.3f, 0.3f, 0.33f), new Color(0.5f, 0.32f, 0.22f), new Color(0.35f, 0.28f, 0.25f) };
            for (int i = 0; i < 5; i++)
                AddTo("bungalow", BakeOne("Buildings/Bungalows", $"Bungalow_{i + 1}", t => UrbanKit.Bungalow(t, ctx, UrbanKit.Renders[(i * 4 + 1) % UrbanKit.Renders.Length], roofs[i % roofs.Length], i)));
            BakeOne("Buildings/Industrial", "Warehouse_A", t => UrbanKit.Warehouse(t, ctx, 16f, 22f, "UNIT 1", new Color(0.42f, 0.48f, 0.54f)));
            BakeOne("Buildings/Industrial", "Warehouse_B", t => UrbanKit.Warehouse(t, ctx, 14f, 18f, "UNIT 2", new Color(0.55f, 0.52f, 0.45f)));
            BakeOne("Buildings/Industrial", "PetrolStation", t => UrbanKit.PetrolStation(t, ctx));
            for (int i = 0; i < UrbanKit.ShopTypes.Length; i++)
            {
                var type = UrbanKit.ShopTypes[i];
                var wall = UrbanKit.Renders[(i * 7 + 2) % UrbanKit.Renders.Length];
                AddTo("shop", BakeOne("Buildings/Shops", $"Shop_{type.sign.Replace(' ', '_')}", t => UrbanKit.ShopUnit(t, ctx, type, wall, UrbanKit.Stone)));
            }
        }

        /// <summary>
        /// A Blender-made prop (ART006, Tools/Blender/props_gen.py) baked as its own prefab, unmerged so its detail levels
        /// and per-slot surfaces survive; the old box-built prop is the fallback when the FBX is missing.
        /// </summary>
        static GameObject BakeKitProp(string name, string kit, System.Action<Transform> fallback, string list = null, float yaw = 0f, System.Action<Transform> extra = null)
        {
            if (!PropImporter.Available(kit)) return fallback != null ? BakeProp(name, fallback, list) : null;
            var p = BakeOne("Props", name, t =>
            {
                PropImporter.Place(t, kit, Vector3.zero, yaw);
                extra?.Invoke(t);
            }, false);
            if (list != null) AddTo(list, p);
            return p;
        }

        /// <summary>
        /// A street-kit prop (rework 2, Tools/Blender/street_kit.py) baked as its own prefab, unmerged so its LOD group
        /// and baked material survive. extra gets the placed model (loot containers go on it). Falls back to the old
        /// builder - with an error in the log - when the kit model is missing.
        /// </summary>
        static GameObject BakeStreet(string name, string kit, System.Action<Transform> fallback, string list = null, System.Action<GameObject> extra = null)
        {
            if (!World.StreetKit.Has(kit))
            {
                Debug.LogError($"[Morriston] street kit model {kit} missing: {name} falls back to the old box-built prop");
                return fallback != null ? BakeProp(name, fallback, list) : null;
            }
            var p = BakeOne("Props", name, t =>
            {
                var go = World.StreetKit.Place(t, kit, Vector3.zero, 0f, "Kit_" + kit);
                if (go) extra?.Invoke(go);
            }, false);
            if (list != null) AddTo(list, p);
            return p;
        }

        static GameObject BakeProp(string name, System.Action<Transform> build, string list = null)
        {
            var p = BakeOne("Props", name, t =>
            {
                build(t);
                // props are built as a child "root" at the origin: flatten one level
                if (t.childCount == 1 && t.GetChild(0).localPosition == Vector3.zero)
                {
                    var child = t.GetChild(0);
                    foreach (var c in child.GetComponents<Component>())
                    {
                        if (c is Transform) continue;
                        var copy = t.gameObject.AddComponent(c.GetType());
                        EditorUtility.CopySerialized(c, copy);
                        Object.DestroyImmediate(c);
                    }
                    while (child.childCount > 0) child.GetChild(0).SetParent(t, false);
                    Object.DestroyImmediate(child.gameObject);
                }
            });
            if (list != null) AddTo(list, p);
            return p;
        }

        static void BakePropPrefabs()
        {
            // textured cars in four states (good, worn, wreck, burnt); the block cars are only a fallback
            bool realCars = CarImporter.BuildAll(ctx, PrefabBaker.GenDir, (name, prefab, list) => { P[name] = prefab; AddTo(list, prefab); });
            if (!realCars)
            {
                var colors = Props.CarColors;
                for (int i = 0; i < 10; i++)
                {
                    var c = colors[i % colors.Length] * 0.85f;
                    c.a = 1;
                    bool wreck = i % 2 == 1;
                    BakeProp($"Car_{i + 1:00}", t => Props.Car(ctx, t, Vector3.zero, 0, c, wreck, i % 3 != 2), "carWreck");
                }
                for (int i = 0; i < 4; i++) BakeProp($"Car_Burnt_{i + 1}", t => Props.Car(ctx, t, Vector3.zero, 0, Color.black, true, false, false, true), "burnt");
                BakeProp("PoliceCar", t => Props.Car(ctx, t, Vector3.zero, 0, Color.white, false, true, true), "police");
                BakeProp("PoliceCar_Wrecked", t => Props.Car(ctx, t, Vector3.zero, 0, Color.white, true, true, true), "police");
            }
            // rework 2 (MAP008): the street furniture is the street kit's real models; the box-built props only stand
            // in when a kit model is missing (and that is logged as an error)
            BakeStreet("LitterBin_1", "LitterBin", t => Props.LitterBin(ctx, t, Vector3.zero, true), "litter", go => BuildKit.Container(ctx, go, "lt_car", "Litter Bin", 0, 1, null, 0.5f));
            BakeStreet("LitterBin_2", "LitterBin", t => Props.LitterBin(ctx, t, Vector3.zero, false), "litter");
            // the skip keeps its loot; one in three is empty, waiting for the builders who never came back
            for (int i = 0; i < 3; i++)
                BakeStreet($"Skip_{i + 1}", i == 2 ? "SkipEmpty" : "Skip", t => Props.Skip(ctx, t, Vector3.zero, 0), "skip",
                    go => BuildKit.Container(ctx, go, "lt_hardware", "Skip", 1, 3, null, 0.2f));
            BakeProp("Dumpster", t => Props.Dumpster(ctx, t, Vector3.zero, 0));
            for (int i = 0; i < 3; i++) BakeProp($"Shed_{i + 1}", t => UrbanKit.Shed(t, ctx, Vector3.zero, 0), "shed");
            for (int i = 0; i < 3; i++) BakeProp($"RaisedBed_{i + 1}", t => UrbanKit.RaisedBed(t, ctx, Vector3.zero, 0, 2.6f + i * 0.8f), "bed");
            BakeProp("Playground", t => UrbanKit.Playground(t, ctx, Vector3.zero, 0));
            // the box-built ones only when the car importer has no real model (vehicles remaster)
            if (!P.ContainsKey("FireEngine")) BakeProp("FireEngine", t => Props.FireEngine(ctx, t, Vector3.zero, 0));
            if (!P.ContainsKey("MilitaryTruck")) BakeProp("MilitaryTruck", t => Props.MilitaryTruck(ctx, t, Vector3.zero, 0));
            BakeStreet("StreetLamp", "LampColumn", t => Props.StreetLamp(t, Vector3.zero, 0));
            // Swansea collects black, green and pink bags, so wheelie bins are the minority (research W6); the few
            // there are come in the council's colours, one with its lid hanging open
            string[] binKits = { "WheelieBin", "WheelieBin_Green", "WheelieBin_Blue", "WheelieBin_Brown", "WheelieBinOpen" };
            for (int i = 0; i < 5; i++)
                BakeStreet($"WheelieBin_{i + 1}", binKits[i], t => Props.WheelieBin(ctx, t, Vector3.zero, 0), "bin",
                    go => BuildKit.Container(ctx, go, i % 2 == 0 ? "lt_car" : "lt_kitchen", "Wheelie Bin", 0, 2, null, 0.4f));
            // no K6 phone box (BT's registered design): a generic modern kiosk when the kit has one
            if (StreetKit.Has("Kiosk")) BakeStreet("PhoneBox", "Kiosk", null);
            BakeStreet("PostBox", "PillarBox", t => Props.PostBox(t, Vector3.zero, 0));
            BakeStreet("BusStop", "BusShelter", t => Props.BusStop(t, Vector3.zero, 0));
            BakeStreet("BollardCannon", "BollardCannon", null, "bollard");
            BakeStreet("BollardSteel", "BollardSteel", null, "bollardSteel");
            BakeStreet("Gully", "Gully", null);
            BakeStreet("Pallet", "Pallet", null, "pallet");
            // bin bags and rubble: one Blender model each, baked in four turns so neighbouring piles differ
            // rework 2: piles of the kit's sacks (black, green and pink), merged into one mesh each
            for (int i = 0; i < 4; i++) BakeProp($"TrashBags_{i + 1}", t => Props.TrashPile(ctx, t, Vector3.zero), "trash");
            for (int i = 0; i < 3; i++) { int k = i; BakeKitProp($"Rubble_{i + 1}", "Rubble_Pile", t => Props.Rubble(ctx, t, Vector3.zero, ctx.R(0.8f, 1.4f)), "rubble", k * 120f); }
            BakeKitProp("Barricade", "Barricade_Planks", t => Props.WoodBarricade(ctx, t, Vector3.zero, 0, 3f));
            BakeKitProp("PoliceBarrier", "Barrier_Police", t => Props.PoliceBarrier(t, Vector3.zero, 0));
            BakeKitProp("JerseyBarrier", "Barrier_Jersey", t => Props.Barrier(t, Vector3.zero, 0));
            if (PropImporter.Available("Sandbag_Wall"))
                // the old sandbag run was 4 m: two 2.4 m walls end to end
                BakeOne("Props", "Sandbags", t => { PropImporter.Place(t, "Sandbag_Wall", new Vector3(-1.15f, 0, 0), 0f); PropImporter.Place(t, "Sandbag_Wall", new Vector3(1.15f, 0, 0), 180f); }, false);
            else BakeProp("Sandbags", t => Props.Sandbags(t, Vector3.zero, 0, 4f));
            // new survival-map props (MAP005 dressing); no box-built fallback, so their placement checks P first
            if (StreetKit.Has("Cone")) BakeStreet("TrafficCone", "Cone", null);
            else BakeKitProp("TrafficCone", "Traffic_Cone", null);
            BakeKitProp("SignRoadClosed", "Sign_RoadClosed", null);
            BakeKitProp("HerasFence", "Fence_Heras", null);
            BakeKitProp("RazorWire", "Razor_Wire", null);
            BakeKitProp("PalletStack", "Pallet_Stack", null);
            BakeProp("SmokeColumn", t => Props.Smoke(ctx, t, Vector3.zero));
            if (StreetKit.Has("BenchUK")) BakeStreet("Bench", "BenchUK", t => Props.Bench(t, Vector3.zero, 0));
            else BakeKitProp("Bench", "Bench_Park", t => Props.Bench(t, Vector3.zero, 0));
            // crafting stations: also what the Workbench / Workshop kits place
            var bench = BakeProp("Workbench", t => Props.Workbench(t, Vector3.zero, 0));
            var shop = BakeProp("GunsmithWorkshop", t => Props.Workshop(t, Vector3.zero, 0));
            var kitBench = ctx.cat.I<PlaceableDefinition>("kit_workbench");
            var kitShop = ctx.cat.I<PlaceableDefinition>("kit_workshop");
            if (kitBench) { kitBench.placePrefab = bench; kitBench.footprint = new Vector3(1.8f, 1.9f, 0.9f); EditorUtility.SetDirty(kitBench); }
            if (kitShop) { kitShop.placePrefab = shop; kitShop.footprint = new Vector3(2f, 1.9f, 0.9f); EditorUtility.SetDirty(kitShop); }
            for (int i = 0; i < 3; i++) BakeProp($"Barrel_{i + 1}", t => Props.Barrel(ctx, t, Vector3.zero), "barrel");
            BakeProp("AmmoCrate", t => { var c = Props.Crate(ctx, t, Vector3.zero, 0, BuildKit.DarkOlive, 0.75f); BuildKit.Container(ctx, c, "lt_military", "Ammo Crate", 1, 2, null, 0.2f); });
            for (int i = 0; i < 6; i++) BakeProp($"Body_{i + 1}", t => Props.Body(ctx, t, Vector3.zero, 0), "body");
            // vegetation: real-sized UK trees from the Blender generator (MAP002); the old block trees only as a fallback
            int realTrees = TreeImporter.BuildAll(PrefabBaker.PrefabDir, PrefabBaker.GenDir, (name, prefab, list) => { P[name] = prefab; AddTo(list, prefab); });
            if (realTrees == 0)
            {
                for (int i = 0; i < 3; i++) BakeProp($"Tree_Pine_{i + 1}", t => Props.PineTree(ctx, t, Vector3.zero), "pine");
                for (int i = 0; i < 5; i++) BakeProp($"Tree_Round_{i + 1}", t => Props.RoundTree(ctx, t, Vector3.zero, i >= 3), "round");
            }
            if (!PL.ContainsKey("shrub"))
                for (int i = 0; i < 3; i++) BakeProp($"Bush_{i + 1}", t => Props.Bush(ctx, t, Vector3.zero), "bush");
        }

        static GameObject Pick(string list) => PL[list][ctx.Ri(0, PL[list].Count)];

        public static readonly Vector2 FirstSpawnXZ = new Vector2(68f, -40f);

        /// <summary>Finds a clear spot near the wanted point (off roads, out of buildings and props) for a crafting station.</summary>
        static GameObject PlaceStation(GameObject prefab, Transform parent, Vector2 wanted)
        {
            Physics.SyncTransforms();
            for (int ring = 0; ring < 12; ring++)
            for (int k = 0; k < 10; k++)
            {
                float ang = k * 36f * Mathf.Deg2Rad + ring;
                var p = wanted + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * ring * 1.5f;
                if (Mathf.Abs(p.x) > Limit || Mathf.Abs(p.y) > Limit || InBuilding(p, 1.2f)) continue;
                float d = rb.Nearest(p, out var road, out var rp, true);
                if (road != null && d < road.width * 0.5f + 1.2f) continue;     // keep off the carriageway
                var pos = V3(p);
                if (Physics.CheckBox(pos + Vector3.up * 1.05f, new Vector3(1.3f, 0.9f, 1.3f), Quaternion.identity, 1 << 0, QueryTriggerInteraction.Ignore)) continue;
                Vector2 face = road != null ? (rp - p) : Vector2.up;
                float yaw = Mathf.Atan2(face.x, face.y) * Mathf.Rad2Deg; // vice and tools face the street, pegboard to the wall
                return PlaceAt(prefab, parent, p, yaw);
            }
            Debug.LogWarning($"[Morriston] no room for {prefab.name} near {wanted}");
            return null;
        }

        /// <summary>A car for the street: mostly wrecks, some that can be repaired, the odd one that still runs.</summary>
        static GameObject PickCar()
        {
            float r = ctx.R(0f, 1f);
            string list = r < 0.14f ? "burnt" : r < 0.58f ? "carWreck" : r < 0.87f ? "carWorn" : "carGood";
            if (!PL.ContainsKey(list)) list = "carWreck";
            return Pick(list);
        }

        /// <summary>
        /// Places a vehicle so all four wheels touch: the ground is sampled under each corner and the car is tilted to
        /// match (a single sample at the centre used to bury one end on Morriston's hills). Driveable cars also get
        /// their own fuel level, condition and repair bill here.
        /// </summary>
        static GameObject PlaceVehicle(GameObject prefab, Transform parent, Vector2 p, float yaw, float halfLen = 2.1f, float halfWid = 0.85f, float lift = 0.06f)
        {
            var box = prefab.GetComponent<BoxCollider>();
            if (box) { halfLen = box.size.z * 0.5f * 0.75f; halfWid = box.size.x * 0.5f * 0.85f; }
            Vector2 f = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)), r = new Vector2(f.y, -f.x);
            float H(Vector2 q) => tb.Height(q.x, q.y);
            float fl = H(p + f * halfLen - r * halfWid), fr = H(p + f * halfLen + r * halfWid), rl = H(p - f * halfLen - r * halfWid), rr = H(p - f * halfLen + r * halfWid);
            float y = (fl + fr + rl + rr) * 0.25f + lift;
            float pitch = -Mathf.Atan2((fl + fr) * 0.5f - (rl + rr) * 0.5f, halfLen * 2f) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2((fr + rr) * 0.5f - (fl + rl) * 0.5f, halfWid * 2f) * Mathf.Rad2Deg;
            var inst = PrefabBaker.Place(prefab, parent, new Vector3(p.x, y, p.y), yaw);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, roll);
            var v = inst.GetComponent<Vehicle>();
            if (v)
            {
                bool broken = v.partsNeeded > 0;
                v.partsNeeded = broken ? ctx.Ri(1, 4) : 0;
                v.condition = broken ? ctx.R(0.35f, 0.65f) : ctx.R(0.7f, 1f);
                v.fuel = broken ? (ctx.Chance(0.5f) ? 0f : ctx.R(0.05f, 0.3f)) : ctx.R(0.12f, 0.5f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(v);
            }
            return inst;
        }

        /// <summary>
        /// Looks for an empty, fairly level rectangle near a point, facing the nearest road. Used for the set-piece
        /// sites that give the town more than one kind of place.
        /// </summary>
        static bool FindSite(Vector2 hint, float w, float d, float maxRadius, out Footprint fp, out Vector2 front)
        {
            fp = default; front = Vector2.up;
            for (float r = 0f; r <= maxRadius; r += 10f)
            {
                int steps = r <= 0f ? 1 : Mathf.CeilToInt(r * 0.6f);
                for (int k = 0; k < steps; k++)
                {
                    float a = k * (Mathf.PI * 2f / steps) + r * 0.37f;
                    var c = hint + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    float edge = Mathf.Max(w, d) * 0.6f + 12f;
                    if (Mathf.Abs(c.x) > Limit - edge || Mathf.Abs(c.y) > Limit - edge) continue;
                    float rd = rb.Nearest(c, out var road, out var rp, true);
                    if (road == null || rd > d * 0.5f + 26f) continue;       // must be reachable from a street
                    front = (rp - c).normalized;
                    fp = Footprint.Make(c, front, w, d);
                    if (!FreeSpot(fp, 1.5f)) continue;
                    float h0 = tb.Height(c.x, c.y);
                    bool steep = false;
                    foreach (var corner in fp.Corners()) if (Mathf.Abs(tb.Height(corner.x, corner.y) - h0) > 2.4f) steep = true;
                    if (steep) continue;
                    return true;
                }
            }
            return false;
        }

        static Vector2 SitePoint(in Footprint fp, float right, float forward) => fp.c + fp.ax * right + fp.ay * forward;

        /// <summary>Levels and paints a site, and reserves it so nothing else is built there.</summary>
        static float ClaimSite(Footprint fp, TerrainBuilder.Layer paint, float strength = 1f)
        {
            float h = tb.Height(fp.c.x, fp.c.y);
            tb.FlattenFootprint(fp, h, 1.5f, 4f);
            float r = Mathf.Max(fp.hx, fp.hy) * 1.5f;
            var grown = fp; grown.hx += 0.5f; grown.hy += 0.5f;
            tb.Paint(new Rect(fp.c.x - r, fp.c.y - r, r * 2f, r * 2f), paint, q => grown.Contains(q) ? strength : 0f);
            placed.Add(Footprint.Make(fp.c, fp.ay, fp.hx * 2f + 1f, fp.hy * 2f + 1f));
            return h;
        }

        static readonly List<(string name, Vector2 c, float radius, string flavor, ZombieVariant special, float weight, int zombies)> sites =
            new List<(string, Vector2, float, string, ZombieVariant, float, int)>();

        static void PlaceSites()
        {
            sites.Clear();
            var grp = BuildKit.Node(ctx.buildings, "Sites", Vector3.zero).transform;
            var dress = BuildKit.Node(ctx.props, "SiteProps", Vector3.zero).transform;

            // ---- petrol station, on a main road
            var main = rb.roads.Where(r => r.major && r.drivable).SelectMany(r => r.pts).ToList();
            Vector2 petrolHint = main.Count > 0 ? main.OrderBy(q => (q - new Vector2(150f, 90f)).sqrMagnitude).First() : new Vector2(150f, 90f);
            if (FindSite(petrolHint, UrbanKit.PetrolWidth + 2f, UrbanKit.PetrolDepth + 2f, 220f, out var pf, out var pfront))
            {
                float h = ClaimSite(pf, TerrainBuilder.Layer.Pavement);
                float yaw = Mathf.Atan2(pfront.x, pfront.y) * Mathf.Rad2Deg;
                PrefabBaker.Place(P["PetrolStation"], grp, new Vector3(pf.c.x, h, pf.c.y), yaw).name = "Petrol Station";
                PlaceVehicle(Pick(PL.ContainsKey("carWorn") ? "carWorn" : "carWreck"), dress, SitePoint(pf, 0f, 3.2f), yaw + 90f);
                PlaceVehicle(Pick("carWreck"), dress, SitePoint(pf, 6.6f, 6.5f), yaw + ctx.R(-30f, 30f));
                PlaceAt(Pick("litter"), dress, SitePoint(pf, -4.5f, -5.5f), 0);
                sites.Add(("Petrol Station", pf.c, 26f, "The pumps ran dry on day two. There is always a can somewhere.", ZombieVariant.Walker, 0f, 6));
            }
            else Debug.LogWarning("[Morriston] no room for the petrol station");

            // ---- trading estate: two warehouse units round a yard
            if (FindSite(new Vector2(250f, 190f), 46f, 40f, 260f, out var tf, out var tfront))
            {
                float h = ClaimSite(tf, TerrainBuilder.Layer.Pavement);
                float yaw = Mathf.Atan2(tfront.x, tfront.y) * Mathf.Rad2Deg;
                var a = SitePoint(tf, -13f, -8f); var b = SitePoint(tf, 12.5f, -10f);
                PrefabBaker.Place(P["Warehouse_A"], grp, new Vector3(a.x, h, a.y), yaw).name = "Trading Estate Unit 1";
                PrefabBaker.Place(P["Warehouse_B"], grp, new Vector3(b.x, h, b.y), yaw).name = "Trading Estate Unit 2";
                Buildings.ShippingContainer(ctx, V3(SitePoint(tf, 17f, 11f)), yaw + 90f, new Color(0.55f, 0.25f, 0.2f), true);
                Buildings.ShippingContainer(ctx, V3(SitePoint(tf, 17f, 14.2f)), yaw + 84f, new Color(0.25f, 0.4f, 0.55f), false);
                PlaceAt(Pick("skip"), dress, SitePoint(tf, -19f, 10f), yaw + 90f);
                PlaceAt(Pick("skip"), dress, SitePoint(tf, 3f, 15f), yaw + 10f);
                PlaceAt(P["Dumpster"], dress, SitePoint(tf, -3f, 4.2f), yaw);
                var van = PL.ContainsKey("carGood") ? PL["carGood"].FirstOrDefault(x => x.name.Contains("Van")) : null;
                PlaceVehicle(van ? van : Pick("carWreck"), dress, SitePoint(tf, -7f, 12f), yaw + 100f);
                PlaceVehicle(Pick("carWreck"), dress, SitePoint(tf, 8f, 9f), yaw + ctx.R(0f, 360f));
                for (int i = 0; i < 4; i++) PlaceAt(Pick("barrel"), dress, SitePoint(tf, -20f + i * 0.9f, -2f + ctx.R(-0.4f, 0.4f)), 0);
                // chain-link fence round the back and sides
                Color mesh = new Color(0.5f, 0.52f, 0.54f);
                Vector3 c0 = V3(SitePoint(tf, -23f, 19f)), c1 = V3(SitePoint(tf, -23f, -20f)), c2 = V3(SitePoint(tf, 23f, -20f)), c3 = V3(SitePoint(tf, 23f, 19f));
                Props.Fence(dress, c0, c1, mesh, false); Props.Fence(dress, c1, c2, mesh, false); Props.Fence(dress, c2, c3, mesh, false);
                sites.Add(("Trading Estate", tf.c, 34f, "Tools, timber and the night shift. The night shift is still here.", ZombieVariant.Brute, 0.3f, 9));
            }
            else Debug.LogWarning("[Morriston] no room for the trading estate");

            // ---- scrapyard: rows of dead cars, the place for engine parts
            if (FindSite(new Vector2(-150f, -250f), 36f, 30f, 260f, out var sf, out var sfront))
            {
                float h = ClaimSite(sf, TerrainBuilder.Layer.Dirt, 0.9f);
                float yaw = Mathf.Atan2(sfront.x, sfront.y) * Mathf.Rad2Deg;
                for (int ix = 0; ix < 5; ix++)
                for (int iz = 0; iz < 3; iz++)
                {
                    if (ix == 2 && iz == 2) continue;                  // the way in
                    var q = SitePoint(sf, -13f + ix * 6.2f + ctx.R(-0.5f, 0.5f), -10.5f + iz * 7.2f + ctx.R(-0.5f, 0.5f));
                    var wreck = ctx.Chance(0.3f) ? Pick("burnt") : Pick("carWreck");
                    var car = PlaceVehicle(wreck, dress, q, yaw + (ctx.Chance(0.5f) ? 0f : 180f) + ctx.R(-12f, 12f));
                    if (ctx.Chance(0.3f))
                    {
                        // one dumped on top of another
                        var top = PlaceVehicle(ctx.Chance(0.4f) ? Pick("burnt") : Pick("carWreck"), dress, q + Random2(ctx, 0f, 0.5f), yaw + ctx.R(0f, 360f));
                        top.transform.position += Vector3.up * 1.25f;
                        top.transform.rotation = Quaternion.Euler(ctx.R(-9f, 9f), ctx.R(0f, 360f), ctx.R(-12f, 12f));
                    }
                }
                PlaceAt(Pick("shed"), dress, SitePoint(sf, 15f, 12f), yaw + 180f);
                PlaceAt(Pick("shed"), dress, SitePoint(sf, -15f, 12.5f), yaw + 180f);
                for (int i = 0; i < 3; i++) PlaceAt(P["AmmoCrate"] ? Pick("barrel") : Pick("barrel"), dress, SitePoint(sf, 12f + i * 0.8f, 9.5f), 0);
                PlaceAt(Pick("skip"), dress, SitePoint(sf, 3f, 12.5f), yaw + 90f);
                Color tin = new Color(0.42f, 0.4f, 0.36f);
                Vector3 c0 = V3(SitePoint(sf, -18f, 14.5f)), c1 = V3(SitePoint(sf, -18f, -15f)), c2 = V3(SitePoint(sf, 18f, -15f)), c3 = V3(SitePoint(sf, 18f, 14.5f));
                Props.Fence(dress, c0, c1, tin, false); Props.Fence(dress, c1, c2, tin, false); Props.Fence(dress, c2, c3, tin, false);
                sites.Add(("Scrapyard", sf.c, 26f, "Engine parts for anyone who can stand the smell.", ZombieVariant.Crawler, 0.3f, 6));
            }
            else Debug.LogWarning("[Morriston] no room for the scrapyard");

            // ---- allotments: sheds and vegetable beds
            if (FindSite(new Vector2(-70f, 290f), 30f, 24f, 280f, out var af, out var afront))
            {
                float h = ClaimSite(af, TerrainBuilder.Layer.Lawn, 0.8f);
                float yaw = Mathf.Atan2(afront.x, afront.y) * Mathf.Rad2Deg;
                for (int ix = 0; ix < 6; ix++)
                for (int iz = 0; iz < 3; iz++)
                {
                    var q = SitePoint(af, -12f + ix * 4.6f, -7.5f + iz * 6.2f);
                    if (ix % 3 == 2 && iz == 0) PlaceAt(Pick("shed"), dress, q, yaw + 180f + ctx.R(-6f, 6f));
                    else PlaceAt(Pick("bed"), dress, q + Random2(ctx, 0f, 0.4f), yaw + ctx.R(-4f, 4f));
                }
                for (int i = 0; i < 3; i++) PlaceAt(Pick("barrel"), dress, SitePoint(af, -13.5f + i * 9f, -10.5f), 0);
                Color picket = new Color(0.5f, 0.42f, 0.3f);
                Vector3 c0 = V3(SitePoint(af, -15f, 11.5f)), c1 = V3(SitePoint(af, -15f, -12f)), c2 = V3(SitePoint(af, 15f, -12f)), c3 = V3(SitePoint(af, 15f, 11.5f));
                Props.Fence(dress, c0, c1, picket, true); Props.Fence(dress, c1, c2, picket, true); Props.Fence(dress, c2, c3, picket, true);
                sites.Add(("Allotments", af.c, 22f, "Somebody's runner beans are still coming up. Somebody is still here.", ZombieVariant.Walker, 0f, 4));
            }
            else Debug.LogWarning("[Morriston] no room for the allotments");
            Debug.Log($"[Morriston] set-piece sites: {string.Join(", ", sites.Select(s => s.name))}");
        }

        /// <summary>The house nearest the old start point becomes the safehouse: where the player begins and comes back to.</summary>
        static void PlaceSafehouse()
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < houses.Count; i++)
            {
                string n = houseObjs[i].name;
                if (!n.StartsWith("Terrace") || n.Contains("Garden")) continue;     // an ordinary terrace, so the swap is like for like
                float dd = (houses[i].front - FirstSpawnXZ).sqrMagnitude;
                if (dd < bd) { bd = dd; best = i; }
            }
            if (best < 0 || !P.ContainsKey("Safehouse")) { Debug.LogWarning("[Morriston] no house to turn into the safehouse"); return; }
            var old = houseObjs[best];
            var inst = PrefabBaker.Place(P["Safehouse"], old.transform.parent, old.transform.position, old.transform.eulerAngles.y);
            inst.name = "Safehouse";
            // same footprint, same door: keep the door marker
            var marker = old.transform.Find("DoorMarker");
            if (marker) marker.SetParent(inst.transform, true);
            Object.DestroyImmediate(old);
            houseObjs[best] = inst;
            houses[best] = (houses[best].fp, houses[best].front, true);
            safehouse = inst.transform;
            Debug.Log($"[Morriston] safehouse at {inst.transform.position}");
        }

        /// <summary>True once the terrain and the road colliders exist, so props can be put on the real surface.</summary>
        static bool groundReady;
        static readonly RaycastHit[] groundHits = new RaycastHit[32];

        /// <summary>
        /// Height of the ground you see: the terrain collider or a road. The heightmap formula used before differs
        /// from the rendered terrain on steep plot edges (bins floated) and roads sit above the terrain (bodies sank).
        /// Before the terrain exists it falls back to the heightmap.
        /// </summary>
        static float SurfaceY(Vector2 p)
        {
            float h = tb.Height(p.x, p.y);
            if (!groundReady) return h;
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, h + 30f, p.y), Vector3.down, groundHits, 60f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                var c = groundHits[i].collider;
                bool ground = c is TerrainCollider || (ctx.roads && c.transform.IsChildOf(ctx.roads));
                if (ground && groundHits[i].point.y > best) best = groundHits[i].point.y;
            }
            return best > float.MinValue ? best : h;
        }

        /// <summary>
        /// Graffiti has to lie flat on a wall: a grid of points across each tag must have wall right behind it. Tags
        /// on a terraced house's side wall, past a corner or a neighbour's setback had parts hanging in the air
        /// (fourth playtest). Those shrink until they fit, or are switched off.
        /// </summary>
        static void FitGraffiti(Transform world)
        {
            Physics.SyncTransforms();
            int total = 0, shrunk = 0, removed = 0;
            foreach (var mf in world.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith("Spray_") || !mf.sharedMesh) continue;
                total++;
                var t = mf.transform;
                bool ok = TagOnWall(t, mf.sharedMesh.bounds);
                for (int attempt = 0; attempt < 3 && !ok; attempt++)
                {
                    t.localScale = new Vector3(t.localScale.x * 0.72f, t.localScale.y * 0.72f, t.localScale.z);
                    ok = TagOnWall(t, mf.sharedMesh.bounds);
                    if (ok) shrunk++;
                }
                bool instance = PrefabUtility.IsPartOfPrefabInstance(t);
                if (!ok)
                {
                    removed++;
                    if (!instance) { Object.DestroyImmediate(mf.gameObject); continue; }   // not merged in by the prefab save
                    mf.gameObject.SetActive(false);
                }
                if (instance) { PrefabUtility.RecordPrefabInstancePropertyModifications(t); PrefabUtility.RecordPrefabInstancePropertyModifications(mf.gameObject); }
            }
            if (total > 0) Debug.Log($"[Morriston] graffiti on {world.name}: {total} tags, {shrunk} shrunk to fit their wall, {removed} removed (no wall behind them)");
        }

        static bool TagOnWall(Transform t, Bounds local)
        {
            for (int ix = 0; ix < 4; ix++)
            for (int iy = 0; iy < 3; iy++)
            {
                var lp = new Vector3(Mathf.Lerp(local.min.x, local.max.x, 0.08f + 0.84f * ix / 3f), Mathf.Lerp(local.min.y, local.max.y, 0.12f + 0.76f * iy / 2f), 0f);
                Vector3 wp = t.TransformPoint(lp);
                Vector3 n = t.forward;
                // the wall is right behind the tag (it sits a few centimetres in front of the facade). Either side may
                // face the wall, and the first ray can pass through a thin wall and hit its far face, so a point
                // passes if EITHER ray finds a surface at the tag.
                bool fromFront = Physics.Raycast(wp + n * 0.3f, -n, out var h1, 0.6f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(Vector3.Dot(h1.point - wp, n)) <= 0.15f;
                bool fromBack = Physics.Raycast(wp - n * 0.3f, n, out var h2, 0.6f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(Vector3.Dot(h2.point - wp, n)) <= 0.15f;
                if (!fromFront && !fromBack) return false;
            }
            return true;
        }

        static GameObject PlaceAt(GameObject prefab, Transform parent, Vector2 p, float yaw, float yOffset = 0f)
        {
            float y = SurfaceY(p) + yOffset;
            return PrefabBaker.Place(prefab, parent, new Vector3(p.x, y, p.y), yaw);
        }

        // =====================================================================================
        // landmarks from real footprints
        static void PlaceLandmarks(Transform parent)
        {
            var grp = BuildKit.Node(parent, "Landmarks", Vector3.zero).transform;
            int unnamed = 0;
            foreach (var w in osm.ways)
            {
                if (!w.Has("building") || !w.Closed) continue;
                OsmData.FitRect(w.pts, out var center, out var size, out float angle);
                if (Mathf.Abs(center.x) > Limit - 10 || Mathf.Abs(center.y) > Limit - 10) continue;
                if (size.x < 3f || size.y < 3f) continue;
                // the side facing the nearest drivable road becomes the front
                rb.Nearest(center, out _, out var roadPt);
                Vector2 toRoad = (roadPt - center).normalized;
                Vector2 ax = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)), ay = new Vector2(-ax.y, ax.x);
                Vector2 front; float width, depth;
                float dx = Vector2.Dot(toRoad, ax), dy = Vector2.Dot(toRoad, ay);
                if (Mathf.Abs(dx) > Mathf.Abs(dy)) { front = ax * Mathf.Sign(dx); width = size.y; depth = size.x; }
                else { front = ay * Mathf.Sign(dy); width = size.x; depth = size.y; }
                float yaw = Mathf.Atan2(front.x, front.y) * Mathf.Rad2Deg;

                string name = w.Name;
                string b = w.Tag("building"), am = w.Tag("amenity"), shop = w.Tag("shop");
                string id = (name ?? $"Building_{++unnamed}").Replace("'", "").Replace(".", "").Replace(",", "").Replace(" ", "_");
                System.Action<Transform> build;
                if (name != null && name.Contains("Tabernacle"))
                    build = t => UrbanKit.Chapel(t, ctx, width, depth, ShortName(name), true);
                else if (name == "Saint John")
                    build = t => UrbanKit.Church(t, ctx, width, depth);
                else if (am == "place_of_worship" || b == "church" || b == "chapel")
                    build = t => UrbanKit.Chapel(t, ctx, width, depth, ShortName(name), false);
                else if (am == "fire_station" || b == "fire_station")
                    build = t => UrbanKit.FireStation(t, ctx, width, depth);
                else if (b == "retail" || shop != null || (name != null && (name == "Matalan" || name == "Iceland" || name == "Spar")))
                    build = t => UrbanKit.Commercial(t, ctx, width, depth, ShortName(name) ?? "STORE", new Color(0.2f, 0.35f, 0.6f), UrbanKit.Renders[7] * 0.95f, "lt_store", 1, true);
                else if (am == "bank" || am == "post_office" || b == "public" || (name != null && name.Contains("Jobcentre")))
                    build = t => UrbanKit.Commercial(t, ctx, width, depth, ShortName(name), new Color(0.15f, 0.25f, 0.4f), UrbanKit.Stone, "lt_house", 2, false);
                else if (am == "veterinary")
                    build = t => UrbanKit.Commercial(t, ctx, width, depth, "VETS", new Color(0.2f, 0.5f, 0.45f), UrbanKit.Renders[1], "lt_clinic", 1, false);
                else if (am == "gambling" || (name != null && name.Contains("Bingo")))
                    build = t => UrbanKit.Commercial(t, ctx, width, depth, "BINGO", new Color(0.55f, 0.15f, 0.4f), UrbanKit.Renders[3], "lt_house", 1, false);
                else if (name != null && name.Contains("MOT"))
                    build = t => UrbanKit.Commercial(t, ctx, width, depth, "MOT CENTRE", new Color(0.75f, 0.45f, 0.1f), UrbanKit.Renders[9], "lt_garage", 1, true);
                else if (name != null)
                    build = t => UrbanKit.Commercial(t, ctx, width, depth, ShortName(name), new Color(0.3f, 0.3f, 0.34f), UrbanKit.Renders[ctx.Ri(0, 10)], "lt_house", 1, false);
                else if (size.x * size.y > 140f)
                    build = t => UrbanKit.Commercial(t, ctx, width, depth, null, Color.gray, UrbanKit.Renders[ctx.Ri(0, 10)], "lt_hardware", 1, true);
                else
                    build = t => UrbanKit.TerraceHouse(t, ctx, UrbanKit.Renders[ctx.Ri(0, 10)], UrbanKit.Stone, ctx.Chance(0.3f), false);

                var prefab = BakeOne("Buildings/Landmarks", id, build);
                Vector2 frontPt = center + front * depth * 0.5f;
                float baseH = tb.Height(frontPt.x, frontPt.y);
                var fp = Footprint.Make(center, front, width, depth);
                tb.FlattenFootprint(fp, baseH - 0.02f, 0.6f, 3f);
                var inst = PrefabBaker.Place(prefab, grp, new Vector3(center.x, baseH, center.y), yaw);
                inst.name = name ?? id;
                placed.Add(Footprint.Make(center, front, width + 1f, depth + 1f));
            }
        }

        // WLD4 (IP and real-place scrub): OSM names are real businesses, chapels and churches. They stay the objects'
        // names (the menu and the photos find "Tabernacle" by name) but never reach a fascia, a plaque or the HUD:
        // each gets an invented name here. Chapel names are the usual biblical ones; Welsh wording is left to the
        // fluent-speaker check.
        static readonly (string osm, string sign, string label)[] Invented =
        {
            ("Tabernacle", "BETHEL 1872", "Bethel Chapel"),
            ("Bethania", "HERMON", "Hermon Chapel"),
            ("Seion Newydd", "SALEM", "Salem Chapel"),
            ("St Davids", "ST CADOC", "St Cadoc's Church"),
            ("Cornerstone", "GOSPEL HALL", "Gospel Hall"),
            ("Salvation Army", "MISSION HALL", "Mission Hall"),
            ("Matalan", "VALLEY OUTLET", "Valley Outlet"),
            ("Iceland", "FROSTFARE", "Frostfare"),
            ("Spar", "TAWE LOCAL", "Tawe Local"),
            ("Lloyds", "CAMBRIAN BANK", "Cambrian Bank"),
            ("Bingo", "BINGO", "Bingo Hall"),
            ("Jobcentre", "JOB CENTRE", "Job Centre"),
            ("Kebab", "KEBAB & PIZZA", "Kebab House"),
            ("Late Shop", "LATE SHOP", "Late Shop"),
            ("Grooming", "DOG GROOMING", "Dog Groomer"),
            ("Post Office", "POST OFFICE", "Post Office"),
            ("Housing Office", "HOUSING OFFICE", "Housing Office"),
        };

        static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var (osm, sign, _) in Invented) if (name.Contains(osm)) return sign;
            // any other named place: a blank fascia or plaque, never the real name
            return null;
        }

        /// <summary>The invented name the HUD shows for a real OSM place.</summary>
        static string Label(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            foreach (var (osm, _, label) in Invented) if (name.Contains(osm)) return label;
            return name;
        }

        // =====================================================================================
        // terraced streets
        static void PlaceTerraces(Transform parent)
        {
            var grp = BuildKit.Node(parent, "Terraces", Vector3.zero).transform;
            int shopIndex = 0;
            foreach (var r in rb.roads.OrderByDescending(x => x.width))
            {
                if (!r.drivable || r.kind == "service") continue;
                bool shops = r.name == "Woodfield Street" || r.name == "Sway Road" || r.name == "Clase Road" && ctx.Chance(0.3f);
                for (int side = -1; side <= 1; side += 2)
                {
                    bool garden = !shops && ctx.Chance(0.45f);
                    float s = 3f;
                    float total = 0f;
                    var cum = new List<float> { 0f };
                    for (int i = 1; i < r.pts.Count; i++) { total += Vector2.Distance(r.pts[i], r.pts[i - 1]); cum.Add(total); }
                    while (s < total - 3f)
                    {
                        int seg = 0;
                        while (seg < cum.Count - 2 && cum[seg + 1] < s) seg++;
                        float t = Mathf.InverseLerp(cum[seg], cum[seg + 1], s);
                        Vector2 a = r.pts[seg], b = r.pts[seg + 1];
                        Vector2 p = Vector2.Lerp(a, b, t);
                        Vector2 dir = (b - a).normalized;
                        Vector2 nrm = new Vector2(-dir.y, dir.x) * side;
                        bool isShop = shops && ctx.Chance(0.75f);
                        // the streets up the hill are post-war bungalows, set back behind front gardens
                        bool bungalow = !shops && p.x < -215f;
                        float w = isShop ? UrbanKit.ShopWidth : bungalow ? UrbanKit.BungalowWidth : UrbanKit.TerraceWidth;
                        float d = isShop ? UrbanKit.ShopDepth : bungalow ? UrbanKit.BungalowDepth : UrbanKit.TerraceDepth;
                        float extra = bungalow ? 3.2f : garden && !isShop ? 1.75f : 0f;
                        float offset = r.width * 0.5f + 2.6f + 0.3f;
                        Vector2 houseCenter = p + nrm * (offset + extra + d * 0.5f);
                        Vector2 front = -nrm;
                        var fp = Footprint.Make(p + nrm * (offset + (extra + d) * 0.5f), front, w, d + extra);
                        if (FreeSpot(fp, 0.3f))
                        {
                            Vector2 frontPt = p + nrm * offset;
                            float baseH = tb.Height(frontPt.x, frontPt.y);
                            // skip very steep lots
                            Vector2 backPt = houseCenter + nrm * d * 0.5f;
                            if (Mathf.Abs(tb.Height(backPt.x, backPt.y) - baseH) < 3.2f)
                            {
                                bool open = bungalow || (!isShop && ctx.Chance(0.25f));
                                GameObject prefab;
                                if (isShop) prefab = PL["shop"][(shopIndex++) % PL["shop"].Count];
                                else if (bungalow) prefab = Pick("bungalow");
                                else prefab = Pick(open ? (garden ? "terraceOpenGarden" : "terraceOpen") : (garden ? "terraceGarden" : "terrace"));
                                float yaw = Mathf.Atan2(front.x, front.y) * Mathf.Rad2Deg;
                                // the house prefab's origin is its body centre; with a garden the body sits further back
                                var inst = PrefabBaker.Place(prefab, grp, new Vector3(houseCenter.x, baseH, houseCenter.y), yaw);
                                inst.name = $"{prefab.name} ({r.name})";
                                tb.FlattenFootprint(Footprint.Make(houseCenter, front, w, d), baseH - 0.02f, 0.4f, 2.5f);
                                placed.Add(fp);
                                houses.Add((fp, frontPt, open || isShop));
                                houseObjs.Add(inst);
                                // front doors sit this far from the left end of the front wall (UrbanKit): terrace 1.05 m,
                                // shop 1.1 m, bungalow 44% of its width
                                float doorX = isShop ? -UrbanKit.ShopWidth * 0.5f + 1.1f : bungalow ? -UrbanKit.BungalowWidth * 0.06f : -UrbanKit.TerraceWidth * 0.5f + 1.05f;
                                AddDoorway(inst.transform, doorX, d * 0.5f, p + nrm * (r.width * 0.5f));
                                s += w + (bungalow ? ctx.R(2.5f, 4.5f) : 0f);     // bungalows stand apart
                                continue;
                            }
                        }
                        s += 2f;
                    }
                }
            }
        }

        // =====================================================================================
        // street dressing
        static void PlaceStreetProps()
        {
            var streets = BuildKit.Node(ctx.props, "Street", Vector3.zero).transform;
            var cars = BuildKit.Node(ctx.props, "Cars", Vector3.zero).transform;
            foreach (var r in rb.roads)
            {
                if (!r.drivable || r.kind == "service") continue;
                bool shopStreet = r.name == "Woodfield Street" || r.name == "Sway Road";
                float total = 0f;
                for (int i = 1; i < r.pts.Count; i++)
                {
                    Vector2 a = r.pts[i - 1], b = r.pts[i];
                    float len = Vector2.Distance(a, b);
                    Vector2 dir = (b - a).normalized, nrm = new Vector2(-dir.y, dir.x);
                    float yawAlong = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                    for (float s = 0; s < len; s += 1f)
                    {
                        total += 1f;
                        Vector2 p = a + dir * s;
                        if (Mathf.Abs(p.x) > Limit || Mathf.Abs(p.y) > Limit) continue;
                        // lamps every ~30 m, alternating sides
                        if (total % 30f < 1f)
                        {
                            int side = ((int)(total / 30f)) % 2 == 0 ? 1 : -1;
                            Vector2 lp = p + nrm * side * (r.width * 0.5f + 1.9f);
                            // the arm is modelled along +Z and must reach over the road (it pointed at the houses: fourth playtest)
                            // a lamp in a door lane slides along the pavement to the nearest free spot instead of
                            // being dropped (skipping them cost a fifth of the town's lamps)
                            foreach (float slide in new[] { 0f, 1.5f, -1.5f, 3f, -3f })
                            {
                                Vector2 q = lp + dir * slide;
                                if (InBuilding(q, 0.5f) || BlocksDoor(q, 0.2f)) continue;
                                PlaceAt(P["StreetLamp"], streets, q, yawAlong + (side > 0 ? 90 : -90));
                                break;
                            }
                        }
                        // parked / abandoned cars along the kerb
                        if (total % 7f < 1f && ctx.Chance(r.major ? 0.12f : 0.2f) && !NearJunction(p, r, 10f))
                        {
                            int side = ctx.Chance(0.5f) ? 1 : -1;
                            Vector2 cp = p + nrm * side * (r.width * 0.5f - 1.15f);
                            float yaw = yawAlong + (ctx.Chance(0.5f) ? 0 : 180) + ctx.R(-6f, 6f);
                            GameObject prefab = PickCar();
                            var car = PlaceVehicle(prefab, cars, cp, yaw);
                            if (prefab.name.StartsWith("Car_Burnt") && ctx.Chance(0.3f)) PlaceAt(P["SmokeColumn"], streets, cp, 0, 0.5f);
                        }
                        // crashed cars in the middle of main roads
                        if (r.major && total % 23f < 1f && ctx.Chance(0.12f) && !NearJunction(p, r, 12f))
                            PlaceVehicle(ctx.Chance(0.3f) ? Pick("burnt") : Pick("carWreck"), cars, p + nrm * ctx.R(-1.5f, 1.5f), yawAlong + ctx.R(-60f, 60f));
                        // litter bins along the shopping streets, the odd skip outside a house being done up
                        if (shopStreet && total % 24f < 1f)
                        {
                            int side = ((int)(total / 24f)) % 2 == 0 ? 1 : -1;
                            Vector2 lb = p + nrm * side * (r.width * 0.5f + 0.9f);
                            if (!InBuilding(lb, 0.4f) && !BlocksDoor(lb, 0.35f)) PlaceAt(Pick("litter"), streets, lb, 0);
                        }
                        if (!r.major && total % 67f < 1f && ctx.Chance(0.3f) && !NearJunction(p, r, 10f))
                        {
                            int side = ctx.Chance(0.5f) ? 1 : -1;
                            PlaceAt(Pick("skip"), streets, p + nrm * side * (r.width * 0.5f - 1.0f), yawAlong + ctx.R(-5f, 5f), 0.05f);
                        }
                        // rubbish on the pavement
                        if (total % 11f < 1f && ctx.Chance(0.25f))
                        {
                            int side = ctx.Chance(0.5f) ? 1 : -1;
                            Vector2 tp = p + nrm * side * (r.width * 0.5f + ctx.R(0.8f, 2.2f));
                            if (!InBuilding(tp, 0.8f) && !BlocksDoor(tp, 0.7f)) PlaceAt(ctx.Chance(0.7f) ? Pick("trash") : Pick("rubble"), streets, tp, ctx.R(0, 360));
                        }
                        // the odd body in the street
                        if (total % 13f < 1f && ctx.Chance(0.05f))
                            PlaceAt(Pick("body"), streets, p + nrm * ctx.R(-r.width * 0.4f, r.width * 0.4f), ctx.R(0, 360), 0.02f);
                    }
                }
            }
            // wheelie bins in front of houses
            // (a few tries along the frontage, never on the doorstep)
            // rework 2: Swansea's kerbside is bags, not wheelie bins (research W6: 0-1 bins per 100 m); about one house
            // in nine keeps one out front
            foreach (var h in houses)
                if (ctx.Chance(0.12f))
                {
                    Vector2 toRoad = (h.front - h.fp.c).normalized;
                    for (int tryBin = 0; tryBin < 5; tryBin++)
                    {
                        Vector2 bp = h.front + toRoad * 0.6f + h.fp.ax * ctx.R(-1.5f, 1.5f);
                        if (BlocksDoor(bp, 0.45f)) continue;
                        PlaceAt(Pick("bin"), streets, bp, Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg);
                        break;
                    }
                }

            // Woodfield Street furniture: phone boxes, post boxes, bus stops, benches
            var wood = rb.roads.Where(x => x.name == "Woodfield Street").ToList();
            int k = 0;
            foreach (var r in wood)
                for (int i = 4; i < r.pts.Count - 4; i += 18)
                {
                    Vector2 dir = (r.pts[i + 1] - r.pts[i]).normalized, nrm = new Vector2(-dir.y, dir.x);
                    int side = k % 2 == 0 ? 1 : -1;
                    string what = (k % 4) switch { 0 => "PhoneBox", 1 => "PostBox", 2 => "BusStop", _ => "Bench" };
                    if (!P.ContainsKey(what) || !P[what]) what = "Bench";
                    // the bus stop's back panel is 3.3 m long: it stands nearer the kerb so the pavement behind it stays
                    // walkable, and no piece of furniture goes in front of a door (the next spot gets it instead)
                    float half = what == "BusStop" ? 1.8f : what == "Bench" ? 1.0f : what == "PhoneBox" ? 0.6f : 0.35f;
                    Vector2 p = r.pts[i] + nrm * side * (r.width * 0.5f + (what == "BusStop" ? 1.0f : 1.4f));
                    if (InBuilding(p, 0.8f) || BlocksDoor(p, half)) continue;
                    float yaw = Mathf.Atan2(-nrm.x * side, -nrm.y * side) * Mathf.Rad2Deg;
                    PlaceAt(P[what], streets, p, yaw);
                    k++;
                }
        }

        /// <summary>
        /// A house is set at the ground height of its plot when placed, before the roads and pavements are shaped. On
        /// a steep street the finished pavement can end up above the house's floor and come through the doorway
        /// (an open house on Slate Street couldn't be walked into). Once the ground is final, every house whose
        /// doorstep or front rooms sit below the ground is raised to it; terraces step up hills like that, and the
        /// 3 m foundation hides the lift.
        /// </summary>
        static void LevelDoorsteps()
        {
            int raised = 0; float most = 0f;
            foreach (var h in houseObjs)
            {
                if (!h) continue;
                var door = h.transform.Find("DoorMarker");
                if (!door) continue;
                Vector3 fwd = h.transform.forward, right = h.transform.right;
                float floor = h.transform.position.y, ground = float.MinValue;
                // just outside the door, the door line itself, and a metre inside, across the door's width
                foreach (float along in new[] { 0.7f, 0f, -1.0f })
                foreach (float side in new[] { -0.6f, 0f, 0.6f })
                {
                    Vector3 q = door.position + fwd * along + right * side;
                    ground = Mathf.Max(ground, SurfaceY(new Vector2(q.x, q.z)));
                }
                float rise = ground - floor;
                if (rise <= 0.12f) continue;
                if (rise > 1.5f) { Debug.LogWarning($"[Morriston] {h.name}: ground {rise:0.00} m above the floor at the door, too steep to level"); continue; }
                h.transform.position += Vector3.up * (rise + 0.03f);
                // marks how far it was lifted, so the door test can photograph the biggest lift each build
                new GameObject("RaisedDoorstep " + (rise + 0.03f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).transform.SetParent(h.transform, false);
                raised++;
                most = Mathf.Max(most, rise);
            }
            Physics.SyncTransforms();
            Debug.Log($"[Morriston] doorsteps: raised {raised} houses to their pavement (most {most:0.00} m)");
        }

        /// <summary>
        /// Marks a house's front door (a "DoorMarker" child the tests check) and keeps the lane from the door out to
        /// the kerb free of street props.
        /// </summary>
        static void AddDoorway(Transform house, float localX, float localZ, Vector2 kerbPoint)
        {
            var marker = new GameObject("DoorMarker");
            marker.transform.SetParent(house, false);
            marker.transform.localPosition = new Vector3(localX, 0f, localZ);
            Vector3 w = marker.transform.position;
            Vector2 door = new Vector2(w.x, w.z);
            Vector2 fwd = new Vector2(house.forward.x, house.forward.z).normalized;
            float toKerb = Vector2.Dot(kerbPoint - door, fwd);
            doorways.Add((door - fwd * 0.3f, door + fwd * Mathf.Max(1.8f, toKerb)));
        }

        /// <summary>True if a prop of this half-size standing at p would be in a doorway's lane (1 m either side of it).</summary>
        static bool BlocksDoor(Vector2 p, float halfSize)
        {
            float clear = 1.0f + halfSize;
            foreach (var (a, b) in doorways)
            {
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                if ((a + ab * t - p).sqrMagnitude < clear * clear) return true;
            }
            return false;
        }

        static bool NearJunction(Vector2 p, RoadBuilder.Road self, float dist)
        {
            foreach (var r in rb.roads)
            {
                if (r == self || !r.drivable) continue;
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    if ((r.pts[i] - p).sqrMagnitude > 1600f) continue;
                    if (OsmData.SegDist(p, r.pts[i], r.pts[i + 1], out _) < dist + r.width * 0.5f) return true;
                }
            }
            return false;
        }

        static bool InBuilding(Vector2 p, float pad)
        {
            foreach (var f in placed)
            {
                if ((f.c - p).sqrMagnitude > 900f) continue;
                var big = f; big.hx += pad; big.hy += pad;
                if (big.Contains(p)) return true;
            }
            return false;
        }

        // =====================================================================================
        // set pieces: Morriston Cross police roadblock, army checkpoint, fire station, graveyard, pitches
        static void PlaceSpecialAreas()
        {
            var sp = BuildKit.Node(ctx.props, "SetPieces", Vector3.zero).transform;

            // police roadblock around St John's on Morriston Cross
            var stJohn = osm.ways.FirstOrDefault(w => w.Name == "Saint John");
            if (stJohn != null)
            {
                var c = TerrainBuilder.Bounds(stJohn.pts).center;
                for (int i = 0; i < 10; i++)
                {
                    float a = i * 36f * Mathf.Deg2Rad;
                    Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 22f;
                    if (InBuilding(p, 0.5f) || BlocksDoor(p, i % 3 == 0 ? 2.3f : 1.2f)) continue;   // a wrecked patrol car once stood on a doorstep
                    float yawRb = i * 36f + 90f + ctx.R(-20, 20);
                    // one patrol car still runs; the rest are write-offs
                    if (i % 3 == 0) PlaceVehicle(i == 0 ? P["PoliceCar"] : P["PoliceCar_Wrecked"], sp, p, yawRb);
                    else PlaceAt(i % 3 == 1 ? P["PoliceBarrier"] : P["JerseyBarrier"], sp, p, yawRb);
                }
                for (int i = 0; i < 5; i++) PlaceAt(Pick("body"), sp, c + Random2(ctx, 14f, 26f), ctx.R(0, 360), 0.02f);
                // vehicles remaster: an ambulance that came for the wounded and a bus that never left, outside the ring
                // (no random draws here, so nothing placed later moves)
                foreach (var (vehKey, vehRing, vehClear) in new[] { ("Ambulance", 31f, 3.5f), ("Bus", 44f, 6.5f) })
                    if (P.ContainsKey(vehKey))
                        for (int vk = 0; vk < 12; vk++)
                        {
                            float va = (vk * 30f + 15f) * Mathf.Deg2Rad;
                            Vector2 vq = c + new Vector2(Mathf.Cos(va), Mathf.Sin(va)) * vehRing;
                            if (InBuilding(vq, vehClear) || BlocksDoor(vq, vehClear)) continue;
                            PlaceVehicle(P[vehKey], sp, vq, -(vk * 30f + 15f));     // along the ring, as if parked on the road round it
                            break;
                        }
                // the outer cordon (MAP005 dressing): cones and ROAD CLOSED boards a few metres outside the ring,
                // some knocked over by the crowd that broke through
                if (P.ContainsKey("TrafficCone"))
                    for (int i = 0; i < 14; i++)
                    {
                        float a = (i * 25.7f + 12f) * Mathf.Deg2Rad;
                        Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * ctx.R(26f, 28f);
                        if (InBuilding(p, 0.3f) || BlocksDoor(p, 0.3f)) continue;
                        var cone = PlaceAt(P["TrafficCone"], sp, p, ctx.R(0, 360));
                        if (cone && ctx.Chance(0.3f))
                        {
                            cone.transform.rotation *= Quaternion.Euler(90f, 0f, 0f);   // knocked over, lying on its side
                            cone.transform.position += Vector3.up * 0.14f;
                        }
                    }
                if (P.ContainsKey("SignRoadClosed"))
                    for (int i = 0; i < 4; i++)
                    {
                        float a = (i * 90f + 45f) * Mathf.Deg2Rad;
                        Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        Vector2 p = c + dir * 31f;
                        if (InBuilding(p, 0.8f) || BlocksDoor(p, 0.6f)) continue;
                        // facing outward, at whoever arrives
                        PlaceAt(P["SignRoadClosed"], sp, p, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
                    }
                AddRegion("Morriston Cross", c, 45f, 2, "The police roadblock held for an afternoon.");
                AddSpawner(c, 30f, 8, ZombieVariant.Police, 0.6f);
                AddLootPoint(c + new Vector2(18, 0), "lt_police", sp);
                AddLootPoint(c + new Vector2(-18, 4), "lt_police", sp);
            }

            // army checkpoint in the biggest car park east of the centre (Clase Road retail)
            var lot = osm.ways.Where(w => w.Tag("amenity") == "parking" && w.Closed)
                              .Select(w => (w, b: TerrainBuilder.Bounds(w.pts)))
                              .Where(x => x.b.center.x > 60f && Mathf.Abs(x.b.center.x) < Limit - 20 && Mathf.Abs(x.b.center.y) < Limit - 20)
                              .OrderByDescending(x => x.b.width * x.b.height).FirstOrDefault();
            if (lot.w != null)
            {
                var c = lot.b.center;
                Buildings.Tent(ctx, V3(c + new Vector2(-8, 6)), 0);
                Buildings.Tent(ctx, V3(c + new Vector2(2, 7)), 0);
                Buildings.Tent(ctx, V3(c + new Vector2(-4, -8)), 180, 5.5f, 7f, 3f, BuildKit.DarkOlive);
                Buildings.ShippingContainer(ctx, V3(c + new Vector2(10, -6)), 90, new Color(0.45f, 0.5f, 0.35f), true);
                Buildings.Watchtower(ctx, V3(c + new Vector2(14, 10)), -90);
                PlaceVehicle(P["MilitaryTruck"], sp, c + new Vector2(-14, -2), 80, 3.0f, 1.1f);
                PlaceVehicle(P["MilitaryTruck"], sp, c + new Vector2(6, -14), 10, 3.0f, 1.1f);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    PlaceAt(P["Sandbags"], sp, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 19f, i * 45f + 90f);
                }
                // razor wire on the outer line, outside the sandbags (MAP005 dressing); gaps where the wire was cut
                if (P.ContainsKey("RazorWire"))
                    for (int i = 0; i < 16; i++)
                    {
                        if (i % 5 == 2) continue;
                        float a = i * 22.5f * Mathf.Deg2Rad;
                        Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 24f;
                        if (InBuilding(p, 0.5f) || BlocksDoor(p, 1.3f)) continue;
                        PlaceAt(P["RazorWire"], sp, p, i * 22.5f + 90f);
                    }
                if (P.ContainsKey("HerasFence"))
                    for (int i = 0; i < 3; i++)
                        PlaceAt(P["HerasFence"], sp, c + new Vector2(-6f + i * 3.4f, -17f), 0f);
                for (int i = 0; i < 5; i++) PlaceAt(P["AmmoCrate"], sp, c + Random2(ctx, 3f, 12f), ctx.R(0, 90));
                for (int i = 0; i < 4; i++) PlaceAt(Pick("barrel"), sp, c + Random2(ctx, 4f, 14f), 0);
                AddRegion("Army Checkpoint", c, 40f, 2, "The army dug in here. The best guns in town, and the worst company.");
                AddSpawner(c, 25f, 10, ZombieVariant.Soldier, 0.8f);
            }

            // fire engines outside the fire station
            var fire = osm.ways.FirstOrDefault(w => w.Tag("amenity") == "fire_station" || w.Tag("building") == "fire_station");
            if (fire != null)
            {
                var c = TerrainBuilder.Bounds(fire.pts).center;
                rb.Nearest(c, out _, out var rp);
                Vector2 toRoad = (rp - c).normalized;
                PlaceVehicle(P["FireEngine"], sp, c + toRoad * 14f + new Vector2(-toRoad.y, toRoad.x) * 3f, Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg + 15f, 3.3f, 1.1f);
                PlaceVehicle(P["FireEngine"], sp, c + toRoad * 13f - new Vector2(-toRoad.y, toRoad.x) * 4f, Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg - 20f, 3.3f, 1.1f);
                AddRegion("Morriston Fire Station", c, 35f, 2, "The engines never left the yard. Neither did the crews.");
                AddSpawner(c, 25f, 6, ZombieVariant.Firefighter, 0.7f);
            }
            // No crafting stations are placed in the world any more: you build a Workbench from a kit (planks and nails,
            // craftable by hand) and the Gunsmith Workshop from a kit made at the workbench.

            // graveyards and football pitches
            foreach (var w in osm.ways.Where(x => x.Closed))
            {
                var b = TerrainBuilder.Bounds(w.pts);
                if (Mathf.Abs(b.center.x) > Limit || Mathf.Abs(b.center.y) > Limit) continue;
                if (w.Tag("amenity") == "grave_yard") UrbanKit.Gravestones(sp, ctx, w.pts, tb);
                if (w.Tag("leisure") == "pitch" && b.width * b.height > 1500f)
                {
                    OsmData.FitRect(w.pts, out var pc, out var psize, out float ang);
                    Vector2 ax = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                    if (psize.y > psize.x) ax = new Vector2(-ax.y, ax.x);
                    float half = Mathf.Max(psize.x, psize.y) * 0.5f - 3f;
                    float yaw = Mathf.Atan2(ax.y, -ax.x) * Mathf.Rad2Deg;
                    foreach (var sgn in new[] { -1f, 1f })
                    {
                        var gp = pc + ax * half * sgn;
                        UrbanKit.FootballGoal(sp, new Vector3(gp.x, tb.Height(gp.x, gp.y), gp.y), Mathf.Atan2(ax.x, ax.y) * Mathf.Rad2Deg + 90f);
                    }
                }
            }
        }

        static Vector3 V3(Vector2 p) => new Vector3(p.x, tb.Height(p.x, p.y), p.y);
        static Vector2 Random2(BuildCtx c, float min, float max)
        {
            float a = c.R(0, Mathf.PI * 2f), r = c.R(min, max);
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }

        static void AddLootPoint(Vector2 p, string table, Transform parent)
        {
            BuildKit.LootPoint(ctx, parent, V3(p) + Vector3.up * 0.1f, table, 0.7f);
        }

        // =====================================================================================
        // trees in parks, gardens and on the hills
        static void PlaceNature()
        {
            var veg = ctx.vegetation;
            bool real = PL.ContainsKey("broadleaf");
            bool shrubs = PL.ContainsKey("shrub");
            crownRadius.Clear();
            // trunks already planted, in 10 m cells, so crowns don't grow through each other
            var planted = new Dictionary<Vector2Int, List<Vector2>>();
            int trees = 0, bushes = 0;
            // more tries than trees: big crowns need room, so most spots in town are turned down (the first build with
            // real trees planted only 344 of 900); the open western hills are woodland
            for (int i = 0; i < 80000 && trees < 900; i++)
            {
                var p = new Vector2(ctx.R(-Limit, Limit), ctx.R(-Limit, Limit));
                bool green = InNoBuild(p) && !IsLot(p);
                float density = green ? (p.x < -200f ? 0.14f : 0.08f) : 0.02f;
                if (!ctx.Chance(density)) continue;
                string list = real ? TreeList(p) : (p.x < -200f && ctx.Chance(0.6f) ? "pine" : "round");
                var prefab = Pick(list);
                float scale = real ? ctx.R(0.85f, 1.15f) : 1f;
                // the crown must not grow through a roof or into the next tree: the clearance is this tree's own
                // measured crown (a sycamore spreads 14 m, a pine 7 m); the outer clumps are sparse, so 85% of it
                float crown = real ? CrownRadius(prefab) * scale : 2.5f;
                if (InBuilding(p, real ? crown * 0.85f : crown)) continue;
                float rd = rb.Nearest(p, out var road, out _, false);
                if (road != null && rd < road.width * 0.5f + 3.5f) continue;   // the trunk stays off the road; crowns may overhang it
                if (TooClose(planted, p, real ? crown * 0.95f : 3f)) continue;
                var tree = PlaceAt(prefab, veg, p, ctx.R(0, 360), real ? -0.05f : -0.1f);
                if (real) tree.transform.localScale = Vector3.one * scale;
                var cell = new Vector2Int(Mathf.FloorToInt(p.x / 10f), Mathf.FloorToInt(p.y / 10f));
                if (!planted.TryGetValue(cell, out var l)) planted[cell] = l = new List<Vector2>();
                l.Add(p);
                trees++;
                if (!ctx.Chance(0.35f)) continue;
                // a shrub at the edge of the crown (gorse on the open hills), never inside a house
                var bp = p + Random2(ctx, crown * 0.55f, crown + 1.5f);
                if (InBuilding(bp, 1.2f)) continue;
                float brd = rb.Nearest(bp, out var bRoad, out _, false);
                if (bRoad != null && brd < bRoad.width * 0.5f + 1.5f) continue;   // never on the carriageway
                string bushList = !shrubs ? "bush" : p.x < -200f && PL.ContainsKey("gorse") && ctx.Chance(0.5f) ? "gorse" : "shrub";
                var b = PlaceAt(Pick(bushList), veg, bp, ctx.R(0, 360), -0.05f);
                if (shrubs) b.transform.localScale = Vector3.one * ctx.R(0.85f, 1.2f);
                bushes++;
            }
            Debug.Log($"[Morriston] {trees} trees, {bushes} shrubs");
        }

        static readonly Dictionary<GameObject, float> crownRadius = new Dictionary<GameObject, float>();

        /// <summary>Half the crown's width, from the tree's detailed mesh (bounds in the prefab's own space).</summary>
        static float CrownRadius(GameObject prefab)
        {
            if (crownRadius.TryGetValue(prefab, out var r)) return r;
            r = 4.5f;
            var lod = prefab.GetComponent<LODGroup>();
            var mf = lod && lod.GetLODs().Length > 0 && lod.GetLODs()[0].renderers.Length > 0 ? lod.GetLODs()[0].renderers[0].GetComponent<MeshFilter>() : null;
            if (mf && mf.sharedMesh)
            {
                var b = mf.sharedMesh.bounds;
                r = Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x), Mathf.Abs(b.min.z), Mathf.Abs(b.max.z));
            }
            crownRadius[prefab] = r;
            return r;
        }

        static bool TooClose(Dictionary<Vector2Int, List<Vector2>> planted, Vector2 p, float gap)
        {
            int cx = Mathf.FloorToInt(p.x / 10f), cy = Mathf.FloorToInt(p.y / 10f);
            for (int x = cx - 1; x <= cx + 1; x++)
            for (int y = cy - 1; y <= cy + 1; y++)
                if (planted.TryGetValue(new Vector2Int(x, y), out var l))
                    foreach (var q in l)
                        if ((q - p).sqrMagnitude < gap * gap) return true;
            return false;
        }

        /// <summary>
        /// Which tree grows here. Woods are mostly one kind, so half the time a tree takes its 60 m patch's species:
        /// spruce plantations and pines on the western hills, oak, sycamore and ash in the parks, birch on the edges.
        /// </summary>
        static string TreeList(Vector2 p)
        {
            bool hills = p.x < -200f;
            string Roll(float r)
            {
                if (hills) return r < 0.36f ? "spruce" : r < 0.64f ? "scotsPine" : r < 0.88f ? "broadleaf" : "birch";
                return r < 0.62f ? "broadleaf" : r < 0.8f ? "birch" : r < 0.9f ? "autumn" : "scotsPine";
            }
            string pick = ctx.Chance(0.5f) ? Roll(PatchHash(Mathf.FloorToInt(p.x / 60f), Mathf.FloorToInt(p.y / 60f))) : Roll(ctx.R(0f, 1f));
            return PL.ContainsKey(pick) ? pick : "broadleaf";
        }

        static float PatchHash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093 ^ y * 19349663 ^ 0x5bd1e995);
                h = (h ^ (h >> 15)) * 2246822519u;
                return ((h ^ (h >> 13)) & 0xffffff) / (float)0xffffff;
            }
        }

        static bool IsLot(Vector2 p)
        {
            foreach (var w in osm.ways)
                if (w.Closed && (w.Tag("amenity") == "parking" || w.Tag("leisure") == "pitch" || w.Tag("amenity") == "grave_yard") && OsmData.PointInPolygon(p, w.pts)) return true;
            return false;
        }

        // =====================================================================================
        // zombies, regions, spawns
        static void AddRegion(string name, Vector2 c, float radius, int priority, string flavor)
        {
            var go = new GameObject("Region_" + name);
            go.transform.SetParent(ctx.regions, false);
            go.transform.position = V3(c);
            var r = go.AddComponent<RegionZone>();
            r.regionName = name; r.radius = radius; r.priority = priority; r.flavor = flavor;
            Regions.Add(r);
        }

        static ZombieSpawner AddSpawner(Vector2 c, float radius, int max, ZombieVariant special = ZombieVariant.Walker, float specialWeight = 0f)
        {
            var go = new GameObject("ZombieSpawner");
            go.transform.SetParent(ctx.spawners, false);
            go.transform.position = V3(c);
            var s = go.AddComponent<ZombieSpawner>();
            s.radius = radius; s.maxAlive = max;
            s.walkerWeight = 1f; s.runnerWeight = 0.05f; s.bruteWeight = 0.06f;   // runners are rare; see the ZombieSpawner defaults for the other types
            s.soldierWeight = special == ZombieVariant.Soldier ? specialWeight : 0f;
            s.policeWeight = special == ZombieVariant.Police ? specialWeight : 0f;
            s.firefighterWeight = special == ZombieVariant.Firefighter ? specialWeight : 0f;
            return s;
        }

        static Transform PlayerSpawn(Vector2 p, float yaw)
        {
            var go = new GameObject("PlayerSpawn");
            go.transform.SetParent(ctx.spawners, false);
            go.transform.position = V3(p) + Vector3.up * 0.15f;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            SpawnPoints.Add(go.transform);
            return go.transform;
        }

        static void PlaceSpawnersAndRegions()
        {
            // zombies wherever there are houses
            for (float x = -Limit + 60; x < Limit; x += 110f)
            for (float z = -Limit + 60; z < Limit; z += 110f)
            {
                var c = new Vector2(x, z);
                int n = placed.Count(f => (f.c - c).sqrMagnitude < 70f * 70f);
                if (n < 4) continue;
                AddSpawner(c, 50f, Mathf.Clamp(n / 6, 3, 7));
            }
            // named areas
            var woodfield = rb.roads.Where(r => r.name == "Woodfield Street").SelectMany(r => r.pts).ToList();
            if (woodfield.Count > 0)
            {
                var c = new Vector2(woodfield.Average(p => p.x), woodfield.Average(p => p.y));
                AddRegion("Woodfield Street", c, 150f, 1, "Morriston's high street. Shutters down, doors kicked in.");
                AddSpawner(c, 40f, 8);
            }
            var tab = osm.ways.FirstOrDefault(w => w.Name != null && w.Name.Contains("Tabernacle"));
            if (tab != null)
            {
                var tc = TerrainBuilder.Bounds(tab.pts).center;
                AddRegion(Label(tab.Name), tc, 35f, 3, "The congregation never left. They cannot see you, but they can hear you.");
                var ts = AddSpawner(tc, 24f, 6);
                ts.blindWeight = 1.6f; ts.walkerWeight = 0.5f;       // the chapel belongs to the blind ones: go quietly
            }
            foreach (var site in sites)
            {
                AddRegion(site.name, site.c, site.radius, 3, site.flavor);
                var ss = AddSpawner(site.c, site.radius, site.zombies);
                if (site.special == ZombieVariant.Brute) ss.bruteWeight = site.weight;
                if (site.special == ZombieVariant.Crawler) ss.crawlerWeight = site.weight;
            }
            var park = osm.ways.FirstOrDefault(w => w.Tag("leisure") == "park");
            if (park != null)
            {
                // the real park runs off the west edge of the map: use the part that's inside it
                var b = TerrainBuilder.Bounds(park.pts);
                float lim = Limit - 25f;
                float x0 = Mathf.Max(b.xMin, -lim), x1 = Mathf.Min(b.xMax, lim), z0 = Mathf.Max(b.yMin, -lim), z1 = Mathf.Min(b.yMax, lim);
                if (x1 > x0 && z1 > z0)
                {
                    var pc = new Vector2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
                    AddRegion("Morriston Park", pc, Mathf.Max(x1 - x0, z1 - z0) * 0.5f, 1, "Something got to the dogs first. Stay off the grass.");
                    var parkSpawner = AddSpawner(pc, 40f, 5);
                    parkSpawner.houndWeight = 0.45f; parkSpawner.runnerWeight = 0.1f;   // packs of infected dogs
                    if (P.ContainsKey("Playground") && OsmData.PointInPolygon(pc, park.pts) && !InBuilding(pc, 6f)) PlaceAt(P["Playground"], ctx.props, pc, ctx.R(0f, 360f));
                }
            }
            foreach (var name in new[] { "Bethania Chapel", "Matalan", "Iceland", "Castle Bingo" })
            {
                var w = osm.ways.FirstOrDefault(x => x.Name == name);
                if (w != null) AddRegion(Label(name), TerrainBuilder.Bounds(w.pts).center, 30f, 2,
                    name == "Bethania Chapel" ? "The pews are full again. Nobody is singing." :
                    name == "Castle Bingo" ? "Eyes down. Nobody is calling the numbers now." :
                    "The shelves went first. Then the people who emptied them.");
            }
            var clase = rb.roads.Where(r => r.name == "Clase Road").SelectMany(r => r.pts).ToList();
            if (clase.Count > 0) AddRegion("Clase Road", new Vector2(clase.Average(p => p.x), clase.Average(p => p.y)), 120f, 0, "Terraces climbing the hill, every door a gamble.");
            AddRegion("Graig", new Vector2(-330f, 0f), 200f, 0, "The hills above town. Wind, bracken and nowhere to hide.");

            // player spawns: Woodfield Street looking south toward the Tabernacle spire, plus a few others
            Vector2 first = FirstSpawnXZ;
            if (woodfield.Count > 0) first = woodfield.OrderBy(p => (p - new Vector2(68f, -40f)).sqrMagnitude).First();
            // the game starts inside the safehouse; the street spot stays as a second spawn (dev captures use it)
            var street = PlayerSpawn(first, 180f);
            var marker = safehouse ? safehouse.GetComponentInChildren<SpawnMarker>(true) : null;
            if (marker)
            {
                FirstSpawn = marker.transform;
                SpawnPoints.Insert(0, marker.transform);
                AddRegion("Safehouse", new Vector2(marker.transform.position.x, marker.transform.position.z), 10f, 5, "Home, for now. Keep the door shut.");
            }
            else FirstSpawn = street;
            foreach (var p in new[] { new Vector2(-200f, -120f), new Vector2(150f, 200f), new Vector2(-120f, 250f), new Vector2(250f, -250f) })
            {
                rb.Nearest(p, out var road, out var cp);
                if (road != null) PlayerSpawn(cp, ctx.R(0, 360));
            }
        }

        /// <summary>
        /// The edge of the playable town (MAP006). In the fifth playtest a car drove through the old border (its walls
        /// were on the Ignore Raycast layer, which the car's movement casts skip) and on along an OSM road over
        /// nothing, with the sky showing below.
        ///   - Invisible walls on the Default layer: they stop the player, zombies and cars.
        ///   - A police roadblock where each road meets the edge: Jersey barriers and a ROAD CLOSED sign, the cordon
        ///     that explains why you can't leave.
        ///   - A skirt of land round the terrain, rising into hills and lost in the haze, so the world doesn't end.
        /// </summary>
        static void MapBorder(Transform world)
        {
            var border = new GameObject("MapBorder");
            border.transform.SetParent(world, false);
            float L = TerrainBuilder.Size * 0.5f - 4f;
            // the remaster's open world (World/WorldBuilder) continues past the town's edge: no walls, no skirt there,
            // and the world builder lifts the roadblocks where its roads carry on
            if (!InWorld)
            foreach (var (pos, size) in new[]
            {
                (new Vector3(0, 40, L), new Vector3(L * 2, 140, 2)), (new Vector3(0, 40, -L), new Vector3(L * 2, 140, 2)),
                (new Vector3(L, 40, 0), new Vector3(2, 140, L * 2)), (new Vector3(-L, 40, 0), new Vector3(2, 140, L * 2))
            })
            {
                var b = new GameObject("Wall");
                b.transform.SetParent(border.transform, false);
                b.transform.position = pos;
                b.layer = Layers.Default;
                b.AddComponent<BoxCollider>().size = size;
            }

            // roadblocks where roads run into the edge
            int blocks = 0;
            var rbParent = BuildKit.Node(ctx.props, "Cordon", Vector3.zero).transform;
            foreach (var road in rb.roads)
            {
                if (!road.drivable || road.pts.Count < 3) continue;
                foreach (bool atEnd in new[] { false, true })
                {
                    var end = atEnd ? road.pts[road.pts.Count - 1] : road.pts[0];
                    var prev = atEnd ? road.pts[road.pts.Count - 3] : road.pts[2];
                    if (Mathf.Max(Mathf.Abs(end.x), Mathf.Abs(end.y)) < RoadBuilder.Edge - 4f) continue;
                    var dir = (end - prev).normalized;                 // pointing out of the town
                    var across = new Vector2(dir.y, -dir.x);
                    var at = end - dir * 3f;
                    float yaw = Mathf.Atan2(across.x, across.y) * Mathf.Rad2Deg;
                    int n = Mathf.Max(2, Mathf.CeilToInt(road.width / 2.1f));
                    for (int i = 0; i < n; i++)
                    {
                        float off = (i - (n - 1) * 0.5f) * 2.1f;
                        PlaceAt(P["JerseyBarrier"], rbParent, at + across * off, yaw + ctx.R(-4f, 4f));
                    }
                    PlaceAt(P["SignRoadClosed"], rbParent, at - dir * 2.2f + across * ctx.R(-1f, 1f), Mathf.Atan2(-dir.x, -dir.y) * Mathf.Rad2Deg);
                    blocks++;
                }
            }
            if (!InWorld) BuildSkirt(border.transform);
            Debug.Log($"[Morriston] map edge: {(InWorld ? "open to the world around it" : "walls solid to cars")}, {blocks} roadblocks where roads meet the edge{(InWorld ? "" : ", a skirt of land outside")}");
        }

        // ------------------------------------------------------------------ the remaster's open world (WorldBuilder) reads these
        /// <summary>True when the open world is built round the town (set by PrototypeBuilder before Build).</summary>
        public static bool InWorld;
        public static RoadBuilder Roads => rb;
        public static GameObject Prefab(string name) => P != null && P.TryGetValue(name, out var p) ? p : null;
        public static List<GameObject> PrefabList(string list) => PL.TryGetValue(list, out var l) ? l : null;
        public static float CrownOf(GameObject prefab) => prefab ? CrownRadius(prefab) : 4.5f;

        /// <summary>
        /// Land beyond the terrain, out to 1.5 km: it starts at the terrain's own edge height (no seam), then rises
        /// into rolling hills, like the Swansea valley sides. No collider: the border walls keep everyone in.
        /// </summary>
        static void BuildSkirt(Transform parent)
        {
            const float cell = 32f, half = TerrainBuilder.Size * 0.5f, outer = 1536f;
            int n = Mathf.RoundToInt(outer * 2f / cell);
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            var index = new Dictionary<(int, int), int>();
            int V(int ix, int iz)
            {
                if (index.TryGetValue((ix, iz), out int v)) return v;
                float x = -outer + ix * cell, z = -outer + iz * cell;
                float cx = Mathf.Clamp(x, -half, half), cz = Mathf.Clamp(z, -half, half);
                float d = Mathf.Max(Mathf.Abs(x) - half, Mathf.Abs(z) - half);       // metres beyond the terrain
                float h = tb.Height(Mathf.Clamp(cx, -half + 1f, half - 1f), Mathf.Clamp(cz, -half + 1f, half - 1f));
                if (d > 0f)
                {
                    float hills = Mathf.SmoothStep(0f, 1f, d / 700f) * 38f;
                    float roll = (Mathf.PerlinNoise(x * 0.004f + 3f, z * 0.004f + 9f) - 0.4f) * 22f * Mathf.SmoothStep(0f, 1f, d / 250f);
                    h += hills + roll;
                }
                verts.Add(new Vector3(x, h - (d > 0f ? 0.05f : 0f), z));
                float shade = Mathf.Lerp(1f, 0.82f, Mathf.Clamp01(d / 900f)) * (0.92f + 0.16f * Mathf.PerlinNoise(x * 0.02f, z * 0.02f));
                cols.Add(new Color(0.33f * shade, 0.42f * shade, 0.22f * shade, 1f));
                index[(ix, iz)] = verts.Count - 1;
                return verts.Count - 1;
            }
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x0 = -outer + ix * cell, z0 = -outer + iz * cell;
                // only cells wholly outside the terrain square (the 32 m grid lines up with its 512 m edges)
                bool inside = x0 >= -half && x0 + cell <= half && z0 >= -half && z0 + cell <= half;
                if (inside) continue;
                int a = V(ix, iz), b = V(ix + 1, iz), c = V(ix, iz + 1), dd = V(ix + 1, iz + 1);
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(dd);
            }
            var mesh = new Mesh { name = "MapSkirt", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("MapSkirt");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.layer = Layers.IgnoreRaycast;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            // mesh and material as assets, so the saved scene keeps them
            PrototypeBuilder.EnsureFolder($"{PrefabBaker.GenDir}/Meshes");
            PrototypeBuilder.EnsureFolder($"{PrefabBaker.GenDir}/Materials");
            AssetDatabase.CreateAsset(mesh, $"{PrefabBaker.GenDir}/Meshes/MapSkirt.asset");
            var mat = new Material(MaterialLibrary.VertexColorToon(0f)) { name = "MapSkirt" };
            AssetDatabase.CreateAsset(mat, $"{PrefabBaker.GenDir}/Materials/MapSkirt.mat");
            mr.sharedMaterial = mat;
        }
    }
}
