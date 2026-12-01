using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>What the land of a tile is for.</summary>
    public enum TileKind { Morriston, Section, Hills, Moor, Farmland, Docks }

    /// <summary>One of the eight 1024 m terrain tiles around Morriston.</summary>
    public sealed class WorldTile
    {
        public Vector2Int idx;            // -1..1 on x and z
        public TileKind kind;
        public string sectionId;          // set on section tiles
        public IRegionBuilder region;     // the section's builder, null until its code lands
        public IGroundShaper shaper;
        public float pad;
        public Vector2 centre, min;       // world x,z of the tile centre and of its south-west corner
        public float[,] h;                // heights in metres, [iz, ix], 1 m cells
        public float[,,] splat;           // [iz, ix, layer]
        public Terrain terrain;
        public TerrainData data;
        public string Name => kind == TileKind.Section ? "Terrain_" + sectionId : $"Terrain_{kind}_{idx.x}_{idx.y}";
    }

    /// <summary>
    /// The ground of the remaster's open world (2026-11-30): eight terrain tiles round Morriston's own, shaped by one
    /// continuous height function so neighbouring tiles agree on every shared vertex. Morriston's terrain is left as
    /// it is; the tiles next to it copy its border heights exactly and blend into the countryside within 90 m.
    /// Section tiles get their flat pad (+-420 m at the pad height, plus the section's ground offsets), blended into
    /// the land around it inside the 92 m margin.
    /// </summary>
    public static class WorldTerrain
    {
        public const int Res = 1025, AlphaRes = 1024;
        public const float Tile = WorldLayout.Tile, Half = Tile * 1.5f;
        // One vertical frame for all nine tiles (-30..150 m): Kilvey Hill (~80 m with its mast) and the valley sides fit,
        // and Morriston's terrain is re-stored on the same frame (it moves by under 3 mm), so every tile quantises onto
        // the same 16-bit grid and the shared border rows match exactly.
        public const float BaseY = -30f, MaxH = 180f;
        public const float PadHalf = 420f, PadBlend = 88f, MorristonBlend = 90f;

        public enum L { Grass = 0, Mud = 1, Pavement = 2, Rock = 3, Meadow = 4, Moor = 5, Gravel = 6, Sand = 7 }
        public const int Layers = 8;

        public static readonly Dictionary<Vector2Int, WorldTile> Tiles = new Dictionary<Vector2Int, WorldTile>();
        static TerrainBuilder mtb;          // Morriston's terrain
        static float[,] mh;                 // Morriston's quantised heights in metres (what its terrain really shows)

        // ------------------------------------------------------------------ helpers
        public static float S01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        static float Fbm(float x, float z, int oct)
        {
            float s = 0f, a = 0.5f, f = 1f, n = 0f;
            for (int i = 0; i < oct; i++) { s += a * Mathf.PerlinNoise(x * f, z * f); n += a; a *= 0.5f; f *= 2.03f; }
            return s / n;
        }
        public static Vector2Int TileIndex(float x, float z) =>
            new Vector2Int(Mathf.Clamp(Mathf.FloorToInt((x + Half) / Tile) - 1, -1, 1), Mathf.Clamp(Mathf.FloorToInt((z + Half) / Tile) - 1, -1, 1));
        public static bool InMorriston(float x, float z) => Mathf.Abs(x) <= Tile * 0.5f && Mathf.Abs(z) <= Tile * 0.5f;
        public static bool InWorld(float x, float z) => Mathf.Abs(x) <= Half && Mathf.Abs(z) <= Half;

        /// <summary>Distance outside a section's pad (0 inside), and whether the point is in that pad.</summary>
        public static float PadDistance(WorldTile t, float x, float z)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x - t.centre.x) - PadHalf), dz = Mathf.Max(0f, Mathf.Abs(z - t.centre.y) - PadHalf);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
        /// <summary>True inside any section's pad (the sections own that ground).</summary>
        public static bool InPad(float x, float z, float grow = 0f)
        {
            foreach (var t in Tiles.Values)
                if (t.kind == TileKind.Section && Mathf.Abs(x - t.centre.x) <= PadHalf + grow && Mathf.Abs(z - t.centre.y) <= PadHalf + grow) return true;
            return false;
        }
        public static float DistanceOutsideMorriston(float x, float z)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x) - Tile * 0.5f), dz = Mathf.Max(0f, Mathf.Abs(z) - Tile * 0.5f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// How much the world may reshape the ground here (roads, river): 0 on Morriston's border and inside pads,
        /// 1 a few metres away from both.
        /// </summary>
        public static float Protect(float x, float z)
        {
            if (InMorriston(x, z)) return 0f;
            float w = S01(DistanceOutsideMorriston(x, z) / 6f);
            var t = Tiles.TryGetValue(TileIndex(x, z), out var tt) ? tt : null;
            if (t != null && t.kind == TileKind.Section) w *= S01(PadDistance(t, x, z) / 4f);
            return w;
        }

        // ------------------------------------------------------------------ the land
        // regional character at the tile centres, [z row south..north, x column west..east]
        static readonly float[,] BaseG = { { 5f, 7f, 3f }, { 50f, 15f, 3f }, { 60f, 16f, 21f } };
        static readonly float[,] ReliefG = { { 2f, 3f, 1.2f }, { 16f, 6f, 1.2f }, { 11f, 5f, 8f } };
        static float Grid(float[,] g, float x, float z)
        {
            float u = Mathf.Clamp((x + Tile) / Tile, 0f, 2f), v = Mathf.Clamp((z + Tile) / Tile, 0f, 2f);
            int i = Mathf.Min(1, (int)u), j = Mathf.Min(1, (int)v);
            float tu = S01(u - i), tv = S01(v - j);
            return Mathf.Lerp(Mathf.Lerp(g[j, i], g[j, i + 1], tu), Mathf.Lerp(g[j + 1, i], g[j + 1, i + 1], tu), tv);
        }

        // the coast: Swansea Bay to the south (beaches below the funfair and the city, a quay along the docks)
        public const float QuayZ = -1180f, QuayX0 = 600f, QuayX1 = 1450f;
        public static float SouthCoastZ(float x) => Mathf.Lerp(-1452f + 5f * Mathf.Sin(x * 0.013f), QuayZ, S01((x - 520f) / 80f));
        public static float WestCoastX(float z) => z < -700f ? -1452f + 4f * Mathf.Sin(z * 0.017f) : -1452f - (z + 700f) * (z + 700f) * 0.004f;
        /// <summary>Metres inland from the nearest shore (negative at sea).</summary>
        public static float Inland(float x, float z) => Mathf.Min(z - SouthCoastZ(x), x - WestCoastX(z));
        public static bool AtSea(float x, float z) => Inland(x, z) < 0f || (x > QuayX0 && x < QuayX1 && z < QuayZ);

        // set pieces of the countryside that shape the ground
        public static readonly Vector2 Quarry = new Vector2(1275f, 1215f);
        public static readonly Vector2 FarmYard = new Vector2(905f, 905f);
        public const float FarmH = 21f;
        public static readonly Vector2 Kilvey = new Vector2(900f, -690f);
        public const float KilveyH = 80f;
        public static readonly Vector2[] Tors = { new Vector2(-1120f, 880f), new Vector2(-760f, 1290f), new Vector2(-1380f, 1180f), new Vector2(-900f, 640f) };

        /// <summary>Rounded-rectangle distance (negative inside).</summary>
        static float RoundRect(Vector2 p, float hx, float hz, float r)
        {
            float qx = Mathf.Abs(p.x) - hx + r, qz = Mathf.Abs(p.y) - hz + r;
            return new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qz, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qz), 0f) - r;
        }
        public static float QuarryPit(float x, float z) => RoundRect(new Vector2(x, z) - (Quarry + new Vector2(-15f, -25f)), 80f, 58f, 28f);
        public const float QuarryFloor = 10f;

        /// <summary>The countryside's natural height at a point (before Morriston's border, the pads, roads and river).</summary>
        public static float Natural(float x, float z)
        {
            float B = Grid(BaseG, x, z), A = Grid(ReliefG, x, z);
            float n1 = Fbm(x * 0.0021f + 31.7f, z * 0.0021f + 12.3f, 4) - 0.5f;
            float n2 = Mathf.PerlinNoise(x * 0.0115f + 5.1f, z * 0.0115f + 77.7f) - 0.5f;
            float h = B + A * n1 * 2.4f + n2 * (0.6f + A * 0.18f);
            // wooded hills in the west: long ridges running north-south, fading out toward the funfair's coast
            float west = S01((-x - 560f) / 420f) * S01((z + 640f) / 260f) * (1f - S01((z - 700f) / 300f));
            if (west > 0f)
            {
                float r = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.0043f + 9.2f, z * 0.0017f + 3.4f) * 2f - 1f);
                h += west * (r * r * 15f - 5f);
            }
            // moorland tors in the north-west
            foreach (var t in Tors)
            {
                float d = Vector2.Distance(new Vector2(x, z), t);
                if (d < 70f) h += 7f * (1f - S01((d - 6f) / 55f)) * (0.8f + 0.4f * Mathf.PerlinNoise(x * 0.15f, z * 0.15f));
            }
            h += EdgeRise(x, z);
            h += (Mathf.PerlinNoise(x * 0.07f + 1.3f, z * 0.07f + 8.1f) - 0.5f) * 0.35f;
            h = Features(x, z, h);
            h = Coast(x, z, h);
            if (h > 120f) h = 120f + 25f * (float)Math.Tanh((h - 120f) / 25f);   // the terrain holds -30..150 m
            return h;
        }

        /// <summary>The land climbs toward the world's land edges: the skyline hills the quarantine fence runs along.</summary>
        static float EdgeRise(float x, float z)
        {
            float dW = x + Half, dN = Half - z, dE = Half - x;
            float r = (1f - S01(dW / 280f)) * 30f * S01((z + 520f) / 200f);
            r = Mathf.Max(r, (1f - S01(dN / 260f)) * 24f);
            r = Mathf.Max(r, (1f - S01(dE / 240f)) * 18f * S01((z + 1000f) / 250f));
            return r;
        }

        static float Features(float x, float z, float h)
        {
            var p = new Vector2(x, z);
            // the quarry: a hill with a stepped pit cut into it, opening south-west to its haul road
            float dq = Vector2.Distance(p, Quarry);
            if (dq < 420f)
            {
                h += 18f * (1f - S01((dq - 90f) / 240f));
                float pit = QuarryPit(x, z);
                if (pit < 80f)
                {
                    float rise = Mathf.Max(0f, pit);
                    float benches = Mathf.Floor(rise / 9f) * 7f + Mathf.Min(rise % 9f, 2.8f) * 2.5f;   // 7 m faces with ledges
                    h = Mathf.Min(h, QuarryFloor + benches);
                    // the haul road: a ramp out of the pit's south-west corner
                    Vector2 a = Quarry + new Vector2(-80f, -70f), b = Quarry + new Vector2(-200f, -170f);
                    // the cutting's sides run out at about 35 degrees (a 14 m cap left sheer, stretched walls)
                    float d = OsmData.SegDist(p, a, b, out float tt);
                    if (d < 80f) h = Mathf.Min(h, Mathf.Lerp(QuarryFloor + 0.5f, QuarryFloor + 9f, tt) + Mathf.Max(0f, d - 6f) * 0.7f);
                }
            }
            // the farmyard is level
            float df = Vector2.Distance(p, FarmYard);
            if (df < 90f) h = Mathf.Lerp(FarmH, h, S01((df - 45f) / 40f));
            // Kilvey Hill: the round hill between the river, the bog and the docks, with the TV mast on top; it blocks the
            // view between the three, so each reads as its own place
            float dk = Vector2.Distance(p, Kilvey);
            if (dk < 340f) h += KilveyH * (1f - S01((dk - 50f) / 280f)) * (0.9f + 0.2f * Mathf.PerlinNoise(x * 0.01f + 4f, z * 0.01f));
            // the docks: one level apron behind the quay
            if (x > QuayX0 - 60f && z < -880f && z > QuayZ - 10f)
            {
                float w = S01((x - (QuayX0 - 60f)) / 60f) * (1f - S01((z + 960f) / 60f)) * (1f - S01((x - 1470f) / 50f));
                h = Mathf.Lerp(h, 3.2f, w);
            }
            return h;
        }

        static float Coast(float x, float z, float land)
        {
            if (x > QuayX0 && x < QuayX1 && z < QuayZ + 2f)
            {
                // a vertical quay wall: the apron runs to the edge, then deep water (the wall mesh hides the drop)
                if (z <= QuayZ - 1f) return -6.5f;
                return Mathf.Lerp(-6.5f, land, S01(z - (QuayZ - 1f)));
            }
            float s = Inland(x, z);
            float beach = Mathf.Max(0.25f + s * 0.045f, -11f);     // a 2.6 degree shore
            if (s <= 0f) return beach;
            return Mathf.Lerp(beach, land, S01(s / 90f));
        }

        // ------------------------------------------------------------------ Morriston's border
        static float MorristonHeight(float x, float z)
        {
            float fx = Mathf.Clamp(x + Tile * 0.5f, 0f, Res - 1.0001f), fz = Mathf.Clamp(z + Tile * 0.5f, 0f, Res - 1.0001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            return Mathf.Lerp(Mathf.Lerp(mh[iz, ix], mh[iz, ix + 1], tx), Mathf.Lerp(mh[iz + 1, ix], mh[iz + 1, ix + 1], tx), tz);
        }

        /// <summary>The land with Morriston's border folded in: equal to Morriston's terrain on its edge, natural 90 m out.</summary>
        static float Land(float x, float z)
        {
            float h = Natural(x, z);
            float px = Mathf.Clamp(x, -Tile * 0.5f, Tile * 0.5f), pz = Mathf.Clamp(z, -Tile * 0.5f, Tile * 0.5f);
            float dm = Mathf.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
            if (dm < MorristonBlend) h += (MorristonHeight(px, pz) - Natural(px, pz)) * (1f - S01(dm / MorristonBlend));
            return h;
        }

        /// <summary>The ground before roads and the river: the land, with a section's pad blended in on its tile.</summary>
        static float Ground(WorldTile t, float x, float z)
        {
            float land = Land(x, z);
            if (t.kind != TileKind.Section) return land;
            float sec = t.pad + (t.shaper != null ? SafeOffset(t, x - t.centre.x, z - t.centre.y) : 0f);
            float d = PadDistance(t, x, z);
            if (d <= 0f) return sec;
            return Mathf.Lerp(sec, land, S01(d / PadBlend));
        }

        static int shaperErrors;
        static float SafeOffset(WorldTile t, float lx, float lz)
        {
            try { return t.shaper.Offset(lx, lz); }
            catch (Exception e)
            {
                if (shaperErrors++ < 3) Debug.LogError($"[World] {t.sectionId} ground shaper threw at {lx:0},{lz:0}: {e.Message}");
                return 0f;
            }
        }

        // ------------------------------------------------------------------ building the height field
        public static void Init(TerrainBuilder morriston, List<IRegionBuilder> regions)
        {
            mtb = morriston;
            shaperErrors = 0;
            Tiles.Clear();
            var md = mtb.terrain.terrainData;
            // Morriston's terrain onto the world's vertical frame (-30..150 m), from its own metre heights
            if (Mathf.Abs(md.size.y - MaxH) > 0.01f || Mathf.Abs(mtb.terrain.transform.position.y - BaseY) > 0.001f)
            {
                var re = new float[Res, Res];
                for (int iz = 0; iz < Res; iz++)
                for (int ix = 0; ix < Res; ix++)
                    re[iz, ix] = Mathf.Clamp01((mtb.heights[iz, ix] - BaseY) / MaxH + 0.25f / 32766f);
                md.size = new Vector3(Tile, MaxH, Tile);
                md.SetHeights(0, 0, re);
                var tp = mtb.terrain.transform.position;
                mtb.terrain.transform.position = new Vector3(tp.x, BaseY, tp.z);
                EditorUtility.SetDirty(md);
                Physics.SyncTransforms();
            }
            var norm = md.GetHeights(0, 0, Res, Res);
            mh = new float[Res, Res];
            for (int iz = 0; iz < Res; iz++)
            for (int ix = 0; ix < Res; ix++)
                mh[iz, ix] = norm[iz, ix] * md.size.y + mtb.terrain.transform.position.y;

            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                if (i == 0 && j == 0) continue;
                var t = new WorldTile { idx = new Vector2Int(i, j), centre = new Vector2(i * Tile, j * Tile) };
                t.min = t.centre - Vector2.one * Tile * 0.5f;
                foreach (var kv in WorldLayout.Centres)
                    if (kv.Key != "morriston" && Vector2.Distance(kv.Value, t.centre) < 1f) { t.kind = TileKind.Section; t.sectionId = kv.Key; }
                if (t.kind == TileKind.Section)
                {
                    t.pad = WorldLayout.PadHeight.TryGetValue(t.sectionId, out var ph) ? ph : 6f;
                    t.region = regions.Find(r => r.Id == t.sectionId);
                    try { t.shaper = t.region?.Ground; }
                    catch (Exception e) { Debug.LogError($"[World] {t.sectionId}.Ground threw: {e.Message}"); }
                }
                else t.kind = i < 0 ? (j > 0 ? TileKind.Moor : TileKind.Hills) : (j > 0 ? TileKind.Farmland : TileKind.Docks);
                Tiles[t.idx] = t;
            }
        }

        /// <summary>Fills every tile's heightmap with the ground (pads, land, coast and Morriston's border).</summary>
        public static void ComputeHeights()
        {
            foreach (var t in Tiles.Values)
            {
                t.h = new float[Res, Res];
                for (int iz = 0; iz < Res; iz++)
                for (int ix = 0; ix < Res; ix++)
                    t.h[iz, ix] = Ground(t, t.min.x + ix, t.min.y + iz);
            }
        }

        /// <summary>
        /// Blends cells in a world rectangle toward f's target with f's weight (times <see cref="Protect"/>), on every
        /// tile the rectangle touches. Tiles sharing an edge evaluate the same world points, so they stay equal.
        /// </summary>
        public static void Modify(Rect r, Func<Vector2, (float h, float w)> f, bool protect = true)
        {
            foreach (var t in Tiles.Values)
            {
                int x0 = Mathf.Max(0, Mathf.FloorToInt(r.xMin - t.min.x)), x1 = Mathf.Min(Res - 1, Mathf.CeilToInt(r.xMax - t.min.x));
                int z0 = Mathf.Max(0, Mathf.FloorToInt(r.yMin - t.min.y)), z1 = Mathf.Min(Res - 1, Mathf.CeilToInt(r.yMax - t.min.y));
                if (x0 > x1 || z0 > z1) continue;
                for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    var p = new Vector2(t.min.x + ix, t.min.y + iz);
                    var (h, w) = f(p);
                    if (protect) w *= Protect(p.x, p.y);
                    if (w > 0f) t.h[iz, ix] = Mathf.Lerp(t.h[iz, ix], h, Mathf.Clamp01(w));
                }
            }
        }

        /// <summary>Lowers cells toward f's target (never raises them): river beds.</summary>
        public static void Lower(Rect r, Func<Vector2, float> target)
        {
            foreach (var t in Tiles.Values)
            {
                int x0 = Mathf.Max(0, Mathf.FloorToInt(r.xMin - t.min.x)), x1 = Mathf.Min(Res - 1, Mathf.CeilToInt(r.xMax - t.min.x));
                int z0 = Mathf.Max(0, Mathf.FloorToInt(r.yMin - t.min.y)), z1 = Mathf.Min(Res - 1, Mathf.CeilToInt(r.yMax - t.min.y));
                if (x0 > x1 || z0 > z1) continue;
                for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    var p = new Vector2(t.min.x + ix, t.min.y + iz);
                    float h = t.h[iz, ix], want = target(p);
                    if (want >= h) continue;
                    t.h[iz, ix] = Mathf.Lerp(h, want, Protect(p.x, p.y));
                }
            }
        }

        /// <summary>Height of the ground in metres at any world point (Morriston's own terrain in the middle).</summary>
        public static float Height(float x, float z)
        {
            if (InMorriston(x, z)) return mtb.Height(x, z);
            if (!Tiles.TryGetValue(TileIndex(x, z), out var t) || t.h == null) return 0f;
            float fx = Mathf.Clamp(x - t.min.x, 0f, Res - 1.0001f), fz = Mathf.Clamp(z - t.min.y, 0f, Res - 1.0001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            return Mathf.Lerp(Mathf.Lerp(t.h[iz, ix], t.h[iz, ix + 1], tx), Mathf.Lerp(t.h[iz + 1, ix], t.h[iz + 1, ix + 1], tx), tz);
        }

        /// <summary>The ground before roads and river were cut in (for road profiles).</summary>
        public static float GroundBeforeRoads(float x, float z)
        {
            if (InMorriston(x, z)) return mtb.Height(x, z);
            return Tiles.TryGetValue(TileIndex(x, z), out var t) ? Ground(t, x, z) : 0f;
        }

        /// <summary>Slope in degrees from the height field (2 m central differences).</summary>
        public static float Slope(float x, float z)
        {
            float dx = Height(x + 1f, z) - Height(x - 1f, z), dz = Height(x, z + 1f) - Height(x, z - 1f);
            return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) * 0.5f) * Mathf.Rad2Deg;
        }

        /// <summary>Copies Morriston's border rows into the tiles that touch it, so the shared vertices are identical.</summary>
        public static void SealMorristonBorder()
        {
            foreach (var t in Tiles.Values)
            for (int iz = 0; iz < Res; iz++)
            for (int ix = 0; ix < Res; ix++)
            {
                if (ix != 0 && ix != Res - 1 && iz != 0 && iz != Res - 1) continue;
                float x = t.min.x + ix, z = t.min.y + iz;
                if (Mathf.Abs(x) <= Tile * 0.5f && Mathf.Abs(z) <= Tile * 0.5f) t.h[iz, ix] = MorristonHeight(x, z);
            }
        }

        // ------------------------------------------------------------------ terrain objects
        public static void CreateTerrains(Transform parent, string genDir, TerrainLayer[] layers, Material mat)
        {
            PrototypeBuilder.EnsureFolder(genDir + "/World");
            float step = MaxH / 32766f;
            foreach (var t in Tiles.Values)
            {
                var data = new TerrainData { heightmapResolution = Res, alphamapResolution = AlphaRes };
                data.size = new Vector3(Tile, MaxH, Tile);
                AssetDatabase.CreateAsset(data, $"{genDir}/World/{t.Name}.asset");
                data.terrainLayers = layers;
                var norm = new float[Res, Res];
                for (int iz = 0; iz < Res; iz++)
                for (int ix = 0; ix < Res; ix++)
                    // a quarter step up so neither rounding nor truncation drops a value onto the step below
                    norm[iz, ix] = Mathf.Clamp01((t.h[iz, ix] - BaseY) / MaxH + 0.25f / 32766f);
                data.SetHeights(0, 0, norm);
                var go = Terrain.CreateTerrainGameObject(data);
                go.name = t.Name;
                go.transform.SetParent(parent, true);
                go.transform.position = new Vector3(t.min.x, BaseY, t.min.y);
                go.isStatic = true;
                var terr = go.GetComponent<Terrain>();
                terr.materialTemplate = mat;
                ApplyQuality(terr);
                t.terrain = terr; t.data = data;
            }
            Physics.SyncTransforms();
            // neighbours: LOD seams stitch, and the shared border check
            Terrain T(int i, int j) => i == 0 && j == 0 ? mtb.terrain : Tiles.TryGetValue(new Vector2Int(i, j), out var tt) ? tt.terrain : null;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                var me = T(i, j);
                if (me) me.SetNeighbors(T(i - 1, j), T(i, j + 1), T(i + 1, j), T(i, j - 1));
            }
            ApplyQuality(mtb.terrain, true);
            // measure how well the shared borders really match (rendered heights, both sides)
            float worst = 0f; string where = "";
            for (int k = 0; k <= 1024; k += 8)
            {
                float s = -512f + k;
                foreach (var p in new[] { new Vector2(s, 512f), new Vector2(s, -512f), new Vector2(512f, s), new Vector2(-512f, s) })
                {
                    float a = mtb.terrain.SampleHeight(new Vector3(p.x, 0, p.y)) + mtb.terrain.transform.position.y;
                    var nb = Tiles[new Vector2Int(p.x >= 512f ? 1 : p.x <= -512f ? -1 : 0, p.y >= 512f ? 1 : p.y <= -512f ? -1 : 0)];
                    float b = nb.terrain.SampleHeight(new Vector3(p.x, 0, p.y)) + nb.terrain.transform.position.y;
                    if (Mathf.Abs(a - b) > worst) { worst = Mathf.Abs(a - b); where = $"{p} (Morriston {a:0.000}, {nb.Name} {b:0.000})"; }
                }
            }
            Debug.Log($"[World] {Tiles.Count} terrain tiles; worst height difference on Morriston's border {worst * 1000f:0.0} mm at {where} (one 16-bit step is {step * 1000f:0.0} mm)");
        }

        /// <summary>Distances and detail for a 3 km world under the game's fog (everything past ~230 m is fog).</summary>
        public static void ApplyQuality(Terrain terr, bool morriston = false)
        {
            terr.drawInstanced = true;                 // terrain patches drawn instanced: far fewer draw calls
            terr.heightmapPixelError = morriston ? 4f : 5f;
            terr.basemapDistance = morriston ? 220f : 150f;
            terr.treeDistance = 260f;
            terr.detailObjectDistance = 65f;
            terr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            terr.allowAutoConnect = true;
            terr.groupingID = 1;
        }

        // ------------------------------------------------------------------ painting
        public static float[,,] MorristonSplat => mtb.alpha;

        /// <summary>Writes each tile's splat map (painters fill t.splat first), normalised.</summary>
        public static void ApplySplat()
        {
            foreach (var t in Tiles.Values)
            {
                Macro(t);
                for (int iz = 0; iz < AlphaRes; iz++)
                for (int ix = 0; ix < AlphaRes; ix++)
                {
                    float sum = 0f;
                    for (int l = 0; l < Layers; l++) sum += Mathf.Max(0f, t.splat[iz, ix, l]);
                    for (int l = 0; l < Layers; l++) t.splat[iz, ix, l] = sum > 0f ? Mathf.Max(0f, t.splat[iz, ix, l]) / sum : (l == 0 ? 1f : 0f);
                }
                t.data.SetAlphamaps(0, 0, t.splat);
                EditorUtility.SetDirty(t.data);
                // the control textures are sub-assets: mark them too, or the saved scene can come back all grass
                foreach (var tex in t.data.alphamapTextures) EditorUtility.SetDirty(tex);
            }
        }

        /// <summary>
        /// Lush and dry shares of plain grass at a world point: two octaves of world-space noise, patches 50-200 m
        /// across. Shared with Morriston's TerrainBuilder so the town's grass varies the same way.
        /// </summary>
        public static (float lush, float dry) GrassMacro(float x, float z)
        {
            float n = Mathf.PerlinNoise(x / 170f + 31.7f, z / 170f + 7.3f) * 0.65f + Mathf.PerlinNoise(x / 47f + 3.1f, z / 47f + 91.4f) * 0.35f;
            return (Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.44f, 0.30f, n)), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.54f, 0.70f, n)));
        }

        /// <summary>
        /// Macro variation (lead, rework 2: from height the ground beyond the grass range read as one flat yellow-green
        /// sheet). Part of the plain grass turns to lush meadow or dry moor grass in patches; banks over 24 degrees
        /// show mud, steep ones over 34 rock. Runs on the painted weights before they are normalised.
        /// </summary>
        static void Macro(WorldTile t)
        {
            int g = (int)L.Grass, me = (int)L.Meadow, mo = (int)L.Moor, mu = (int)L.Mud, ro = (int)L.Rock;
            int hn = t.h != null ? t.h.GetLength(0) : 0;
            for (int iz = 0; iz < AlphaRes; iz++)
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                float gw = Mathf.Max(0f, t.splat[iz, ix, g]);
                if (gw > 0.01f)
                {
                    var (lush, dry) = GrassMacro(t.min.x + ix + 0.5f, t.min.y + iz + 0.5f);
                    float toMe = gw * lush * 0.7f, toMo = gw * dry * 0.6f;
                    t.splat[iz, ix, g] = gw - toMe - toMo;
                    t.splat[iz, ix, me] += toMe;
                    t.splat[iz, ix, mo] += toMo;
                }
                if (hn < 3) continue;
                // slope from the 1 m height grid
                int x0 = Mathf.Max(0, ix - 1), x1 = Mathf.Min(hn - 1, ix + 1), z0 = Mathf.Max(0, iz - 1), z1 = Mathf.Min(hn - 1, iz + 1);
                float gx = (t.h[iz, x1] - t.h[iz, x0]) / (x1 - x0), gz = (t.h[z1, ix] - t.h[z0, ix]) / (z1 - z0);
                float slope = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                if (slope <= 24f) continue;
                float soft = Mathf.Max(0f, t.splat[iz, ix, g]) + Mathf.Max(0f, t.splat[iz, ix, me]) + Mathf.Max(0f, t.splat[iz, ix, mo]);
                if (soft <= 0.01f) continue;
                float k = Mathf.InverseLerp(24f, 40f, slope) * 0.8f, rock = Mathf.InverseLerp(30f, 42f, slope);
                t.splat[iz, ix, g] *= 1f - k; t.splat[iz, ix, me] *= 1f - k; t.splat[iz, ix, mo] *= 1f - k;
                t.splat[iz, ix, ro] += soft * k * rock;
                t.splat[iz, ix, mu] += soft * k * (1f - rock);
            }
        }

        /// <summary>Paints a layer into a world rectangle with a weight function (like Morriston's TerrainBuilder.Paint).</summary>
        public static void Paint(Rect r, L layer, Func<Vector2, float> weight)
        {
            int li = (int)layer;
            foreach (var t in Tiles.Values)
            {
                int x0 = Mathf.Max(0, Mathf.FloorToInt(r.xMin - t.min.x)), x1 = Mathf.Min(AlphaRes - 1, Mathf.CeilToInt(r.xMax - t.min.x));
                int z0 = Mathf.Max(0, Mathf.FloorToInt(r.yMin - t.min.y)), z1 = Mathf.Min(AlphaRes - 1, Mathf.CeilToInt(r.yMax - t.min.y));
                if (x0 > x1 || z0 > z1) continue;
                for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    float w = Mathf.Clamp01(weight(new Vector2(t.min.x + ix + 0.5f, t.min.y + iz + 0.5f)));
                    if (w <= 0f) continue;
                    for (int l = 0; l < Layers; l++) t.splat[iz, ix, l] *= 1f - w;
                    t.splat[iz, ix, li] += w;
                }
            }
        }

        /// <summary>Strongest layer at a world point (after painting).</summary>
        public static L LayerAt(float x, float z)
        {
            if (!Tiles.TryGetValue(TileIndex(x, z), out var t) || t.splat == null) return L.Grass;
            int ix = Mathf.Clamp(Mathf.FloorToInt(x - t.min.x), 0, AlphaRes - 1), iz = Mathf.Clamp(Mathf.FloorToInt(z - t.min.y), 0, AlphaRes - 1);
            int best = 0;
            for (int l = 1; l < Layers; l++) if (t.splat[iz, ix, l] > t.splat[iz, ix, best]) best = l;
            return (L)best;
        }

        public static float Weight(float x, float z, L layer)
        {
            if (!Tiles.TryGetValue(TileIndex(x, z), out var t) || t.splat == null) return 0f;
            int ix = Mathf.Clamp(Mathf.FloorToInt(x - t.min.x), 0, AlphaRes - 1), iz = Mathf.Clamp(Mathf.FloorToInt(z - t.min.y), 0, AlphaRes - 1);
            float sum = 0f;
            for (int l = 0; l < Layers; l++) sum += Mathf.Max(0f, t.splat[iz, ix, l]);
            return sum > 0f ? t.splat[iz, ix, (int)layer] / sum : 0f;
        }

        // ------------------------------------------------------------------ grass
        /// <summary>
        /// Grass clumps (the same swaying detail meshes Morriston uses) wherever the ground is green, never on roads,
        /// rock, sand, gravel or paving, and never inside the sections' pads (their builders dress their own ground).
        /// </summary>
        public static int PlantGrass(Func<Vector2, bool> blocked)
        {
            var src = mtb.terrain.terrainData.detailPrototypes;
            if (src == null || src.Length == 0) return 0;
            int planted = 0;
            foreach (var t in Tiles.Values)
            {
                t.data.detailPrototypes = src;
                t.data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
                t.data.SetDetailResolution(AlphaRes, 32);
                var shortMap = new int[AlphaRes, AlphaRes];
                var tallMap = new int[AlphaRes, AlphaRes];
                for (int iz = 0; iz < AlphaRes; iz++)
                for (int ix = 0; ix < AlphaRes; ix++)
                {
                    float x = t.min.x + ix + 0.5f, z = t.min.y + iz + 0.5f;
                    if (t.kind == TileKind.Section && PadDistance(t, x, z) <= 0f) continue;
                    float sum = 0f;
                    for (int l = 0; l < Layers; l++) sum += t.splat[iz, ix, l];
                    if (sum <= 0f) continue;
                    float g = (t.splat[iz, ix, (int)L.Grass] + t.splat[iz, ix, (int)L.Meadow] * 1.1f + t.splat[iz, ix, (int)L.Moor] * 0.9f) / sum;
                    float hard = (t.splat[iz, ix, (int)L.Pavement] + t.splat[iz, ix, (int)L.Rock] + t.splat[iz, ix, (int)L.Gravel] + t.splat[iz, ix, (int)L.Sand]) / sum;
                    if (hard > 0.3f || g < 0.35f) continue;
                    if (blocked(new Vector2(x, z))) continue;
                    float n = Mathf.PerlinNoise(x * 0.07f + 3f, z * 0.07f + 9f);
                    shortMap[iz, ix] = Mathf.RoundToInt(g * (1.0f + n * 3.0f));
                    // meadows, moor and field margins grow long: nobody has cut anything for months
                    float wild = (t.splat[iz, ix, (int)L.Meadow] + t.splat[iz, ix, (int)L.Moor]) / sum;
                    if ((wild > 0.4f || g > 0.75f) && Mathf.PerlinNoise(x * 0.11f + 50f, z * 0.11f + 20f) > 0.52f - wild * 0.25f)
                        tallMap[iz, ix] = n > 0.6f ? 2 : 1;
                    planted += shortMap[iz, ix] + tallMap[iz, ix];
                }
                t.data.SetDetailLayer(0, 0, 0, shortMap);
                if (src.Length > 1) t.data.SetDetailLayer(0, 0, 1, tallMap);
                t.terrain.detailObjectDensity = 1f;
                EditorUtility.SetDirty(t.data);
            }
            return planted;
        }

        // ------------------------------------------------------------------ PBR layers
        const string Src = "SourceAssets/Remaster/world";
        const string ArtDir = "Assets/_Project/Art/Remaster/world/Terrain";

        /// <summary>
        /// The eight ground layers: Morriston's own grass and paving (so the seam doesn't show), plus six downloaded 2K
        /// PBR sets (albedo, OpenGL normal, and a mask map packed from AO, roughness and height).
        /// </summary>
        public static TerrainLayer[] BuildLayers(string genDir)
        {
            var m = mtb.terrain.terrainData.terrainLayers;
            var layers = new TerrainLayer[Layers];
            layers[(int)L.Grass] = m[(int)TerrainBuilder.Layer.Grass];
            layers[(int)L.Pavement] = m[(int)TerrainBuilder.Layer.Pavement];
            layers[(int)L.Mud] = Pbr(genDir, "Mud", "brown_mud_02/brown_mud_02_diff_2k.jpg", "brown_mud_02/brown_mud_02_nor_gl_2k.jpg", "brown_mud_02/brown_mud_02_arm_2k.jpg", null, null, "brown_mud_02/brown_mud_02_disp_2k.jpg", 3.2f, new Color(0.92f, 0.9f, 0.88f))
                                  ?? m[(int)TerrainBuilder.Layer.Dirt];
            layers[(int)L.Rock] = Pbr(genDir, "Rock", "rock_face_03/rock_face_03_diff_2k.jpg", "rock_face_03/rock_face_03_nor_gl_2k.jpg", "rock_face_03/rock_face_03_arm_2k.jpg", null, null, "rock_face_03/rock_face_03_disp_2k.jpg", 7f, new Color(0.85f, 0.86f, 0.86f))
                                  ?? m[(int)TerrainBuilder.Layer.Rubble];
            layers[(int)L.Meadow] = Pbr(genDir, "Meadow", "Grass004/Grass004_2K-JPG_Color.jpg", "Grass004/Grass004_2K-JPG_NormalGL.jpg", null, "Grass004/Grass004_2K-JPG_AmbientOcclusion.jpg", "Grass004/Grass004_2K-JPG_Roughness.jpg", "Grass004/Grass004_2K-JPG_Displacement.jpg", 4.5f, new Color(0.78f, 0.8f, 0.7f))
                                  ?? m[(int)TerrainBuilder.Layer.Lawn];
            layers[(int)L.Moor] = Pbr(genDir, "Moor", "Ground037/Ground037_2K-JPG_Color.jpg", "Ground037/Ground037_2K-JPG_NormalGL.jpg", null, "Ground037/Ground037_2K-JPG_AmbientOcclusion.jpg", "Ground037/Ground037_2K-JPG_Roughness.jpg", "Ground037/Ground037_2K-JPG_Displacement.jpg", 5f, new Color(0.8f, 0.78f, 0.7f))
                                  ?? m[(int)TerrainBuilder.Layer.Grass];
            layers[(int)L.Gravel] = Pbr(genDir, "Gravel", "gravel_ground_01/gravel_ground_01_diff_2k.jpg", "gravel_ground_01/gravel_ground_01_nor_gl_2k.jpg", "gravel_ground_01/gravel_ground_01_arm_2k.jpg", null, null, "gravel_ground_01/gravel_ground_01_disp_2k.jpg", 3.5f, new Color(0.9f, 0.9f, 0.9f))
                                  ?? m[(int)TerrainBuilder.Layer.Rubble];
            layers[(int)L.Sand] = Pbr(genDir, "Sand", "damp_beach_sand/damp_beach_sand_diff_2k.jpg", "damp_beach_sand/damp_beach_sand_nor_gl_2k.jpg", "damp_beach_sand/damp_beach_sand_arm_2k.jpg", null, null, "damp_beach_sand/damp_beach_sand_disp_2k.jpg", 4f, new Color(0.9f, 0.88f, 0.84f))
                                  ?? m[(int)TerrainBuilder.Layer.Dirt];
            return layers;
        }

        static TerrainLayer Pbr(string genDir, string name, string albedo, string normal, string arm, string ao, string rough, string disp, float tile, Color tint)
        {
            string a = Path.Combine(Src, albedo), n = Path.Combine(Src, normal);
            if (!File.Exists(a) || !File.Exists(n)) { Debug.LogError($"[World] terrain layer {name}: source textures missing under {Src}"); return null; }
            PrototypeBuilder.EnsureFolder(ArtDir);
            string aPath = $"{ArtDir}/{name}_albedo.jpg", nPath = $"{ArtDir}/{name}_normal.jpg", mPath = $"{ArtDir}/{name}_mask.png";
            CopyIfChanged(a, aPath);
            CopyIfChanged(n, nPath);
            if (!File.Exists(mPath)) WriteMask(mPath, arm != null ? Path.Combine(Src, arm) : null, ao != null ? Path.Combine(Src, ao) : null, rough != null ? Path.Combine(Src, rough) : null, disp != null ? Path.Combine(Src, disp) : null);
            AssetDatabase.ImportAsset(aPath); AssetDatabase.ImportAsset(nPath); AssetDatabase.ImportAsset(mPath);
            Setup(aPath, TextureImporterType.Default, true);
            Setup(nPath, TextureImporterType.NormalMap, false);
            Setup(mPath, TextureImporterType.Default, false);
            var layer = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(aPath),
                normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(nPath),
                maskMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(mPath),
                tileSize = new Vector2(tile, tile),
                normalScale = 1f,
                metallic = 0f,
                smoothness = 0.2f,
                // the photo sets are brighter and more saturated than the game's grade wants: a gentle tint keeps
                // albedo inside the 30-220 sRGB band
                diffuseRemapMin = Vector4.zero,
                diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f),
                maskMapRemapMin = Vector4.zero,
                maskMapRemapMax = Vector4.one,
            };
            AssetDatabase.CreateAsset(layer, $"{genDir}/World/{name}.terrainlayer");
            return layer;
        }

        static void CopyIfChanged(string src, string dst)
        {
            if (File.Exists(dst) && new FileInfo(dst).Length == new FileInfo(src).Length) return;
            File.Copy(src, dst, true);
        }

        static void Setup(string path, TextureImporterType type, bool srgb)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (!ti) return;
            bool dirty = ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != 2048 || ti.wrapMode != TextureWrapMode.Repeat;
            if (!dirty) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = 2048;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.mipmapEnabled = true;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }

        /// <summary>URP terrain mask map: R metallic, G ambient occlusion, B height, A smoothness.</summary>
        static void WriteMask(string dst, string arm, string ao, string rough, string disp)
        {
            Color32[] Load(string p, out int w, out int h)
            {
                w = h = 0;
                if (p == null || !File.Exists(p)) return null;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                tex.LoadImage(File.ReadAllBytes(p));
                w = tex.width; h = tex.height;
                var px = tex.GetPixels32();
                UnityEngine.Object.DestroyImmediate(tex);
                return px;
            }
            var armPx = Load(arm, out int w0, out int h0);
            var aoPx = Load(ao, out int w1, out int h1);
            var roughPx = Load(rough, out int w2, out int h2);
            var dispPx = Load(disp, out int w3, out int h3);
            int W = Mathf.Max(w0, Mathf.Max(w1, Mathf.Max(w2, w3))), H = Mathf.Max(h0, Mathf.Max(h1, Mathf.Max(h2, h3)));
            if (W == 0) return;
            var outPx = new Color32[W * H];
            byte At(Color32[] px, int pw, int ph, int x, int y, int ch, byte def)
            {
                if (px == null) return def;
                int sx = x * pw / W, sy = y * ph / H;
                var c = px[sy * pw + sx];
                return ch == 0 ? c.r : ch == 1 ? c.g : ch == 2 ? c.b : c.a;
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                byte occ = armPx != null ? At(armPx, w0, h0, x, y, 0, 255) : At(aoPx, w1, h1, x, y, 0, 255);
                byte r = armPx != null ? At(armPx, w0, h0, x, y, 1, 200) : At(roughPx, w2, h2, x, y, 0, 200);
                byte metal = armPx != null ? At(armPx, w0, h0, x, y, 2, 0) : (byte)0;
                byte height = At(dispPx, w3, h3, x, y, 0, 128);
                // wet British ground: a touch smoother than the dry photo's roughness says
                byte smooth = (byte)Mathf.Clamp(255 - r + 14, 0, 255);
                outPx[y * W + x] = new Color32(metal, occ, height, smooth);
            }
            var tex2 = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            tex2.SetPixels32(outPx);
            tex2.Apply();
            File.WriteAllBytes(dst, tex2.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex2);
        }

        public static Material TerrainMaterial(string genDir)
        {
            // Morriston's terrain material when it exists, so the two light the same way
            var m = mtb.terrain.materialTemplate;
            if (m) return m;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")) { name = "WorldTerrainMaterial" };
            AssetDatabase.CreateAsset(mat, genDir + "/World/WorldTerrainMaterial.mat");
            return mat;
        }
    }
}
