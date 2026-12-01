using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Crymlyn Bog (Cors Crymlyn), the remaster's east section: the largest lowland fen in Wales, rebuilt as an
    /// original survival space. A sunken basin of reedbeds and black pools crossed by raised timber boardwalks
    /// (the safe routes: wading is slow), alder and willow carr on low islands, the Tennant Canal with its towpath,
    /// a drained lock and rotting narrowboats along the south, a land-drainage pumping station (the crescendo: its
    /// siren), the edge of the old Llandarcy refinery to the east (tanks, pipe racks, a flare stack still burning),
    /// a pylon line marching across, the railway embankment along the north, the reserve centre (safehouse) at the
    /// end of the access road, bird hides, an anglers' hut, and the island where the evacuation failed.
    ///
    /// Local coordinates: metres from the tile centre, x east, z north; heights are offsets from the pad.
    /// </summary>
    public partial class BogRegion : IRegionBuilder
    {
        public string Id => "bog";
        public string DisplayName => "Crymlyn Bog";
        public IGroundShaper Ground => shaper;
        static readonly BogGround shaper = new BogGround();

        RegionContext ctx;
        Transform root, colliders, props, gameplay;

        // ------------------------------------------------------------------ levels (offsets from the pad)
        public const float FenWater = -0.45f;     // the open water of the pools, flashes and drains
        public const float CanalWater = -0.25f;   // the Tennant Canal, held up behind its banks
        public const float LockWater = -1.8f;     // the lock chamber, half drained
        public const float Deck = 0.95f;          // boardwalk deck: 1.4 m over the water
        public const float Towpath = 0.45f;
        public const float CanalZ = -262f;        // canal centre line; water from -268.5 to -255.5
        public const float CanalHalf = 6.5f;
        public const float CanalEnd = 378f;       // headwalls at +-this
        public const float LockX0 = 22f, LockX1 = 58f, LockHalf = 3f;
        public const float RailZ = 336f;
        public const float BridgeX = -22f;        // the railway bridge over the main drain

        // ------------------------------------------------------------------ layout
        public static readonly Vector2 Centre = new Vector2(-232f, 30f);             // reserve centre (safehouse)
        public static readonly Rect CarPark = new Rect(-292f, -16f, 44f, 58f);
        public static readonly Vector2 PumpHouse = new Vector2(178f, -235f);
        public static readonly Vector2 EvacIsland = new Vector2(130f, 150f);
        public static readonly Vector2 HideA = new Vector2(-118f, 15f), HideB = new Vector2(-68f, 228f);
        public static readonly Vector2 Anglers = new Vector2(-160f, -243f);

        /// <summary>The main drain (Prif Ffos): from the culvert under the railway to the pumping station's sump.</summary>
        public static readonly Vector2[] Drain =
        {
            new Vector2(-22f, 376f), new Vector2(-22f, 330f), new Vector2(-28f, 250f), new Vector2(-5f, 180f), new Vector2(45f, 110f),
            new Vector2(70f, 40f), new Vector2(85f, -40f), new Vector2(110f, -120f), new Vector2(150f, -190f), new Vector2(172f, -224f),
        };

        /// <summary>Pools: centre, radii, turn (degrees), bed offset.</summary>
        public static readonly (Vector2 c, Vector2 r, float rot, float bed)[] Pools =
        {
            (new Vector2(-118f, 46f), new Vector2(56f, 32f), 12f, -1.35f),   // Pwll Mawr, under hide A
            (new Vector2(150f, 42f), new Vector2(40f, 24f), -20f, -1.2f),
            (new Vector2(-40f, -140f), new Vector2(44f, 28f), 30f, -1.2f),
            (new Vector2(-84f, 232f), new Vector2(36f, 22f), 0f, -1.1f),      // under hide B
            (new Vector2(62f, -72f), new Vector2(22f, 14f), 50f, -1.0f),
            (new Vector2(212f, 190f), new Vector2(26f, 18f), 0f, -1.0f),
            (new Vector2(-168f, 150f), new Vector2(20f, 14f), -30f, -1.0f),
            (new Vector2(112f, 252f), new Vector2(28f, 15f), 10f, -1.0f),
            (new Vector2(-150f, -170f), new Vector2(26f, 16f), 70f, -1.0f),
            (new Vector2(200f, -60f), new Vector2(18f, 12f), 0f, -0.9f),
        };

        /// <summary>Islands of drier ground (carr): centre, radii, turn, top offset.</summary>
        public static readonly (Vector2 c, Vector2 r, float rot, float top)[] Islands =
        {
            (new Vector2(5f, 22f), new Vector2(44f, 30f), 15f, 0.72f),      // Ynys Ganol, the hub
            (EvacIsland, new Vector2(38f, 30f), -10f, 0.8f),                // the failed evacuation
            (new Vector2(-60f, 122f), new Vector2(20f, 14f), 30f, 0.5f),
            (new Vector2(-150f, -92f), new Vector2(25f, 15f), -20f, 0.5f),
            (new Vector2(200f, -122f), new Vector2(22f, 17f), 40f, 0.5f),
            (new Vector2(60f, 228f), new Vector2(18f, 12f), 0f, 0.45f),
            (new Vector2(-120f, 182f), new Vector2(16f, 12f), 60f, 0.45f),
            (new Vector2(170f, 260f), new Vector2(20f, 13f), -40f, 0.45f),
        };

        /// <summary>Boardwalks (deck at <see cref="Deck"/>): the safe ways across. Ends ramp down to the ground.</summary>
        public static readonly Vector2[][] Boardwalks =
        {
            // B1 the spine: reserve centre veranda -> south shore of Pwll Mawr -> Ynys Ganol
            new[] { new Vector2(-219f, 30f), new Vector2(-190f, 30f), new Vector2(-168f, 8f), new Vector2(-130f, -6f), new Vector2(-80f, -8f), new Vector2(-38f, 8f), new Vector2(-16f, 16f), new Vector2(30f, 24f) },
            // B2 east to the refinery gate (a collapsed stretch near the end)
            new[] { new Vector2(30f, 24f), new Vector2(80f, 12f), new Vector2(125f, -4f), new Vector2(175f, -16f), new Vector2(238f, -12f), new Vector2(250f, -12f) },
            // B3 north-east to the evacuation island, over the main drain
            new[] { new Vector2(30f, 24f), new Vector2(60f, 70f), new Vector2(95f, 125f), new Vector2(108f, 146f) },
            // B4 south to the canal at the lock
            new[] { new Vector2(5f, -6f), new Vector2(12f, -60f), new Vector2(28f, -120f), new Vector2(46f, -180f), new Vector2(52f, -230f), new Vector2(52f, -246f) },
            // B5 north past hide B to the railway bridge
            new[] { new Vector2(2f, 46f), new Vector2(-12f, 100f), new Vector2(-30f, 160f), new Vector2(-48f, 205f), new Vector2(-44f, 255f), new Vector2(-32f, 300f), new Vector2(-30f, 318f) },
            // B6 from the east walk down the drain to the pumping station
            new[] { new Vector2(125f, -4f), new Vector2(140f, -60f), new Vector2(158f, -130f), new Vector2(170f, -200f), new Vector2(176f, -218f) },
            // spurs to the hides
            new[] { new Vector2(-118f, -7f), new Vector2(-118f, 13.4f) },
            new[] { new Vector2(-47f, 222f), new Vector2(-66.4f, 228f) },
        };

        /// <summary>Gravel paths on dry ground (towpath, car park walk, refinery road): points and width.</summary>
        public static readonly (Vector2[] pts, float w)[] Paths =
        {
            (new[] { new Vector2(-376f, -252f), new Vector2(376f, -252f) }, 6.5f),                                    // towpath (north bank)
            (new[] { new Vector2(-262f, -16f), new Vector2(-262f, -120f), new Vector2(-250f, -200f), new Vector2(-240f, -250f) }, 3.2f),  // reserve centre to the towpath
            (new[] { new Vector2(272f, -250f), new Vector2(272f, 330f) }, 7f),                                         // refinery service road
            (new[] { new Vector2(252f, -12f), new Vector2(272f, -12f) }, 5f),                                          // refinery gate track
            (new[] { new Vector2(-30f, 318f), new Vector2(-29f, 360f), new Vector2(-26f, 376f) }, 2.6f),             // under the railway bridge
        };

        /// <summary>The access road from the middle of the west edge (the world's road joins here) to the car park.</summary>
        public static readonly Vector2[] Road = { new Vector2(-420f, 0f), new Vector2(-340f, 0f), new Vector2(-300f, 6f), new Vector2(-292f, 8f) };

        /// <summary>The access road's half width and the clear verge every roadside post keeps from the asphalt.</summary>
        public const float RoadHalf = 3.5f, RoadVerge = 0.8f;

        /// <summary>
        /// Spots along the access road for roadside furniture: every <paramref name="step"/> m from
        /// <paramref name="start"/> m along it (stopping <paramref name="endMargin"/> m before its end), offset
        /// <paramref name="offset"/> m to the left of travel (north; negative = south), with the direction back to the
        /// road. Ninth playtest item 18: furniture placed by fixed coordinates ended up on a bending road.
        /// </summary>
        static IEnumerable<(Vector2 at, Vector2 toRoad)> RoadSide(float start, float step, float offset, float endMargin)
        {
            float total = 0f;
            for (int i = 0; i < Road.Length - 1; i++) total += Vector2.Distance(Road[i], Road[i + 1]);
            for (float s = start; s <= total - endMargin; s += step)
            {
                float acc = 0f;
                for (int i = 0; i < Road.Length - 1; i++)
                {
                    float len = Vector2.Distance(Road[i], Road[i + 1]);
                    if (s > acc + len && i < Road.Length - 2) { acc += len; continue; }
                    var dir = (Road[i + 1] - Road[i]) / len;
                    var nrm = new Vector2(-dir.y, dir.x);
                    var p = Road[i] + dir * (s - acc) + nrm * offset;
                    // a bend can bring the other leg closer: push out until clear of the whole road
                    for (int k = 0; k < 8 && PolyDist(p, Road, out _) < Mathf.Abs(offset) - 0.05f; k++) p += nrm * Mathf.Sign(offset) * 0.25f;
                    yield return (p, -nrm * Mathf.Sign(offset));
                    break;
                }
            }
        }

        /// <summary>True when a post of radius r at p keeps the verge clear of the access road's asphalt and of the
        /// open world's road, which runs 39 m into the pad over the access road's first stretch (build11: the first
        /// lamp, 4.7 m off the access road's centre, stood on the A48's 9.5 m asphalt).</summary>
        bool ClearOfRoad(Vector2 p, float r) => PolyDist(p, Road, out _) >= RoadHalf + RoadVerge + r
            && !(WorldRoads.Roads.Count > 0 && WorldRoads.OnRoad(new Vector2(ctx.origin.x + p.x, ctx.origin.z + p.y), RoadVerge + r));

        public static readonly Vector2[] Pylons =
        {
            new Vector2(-360f, -105f), new Vector2(-216f, -31f), new Vector2(-72f, 43f), new Vector2(72f, 117f), new Vector2(216f, 191f), new Vector2(360f, 265f),
        };

        // ==================================================================== build
        public void Build(RegionContext context)
        {
            ctx = context;
            mats.Clear(); modelCache.Clear(); keepOut.Clear();
            // start from an empty generated folder: overwriting last run's materials in place left stale draws
            // (the road came out in another material's textures in the second sandbox run)
            if (AssetDatabase.IsValidFolder(ctx.genDir)) AssetDatabase.DeleteAsset(ctx.genDir);
            PrototypeBuilder.EnsureFolder(ctx.genDir);
            ShaderUtil.allowAsyncCompilation = false;   // first renders in batch mode must not draw grey stand-ins
            root = ctx.root;
            colliders = Node(root, "Colliders", Vector3.zero).transform;
            props = Node(root, "Props", Vector3.zero).transform;
            gameplay = Node(root, "Gameplay", Vector3.zero).transform;
            var t0 = System.DateTime.Now;

            DefineMaterials();
            PaintGround();
            BuildWater();
            BuildRoadAndCarPark();
            BuildReserveCentre();
            BuildBoardwalks();
            BuildHides();
            BuildCanal();
            BuildPumpHouse();
            BuildRefinery();
            BuildPylons();
            BuildRailway();
            BuildEvacuation();
            BuildSignsAndDressing();
            BuildStoryBeats();
            PlantCarr();
            PlantReeds();
            PlantDetails();
            BuildMist();
            BuildGrade();
            SandboxAtmosphere();
            BuildGameplay();
            BuildHordeEntries();
            BakeProbe();
            Physics.SyncTransforms();
            Debug.Log($"[Bog] built in {(System.DateTime.Now - t0).TotalSeconds:0.0}s: {root.GetComponentsInChildren<Renderer>().Length} renderers, " +
                      $"{root.GetComponentsInChildren<Light>().Length} lights, {root.GetComponentsInChildren<Collider>().Length} colliders");
        }

        // ------------------------------------------------------------------ keep-out zones (reeds, trees, details)
        readonly List<(Vector2 c, float r)> keepOut = new List<(Vector2, float)>();
        void KeepOut(Vector2 c, float r) => keepOut.Add((c, r));

        bool Blocked(Vector2 p, float pad)
        {
            foreach (var k in keepOut) if ((k.c - p).sqrMagnitude < (k.r + pad) * (k.r + pad)) return true;
            foreach (var bw in Boardwalks) if (PolyDist(p, bw, out _) < 1.3f + pad) return true;
            foreach (var path in Paths) if (PolyDist(p, path.pts, out _) < path.w * 0.5f + pad) return true;
            if (PolyDist(p, Road, out _) < 5f + pad) return true;
            if (CarPark.Contains(p)) return true;
            return false;
        }

        // ==================================================================== gameplay
        void BuildGameplay()
        {
            var b = ctx.build;
            // named places (HUD shows the name and line on entry; smaller zones win)
            Region("Crymlyn Bog", new Vector2(0f, 0f), 410f, 0, "The biggest fen in Wales. It has been swallowing things for ten thousand years.");
            Region("Reserve Centre", Centre, 22f, 5, "Kettle, first-aid box, a door that locks. Stay off the reeds after dark.");
            Region("Heol y Gors", new Vector2(-350f, 2f), 60f, 1, "The only road in. Somebody tried to drive out. Look where they stopped.");
            Region("Pwll Mawr", Pools[0].c, 60f, 2, "The big pool. Black water, and it is never as shallow as it looks.");
            Region("Ynys Ganol", Islands[0].c, 42f, 3, "Dry feet for the first time in an hour. The alders whisper.");
            Region("The Last Evac", EvacIsland, 45f, 4, "They waited three days for the helicopter. It never came. Most of them are still here.");
            Region("Tennant Canal", new Vector2(-180f, CanalZ), 190f, 1, "Two hundred years old and still holding its water. And whatever went in.");
            Region("Tennant Canal", new Vector2(200f, CanalZ), 190f, 1, "Two hundred years old and still holding its water. And whatever went in.");
            Region("Crymlyn Lock", new Vector2(40f, CanalZ), 30f, 3, "Drained for repairs when it all began. Something is still at the bottom.");
            Region("Gors Pumping Station", PumpHouse, 36f, 4, "The flood pump has no power. Back a tractor onto the drive and it will run. So will everything that hears it.");
            Region("Llandarcy Refinery", new Vector2(320f, 60f), 140f, 2, "Fenced, flammable and abandoned. The flare never went out.");
            Region("Railway Embankment", new Vector2(60f, RailZ), 120f, 2, "The freight stopped where it stood. The tanks are still full.");
            Region("Bird Hide", HideA, 14f, 4, "Built for watching quietly. Still the best use for it.");
            Region("North Hide", HideB, 14f, 4, "Built for watching quietly. Still the best use for it.");
            Region("Anglers' Hut", Anglers, 18f, 4, "Tackle, tea and a lock-up nobody got round to opening.");

            // the bog's dead: slow walkers in the open, crawlers lying in the shallows that rise when you pass
            Spawner(new Vector2(-300f, 0f), 30f, 4);                                  // the road and car park
            Spawner(new Vector2(-150f, 10f), 40f, 6, crawler: 0.9f);                  // reeds round Pwll Mawr
            Spawner(new Vector2(-70f, -60f), 40f, 5, crawler: 0.8f);
            Spawner(Islands[0].c, 28f, 6);                                            // the hub island
            Spawner(new Vector2(80f, 60f), 35f, 5, crawler: 1.0f);
            Spawner(EvacIsland, 32f, 9, soldier: 1.2f);                                // the evacuation's dead
            Spawner(new Vector2(-30f, -180f), 40f, 5, crawler: 0.8f);
            Spawner(new Vector2(-40f, 230f), 35f, 5, crawler: 0.6f);
            Spawner(new Vector2(-120f, CanalZ + 10f), 45f, 6);                        // towpath west
            Spawner(new Vector2(40f, CanalZ + 8f), 30f, 5);                           // the lock
            Spawner(PumpHouse, 30f, 7, brute: 0.15f);
            Spawner(new Vector2(300f, -80f), 50f, 7, brute: 0.2f);                    // refinery tanks
            Spawner(new Vector2(300f, 180f), 50f, 6, brute: 0.15f);
            Spawner(new Vector2(130f, RailZ - 4f), 45f, 6);                           // the freight train
            Spawner(new Vector2(200f, 120f), 40f, 5, crawler: 1.0f);
            Spawner(new Vector2(150f, -110f), 40f, 5, crawler: 0.7f);

            MorristonBuilder.Regions?.RemoveAll(r => !r);
        }

        void Region(string name, Vector2 c, float radius, int priority, string flavor)
        {
            var go = new GameObject("Region_" + name);
            go.transform.SetParent(ctx.build.regions, false);
            go.transform.position = P(c.x, c.y);
            var r = go.AddComponent<RegionZone>();
            r.regionName = name; r.radius = radius; r.priority = priority; r.flavor = flavor;
            // the map's region list feeds the GameManager (additive: the world build reads the same list)
            MorristonBuilder.Regions?.Add(r);
        }

        void Spawner(Vector2 c, float radius, int max, float crawler = 0.1f, float soldier = 0f, float brute = 0.06f)
        {
            var go = new GameObject("ZombieSpawner_Bog");
            go.transform.SetParent(ctx.build.spawners, false);
            go.transform.position = P(c.x, c.y);
            var s = go.AddComponent<ZombieSpawner>();
            s.radius = radius; s.maxAlive = max;
            s.walkerWeight = 1f; s.runnerWeight = 0.04f; s.bruteWeight = brute;
            s.soldierWeight = soldier; s.crawlerWeight = crawler;
        }

        void Loot(Vector3 pos, string table, float chance = 0.65f)
        {
            BuildKit.LootPoint(ctx.build, ctx.build.loot, pos + Vector3.up * 0.1f, table, chance);
        }

        /// <summary>A body already lying here (the game spawns a real zombie ragdoll when the player comes near).</summary>
        void Corpse(Vector3 pos, float yaw, ZombieVariant v = ZombieVariant.Walker)
        {
            var go = Node(gameplay, "Corpse", pos + Vector3.up * 0.05f, yaw);
            go.AddComponent<CorpseProp>().variant = v;
        }

        // ==================================================================== photos
        public IEnumerable<(string name, Vector3 cam, Vector3 target)> PhotoSpots(RegionContext c)
        {
            ctx = c;
            Vector3 Eye(float x, float z, float yOff) => L(x, z, yOff + 1.7f);
            yield return ("01_access_road", P(-372f, -3f, 1.7f), P(-250f, 20f, 4f));
            yield return ("02_reserve_centre", P(-282f, 6f, 1.7f), L(-232f, 30f, 2.6f));
            yield return ("03_boardwalk_spine", Eye(-176f, 18f, Deck), L(-90f, -4f, 2.2f));
            yield return ("04_hide_pwll_mawr", L(-118f, 16.2f, Deck + 1.25f), L(-118f, 70f, 0.4f));
            yield return ("05_hub_island", Eye(-30f, 11f, Deck), L(40f, 40f, 3f));
            yield return ("06_evacuation", Eye(104f, 141f, Deck), L(140f, 152f, 1.2f));
            yield return ("07_towpath_lock", P(-20f, -250f, 1.7f), L(60f, -262f, 0.8f));
            yield return ("08_pump_house", P(140f, -252f, 1.7f), L(178f, -235f, 3.5f));
            yield return ("09_refinery_gate", Eye(222f, -12f, Deck), L(320f, 60f, 12f));
            yield return ("10_railway_bridge", Eye(-36f, 296f, Deck), L(-22f, 336f, 4.5f));
            yield return ("11_reeds_closeup", Eye(-90f, -9f, Deck), L(-60f, -40f, 0.8f));
            yield return ("14_drowned_trees", Eye(-48f, 205f, Deck), L(-90f, 240f, 2f));
            yield return ("15_torch_on_the_walk", Eye(23f, -104f, Deck), L(28f, -117f, Deck + 0.2f));
            yield return ("16_fishermans_camp", P(187f, -108f, 1.7f), P(196f, -118f, 0.7f));
            yield return ("17_land_rover", P(-236f, -150f, 1.7f), P(-206f, -158f, 1.2f));
            // the owner's ninth-playtest frame (v4 1:00-1:21): walking east up Heol y Gors towards the car park, where
            // a lamp column stood on the centre line and the height barrier spanned the asphalt
            yield return ("18_road_owner_frame", P(-336f, 1.4f, 1.7f), P(-282f, 9.6f, 1.5f));
            yield return ("19_road_barrier_close", P(-306f, 3.2f, 1.7f), P(-288f, 9.2f, 1.6f));
            yield return ("18_quad_and_flare", Eye(132f, -9f, Deck), L(152f, -21f, 0.4f));
            // review aerials: in the sandbox only, the fog is thinned while they are taken so the layout reads
            bool sandbox = GameObject.Find("SandboxTerrain");
            float fog = RenderSettings.fogDensity;
            if (sandbox) RenderSettings.fogDensity = 0.0014f;
            yield return ("12_aerial_southwest", L(-330f, -290f, 105f), L(-60f, 0f, 0f));
            yield return ("13_aerial_east", L(330f, 150f, 85f), L(40f, -40f, 0f));
            if (sandbox) RenderSettings.fogDensity = fog;
            if (!sandbox) yield break;
            // dusk review shots (sandbox only): the sun almost down, the fog greying, so the practicals and the flare
            // carry the frame as the night column of the art bible asks
            var sun = RenderSettings.sun;
            var keep = (sun ? sun.color : Color.white, sun ? sun.intensity : 1f, sun ? sun.transform.rotation : Quaternion.identity,
                        RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.fogColor);
            var sky = RenderSettings.skybox;
            float skyExp = sky && sky.HasProperty("_Exposure") ? sky.GetFloat("_Exposure") : 1f;
            if (sun) { sun.color = new Color(1f, 0.68f, 0.5f); sun.intensity = 0.18f; sun.transform.rotation = Quaternion.Euler(3f, -60f, 0f); }
            RenderSettings.ambientSkyColor = new Color(0.2f, 0.22f, 0.26f);
            RenderSettings.ambientEquatorColor = new Color(0.15f, 0.15f, 0.15f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.05f, 0.045f);
            RenderSettings.fogColor = new Color(0.27f, 0.29f, 0.29f);
            if (sky && sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", skyExp * 0.32f);
            DynamicGI.UpdateEnvironment();   // the ambient probe only follows RenderSettings when it is rebuilt
            yield return ("19_dusk_flare", Eye(108f, 146f, Deck), L(342f, 300f, 60f));
            yield return ("20_dusk_reserve_centre", Eye(-190f, 30f, Deck), L(-228f, 30f, 2.5f));
            yield return ("21_dusk_torch", Eye(23f, -104f, Deck), L(28f, -117f, Deck + 0.2f));
            if (sun) { sun.color = keep.Item1; sun.intensity = keep.Item2; sun.transform.rotation = keep.Item3; }
            RenderSettings.ambientSkyColor = keep.Item4; RenderSettings.ambientEquatorColor = keep.Item5; RenderSettings.ambientGroundColor = keep.Item6;
            RenderSettings.fogColor = keep.Item7;
            if (sky && sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", skyExp);
            DynamicGI.UpdateEnvironment();
        }
    }

    /// <summary>
    /// The bog's ground: a shallow basin under the fen (most of it a few centimetres either side of the water),
    /// pools sunk into it, islands raised out of it, the main drain cut through it, the canal held between its banks,
    /// the railway on its embankment. Everything returns to the pad height in the outer 40 m for the world's roads.
    /// </summary>
    public sealed class BogGround : IGroundShaper
    {
        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

        static float Ellipse(Vector2 p, Vector2 c, Vector2 r, float rotDeg)
        {
            var d = p - c;
            float a = -rotDeg * Mathf.Deg2Rad, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            var q = new Vector2(d.x * ca - d.y * sa, d.x * sa + d.y * ca);
            return Mathf.Sqrt(q.x * q.x / (r.x * r.x) + q.y * q.y / (r.y * r.y));
        }

        /// <summary>0 outside the fen basin, 1 well inside it (the rim wanders with noise).</summary>
        public static float Fen(float x, float z)
        {
            float wobble = (Mathf.PerlinNoise(x * 0.02f + 40f, z * 0.02f + 17f) - 0.5f) * 22f;
            float inside = Mathf.Min(Mathf.Min(x - -200f, 248f - x), Mathf.Min(z - -238f, 316f - z)) + wobble;
            return Smooth(0f, 26f, inside);
        }

        public float Offset(float x, float z)
        {
            var p = new Vector2(x, z);
            float n1 = Mathf.PerlinNoise(x * 0.012f + 11f, z * 0.012f + 7f);
            float n2 = Mathf.PerlinNoise(x * 0.055f + 3f, z * 0.055f + 5f);
            float n3 = Mathf.PerlinNoise(x * 0.21f + 9f, z * 0.21f + 1f);
            float fen = Fen(x, z);
            float dry = (n2 - 0.5f) * 0.12f + (n3 - 0.5f) * 0.03f;
            float fenH = -0.33f + (n1 - 0.5f) * 0.55f + (n2 - 0.5f) * 0.16f + (n3 - 0.5f) * 0.04f;
            float h = Mathf.Lerp(dry, fenH, fen);

            if (fen > 0.01f)
            {
                foreach (var pool in BogRegion.Pools)
                {
                    float e = Ellipse(p, pool.c, pool.r, pool.rot) + (n2 - 0.5f) * 0.25f;
                    if (e < 1.35f) h = Mathf.Min(h, Mathf.Lerp(pool.bed, h, Smooth(0.45f, 1.3f, e)));
                }
                foreach (var isl in BogRegion.Islands)
                {
                    // ragged shores: a smooth ellipse read as a disc from the air
                    float e = Ellipse(p, isl.c, isl.r, isl.rot) + (n1 - 0.5f) * 0.3f + (n2 - 0.5f) * 0.55f + (n3 - 0.5f) * 0.15f;
                    if (e < 1.25f) h = Mathf.Max(h, Mathf.Lerp(isl.top + (n3 - 0.5f) * 0.12f, h, Smooth(0.55f, 1.2f, e)));
                }
            }

            // the main drain: a 5 m channel with soft banks, its bed 1.4 m down
            float dd = PolyDistStatic(p, BogRegion.Drain);
            if (dd < 9f) h = Mathf.Min(h, Mathf.Lerp(-1.45f, h, Smooth(2.2f, 7.5f, dd)));

            // the canal: stone-walled cut, towpath on the north bank, a rough embankment on the south
            if (Mathf.Abs(x) < BogRegion.CanalEnd + 6f)
            {
                float dz = z - BogRegion.CanalZ;
                float ad = Mathf.Abs(dz);
                float ends = Smooth(BogRegion.CanalEnd + 6f, BogRegion.CanalEnd - 2f, Mathf.Abs(x));
                float bank = dz > 0 ? BogRegion.Towpath : 0.6f + (n2 - 0.5f) * 0.3f;
                float bankW = dz > 0 ? 14f : 22f;
                float cut;
                if (ad < BogRegion.CanalHalf) cut = -1.9f;
                else if (ad < BogRegion.CanalHalf + bankW) cut = bank;
                else cut = Mathf.Lerp(bank, h, Smooth(BogRegion.CanalHalf + bankW, BogRegion.CanalHalf + bankW + 10f, ad));
                bool inLock = x > BogRegion.LockX0 && x < BogRegion.LockX1;
                if (inLock && ad < BogRegion.CanalHalf) cut = ad < BogRegion.LockHalf ? -2.6f : BogRegion.Towpath;
                if (ad < BogRegion.CanalHalf + bankW + 10f) h = Mathf.Lerp(h, cut, ends);
                // the drain reaches the pumping station's sump through the bank
            }

            // the railway embankment (its height fades out towards the tile's east and west edges)
            {
                float ad = Mathf.Abs(z - BogRegion.RailZ);
                float tall = 5.2f * Smooth(395f, 345f, Mathf.Abs(x));
                float emb = ad < 4.6f ? tall : Mathf.Lerp(tall, -10f, (ad - 4.6f) / 11f);   // about 1:2 side slopes
                float gap = Mathf.Abs(x - BogRegion.BridgeX);
                if (gap < 12f) emb = Mathf.Lerp(Mathf.Min(emb, h), emb, Smooth(10.5f, 12f, gap));   // the bridge opening
                h = Mathf.Max(h, emb);
            }

            // the access road, the car park and the reserve centre sit at the pad height
            if (x < -195f)
            {
                float flat = Mathf.Max(Smooth(-200f, -215f, x), 0f);
                if (z > -240f && z < 120f) h = Mathf.Lerp(h, 0f, flat);
            }
            // refinery hardstanding
            if (x > 252f && z > -246f && z < 318f) h = Mathf.Lerp(h, 0.12f, Smooth(252f, 258f, x) * Smooth(318f, 310f, z));

            // hand the outer 40 m back to the world
            float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            return h * Smooth(398f, 378f, edge);
        }

        static float PolyDistStatic(Vector2 p, IList<Vector2> pts)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = pts[i]; var ab = pts[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }
    }
}
