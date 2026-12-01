using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using L = ZS.EditorTools.World.WorldTerrain.L;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Builds the remaster's 3 x 3 km open world around Morriston (called from PrototypeBuilder.Build right after
    /// MorristonBuilder.Build): eight terrain tiles, the River Tawe and Swansea Bay, the connecting roads, the
    /// countryside (wooded hills W, moor and plantation NW, farmland and quarry NE, docks and Kilvey Hill SE), the world
    /// border, and then each section through its IRegionBuilder. Works with no section builders at all: the pads
    /// stay flat and empty.
    /// </summary>
    public static class WorldBuilder
    {
        public static bool Enabled = Environment.GetEnvironmentVariable("ZS_NO_WORLD") != "1";
        static BuildCtx ctx;
        static Transform worldRoot;
        public static Transform Places, Vegetation, Border, Structures;
        public static readonly Dictionary<string, RegionContext> Contexts = new Dictionary<string, RegionContext>();
        static readonly Dictionary<Vector2Int, byte[,]> mask = new Dictionary<Vector2Int, byte[,]>();
        public const byte Free = 0, RoadMask = 1, WaterMask = 2, BuiltMask = 3;

        public static void Build(BuildCtx context, Transform world)
        {
            if (!Enabled) { Debug.Log("[World] ZS_NO_WORLD=1: Morriston only"); return; }
            ctx = context; worldRoot = world;
            var t0 = DateTime.Now;
            Contexts.Clear(); mask.Clear();
            var gen = PrototypeBuilder.GenDir;
            PrototypeBuilder.EnsureFolder(gen + "/World");
            List<IRegionBuilder> regions;
            try { regions = RegionRegistry.All(); }
            catch (Exception e) { Debug.LogError("[World] could not list the section builders: " + e.Message); regions = new List<IRegionBuilder>(); }
            Debug.Log($"[World] section builders found: {(regions.Count == 0 ? "none (pads stay empty)" : string.Join(", ", regions.Select(r => r.Id)))}");

            Places = Node(world, "WorldPlaces"); Vegetation = Node(ctx.vegetation, "WorldVegetation");
            Border = Node(world, "WorldBorder"); Structures = Node(ctx.buildings, "WorldStructures");

            // ---- ground
            WorldTerrain.Init(MorristonBuilder.Terrain, regions);
            WorldWater.Layout();
            WorldTerrain.ComputeHeights();
            Lap(ref t0, "heights");
            WorldRoads.Layout();
            WorldRoads.Profiles();
            WorldRoads.Carve();
            WorldWater.Carve();
            WorldPlaces.ShapeGround();
            WorldTerrain.SealMorristonBorder();
            Lap(ref t0, "roads and river carved");
            var layers = WorldTerrain.BuildLayers(gen);
            var mat = WorldTerrain.TerrainMaterial(gen);
            WorldTerrain.CreateTerrains(Node(world, "WorldTerrain"), gen, layers, mat);
            Lap(ref t0, "terrain tiles");

            // ---- paint
            foreach (var t in WorldTerrain.Tiles.Values) PaintBase(t);
            WorldRoads.PaintVerges();
            WorldWater.Paint();
            WorldPlaces.Paint();
            WorldTerrain.ApplySplat();
            Lap(ref t0, "painted");

            // ---- roads, water, places
            WorldRoads.BuildMeshes(ctx.roads, Structures);
            LiftCordons();
            WorldWater.Build(world, gen);
            BuildMasks();
            WorldPlaces.Build(ctx);
            Lap(ref t0, "roads, water and places");

            // ---- green
            int trees = PlantTrees();
            int grass = WorldTerrain.PlantGrass(p => MaskAt(p) != Free || MaskAround(p, 1) != Free);
            Debug.Log($"[World] {trees} trees and shrubs, {grass} grass clumps");
            Lap(ref t0, "vegetation");

            BuildBorder();
            BuildSkirt();
            Lap(ref t0, "border");

            // ---- sections
            foreach (var t in WorldTerrain.Tiles.Values.Where(t => t.kind == TileKind.Section).OrderBy(t => t.sectionId))
            {
                var rctx = MakeContext(t.sectionId, ctx, world);
                Contexts[t.sectionId] = rctx;
                if (t.region == null) { Debug.Log($"[World] {t.sectionId}: no builder yet, its pad stays empty"); continue; }
                var ts = DateTime.Now;
                try
                {
                    t.region.Build(rctx);
                    WireSection(t.sectionId, rctx);
                    Debug.Log($"[World] {t.sectionId} built in {(DateTime.Now - ts).TotalSeconds:0.0}s: {rctx.root.GetComponentsInChildren<Renderer>().Length} renderers, {rctx.root.GetComponentsInChildren<Light>().Length} lights");
                }
                catch (Exception e) { Debug.LogError($"[World] section {t.sectionId} failed to build: {e}"); }
            }
            Physics.SyncTransforms();
            Lap(ref t0, "sections");
        }

        /// <summary>
        /// Integration of the remaster streams (2026-11-30): gives a built section its atmosphere box (graphics) and the
        /// runtime for its crescendo set piece (the funfair's generic CrescendoEvent; the riverside bell has its own).
        /// </summary>
        static void WireSection(string id, RegionContext rctx)
        {
            try
            {
                float pad = WorldLayout.PadHeight.TryGetValue(id, out var ph) ? ph : rctx.origin.y;
                DVSectionAtmosphere.CreateForSection(rctx.root, id, rctx.origin, pad);
            }
            catch (Exception e) { Debug.LogError($"[World] {id}: atmosphere failed: {e.Message}"); }

            foreach (var tr in rctx.root.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name == "CRESCENDO_BusStation" && !tr.GetComponentInChildren<CrescendoEvent>(true))
                {
                    var sw = tr.Find("Switch");
                    if (!sw) { Debug.LogError("[World] city: CRESCENDO_BusStation has no Switch"); continue; }
                    sw.gameObject.layer = Layers.Interactable;
                    var ev = sw.gameObject.AddComponent<CrescendoEvent>();
                    ev.root = tr;
                    ev.eventName = "Bus station seal";
                    ev.prompt = "Bring the shutters down (it will be loud)";
                    ev.openPart = "Shutter"; ev.openOffset = new Vector3(0f, -4.2f, 0f); ev.openSeconds = 9f;
                    ev.blockerName = "ShutterBlock"; ev.blockerSeals = true; ev.beaconName = "Beacon";
                    ev.noiseRadius = 240f; ev.noiseSeconds = 90f; ev.strength = 1.5f;
                    Debug.Log("[World] city: bus-station seal wired");
                }
                else if (tr.name == "Crescendo_FloodPump" && !tr.GetComponentInChildren<CrescendoEvent>(true))
                {
                    var hook = tr.Find("HookupSpot");
                    if (!hook) { Debug.LogError("[World] bog: Crescendo_FloodPump has no HookupSpot"); continue; }
                    // a control cabinet beside the bay: the player parks a vehicle in the bay, then holds E here (rework 2:
                    // the street kit's grey cabinet with its box collider on the root; it was a yellow Unity cube)
                    var post = StreetKit.Has("CabinetGrey") ? StreetKit.Place(tr, "CabinetGrey", Vector3.zero, 0f, "Switch", "box") : null;
                    if (post)
                    {
                        post.transform.SetPositionAndRotation(hook.position + hook.right * 2.4f - hook.up * 0.2f, hook.rotation);
                        post.layer = Layers.Interactable;
                    }
                    else
                    {
                        post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        post.name = "Switch";
                        post.transform.SetParent(tr, false);
                        post.transform.position = hook.position + hook.right * 2.4f + Vector3.up * 0.75f;
                        post.transform.rotation = hook.rotation;
                        post.transform.localScale = new Vector3(0.45f, 1.5f, 0.3f);
                        post.layer = Layers.Interactable;
                        post.GetComponent<Renderer>().sharedMaterial = MaterialLibrary.Toon(new Color(0.85f, 0.68f, 0.12f), 0f);
                    }
                    var ev = post.AddComponent<CrescendoEvent>();
                    ev.root = tr;
                    ev.eventName = "Flood pump";
                    ev.prompt = "Engage the pump drive (it will be loud)";
                    ev.needsVehicle = true; ev.vehicleRadius = 9f; ev.needsVehiclePrompt = "Reverse a vehicle into the pump bay";
                    ev.openPart = ""; ev.blockerName = ""; ev.beaconName = "";
                    ev.noiseRadius = 260f; ev.noiseSeconds = 100f; ev.strength = 1.5f;
                    Debug.Log("[World] bog: flood pump wired");
                }
            }
        }

        static void Lap(ref DateTime t, string what)
        {
            Debug.Log($"[World] {what} in {(DateTime.Now - t).TotalSeconds:0.0}s");
            t = DateTime.Now;
        }

        public static Transform Node(Transform parent, string name)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g.transform;
        }

        /// <summary>Merges everything under root into a few meshes (one per material).</summary>
        public static void Combine(Transform root) => MeshCombiner.CombineCells(root, float.MaxValue, root.name);

        /// <summary>A section's context: its pad centre, the world's ground sampler (any tile), a generated-assets folder.</summary>
        public static RegionContext MakeContext(string id, BuildCtx b, Transform world)
        {
            var c = WorldLayout.Centres[id];
            float pad = WorldLayout.PadHeight.TryGetValue(id, out var ph) ? ph : 6f;
            var root = world ? world.Find("Region_" + id) : null;
            if (!root && world) root = Node(world, "Region_" + id);
            var rctx = new RegionContext
            {
                id = id,
                origin = new Vector3(c.x, pad, c.y),
                root = root,
                build = b,
                rng = new System.Random(id.GetHashCode()),
                groundY = GroundY,
                genDir = PrototypeBuilder.GenDir + "/Regions/" + id,
            };
            PrototypeBuilder.EnsureFolder(rctx.genDir);
            return rctx;
        }

        /// <summary>Ground height from whichever terrain tile is under the point (works in a saved scene too).</summary>
        public static float GroundY(float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            foreach (var t in Terrain.activeTerrains)
            {
                if (!t || !t.terrainData) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (x >= o.x && x <= o.x + s.x && z >= o.z && z <= o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            return 0f;
        }

        /// <summary>Morriston's edge roadblocks stay, except where a world road carries on.</summary>
        static void LiftCordons()
        {
            var cordon = ctx.props ? ctx.props.Find("Cordon") : null;
            int lifted = 0;
            if (cordon)
                foreach (Transform c in cordon.Cast<Transform>().ToList())
                {
                    var p = new Vector2(c.position.x, c.position.z);
                    if (WorldRoads.ContinuedEnds.Any(e => (e - p).sqrMagnitude < 14f * 14f)) { UnityEngine.Object.DestroyImmediate(c.gameObject); lifted++; }
                }
            Debug.Log($"[World] lifted {lifted} cordon pieces where {WorldRoads.ContinuedEnds.Count} roads continue out of Morriston");
        }

        // ------------------------------------------------------------------ painting
        public static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093 ^ y * 19349663 ^ 0x5bd1e995);
                h = (h ^ (h >> 15)) * 2246822519u;
                return ((h ^ (h >> 13)) & 0xffffff) / (float)0xffffff;
            }
        }

        /// <summary>The farmland's field grid: which field a point is in, and how far it is from the nearest field edge.</summary>
        public static Vector2Int Field(float x, float z, out float edge)
        {
            int i = 0, j = 0; edge = float.MaxValue;
            for (int k = 0; k < 9; k++)
            {
                float lx = FieldLineX(k, z);
                if (x > lx) i = k + 1;
                edge = Mathf.Min(edge, Mathf.Abs(x - lx));
                float lz = FieldLineZ(k, x);
                if (z > lz) j = k + 1;
                edge = Mathf.Min(edge, Mathf.Abs(z - lz));
            }
            return new Vector2Int(i, j);
        }
        public static float FieldLineX(int i, float z) => 590f + i * 128f + 16f * Mathf.Sin(z * 0.011f + i * 1.7f);
        public static float FieldLineZ(int j, float x) => 640f + j * 104f + 13f * Mathf.Sin(x * 0.012f + j * 2.3f);
        public static bool InFarmland(float x, float z) => x > 600f && z > 610f && x < 1500f && z < 1500f;
        /// <summary>0 pasture, 1 hay meadow, 2 ploughed, 3 stubble.</summary>
        public static int FieldType(Vector2Int f) => (int)(Hash(f.x * 7 + 3, f.y * 13 + 1) * 4f) % 4;
        public static float Woodland(float x, float z) => WorldTerrain.S01((Mathf.PerlinNoise(x * 0.0062f + 3.3f, z * 0.0062f + 7.7f) - 0.4f) / 0.12f);
        public static bool InPlantation(float x, float z)
        {
            if (x > -1010f || x < -1490f || z < 990f || z > 1490f) return false;
            // rides (firebreaks) every 120 m
            float rx = Mathf.Repeat(x + 1490f, 120f), rz = Mathf.Repeat(z - 990f, 120f);
            return rx > 7f && rz > 7f;
        }

        static void PaintBase(WorldTile t)
        {
            const int R = WorldTerrain.AlphaRes;
            t.splat = new float[R, R, WorldTerrain.Layers];
            var ms = WorldTerrain.MorristonSplat;
            for (int iz = 0; iz < R; iz++)
            for (int ix = 0; ix < R; ix++)
            {
                float x = t.min.x + ix + 0.5f, z = t.min.y + iz + 0.5f;
                float h = WorldTerrain.Height(x, z);
                float slope = WorldTerrain.Slope(x, z);
                float n1 = Mathf.PerlinNoise(x * 0.031f + 2f, z * 0.031f + 5f), n2 = Mathf.PerlinNoise(x * 0.12f + 9f, z * 0.12f + 4f), n3 = Mathf.PerlinNoise(x * 0.009f + 20f, z * 0.009f + 40f);
                var w = new float[WorldTerrain.Layers];
                bool pad = t.kind == TileKind.Section && WorldTerrain.PadDistance(t, x, z) <= 0f;
                if (pad)
                {
                    // the section's ground to build on: the same paint as its margin, so no outline of the pad shows
                    w[(int)L.Grass] = 1f;
                    w[(int)L.Meadow] = Mathf.Clamp01((n3 - 0.4f) * 2f);
                    w[(int)L.Mud] = Mathf.Clamp01((n1 - 0.66f) * 3f) * 0.6f;
                    if (t.sectionId == "bog") w[(int)L.Moor] = 0.7f;
                }
                else switch (t.kind)
                {
                    case TileKind.Hills:
                    {
                        float wood = Woodland(x, z);
                        w[(int)L.Grass] = 0.7f * (1f - wood) + 0.25f;
                        w[(int)L.Mud] = wood * (0.55f + 0.5f * n2);
                        w[(int)L.Moor] = Mathf.Clamp01((n3 - 0.55f) * 3f) * (1f - wood);
                        break;
                    }
                    case TileKind.Moor:
                    {
                        w[(int)L.Moor] = 0.9f;
                        w[(int)L.Grass] = Mathf.Clamp01((n3 - 0.45f) * 2.5f) * 0.8f;
                        w[(int)L.Mud] = Mathf.Clamp01((n1 - 0.62f) * 4f) * 0.7f;
                        if (InPlantation(x, z)) { w[(int)L.Mud] = 1f; w[(int)L.Moor] = 0.3f * n2; }
                        break;
                    }
                    case TileKind.Farmland:
                    {
                        if (InFarmland(x, z))
                        {
                            var f = Field(x, z, out float edge);
                            int type = FieldType(f);
                            if (edge < 3.5f) { w[(int)L.Grass] = 0.6f; w[(int)L.Mud] = 0.5f; w[(int)L.Meadow] = 0.4f; }
                            else if (type == 0) { w[(int)L.Grass] = 1f; w[(int)L.Mud] = Mathf.Clamp01((n2 - 0.7f) * 3f); }
                            else if (type == 1) { w[(int)L.Meadow] = 1f; w[(int)L.Grass] = 0.3f * n1; }
                            else if (type == 2)
                            {
                                // ploughed: furrows along the field's long side, gone to weed at the headlands
                                float fur = Mathf.Abs(Mathf.Sin((x * 0.6f + z * 0.08f) * 2.1f));
                                w[(int)L.Mud] = 0.8f + 0.4f * fur;
                                w[(int)L.Grass] = edge < 9f ? 0.7f : 0.15f * n2;
                            }
                            else { w[(int)L.Moor] = 1f; w[(int)L.Meadow] = 0.3f * n2; }
                        }
                        else { w[(int)L.Grass] = 1f; w[(int)L.Meadow] = 0.5f * n3; }
                        break;
                    }
                    case TileKind.Docks:
                    {
                        bool apron = x > WorldTerrain.QuayX0 - 40f && z < -890f && z > WorldTerrain.QuayZ - 2f;
                        // worn hard standing: gravel and oily mud, slabs only in patches (all-slab read as a wooden deck)
                        if (apron) { w[(int)L.Gravel] = 1f; w[(int)L.Pavement] = Mathf.Clamp01((n3 - 0.55f) * 2.5f) * 0.8f; w[(int)L.Mud] = Mathf.Clamp01((n1 - 0.55f) * 2.5f) * 0.7f + Mathf.Clamp01((n2 - 0.75f) * 3f); }
                        else { w[(int)L.Grass] = 0.8f; w[(int)L.Gravel] = Mathf.Clamp01((n1 - 0.45f) * 2f) * 0.8f; w[(int)L.Moor] = Mathf.Clamp01((n3 - 0.5f) * 2f); }
                        break;
                    }
                    default:
                    {
                        // a section tile's margin: rough grass and meadow between the pad and the neighbours
                        w[(int)L.Grass] = 1f;
                        w[(int)L.Meadow] = Mathf.Clamp01((n3 - 0.4f) * 2f);
                        w[(int)L.Mud] = Mathf.Clamp01((n1 - 0.66f) * 3f) * 0.6f;
                        if (t.sectionId == "bog") w[(int)L.Moor] = 0.7f;
                        break;
                    }
                }
                // pads too: a section's valley sides get rock, its beach gets sand
                {
                    // steep ground shows rock; the quarry is all rock and gravel
                    float rock = WorldTerrain.S01((slope - 27f) / 12f);
                    if (WorldTerrain.QuarryPit(x, z) < 6f) { rock = Mathf.Max(rock, 0.6f); w[(int)L.Gravel] += h < WorldTerrain.QuarryFloor + 1.5f ? 2f : 0.4f; }
                    foreach (var tor in WorldTerrain.Tors) if (Vector2.Distance(new Vector2(x, z), tor) < 22f + n2 * 10f) rock = Mathf.Max(rock, 0.8f);
                    if (rock > 0f) for (int l = 0; l < w.Length; l++) w[l] *= 1f - rock;
                    w[(int)L.Rock] += rock * 1.2f;
                    // beaches and the sea bed
                    float inland = WorldTerrain.Inland(x, z);
                    if (h < 2.2f && inland < 70f)
                    {
                        float s = WorldTerrain.S01((2.2f - h) / 1.6f);
                        for (int l = 0; l < w.Length; l++) w[l] *= 1f - s;
                        w[(int)L.Sand] += s * 1.3f;
                        w[(int)L.Gravel] += s * 0.4f * n2;
                    }
                    if (h < -0.5f) { w[(int)L.Mud] += 0.6f; }
                }
                // Morriston's own paint carries over its border and fades out over 24 m (its grass is our grass)
                float dm = WorldTerrain.DistanceOutsideMorriston(x, z);
                if (dm < 24f && ms != null)
                {
                    int mx = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp(x, -511.5f, 511.5f) + 512f), 0, 1023), mz = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp(z, -511.5f, 511.5f) + 512f), 0, 1023);
                    var m = new float[WorldTerrain.Layers];
                    m[(int)L.Grass] = ms[mz, mx, 0] + ms[mz, mx, 4];
                    m[(int)L.Mud] = ms[mz, mx, 1];
                    m[(int)L.Pavement] = ms[mz, mx, 2];
                    m[(int)L.Gravel] = ms[mz, mx, 3];
                    float k = 1f - WorldTerrain.S01(dm / 24f), sum = 0f;
                    foreach (var v in w) sum += v;
                    for (int l = 0; l < w.Length; l++) w[l] = Mathf.Lerp(sum > 0f ? w[l] / sum : 0f, m[l], k);
                }
                for (int l = 0; l < w.Length; l++) t.splat[iz, ix, l] = w[l];
            }
        }

        // ------------------------------------------------------------------ masks (where nothing should grow)
        static void BuildMasks()
        {
            foreach (var t in WorldTerrain.Tiles.Values) mask[t.idx] = new byte[WorldTerrain.AlphaRes, WorldTerrain.AlphaRes];
            foreach (var r in WorldRoads.Roads)
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    Vector2 a = r.pts[i], b = r.pts[i + 1];
                    float lim = r.Half + 1.6f;
                    Stamp(new Rect(Mathf.Min(a.x, b.x) - lim, Mathf.Min(a.y, b.y) - lim, Mathf.Abs(a.x - b.x) + lim * 2f, Mathf.Abs(a.y - b.y) + lim * 2f), RoadMask,
                        p => OsmData.SegDist(p, a, b, out _) < lim);
                }
            for (int i = 0; i < WorldWater.Line.Count - 1; i++)
            {
                Vector2 a = WorldWater.Line[i], b = WorldWater.Line[i + 1];
                float lim = WorldWater.HalfWidth + 2.5f;
                Stamp(new Rect(Mathf.Min(a.x, b.x) - lim, Mathf.Min(a.y, b.y) - lim, Mathf.Abs(a.x - b.x) + lim * 2f, Mathf.Abs(a.y - b.y) + lim * 2f), WaterMask,
                    p => OsmData.SegDist(p, a, b, out _) < lim);
            }
            foreach (var t in WorldTerrain.Tiles.Values)
            {
                var m = mask[t.idx];
                for (int iz = 0; iz < WorldTerrain.AlphaRes; iz++)
                for (int ix = 0; ix < WorldTerrain.AlphaRes; ix++)
                    if (m[iz, ix] == Free && t.h[iz, ix] < 0.6f) m[iz, ix] = WaterMask;
            }
        }

        /// <summary>Marks a world rectangle's cells (where test says so) with a mask value.</summary>
        public static void Stamp(Rect r, byte value, Func<Vector2, bool> test)
        {
            foreach (var t in WorldTerrain.Tiles.Values)
            {
                if (!mask.TryGetValue(t.idx, out var m)) continue;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(r.xMin - t.min.x)), x1 = Mathf.Min(WorldTerrain.AlphaRes - 1, Mathf.CeilToInt(r.xMax - t.min.x));
                int z0 = Mathf.Max(0, Mathf.FloorToInt(r.yMin - t.min.y)), z1 = Mathf.Min(WorldTerrain.AlphaRes - 1, Mathf.CeilToInt(r.yMax - t.min.y));
                for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                    if (m[iz, ix] == Free && test(new Vector2(t.min.x + ix + 0.5f, t.min.y + iz + 0.5f))) m[iz, ix] = value;
            }
        }

        /// <summary>Reserves a building footprint (rotated rectangle) so trees and grass keep off it.</summary>
        public static void Reserve(Vector2 c, float w, float d, float yaw, float margin = 1.5f)
        {
            float rad = Mathf.Sqrt(w * w + d * d) * 0.5f + margin;
            var fwd = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
            var right = new Vector2(fwd.y, -fwd.x);
            Stamp(new Rect(c.x - rad, c.y - rad, rad * 2f, rad * 2f), BuiltMask, p =>
            {
                var q = p - c;
                return Mathf.Abs(Vector2.Dot(q, right)) < w * 0.5f + margin && Mathf.Abs(Vector2.Dot(q, fwd)) < d * 0.5f + margin;
            });
        }

        public static byte MaskAt(Vector2 p)
        {
            if (!WorldTerrain.InWorld(p.x, p.y) || WorldTerrain.InMorriston(p.x, p.y)) return BuiltMask;
            var idx = WorldTerrain.TileIndex(p.x, p.y);
            if (!mask.TryGetValue(idx, out var m)) return BuiltMask;
            var t = WorldTerrain.Tiles[idx];
            int ix = Mathf.Clamp(Mathf.FloorToInt(p.x - t.min.x), 0, WorldTerrain.AlphaRes - 1), iz = Mathf.Clamp(Mathf.FloorToInt(p.y - t.min.y), 0, WorldTerrain.AlphaRes - 1);
            return m[iz, ix];
        }

        /// <summary>The worst mask value in a square of the given radius (metres).</summary>
        public static byte MaskAround(Vector2 p, float r)
        {
            byte worst = Free;
            for (float dz = -r; dz <= r; dz += 1f)
            for (float dx = -r; dx <= r; dx += 1f)
            {
                byte v = MaskAt(p + new Vector2(dx, dz));
                if (v != Free) return v;
            }
            return worst;
        }

        // ------------------------------------------------------------------ trees
        static readonly Dictionary<Vector2Int, List<Vector2>> planted = new Dictionary<Vector2Int, List<Vector2>>();
        static int plantedCount;

        static GameObject PickFrom(string list, float r)
        {
            var l = MorristonBuilder.PrefabList(list);
            if (l == null || l.Count == 0) l = MorristonBuilder.PrefabList("broadleaf");
            if (l == null || l.Count == 0) return null;
            return l[Mathf.Clamp((int)(r * l.Count), 0, l.Count - 1)];
        }

        static GameObject Shrub(string kind, float r)
        {
            var l = MorristonBuilder.PrefabList("shrub");
            if (l == null || l.Count == 0) return null;
            var named = l.Where(p => p.name.Contains(kind)).ToList();
            if (named.Count == 0) named = l;
            return named[Mathf.Clamp((int)(r * named.Count), 0, named.Count - 1)];
        }

        static bool Crowded(Vector2 p, float gap)
        {
            int cx = Mathf.FloorToInt(p.x / 10f), cy = Mathf.FloorToInt(p.y / 10f);
            int span = Mathf.CeilToInt(gap / 10f);
            for (int x = cx - span; x <= cx + span; x++)
            for (int y = cy - span; y <= cy + span; y++)
                if (planted.TryGetValue(new Vector2Int(x, y), out var l))
                    foreach (var q in l) if ((q - p).sqrMagnitude < gap * gap) return true;
            return false;
        }

        static bool TreeSpot(Vector2 p, float clear)
        {
            if (!WorldTerrain.InWorld(p.x, p.y) || WorldTerrain.InMorriston(p.x, p.y)) return false;
            if (WorldTerrain.InPad(p.x, p.y, 2f)) return false;
            if (Mathf.Abs(p.x) > WorldTerrain.Half - 14f || Mathf.Abs(p.y) > WorldTerrain.Half - 14f) return false;   // the border fence line
            if (MaskAround(p, clear) != Free) return false;
            float h = WorldTerrain.Height(p.x, p.y);
            if (h < 1.2f || WorldTerrain.Slope(p.x, p.y) > 36f) return false;
            return true;
        }

        static GameObject Plant(GameObject prefab, Vector2 p, float scale, float gap, Transform parent)
        {
            if (!prefab) return null;
            var go = PrefabBaker.Place(prefab, parent, new Vector3(p.x, WorldTerrain.Height(p.x, p.y) - 0.06f, p.y), ctx.R(0f, 360f));
            go.transform.localScale = Vector3.one * scale;
            var cell = new Vector2Int(Mathf.FloorToInt(p.x / 10f), Mathf.FloorToInt(p.y / 10f));
            if (!planted.TryGetValue(cell, out var l)) planted[cell] = l = new List<Vector2>();
            l.Add(p);
            plantedCount++;
            return go;
        }

        static int PlantTrees()
        {
            planted.Clear(); plantedCount = 0;
            if (MorristonBuilder.PrefabList("broadleaf") == null) { Debug.LogError("[World] no tree prefabs: the countryside stays bare"); return 0; }
            var groups = new Dictionary<TileKind, Transform>();
            Transform G(TileKind k) { if (!groups.TryGetValue(k, out var g)) groups[k] = g = Node(Vegetation, k.ToString()); return g; }

            // the west: broadleaf woods on the hills, Scots pine on the ridges, birch at the edges
            for (int i = 0; i < 90000 && plantedCount < 4200; i++)
            {
                var p = new Vector2(ctx.R(-1530f, -560f), ctx.R(-560f, 520f));
                float wood = Woodland(p.x, p.y);
                if (!ctx.Chance(wood * 0.9f + 0.03f)) continue;
                float h = WorldTerrain.Height(p.x, p.y);
                string list = h > 62f && ctx.Chance(0.6f) ? "scotsPine" : wood < 0.5f ? (ctx.Chance(0.5f) ? "birch" : "broadleaf") : ctx.Chance(0.12f) ? "autumn" : "broadleaf";
                float scale = ctx.R(0.85f, 1.2f), crown = MorristonBuilder.CrownOf(PickFrom(list, 0f)) * scale;
                if (!TreeSpot(p, 3f) || Crowded(p, Mathf.Max(3.5f, crown * (wood > 0.7f ? 0.8f : 1.1f)))) continue;
                var t = Plant(PickFrom(list, ctx.R(0f, 1f)), p, scale, crown, G(TileKind.Hills));
                if (t && ctx.Chance(0.25f))
                {
                    var b = p + new Vector2(ctx.R(-5f, 5f), ctx.R(-5f, 5f));
                    if (TreeSpot(b, 1.5f)) Plant(Shrub(ctx.Chance(0.5f) ? "Hawthorn" : "Rhododendron", ctx.R(0f, 1f)), b, ctx.R(0.8f, 1.2f), 2f, G(TileKind.Hills));
                }
            }
            int west = plantedCount;
            // the north-west: a spruce plantation in rows, gorse and the odd rowan or birch on the open moor
            var moor = G(TileKind.Moor);
            // rows 7 m apart, trees 6.5 m along a row, a quarter felled or windblown (6,000 at 5.5 m was too many objects)
            for (float z = 996f; z < 1488f; z += 7f)
            for (float x = -1486f; x < -1012f; x += 6.5f)
            {
                var p = new Vector2(x + ctx.R(-0.8f, 0.8f), z + ctx.R(-0.8f, 0.8f));
                if (!InPlantation(p.x, p.y) || !TreeSpot(p, 2f) || ctx.Chance(0.25f)) continue;
                Plant(PickFrom("spruce", ctx.R(0f, 1f)), p, ctx.R(0.85f, 1.15f), 3f, moor);
            }
            int plantation = plantedCount - west;
            for (int i = 0; i < 12000; i++)
            {
                var p = new Vector2(ctx.R(-1530f, -520f), ctx.R(520f, 1530f));
                if (InPlantation(p.x, p.y) || !ctx.Chance(0.25f)) continue;
                bool gorse = ctx.Chance(0.75f);
                if (!TreeSpot(p, 2f) || Crowded(p, gorse ? 3f : 7f)) continue;
                if (gorse) Plant(Shrub("Gorse", ctx.R(0f, 1f)), p, ctx.R(0.8f, 1.3f), 2f, moor);
                else Plant(PickFrom(ctx.Chance(0.5f) ? "birch" : "scotsPine", ctx.R(0f, 1f)), p, ctx.R(0.75f, 1.05f), 5f, moor);
                if (plantedCount - west - plantation > 900) break;
            }
            // the north-east: hedgerows on the field edges (hawthorn and privet, an oak or ash every so often), with gaps
            var farm = G(TileKind.Farmland);
            int hedges = 0;
            for (int k = 0; k < 9; k++)
            {
                for (float s = 600f; s < 1500f; s += 3.1f)
                {
                    foreach (bool alongZ in new[] { true, false })
                    {
                        Vector2 p = alongZ ? new Vector2(FieldLineX(k, s), s) : new Vector2(s, FieldLineZ(k, s));
                        if (!InFarmland(p.x, p.y)) continue;
                        // a field gate every so often
                        if (Mathf.Repeat(s + k * 37f, 160f) < 6f) continue;
                        if (!TreeSpot(p, 2f)) continue;
                        if (ctx.Chance(0.04f) && !Crowded(p, 8f)) { Plant(PickFrom(ctx.Chance(0.7f) ? "broadleaf" : "birch", ctx.R(0f, 1f)), p, ctx.R(0.9f, 1.2f), 6f, farm); continue; }
                        Plant(Shrub(ctx.Chance(0.65f) ? "Hawthorn" : ctx.Chance(0.5f) ? "Privet" : "Laurel", ctx.R(0f, 1f)), p + new Vector2(ctx.R(-0.4f, 0.4f), ctx.R(-0.4f, 0.4f)), ctx.R(0.9f, 1.35f), 1.5f, farm);
                        hedges++;
                    }
                }
            }
            // copses on the valley side above the river
            for (int i = 0; i < 6000; i++)
            {
                var p = new Vector2(ctx.R(520f, 1530f), ctx.R(520f, 1530f));
                if (InFarmland(p.x, p.y) && p.x > 640f) continue;
                if (!ctx.Chance(Woodland(p.x + 300f, p.y) * 0.6f + 0.05f) || !TreeSpot(p, 3f) || Crowded(p, 7f)) continue;
                Plant(PickFrom(ctx.Chance(0.6f) ? "broadleaf" : "birch", ctx.R(0f, 1f)), p, ctx.R(0.85f, 1.15f), 6f, farm);
            }
            // the river: alders (birch stands in) and scrub along both banks, outside the pads
            var bank = G(TileKind.Section);
            for (int i = 0; i < WorldWater.Line.Count - 1; i += 3)
            {
                var a = WorldWater.Line[i]; var d = (WorldWater.Line[i + 1] - a).normalized; var n = new Vector2(-d.y, d.x);
                foreach (float side in new[] { -1f, 1f })
                {
                    if (!ctx.Chance(0.4f)) continue;
                    var p = a + n * side * (WorldWater.HalfWidth + ctx.R(5f, 14f));
                    if (!TreeSpot(p, 2.5f) || Crowded(p, 6f)) continue;
                    Plant(ctx.Chance(0.5f) ? PickFrom(ctx.Chance(0.6f) ? "birch" : "broadleaf", ctx.R(0f, 1f)) : Shrub(ctx.Chance(0.5f) ? "Hawthorn" : "Laurel", ctx.R(0f, 1f)), p, ctx.R(0.8f, 1.15f), 5f, bank);
                }
            }
            // the sections' margins and the rest of the countryside: scattered trees and scrub, thinning toward the coast
            var margin = G(TileKind.Docks);
            for (int i = 0; i < 26000; i++)
            {
                var p = new Vector2(ctx.R(-1530f, 1530f), ctx.R(-1530f, 1530f));
                var idx = WorldTerrain.TileIndex(p.x, p.y);
                if (!WorldTerrain.Tiles.TryGetValue(idx, out var tile)) continue;
                if (tile.kind == TileKind.Hills || tile.kind == TileKind.Moor || (tile.kind == TileKind.Farmland && InFarmland(p.x, p.y))) continue;
                float dens = tile.kind == TileKind.Docks ? 0.05f : 0.18f;
                if (Vector2.Distance(p, WorldTerrain.Kilvey) < 320f) dens = 0.3f * Woodland(p.x, p.y + 500f) + 0.05f;
                if (WorldTerrain.Inland(p.x, p.y) < 120f) dens *= 0.3f;
                if (!ctx.Chance(dens) || !TreeSpot(p, 3f) || Crowded(p, 7f)) continue;
                bool shrub = ctx.Chance(0.35f);
                Plant(shrub ? Shrub(ctx.Chance(0.5f) ? "Hawthorn" : "Gorse", ctx.R(0f, 1f)) : PickFrom(ctx.Chance(0.55f) ? "broadleaf" : ctx.Chance(0.5f) ? "birch" : "scotsPine", ctx.R(0f, 1f)), p, ctx.R(0.8f, 1.15f), 5f, margin);
            }
            Debug.Log($"[World] trees: west woods {west}, plantation {plantation}, hedgerow shrubs {hedges}, total {plantedCount}");
            return plantedCount;
        }

        // ------------------------------------------------------------------ the world's edge
        /// <summary>
        /// Natural first: the sea in the south, the land climbing to a ridge on the other three sides, and along that
        /// ridge the army's quarantine fence (chain-link on posts, warning signs, roadblocks where the dual carriageway
        /// leaves). Invisible walls only as the backstop: just inside the world's edge, and offshore where the water
        /// gets chest-deep.
        /// </summary>
        static void BuildBorder()
        {
            float E = WorldTerrain.Half;
            // backstop walls (Default layer: they stop the player, zombies and cars)
            foreach (var (pos, size) in new[]
            {
                (new Vector3(0f, 60f, E - 2f), new Vector3(E * 2f, 240f, 2f)), (new Vector3(0f, 60f, -E + 2f), new Vector3(E * 2f, 240f, 2f)),
                (new Vector3(E - 2f, 60f, 0f), new Vector3(2f, 240f, E * 2f)), (new Vector3(-E + 2f, 60f, 0f), new Vector3(2f, 240f, E * 2f)),
            })
                Wall(pos, size, Quaternion.identity);
            // offshore: where the beach shelves to about 1.3 m (34 m out), and along the quay's edge
            var line = new List<Vector2>();
            for (float z = -560f; z >= -1452f; z -= 12f) line.Add(new Vector2(WorldTerrain.WestCoastX(z) - 34f, z));
            for (float x = -1490f; x <= WorldTerrain.QuayX0 + 1f; x += 12f) line.Add(new Vector2(x, WorldTerrain.SouthCoastZ(x) - 34f));
            for (int i = 0; i < line.Count - 1; i++) WallBetween(line[i], line[i + 1], -6f, 5f);
            WallBetween(new Vector2(WorldTerrain.QuayX0, WorldTerrain.QuayZ - 2f), new Vector2(WorldTerrain.QuayX1, WorldTerrain.QuayZ - 2f), -7f, 7f);
            WallBetween(new Vector2(WorldTerrain.QuayX1, WorldTerrain.QuayZ - 2f), new Vector2(E, WorldTerrain.QuayZ - 2f), -7f, 9f);

            // the quarantine fence on the skyline, 9 m inside the edge
            float F = E - 9f;
            var runs = new List<List<Vector2>>
            {
                Run(new Vector2(-F, -540f), new Vector2(-F, F)),
                Run(new Vector2(-F, F), new Vector2(F, F)),
                Run(new Vector2(F, F), new Vector2(F, -980f)),
            };
            int panels = 0;
            foreach (var run in runs) panels += Fence(run);
            Debug.Log($"[World] border: backstop walls, {line.Count} offshore wall pieces, {panels} fence panels on the skyline");
        }

        static List<Vector2> Run(Vector2 a, Vector2 b)
        {
            var l = new List<Vector2>();
            int n = Mathf.CeilToInt(Vector2.Distance(a, b) / 3f);
            for (int i = 0; i <= n; i++) l.Add(Vector2.Lerp(a, b, i / (float)n));
            return l;
        }

        static void Wall(Vector3 pos, Vector3 size, Quaternion rot)
        {
            var b = new GameObject("Wall");
            b.transform.SetParent(Border, false);
            b.transform.SetPositionAndRotation(pos, rot);
            b.layer = Layers.Default;
            b.AddComponent<BoxCollider>().size = size;
        }

        static void WallBetween(Vector2 a, Vector2 b, float y0, float y1)
        {
            var d = b - a;
            if (d.sqrMagnitude < 0.01f) return;
            Wall(new Vector3((a.x + b.x) * 0.5f, (y0 + y1) * 0.5f, (a.y + b.y) * 0.5f), new Vector3(1.5f, y1 - y0, d.magnitude + 0.6f),
                Quaternion.Euler(0f, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 0f));
        }

        static Material chainLink;
        static int Fence(List<Vector2> run)
        {
            if (!chainLink) chainLink = ChainLinkMaterial();
            var root = Node(Border, "QuarantineFence");
            var metal = new Color(0.42f, 0.44f, 0.45f);
            int panels = 0, chunk = 0;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            Transform posts = Node(root, "Posts_0");
            void Flush()
            {
                if (v.Count == 0) return;
                var m = new Mesh { name = "ChainLink", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
                var go = new GameObject("ChainLink");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = chainLink;
                v.Clear(); uv.Clear(); tri.Clear();
                MeshCombiner.Context = "Props"; Combine(posts); MeshCombiner.Context = "Buildings";
                posts = Node(root, "Posts_" + (++chunk));
            }
            for (int i = 0; i < run.Count; i++)
            {
                var p = run[i];
                bool gap = WorldWater.RiverDistance(p, out _) < WorldWater.HalfWidth + 2f || WorldRoads.OnRoad(p, 1.5f);
                float y = WorldTerrain.Height(p.x, p.y);
                if (!gap) BuildKit.Deco(posts, "Post", new Vector3(p.x, y + 1.6f, p.y), new Vector3(0.09f, 3.4f, 0.09f), metal, 0.01f, default, 0f);
                if (i == 0) continue;
                var q = run[i - 1];
                if (gap || WorldWater.RiverDistance(q, out _) < WorldWater.HalfWidth + 2f || WorldRoads.OnRoad(q, 1.5f)) continue;
                float yq = WorldTerrain.Height(q.x, q.y);
                int s = v.Count;
                float u0 = (i - 1) * 3f / 2.2f, u1 = i * 3f / 2.2f;
                v.Add(new Vector3(q.x, yq + 0.05f, q.y)); v.Add(new Vector3(p.x, y + 0.05f, p.y)); v.Add(new Vector3(q.x, yq + 3.0f, q.y)); v.Add(new Vector3(p.x, y + 3.0f, p.y));
                uv.Add(new Vector2(u0, 0f)); uv.Add(new Vector2(u1, 0f)); uv.Add(new Vector2(u0, 1.35f)); uv.Add(new Vector2(u1, 1.35f));
                tri.Add(s); tri.Add(s + 2); tri.Add(s + 1); tri.Add(s + 1); tri.Add(s + 2); tri.Add(s + 3);
                // top rail and an outward-leaning barbed-wire arm every third post
                var c = new Vector3((p.x + q.x) * 0.5f, (y + yq) * 0.5f + 3.05f, (p.y + q.y) * 0.5f);
                float yaw = Mathf.Atan2(p.x - q.x, p.y - q.y) * Mathf.Rad2Deg, pitch = -Mathf.Atan2(y - yq, 3f) * Mathf.Rad2Deg;
                BuildKit.Deco(posts, "Rail", c, new Vector3(0.05f, 0.05f, 3.05f), metal, 0.01f, new Vector3(pitch, yaw, 0f), 0f);
                BuildKit.Deco(posts, "Rail", c + Vector3.up * 0.35f, new Vector3(0.02f, 0.02f, 3.05f), metal * 0.7f, 0.005f, new Vector3(pitch, yaw, 0f), 0f);
                // solid to the player: one thin box per panel
                var col = new GameObject("FenceCollider");
                col.transform.SetParent(root, false);
                col.transform.SetPositionAndRotation(new Vector3(c.x, (y + yq) * 0.5f + 1.6f, c.z), Quaternion.Euler(0f, yaw, 0f));
                col.AddComponent<BoxCollider>().size = new Vector3(0.15f, 3.4f, 3.05f);
                panels++;
                if (panels % 40 == 0) Flush();
                if (panels % 80 == 20) Props.Sign(ctx, root, new Vector3(p.x, y, p.y) + new Vector3(Mathf.Sign(-p.x) * (Mathf.Abs(p.x) > 1500f ? 0.4f : 0f), 0f, Mathf.Sign(-p.y) * (Mathf.Abs(p.y) > 1500f ? 0.4f : 0f)),
                    yaw + 90f, "QUARANTINE", new Color(0.75f, 0.12f, 0.1f));
            }
            Flush();
            return panels;
        }

        static Material ChainLinkMaterial()
        {
            const string dir = "Assets/_Project/Art/Remaster/world/Fence", path = dir + "/ChainLink.png";
            PrototypeBuilder.EnsureFolder(dir);
            if (!System.IO.File.Exists(path))
            {
                const int N = 128;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // diamond mesh: two diagonal wire families, 2.5 px thick
                    float a = Mathf.Abs(Mathf.Repeat(x + y, 32f) - 16f), b = Mathf.Abs(Mathf.Repeat(x - y + 256, 32f) - 16f);
                    bool on = a > 14.6f || b > 14.6f;
                    byte g = (byte)(on ? 120 + (x * 7 + y * 3) % 30 : 0);
                    px[y * N + x] = new Color32(g, (byte)(g + 2), (byte)(g + 4), (byte)(on ? 255 : 0));
                }
                tex.SetPixels32(px); tex.Apply();
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Repeat; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f; ti.SaveAndReimport(); }
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "ChainLink", enableInstancing = true };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            m.SetColor("_BaseColor", new Color(0.62f, 0.64f, 0.66f));
            m.SetFloat("_AlphaClip", 1f); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cutoff", 0.5f);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_Metallic", 0.6f); m.SetFloat("_Smoothness", 0.45f);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            AssetDatabase.CreateAsset(m, PrototypeBuilder.GenDir + "/World/ChainLink.mat");
            return m;
        }

        /// <summary>
        /// Land beyond the fence out to ~6 km: it starts under the world's edge (no seam), then rises into the hills
        /// of the Swansea valley and the mountain ridge in the west; the sea plane covers the south. No collider.
        /// </summary>
        static void BuildSkirt()
        {
            const float cell = 48f, outer = 6144f;
            float half = WorldTerrain.Half;
            int n = Mathf.RoundToInt(outer * 2f / cell);
            var verts = new List<Vector3>(); var cols = new List<Color>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            var index = new Dictionary<(int, int), int>();
            int V(int ix, int iz)
            {
                if (index.TryGetValue((ix, iz), out int vi)) return vi;
                float x = -outer + ix * cell, z = -outer + iz * cell;
                float d = Mathf.Max(Mathf.Abs(x) - half, Mathf.Abs(z) - half);
                float cx = Mathf.Clamp(x, -half + 1f, half - 1f), cz = Mathf.Clamp(z, -half + 1f, half - 1f);
                float h;
                if (d <= 0f) h = WorldTerrain.Height(x, z) - 3f;                      // under the terrain: hides any crack
                else
                {
                    float edge = WorldTerrain.Height(cx, cz) - 0.4f;
                    float west = WorldTerrain.S01((-x - half) / 1800f), north = WorldTerrain.S01((z - half) / 2000f), east = WorldTerrain.S01((x - half) / 2000f);
                    float ridge = Mathf.PerlinNoise(x * 0.0009f + 4f, z * 0.0009f + 2f);
                    float rise = Mathf.Max(west * (180f + 120f * ridge), Mathf.Max(north * (120f + 90f * ridge), east * (90f + 60f * ridge)));
                    float roll = (Mathf.PerlinNoise(x * 0.003f + 3f, z * 0.003f + 9f) - 0.45f) * 40f * WorldTerrain.S01(d / 400f);
                    h = edge + (rise + roll) * WorldTerrain.S01(d / 1400f) + roll * 0.2f;
                    if (WorldTerrain.AtSea(x, z) || z < -1450f && x < 1600f) h = Mathf.Min(h, -12f);
                }
                verts.Add(new Vector3(x, h, z));
                float shade = Mathf.Lerp(1f, 0.78f, Mathf.Clamp01(d / 3000f)) * (0.9f + 0.2f * Mathf.PerlinNoise(x * 0.01f, z * 0.01f));
                float high = Mathf.Clamp01((h - 60f) / 160f);
                var c = Color.Lerp(new Color(0.42f, 0.47f, 0.32f), new Color(0.48f, 0.42f, 0.34f), high) * shade; c.a = 1f;
                cols.Add(c);
                uvs.Add(new Vector2(x, z) / 9f);
                index[(ix, iz)] = verts.Count - 1;
                return verts.Count - 1;
            }
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x0 = -outer + ix * cell, z0 = -outer + iz * cell;
                // only cells outside (or overlapping) the world square: the first ring overlaps 48 m under the terrain
                bool inside = x0 >= -half + cell && x0 + cell <= half - cell && z0 >= -half + cell && z0 + cell <= half - cell;
                if (inside) continue;
                int a = V(ix, iz), b = V(ix + 1, iz), c = V(ix, iz + 1), dd = V(ix + 1, iz + 1);
                tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(dd);
            }
            var mesh = new Mesh { name = "WorldSkirt", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("WorldSkirt");
            go.transform.SetParent(Border, false);
            go.layer = Layers.IgnoreRaycast;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // textured like the fields: the meadow photo under vertex-colour shading
            var mat = new Material(MaterialLibrary.VertexColorToon(0f)) { name = "WorldSkirt" };
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Remaster/world/Terrain/Meadow_albedo.jpg");
            if (tex) mat.SetTexture("_BaseMap", tex);
            AssetDatabase.CreateAsset(mat, PrototypeBuilder.GenDir + "/World/WorldSkirt.mat");
            mr.sharedMaterial = mat;
        }

        // ------------------------------------------------------------------ photos
        /// <summary>World review photos (called by Screenshots.CaptureAll): the overview, every tile transition, the roads
        /// into each section, the sea and the river, the countryside places, and each section's own photo spots.</summary>
        public static void Photos()
        {
            if (!GameObject.Find("WorldTerrain")) return;
            Vector3 G(float x, float z) => new Vector3(x, GroundY(x, z), z);
            Vector3 Eye(float x, float z) => G(x, z) + Vector3.up * 1.7f;
            float fog = RenderSettings.fogDensity;
            bool fogOn = RenderSettings.fog;
            try
            {
                // map views: no fog for these only, or a 3 km world is a grey card (thinning it to 12% was not enough)
                RenderSettings.fog = false;
                Screenshots.Shot("W00_aerial_overview", new Vector3(-300f, 2300f, -2600f), new Vector3(0f, 0f, 150f), 60);
                Screenshots.Shot("W01_aerial_north", new Vector3(200f, 650f, -300f), new Vector3(300f, 0f, 1200f), 60);
                Screenshots.Shot("W02_aerial_south_bay", new Vector3(900f, 520f, -300f), new Vector3(300f, 0f, -1300f), 60);
                Screenshots.Shot("W03_aerial_west_hills", new Vector3(-300f, 420f, 300f), new Vector3(-1100f, 30f, 200f), 60);
                Screenshots.Shot("W04_aerial_farm_quarry", new Vector3(700f, 260f, 650f), new Vector3(1150f, 20f, 1100f), 60);
                Screenshots.Shot("W05_aerial_docks_kilvey", new Vector3(500f, 240f, -1350f), new Vector3(1000f, 20f, -900f), 60);
                // ground views at the game's own fog: what the player sees
                RenderSettings.fog = fogOn;
                // tile transitions: standing on Morriston's edge, looking out
                Screenshots.Shot("W10_edge_north", Eye(-150f, 470f), G(-150f, 640f) + Vector3.up * 4f, 68);
                Screenshots.Shot("W11_edge_east", Eye(470f, 150f), G(650f, 150f) + Vector3.up * 2f, 68);
                Screenshots.Shot("W12_edge_south", Eye(-200f, -470f), G(-200f, -660f) + Vector3.up * 2f, 68);
                Screenshots.Shot("W13_edge_west", Eye(-506f, -47f) + Vector3.up * 0.3f, G(-700f, -95f) + Vector3.up * 5f, 68);   // on Caemawr Road: no tree in the lens
                Screenshots.Shot("W14_corner_northeast", Eye(470f, 470f) + Vector3.up * 6f, G(640f, 640f), 68);
                Screenshots.Shot("W15_corner_southwest", Eye(-470f, -470f) + Vector3.up * 6f, G(-650f, -650f), 68);
                // roads into each section (in a freshly opened scene the layout is recomputed; heights come from the terrain)
                if (WorldRoads.Roads.Count == 0) { WorldWater.Layout(); WorldRoads.Layout(); }
                foreach (var r in WorldRoads.Roads.Where(r => r.pts.Count > 40).ToList())
                {
                    int j = r.pts.Count - 8, i = Mathf.Max(0, j - 32);
                    var a = r.pts[i] + r.Normal(i) * (r.Half * 0.3f); var b = r.pts[j];
                    Screenshots.Shot("W2_road_" + Safe(r.name), G(a.x, a.y) + Vector3.up * 1.9f, G(b.x, b.y) + Vector3.up * 1.4f, 68);
                }
                // the river and the sea
                Screenshots.Shot("W30_river_bridge", Eye(585f, -40f) + Vector3.up * 2f, G(556f, 10f) + Vector3.up * 3f, 70);
                Screenshots.Shot("W31_river_below_village", Eye(260f, 539f) + Vector3.up * 3f, G(420f, 574f) + Vector3.up * 1f, 66);   // from the carriageway
                Screenshots.Shot("W31b_river_north_edge", Eye(150f, 1470f) + Vector3.up * 6f, G(90f, 1530f), 66);
                Screenshots.Shot("W32_river_mouth", Eye(520f, -1330f) + Vector3.up * 4f, G(470f, -1500f), 66);
                Screenshots.Shot("W33_sea_funfair", Eye(-700f, -1420f) + Vector3.up * 3f, new Vector3(-1300f, 0f, -1650f), 66);
                Screenshots.Shot("W34_quay", Eye(900f, -1150f) + Vector3.up * 1f, new Vector3(1200f, 2f, -1200f), 66);
                Screenshots.Shot("W35_dual_carriageway", Eye(-500f, 575f) + Vector3.up * 1.5f, G(-900f, 610f) + Vector3.up * 2f, 66);
                Screenshots.Shot("W36_roundabout", G(70f, 585f) + Vector3.up * 9f, G(WorldRoads.Roundabout.x, WorldRoads.Roundabout.y), 66);
                Screenshots.Shot("W37_border_fence", Eye(-1460f, 300f) + Vector3.up * 1f, G(-1527f, 330f) + Vector3.up * 2f, 66);
                foreach (var shot in WorldPlaces.PhotoSpots())
                    Screenshots.Shot(shot.name, shot.cam, shot.target, 66);
            }
            finally { RenderSettings.fogDensity = fog; RenderSettings.fog = fogOn; }
            // each section's own spots
            var world = GameObject.Find("World");
            var bctx = new BuildCtx();
            foreach (var r in RegionRegistry.All())
            {
                var rctx = MakeContext(r.Id, bctx, world ? world.transform : null);
                try { foreach (var (name, cam, target) in r.PhotoSpots(rctx)) Screenshots.Shot($"Region_{r.Id}_{name}", cam, target, 60); }
                catch (Exception e) { Debug.LogError($"[World] {r.Id} photo spots failed: {e.Message}"); }
            }
        }

        static string Safe(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '_').ToArray());
    }
}
