using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The remaster's open world (2026-11-30): five sections on a grid of 1024 m terrain tiles.
    /// Morriston keeps the tile at the origin; each other section is built by one <see cref="IRegionBuilder"/>,
    /// found by reflection, so a section's code can land without the world code knowing it.
    /// x is east, z is north, all in metres.
    /// </summary>
    public static class WorldLayout
    {
        public const float Tile = 1024f;

        /// <summary>Centre of each section's tile.</summary>
        public static readonly Dictionary<string, Vector2> Centres = new Dictionary<string, Vector2>
        {
            { "morriston", new Vector2(0f, 0f) },          // the existing town (MorristonBuilder)
            { "riverside", new Vector2(0f, 1024f) },       // north: Tawe-valley village, chapel, stone bridge, river
            { "bog",       new Vector2(1024f, 0f) },       // east: Crymlyn Bog fen, reedbeds, boardwalks, canal
            { "city",      new Vector2(0f, -1024f) },      // south: Swansea city centre, shopping centre, hotel tower
            { "funfair",   new Vector2(-1024f, -1024f) },  // south-west: Swansea Bay seafront funfair, beach, pier, sea
        };

        /// <summary>Ground height of each section's flat build pad (world y). The world builder shapes the
        /// terrain so the pad is flat at this height and blends to the neighbours outside it.</summary>
        public static readonly Dictionary<string, float> PadHeight = new Dictionary<string, float>
        {
            { "riverside", 12f }, { "bog", 3f }, { "city", 6f }, { "funfair", 4f },
        };

        /// <summary>Sea level (world y). The funfair tile's south and west edges run down into the sea.</summary>
        public const float SeaLevel = 0f;
    }

    /// <summary>Everything a section builder gets. Positions handed to it are world positions.</summary>
    public sealed class RegionContext
    {
        public string id;
        public Vector3 origin;           // centre of the section's tile, at pad height
        public float padHalfSize = 420f; // the flat, buildable square is origin +- this on x and z
        public Transform root;           // parent everything here (or under ctx.* children for gameplay objects)
        public BuildCtx build;           // the map build context: loot points, spawners, regions, catalog
        public System.Random rng;
        /// <summary>Terrain height at world x,z (the pad is flat; outside it the world builder decides).</summary>
        public Func<float, float, float> groundY;
        /// <summary>Folder for this section's generated assets (materials, meshes), created for you.</summary>
        public string genDir;

        public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        public Vector3 W(float localX, float localZ, float up = 0f)
        {
            float x = origin.x + localX, z = origin.z + localZ;
            return new Vector3(x, groundY(x, z) + up, z);
        }
    }

    /// <summary>One section's description of the ground it needs: heights relative to the pad, in local
    /// coordinates (0,0 = tile centre). The world builder applies it to the terrain; the sandbox does too.</summary>
    public interface IGroundShaper
    {
        /// <summary>Offset from pad height at local x,z (negative = below the pad: river beds, water, sea).
        /// Called for every terrain sample inside the tile.</summary>
        float Offset(float localX, float localZ);
    }

    /// <summary>A section of the world. Implement it in Assets/_Project/Editor/World/Regions/{Name}Region.cs.</summary>
    public interface IRegionBuilder
    {
        string Id { get; }                 // one of WorldLayout.Centres' keys
        string DisplayName { get; }        // shown on the HUD when entering
        /// <summary>Optional ground shape (null = flat pad).</summary>
        IGroundShaper Ground { get; }
        /// <summary>Builds the section: geometry, lights, props, loot points, zombie spawners, region zones,
        /// a safehouse, photo spots. Runs after the terrain exists.</summary>
        void Build(RegionContext ctx);
        /// <summary>Camera spots for screenshots (world positions): name, camera, look-at target.</summary>
        IEnumerable<(string name, Vector3 cam, Vector3 target)> PhotoSpots(RegionContext ctx);
    }

    public static class RegionRegistry
    {
        public static List<IRegionBuilder> All()
        {
            return TypeCache.GetTypesDerivedFrom<IRegionBuilder>()
                .Where(t => !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null)
                .Select(t => (IRegionBuilder)Activator.CreateInstance(t))
                .OrderBy(r => r.Id)
                .ToList();
        }

        public static IRegionBuilder Find(string id) => All().FirstOrDefault(r => r.Id == id);
    }

    /// <summary>
    /// Builds ONE section alone on its own terrain tile, with the game's lighting and post-processing, and
    /// photographs its PhotoSpots into Screenshots/Region_{id}_{name}.png. For fast iteration in a section's
    /// own worktree. Batch: -executeMethod ZS.EditorTools.World.RegionSandbox.Batch -region funfair
    /// </summary>
    public static class RegionSandbox
    {
        public static void Batch()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-region");
                if (i < 0 || i + 1 >= args.Length) throw new Exception("pass -region <id>");
                Build(args[i + 1], true);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static RegionContext Build(string id, bool photos)
        {
            var region = RegionRegistry.Find(id) ?? throw new Exception("no IRegionBuilder with Id " + id);
            var t0 = DateTime.Now;
            ProjectSetup.Apply();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PrototypeBuilder.EnsureFolder(PrototypeBuilder.GenDir);
            var cat = ItemCatalogBuilder.Build(false);
            var bctx = new BuildCtx { cat = cat, font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") };
            var world = new GameObject("World").transform;
            Transform Child(string n) { var g = new GameObject(n); g.transform.SetParent(world, false); return g.transform; }
            bctx.roads = Child("Roads"); bctx.buildings = Child("Buildings"); bctx.props = Child("Props");
            bctx.vegetation = Child("Vegetation"); bctx.loot = Child("LootSpawns"); bctx.spawners = Child("Spawners");
            bctx.regions = Child("Regions");
            PrototypeBuilder.SetupLightingForSandbox();

            var centre = WorldLayout.Centres[id];
            float pad = WorldLayout.PadHeight.TryGetValue(id, out var ph) ? ph : 10f;
            var terrain = MakeTile(centre, pad, region.Ground, PrototypeBuilder.GenDir + "/Sandbox_" + id);
            terrain.transform.SetParent(world, true);
            Physics.SyncTransforms();

            var ctx = new RegionContext
            {
                id = id,
                origin = new Vector3(centre.x, pad, centre.y),
                root = Child("Region_" + id),
                build = bctx,
                rng = new System.Random(id.GetHashCode()),
                groundY = (x, z) => terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y,
                genDir = PrototypeBuilder.GenDir + "/Regions/" + id,
            };
            PrototypeBuilder.EnsureFolder(ctx.genDir);
            region.Build(ctx);
            PrototypeBuilder.CreatePostProcessingForSandbox();
            Debug.Log($"[RegionSandbox] {id} built in {(DateTime.Now - t0).TotalSeconds:0.0}s: {bctx.lootPoints.Count} loot points, " +
                      $"{world.GetComponentsInChildren<Renderer>().Length} renderers, {world.GetComponentsInChildren<Light>().Length} lights");
            if (photos)
                foreach (var (name, cam, target) in region.PhotoSpots(ctx))
                    Screenshots.Shot($"Region_{id}_{name}", cam, target, 60);
            return ctx;
        }

        /// <summary>A 1024 m terrain tile centred on <paramref name="centre"/>, flat at pad height inside the pad,
        /// shaped by the section's ground offsets. Grass layer only (the world builder paints properly).</summary>
        public static Terrain MakeTile(Vector2 centre, float pad, IGroundShaper shaper, string assetPath)
        {
            const int res = 513;
            const float maxH = 120f, baseY = -40f;   // terrain spans y -40..80 so sea beds and hills both fit
            var data = new TerrainData { heightmapResolution = res };
            data.size = new Vector3(WorldLayout.Tile, maxH, WorldLayout.Tile);
            var h = new float[res, res];
            for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float lx = ix / (float)(res - 1) * WorldLayout.Tile - WorldLayout.Tile * 0.5f;
                float lz = iz / (float)(res - 1) * WorldLayout.Tile - WorldLayout.Tile * 0.5f;
                float y = pad + (shaper != null ? shaper.Offset(lx, lz) : 0f);
                h[iz, ix] = Mathf.Clamp01((y - baseY) / maxH);
            }
            data.SetHeights(0, 0, h);
            var grass = new TerrainLayer { diffuseTexture = Texture2D.grayTexture, tileSize = new Vector2(4, 4) };
            data.terrainLayers = new[] { grass };
            AssetDatabase.CreateAsset(data, assetPath + ".asset");
            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "SandboxTerrain";
            go.transform.position = new Vector3(centre.x - WorldLayout.Tile * 0.5f, baseY, centre.y - WorldLayout.Tile * 0.5f);
            return go.GetComponent<Terrain>();
        }
    }
}
