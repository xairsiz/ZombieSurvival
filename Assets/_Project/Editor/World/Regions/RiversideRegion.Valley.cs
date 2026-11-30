using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools.World
{
    /// <summary>The valley: terrain surfaces, the river and its weir, the stone bridge, the footbridge, the railway shelf
    /// and viaduct, the tinplate works, the rugby club, the allotments, the park and playground, the woods.</summary>
    public partial class RiversideRegion
    {
        Transform water;

        // ------------------------------------------------------------------ terrain surfaces
        static readonly (string id, float tile)[] TerrainSets =
        {
            ("leafy_grass", 3.2f), ("sparse_grass", 4f), ("forest_leaves_02", 4.5f), ("river_small_rocks", 3.5f),
            ("dry_river_pebbles", 2.6f), ("park_dirt", 3.5f), ("gravel_floor", 3f), ("mossy_rock", 6f),
        };

        void PaintTerrain()
        {
            Terrain terr = null;
            foreach (var t in Terrain.activeTerrains)
            {
                var p = t.transform.position; var s = t.terrainData.size;
                if (C.origin.x >= p.x && C.origin.x <= p.x + s.x && C.origin.z >= p.z && C.origin.z <= p.z + s.z) terr = t;
            }
            if (!terr) { Debug.LogError("[Riverside] no terrain under the section: ground left unpainted"); return; }
            var data = terr.terrainData;
            var mine = new TerrainLayer[TerrainSets.Length];
            PrototypeBuilder.EnsureFolder(C.genDir + "/Terrain");
            // URP's terrain reads smoothness from the colour map's alpha unless a mask map is given; the JPGs have
            // none (alpha 1 = mirror-smooth, the ground came out white). A flat mask: no metal, full AO, mid height, matte.
            var maskTex = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            var mp = new Color32[16];
            for (int i = 0; i < 16; i++) mp[i] = new Color32(0, 255, 128, 38);
            maskTex.SetPixels32(mp); maskTex.Apply();
            var mask = SaveTex("TerrainMask", maskTex, false, true);
            for (int i = 0; i < mine.Length; i++)
            {
                var (id, tile) = TerrainSets[i];
                var tl = new TerrainLayer
                {
                    name = "Riv_" + id, diffuseTexture = LoadTex(id, "diff.jpg"), normalMapTexture = LoadTex(id, "nor_gl.jpg"),
                    tileSize = new Vector2(tile, tile), smoothness = 0f, metallic = 0f, normalScale = 1f, maskMapTexture = mask,
                };
                // pull the grasses towards a wet Welsh green (the first golden-hour photos read as dry, tan pasture)
                if (id == "leafy_grass") { tl.diffuseRemapMin = Vector4.zero; tl.diffuseRemapMax = new Vector4(0.62f, 0.95f, 0.5f, 1f); }
                if (id == "sparse_grass") { tl.diffuseRemapMin = Vector4.zero; tl.diffuseRemapMax = new Vector4(0.85f, 1.02f, 0.72f, 1f); }
                string path = $"{C.genDir}/Terrain/{tl.name}.terrainlayer";
                if (AssetDatabase.LoadAssetAtPath<TerrainLayer>(path)) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(tl, path);
                mine[i] = tl;
            }
            var old = data.terrainLayers ?? new TerrainLayer[0];
            var all = new List<TerrainLayer>(old);
            int baseIdx = all.Count;
            all.AddRange(mine);
            float[,,] prev = null;
            int res0 = data.alphamapResolution;
            if (res0 >= 512 && old.Length > 0) prev = data.GetAlphamaps(0, 0, res0, res0);
            if (data.alphamapResolution < 512) data.alphamapResolution = 512;
            data.terrainLayers = all.ToArray();
            int res = data.alphamapResolution, L = all.Count;
            var a = new float[res, res, L];
            var tp = terr.transform.position; var size = data.size;
            var w = new float[mine.Length];
            for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float x = tp.x + ix / (float)(res - 1) * size.x - C.origin.x;
                float z = tp.z + iz / (float)(res - 1) * size.z - C.origin.z;
                float edge = Mathf.Clamp01((WorldLayout.Tile * 0.5f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(z))) / 40f);
                if (prev != null) for (int k = 0; k < old.Length; k++) a[iz, ix, k] = prev[iz, ix, k] * (1f - edge);
                else if (old.Length > 0) a[iz, ix, 0] = 1f - edge;
                if (edge <= 0f) continue;
                SurfaceWeights(x, z, w);
                float sum = 0f; foreach (var v in w) sum += v;
                for (int k = 0; k < w.Length; k++) a[iz, ix, baseIdx + k] = w[k] / Mathf.Max(1e-4f, sum) * edge;
            }
            data.SetAlphamaps(0, 0, a);
            terr.basemapDistance = 160f;
        }

        /// <summary>Terrain layer weights at a local point: grass, rough grass, woodland floor, river bed, pebbles, dirt, gravel, rock.</summary>
        void SurfaceWeights(float x, float z, float[] w)
        {
            Array.Clear(w, 0, w.Length);
            float h = GroundAt(x, z);
            float gx = GroundAt(x + 2f, z) - GroundAt(x - 2f, z), gz = GroundAt(x, z + 2f) - GroundAt(x, z - 2f);
            float slope = Mathf.Sqrt(gx * gx + gz * gz) / 4f;
            float n1 = Mathf.PerlinNoise(x * 0.035f + 11f, z * 0.035f + 5f), n2 = Mathf.PerlinNoise(x * 0.11f, z * 0.11f + 40f);
            float d = Mathf.Abs(x - RiverX(z));
            float bank = Walled(z) ? 2.6f : 9f;
            if (d < RiverHalf - 1f) { w[3] = 1f; w[4] = n2 * 0.4f; return; }
            if (d < RiverHalf + bank)
            {
                float t = (d - RiverHalf + 1f) / (bank + 1f);
                w[4] = 1f - t; w[1] = t * 0.8f; w[5] = t * 0.3f * n1; return;
            }
            if (Mathf.Abs(x - RailX) < 2.2f && Mathf.Abs(h - RailY) < 0.6f) { w[6] = 1f; return; }
            if (h > 1.2f)
            {
                float forest = Mathf.Clamp01((h - 1.2f) / 5f);
                w[2] = forest * (0.6f + 0.6f * n1); w[1] = (1f - forest) + 0.5f * (1f - n1); w[7] = Mathf.Clamp01((slope - 0.55f) * 3f) * 1.5f;
                return;
            }
            // allotments, the works and the rugby pitch
            if (x > 10f && x < 58f && z > -340f && z < -246f) { w[5] = 0.7f + n2 * 0.4f; w[0] = 0.35f * (1f - n2); return; }
            if (x > 138f && x < 266f && z > 145f && z < 338f) { w[5] = 0.5f * n1; w[6] = 0.4f * n2; w[1] = 0.7f; return; }
            if (x > 150f && x < 230f && z > -280f && z < -156f) { w[0] = 1f; w[1] = 0.12f * n2; return; }
            w[0] = 0.75f + 0.3f * n1; w[1] = Mathf.Clamp01(n2 - 0.45f) * 2f + (1f - n1) * 0.35f; w[5] = Mathf.Clamp01(n1 * n2 - 0.42f) * 2f;
        }

        // ------------------------------------------------------------------ the river
        void BuildRiver()
        {
            water = BuildKit.Node(root, "Water", Vector3.zero).transform;
            // the water: two sheets (above and below the weir), UVs in metres, v running downstream
            foreach (bool upper in new[] { true, false })
            {
                var mb = new MB();
                float z0 = upper ? WeirZ - 0.6f : -WorldLayout.Tile * 0.5f, z1 = upper ? WorldLayout.Tile * 0.5f : WeirZ + 1.6f;
                float y = upper ? WaterUp : WaterDown;
                float hw = RiverHalf + (Walled(0f) ? 1.0f : 3f);
                for (float z = z0; z < z1; z += 4f)
                {
                    float za = z, zb = Mathf.Min(z + 4f, z1);
                    float xa = RiverX(za), xb = RiverX(zb);
                    float wa = RiverHalf + (Walled(za) ? 1.2f : 3.5f), wb = RiverHalf + (Walled(zb) ? 1.2f : 3.5f);
                    mb.QuadUV(new Vector3(xa - wa, y, za), new Vector3(xa + wa, y, za), new Vector3(xb + wb, y, zb), new Vector3(xb - wb, y, zb),
                        new Vector2(-wa, -za), new Vector2(wa, -za), new Vector2(wb, -zb), new Vector2(-wb, -zb), Vector3.up);
                    _ = hw;
                }
                var go = Emit(water, upper ? "Water_Upstream" : "Water_Downstream", mb, mats["water"], C.origin, false, false);
                go.GetComponent<MeshRenderer>().receiveShadows = true;
                var flow = go.AddComponent<ZS.RiverFlow>();
                flow.speed = new Vector2(0f, upper ? 0.45f : 0.85f);                  // metres per second downstream
                flow.detailSpeed = new Vector2(0.05f, upper ? 0.3f : 0.6f);
            }
            BuildWeir();
            BuildRiverWalls();
            // mist lying on the water in soft layers
            var mist = BuildKit.Node(water, "Mist", Vector3.zero).transform;
            var mistMb = new MB();
            int cards = 0;
            for (float z = -500f; z < 500f; z += 26f)
            {
                for (int layer = 0; layer < 2; layer++)
                {
                    float zc = z + C.R(-8f, 8f), xc = RiverX(zc) + C.R(-4f, 4f);
                    float y = WaterAt(zc) + 0.35f + layer * C.R(0.7f, 1.4f);
                    float len = C.R(34f, 52f), wid = C.R(24f, 40f);
                    float rot = C.R(-0.25f, 0.25f);
                    var ax = new Vector3(Mathf.Cos(rot), 0, Mathf.Sin(rot)); var az = new Vector3(-Mathf.Sin(rot), 0, Mathf.Cos(rot));
                    var c = new Vector3(xc, y, zc);
                    mistMb.QuadUV(c - ax * wid * 0.5f - az * len * 0.5f, c + ax * wid * 0.5f - az * len * 0.5f, c + ax * wid * 0.5f + az * len * 0.5f, c - ax * wid * 0.5f + az * len * 0.5f,
                        new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), Vector3.up);
                }
                // one mesh per ~200 m of river (mist is overdraw, not draw calls)
                if (++cards % 8 == 0 || z + 26f >= 500f)
                {
                    var mgo = Emit(mist, "MistCards", mistMb, mats["mist"], C.origin, false, false);
                    if (mgo) mgo.GetComponent<MeshRenderer>().receiveShadows = false;
                    mistMb = new MB();
                }
            }
            // boulders below the weir and along the rural banks; shrubs and ferns on the banks
            for (int i = 0; i < 26; i++)
            {
                float z = i < 10 ? WeirZ - C.R(4f, 40f) : C.R(-480f, 480f);
                if (i >= 10 && Walled(z)) continue;
                float side = C.Chance(0.5f) ? -1f : 1f;
                float d = i < 10 ? C.R(-RiverHalf + 2f, RiverHalf - 2f) : side * C.R(RiverHalf - 3f, RiverHalf + 1f);
                float x = RiverX(z) + d;
                Model("rock_07", valley, L(x, WaterAt(z) - C.R(0.3f, 0.9f), z), C.R(0, 360), C.R(0.8f, 2.2f), 1f, new Vector3(C.R(-15, 15), 0, C.R(-15, 15)));
            }
            for (float z = -500f; z < 500f; z += 7f)
                foreach (float side in new[] { -1f, 1f })
                {
                    if (Walled(z) || C.Chance(0.45f)) continue;
                    float x = RiverX(z) + side * C.R(RiverHalf + 4f, RiverHalf + 11f);
                    if (OnRoad(new Vector2(x, z), 2f) || Mathf.Abs(z - FootbridgeZ) < 6f) continue;
                    Model(C.Chance(0.6f) ? "shrub_03" : "fern_02", valley, W(x, z, -0.05f), C.R(0, 360), C.R(0.8f, 2.0f));
                }
        }

        void BuildWeir()
        {
            var stone = new MB(); var foam = new MB();
            float xc = RiverX(WeirZ), hw = RiverHalf + 2.5f;
            // crest sill, then a stepped sloping apron down to the lower pool
            float zTop = WeirZ + 0.8f, zBot = WeirZ - 3.2f;
            stone.Box(new Vector3(xc, WaterUp - 0.55f, zTop + 0.3f), new Vector3(hw * 2f, 1.3f, 1.2f));
            int steps = 4;
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                float y = Mathf.Lerp(WaterUp + 0.05f, WaterDown - 0.15f, t1);
                float za = Mathf.Lerp(zTop, zBot, t0), zb = Mathf.Lerp(zTop, zBot, t1);
                stone.Box(new Vector3(xc, y - 0.6f, (za + zb) * 0.5f), new Vector3(hw * 2f, 1.2f, za - zb));
            }
            Emit(valley, "Weir", stone, mats["stoneBlock"], C.origin, true);
            // white water: over the crest, down the face, and the churn below
            float y0 = WaterUp + 0.06f, y1 = WaterDown + 0.04f;
            foam.QuadUV(new Vector3(xc - hw + 1.5f, y0, zTop), new Vector3(xc + hw - 1.5f, y0, zTop), new Vector3(xc + hw - 1.5f, y1 + 0.1f, zBot), new Vector3(xc - hw + 1.5f, y1 + 0.1f, zBot),
                new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 1.2f), new Vector2(0, 1.2f), Vector3.up);
            for (int k = 0; k < 3; k++)
            {
                float za = zBot - k * 2.5f, zb = zBot - 9f - k * 3f;
                float yy = y1 + 0.02f + k * 0.01f;
                float xa = RiverX(za), xb = RiverX(zb);
                foam.QuadUV(new Vector3(xa - RiverHalf + 1f, yy, za), new Vector3(xa + RiverHalf - 1f, yy, za), new Vector3(xb + RiverHalf - 1f, yy, zb), new Vector3(xb - RiverHalf + 1f, yy, zb),
                    new Vector2(k * 0.33f, 0), new Vector2(5 + k * 0.33f, 0), new Vector2(5 + k * 0.33f, 2.2f), new Vector2(k * 0.33f, 2.2f), Vector3.up);
            }
            var fgo = Emit(water, "WeirFoam", foam, mats["foam"], C.origin, false, false);
            var ff = fgo.AddComponent<ZS.RiverFlow>(); ff.speed = new Vector2(0.03f, 0.25f); ff.detailSpeed = Vector2.zero;
        }

        void BuildRiverWalls()
        {
            var mb = new MB(); var cope = new MB();
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3? pa = null, pb = null;
                for (float z = -170f; z <= 205f; z += 2f)
                {
                    bool skip = Mathf.Abs(z - BridgeZ) < 5f;
                    float x = RiverX(z) + side * (RiverHalf + 0.9f);
                    float bot = WaterAt(z) - 1.4f, top = 0.9f;
                    var a = new Vector3(x, bot, z); var b = new Vector3(x, top, z);
                    if (pa.HasValue && !skip)
                    {
                        var hint = new Vector3(-side, 0, 0);
                        var off = new Vector3(side * 0.55f, 0, 0);
                        mb.Quad(pa.Value, pb.Value, b, a, hint);                                       // river face
                        mb.Quad(pb.Value + off + Vector3.down * (top + 0.2f), pb.Value + off, b + off, b + off + Vector3.down * (top + 0.2f), -hint);   // land face (parapet)
                        cope.Quad(pb.Value - off * 0.15f + Vector3.up * 0.12f, b - off * 0.15f + Vector3.up * 0.12f, b + off * 1.15f + Vector3.up * 0.12f, pb.Value + off * 1.15f + Vector3.up * 0.12f, Vector3.up);
                        cope.Quad(pb.Value - off * 0.15f, b - off * 0.15f, b - off * 0.15f + Vector3.up * 0.12f, pb.Value - off * 0.15f + Vector3.up * 0.12f, hint);
                    }
                    if (skip) { pa = null; pb = null; continue; }
                    pa = a; pb = b;
                }
            }
            Emit(valley, "RiverWalls", mb, mats["stoneBlock"], C.origin, true);
            Emit(valley, "RiverWallCoping", cope, mats["trimStone"], C.origin, true);
        }

        // ------------------------------------------------------------------ arches (bridge and viaduct)
        sealed class Span { public float x0, x1, ySpring, yCrown; }

        static float ArchY(Span s, float x)
        {
            float c = (s.x1 - s.x0) * 0.5f, f = s.yCrown - s.ySpring;
            float R = (c * c + f * f) / (2f * f), cx = (s.x0 + s.x1) * 0.5f, cy = s.yCrown - R;
            return cy + Mathf.Sqrt(Mathf.Max(0f, R * R - (x - cx) * (x - cx)));
        }

        /// <summary>
        /// A masonry bridge in its own frame (x along, y up, z across): faces, the arch soffits and pier sides, the
        /// parapets with coping, the deck surface. deckY = road level, footY = where the masonry goes into the ground.
        /// </summary>
        void Arches(Transform parent, string name, Vector3 framePos, float yaw, float xStart, float xEnd, float hw, List<Span> spans,
            Func<float, float> deckY, Func<float, float> footY, Material face, Material ring, Material deckMat, float parapet = 1.1f)
        {
            var bottom = new List<Vector2>();
            void Foot(float from, float to)
            {
                for (float x = from; x < to - 0.01f; x += 1f) bottom.Add(new Vector2(x, footY(x)));
            }
            float cur = xStart;
            foreach (var s in spans)
            {
                Foot(cur, s.x0);
                bottom.Add(new Vector2(s.x0, footY(s.x0))); bottom.Add(new Vector2(s.x0, s.ySpring));
                int n = Mathf.Max(8, Mathf.CeilToInt((s.x1 - s.x0) / 0.5f));
                for (int i = 1; i < n; i++) { float x = Mathf.Lerp(s.x0, s.x1, i / (float)n); bottom.Add(new Vector2(x, ArchY(s, x))); }
                bottom.Add(new Vector2(s.x1, s.ySpring)); bottom.Add(new Vector2(s.x1, footY(s.x1)));
                cur = s.x1;
            }
            Foot(cur, xEnd);
            bottom.Add(new Vector2(xEnd, footY(xEnd)));
            var body = new MB(); var rings = new MB(); var deck = new MB(); var coping = new MB();
            float pz = hw - 0.5f;
            for (int i = 0; i + 1 < bottom.Count; i++)
            {
                var b0 = bottom[i]; var b1 = bottom[i + 1];
                var seg = b1 - b0;
                var outN = new Vector3(seg.y, -seg.x, 0f);
                body.Quad(new Vector3(b0.x, b0.y, -hw), new Vector3(b0.x, b0.y, hw), new Vector3(b1.x, b1.y, hw), new Vector3(b1.x, b1.y, -hw), outN);
                if (Mathf.Abs(seg.x) < 1e-3f) continue;
                float t0 = deckY(b0.x) + parapet, t1 = deckY(b1.x) + parapet;
                foreach (float s in new[] { -1f, 1f })
                    body.Quad(new Vector3(b0.x, b0.y, s * hw), new Vector3(b0.x, t0, s * hw), new Vector3(b1.x, t1, s * hw), new Vector3(b1.x, b1.y, s * hw), new Vector3(0, 0, s));
            }
            // deck, parapet inner faces, coping
            for (float x = xStart; x < xEnd - 0.01f; x += 1f)
            {
                float x1 = Mathf.Min(x + 1f, xEnd);
                float d0 = deckY(x), d1 = deckY(x1);
                deck.Quad(new Vector3(x, d0 + 0.02f, -pz), new Vector3(x, d0 + 0.02f, pz), new Vector3(x1, d1 + 0.02f, pz), new Vector3(x1, d1 + 0.02f, -pz), Vector3.up);
                foreach (float s in new[] { -1f, 1f })
                {
                    body.Quad(new Vector3(x, d0, s * pz), new Vector3(x, d0 + parapet, s * pz), new Vector3(x1, d1 + parapet, s * pz), new Vector3(x1, d1, s * pz), new Vector3(0, 0, -s));
                    float zi = s * (pz - 0.06f), zo = s * (hw + 0.06f);
                    coping.Quad(new Vector3(x, d0 + parapet + 0.12f, zi), new Vector3(x, d0 + parapet + 0.12f, zo), new Vector3(x1, d1 + parapet + 0.12f, zo), new Vector3(x1, d1 + parapet + 0.12f, zi), Vector3.up);
                    coping.Quad(new Vector3(x, d0 + parapet, zo), new Vector3(x, d0 + parapet + 0.12f, zo), new Vector3(x1, d1 + parapet + 0.12f, zo), new Vector3(x1, d1 + parapet, zo), new Vector3(0, 0, s));
                    coping.Quad(new Vector3(x, d0 + parapet, zi), new Vector3(x, d0 + parapet + 0.12f, zi), new Vector3(x1, d1 + parapet + 0.12f, zi), new Vector3(x1, d1 + parapet, zi), new Vector3(0, 0, -s));
                }
            }
            // ends of the parapets
            foreach (float xe in new[] { xStart, xEnd })
                foreach (float s in new[] { -1f, 1f })
                {
                    float d = deckY(xe);
                    body.Quad(new Vector3(xe, d, s * pz), new Vector3(xe, d + parapet, s * pz), new Vector3(xe, d + parapet, s * hw), new Vector3(xe, d, s * hw), new Vector3(xe < (xStart + xEnd) * 0.5f ? -1 : 1, 0, 0));
                }
            // voussoir rings on both faces
            foreach (var s in spans)
            {
                float c = (s.x1 - s.x0) * 0.5f, f = s.yCrown - s.ySpring;
                float R = (c * c + f * f) / (2f * f), cx = (s.x0 + s.x1) * 0.5f, cy = s.yCrown - R;
                float a0 = Mathf.Atan2(s.ySpring - cy, s.x1 - cx), a1 = Mathf.PI - a0;
                int n = 24;
                for (int i = 0; i < n; i++)
                {
                    float u0 = Mathf.Lerp(a0, a1, i / (float)n), u1 = Mathf.Lerp(a0, a1, (i + 1) / (float)n);
                    var d0 = new Vector2(Mathf.Cos(u0), Mathf.Sin(u0)); var d1 = new Vector2(Mathf.Cos(u1), Mathf.Sin(u1));
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float z = side * (hw + 0.05f);
                        var p0 = new Vector3(cx + d0.x * R, cy + d0.y * R, z); var p1 = new Vector3(cx + d1.x * R, cy + d1.y * R, z);
                        var q0 = new Vector3(cx + d0.x * (R + 0.65f), cy + d0.y * (R + 0.65f), z); var q1 = new Vector3(cx + d1.x * (R + 0.65f), cy + d1.y * (R + 0.65f), z);
                        rings.Quad(p0, p1, q1, q0, new Vector3(0, 0, side));
                        rings.Quad(p0, p1, p1 - new Vector3(0, 0, side * 0.07f), p0 - new Vector3(0, 0, side * 0.07f), -new Vector3((d0.x + d1.x), (d0.y + d1.y), 0));
                    }
                }
            }
            var node = BuildKit.Node(parent, name, Vector3.zero).transform;
            node.position = framePos; node.rotation = Quaternion.Euler(0, yaw, 0);
            Emit(node, "Masonry", body, face, Vector3.zero, true);
            Emit(node, "Voussoirs", rings, ring, Vector3.zero, false);
            Emit(node, "Deck", deck, deckMat, Vector3.zero, true);
            Emit(node, "Coping", coping, mats["trimStone"], Vector3.zero, true);
        }

        // ------------------------------------------------------------------ Yr Hen Bont: the stone road bridge
        const float BridgeX0 = 66f, BridgeX1 = 146f;

        void BuildStoneBridge()
        {
            float rx = RiverX(BridgeZ);
            float xA = rx - RiverHalf - 2.6f, xB = rx + RiverHalf + 2.6f;
            float pier = 2.2f, span = (xB - xA - pier * 2f) / 3f;
            var spans = new List<Span>();
            for (int i = 0; i < 3; i++)
            {
                float x0 = xA + i * (span + pier);
                spans.Add(new Span { x0 = x0, x1 = x0 + span, ySpring = WaterUp + 0.3f, yCrown = 2.0f });
            }
            float hump(float x)
            {
                if (x < xA) return Mathf.Lerp(0.05f, 2.45f, S01((x - BridgeX0) / (xA - BridgeX0)));
                if (x > xB) return Mathf.Lerp(2.45f, 0.05f, S01((x - xB) / (BridgeX1 - xB)));
                float k = (x - rx) / ((xB - xA) * 0.5f);
                return 2.45f + 0.85f * (1f - k * k);
            }
            float foot(float x) => (x < xA || x > xB) ? GroundAt(x, BridgeZ) - 0.6f : WaterUp - 2.6f;
            Arches(valley, "YrHenBont", L(0, 0, BridgeZ), 0f, BridgeX0, BridgeX1, 3.9f, spans, hump, foot, mats["stoneBlock"], mats["trimStone"], mats["asphalt"], 1.05f);
            // cutwaters on the two piers, upstream and downstream
            var cw = new MB();
            foreach (var s in new[] { spans[0], spans[1] })
            {
                float px = s.x1 + pier * 0.5f;
                foreach (float side in new[] { -1f, 1f })
                {
                    float z0 = side * 3.9f, tip = side * 6.0f, yb = WaterUp - 2.6f, yt = WaterUp + 1.9f;
                    var l0 = new Vector3(px - pier * 0.5f, yb, z0); var r0 = new Vector3(px + pier * 0.5f, yb, z0); var t0 = new Vector3(px, yb, tip);
                    var l1 = new Vector3(px - pier * 0.5f, yt, z0); var r1 = new Vector3(px + pier * 0.5f, yt, z0); var t1 = new Vector3(px, yt, tip);
                    cw.Quad(l0, l1, t1, t0, new Vector3(-1, 0, side));
                    cw.Quad(r0, r1, t1, t0, new Vector3(1, 0, side));
                    var apex = new Vector3(px, yt + 1.1f, z0);
                    cw.Tri(l1, t1, apex, new Vector3(-1, 1, side));
                    cw.Tri(r1, t1, apex, new Vector3(1, 1, side));
                }
            }
            Emit(valley, "Cutwaters", cw, mats["stoneBlock"], L(0, 0, BridgeZ), true);
            // a cast plaque on the parapet
            var pl = Sign("BridgePlaque", "PONT YR ALCAN", new Color(0.12f, 0.13f, 0.14f), new Color(0.75f, 0.7f, 0.58f), 2.2f, true, "1826");
            var pn = BuildKit.Node(valley, "BridgePlaque", Vector3.zero).transform;
            pn.position = L(rx, hump(rx) + 0.65f, BridgeZ - 3.38f); pn.rotation = Quaternion.identity;
            SignBoard(pn, Vector3.zero, 0.9f, 0.4f, pl, mats["ironDark"], 0.03f);
        }

        // ------------------------------------------------------------------ the steel footbridge
        void BuildFootbridge()
        {
            float rx = RiverX(FootbridgeZ), x0 = rx - 27f, x1 = rx + 27f, deck = 1.4f, hw = 1.15f;
            var steel = new MB(); var planks = new MB(); var conc = new MB();
            float len = x1 - x0;
            int bays = 18; float bay = len / bays;
            foreach (float s in new[] { -1f, 1f })
            {
                float z = s * hw;
                steel.Box(new Vector3((x0 + x1) * 0.5f, deck - 0.15f, z), new Vector3(len, 0.3f, 0.22f));
                steel.Box(new Vector3((x0 + x1) * 0.5f, deck + 1.95f, z), new Vector3(len - bay, 0.22f, 0.22f));
            }
            var node = BuildKit.Node(valley, "Footbridge", Vector3.zero).transform;
            node.position = L(0, 0, FootbridgeZ);
            Emit(node, "Chords", steel, mats["steelGreen"], Vector3.zero, true);
            for (int i = 0; i < bays; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    float xa = x0 + i * bay, xb = xa + bay;
                    bool up = i % 2 == 0;
                    var a = new Vector3(xa + (up ? 0f : bay * 0.5f), up ? deck : deck + 1.95f, s * hw);
                    var b = new Vector3(xa + (up ? bay * 0.5f : bay), up ? deck + 1.95f : deck, s * hw);
                    var mid = (a + b) * 0.5f; var dir = b - a;
                    float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    Part(node, "Diagonal", Box(new Vector3(dir.magnitude, 0.14f, 0.14f)), mats["steelGreen"], mid, new Vector3(0, 0, ang));
                    if (i % 3 == 0) Part(node, "CrossBeam", Box(new Vector3(0.18f, 0.18f, hw * 2f + 0.2f)), mats["steelGreen"], new Vector3(xa, deck - 0.2f, 0));
                }
            for (float x = x0; x < x1; x += 0.25f)
                planks.Box(new Vector3(x + 0.12f, deck + 0.04f, 0), new Vector3(0.23f, 0.06f, hw * 2f - 0.1f));
            Emit(node, "Planks", planks, mats["planks"], Vector3.zero, true);
            // concrete abutments with short ramps up from the banks
            foreach (float e in new[] { -1f, 1f })
            {
                float xe = e < 0 ? x0 : x1;
                float g = GroundAt(xe, FootbridgeZ);
                conc.Box(new Vector3(xe - e * 1.2f, (g + deck) * 0.5f - 0.6f, 0), new Vector3(2.6f, deck - g + 1.2f, hw * 2f + 0.6f));
                var r = new MB();
                float gr = GroundAt(xe + e * 8f, FootbridgeZ);
                r.Quad(new Vector3(xe, deck + 0.06f, -hw), new Vector3(xe, deck + 0.06f, hw), new Vector3(xe + e * 8f, gr + 0.05f, hw), new Vector3(xe + e * 8f, gr + 0.05f, -hw), Vector3.up);
                foreach (float s in new[] { -1f, 1f })
                    r.Quad(new Vector3(xe, deck + 0.06f, s * hw), new Vector3(xe, gr - 0.5f, s * hw), new Vector3(xe + e * 8f, gr - 0.5f, s * hw), new Vector3(xe + e * 8f, gr + 0.05f, s * hw), new Vector3(0, 0, s));
                Emit(node, "Ramp", r, mats["concrete"], Vector3.zero, true);
            }
            Emit(node, "Abutments", conc, mats["concrete"], Vector3.zero, true);
        }

        // ------------------------------------------------------------------ the old railway: cycle path and viaduct
        void BuildRailwayAndViaduct()
        {
            var path = new MB(); var fence = new MB();
            float vz0 = CwmZ - ViaductHalf - 4f, vz1 = CwmZ + ViaductHalf + 4f;
            for (float z = -WorldLayout.Tile * 0.5f + 60f; z < WorldLayout.Tile * 0.5f - 60f; z += 3f)
            {
                if (z + 3f > vz0 && z < vz1) continue;
                float y = RailY + 0.06f;
                path.Quad(new Vector3(RailX - 1.7f, y, z), new Vector3(RailX + 1.7f, y, z), new Vector3(RailX + 1.7f, y, z + 3f), new Vector3(RailX - 1.7f, y, z + 3f), Vector3.up);
                // post and wire fence on the downhill side
                if (((int)(z / 3f)) % 1 == 0)
                {
                    fence.Box(new Vector3(RailX - 3.6f, RailY + 0.55f, z), new Vector3(0.1f, 1.1f, 0.1f));
                    fence.Box(new Vector3(RailX - 3.6f, RailY + 0.95f, z + 1.5f), new Vector3(0.015f, 0.015f, 3f));
                    fence.Box(new Vector3(RailX - 3.6f, RailY + 0.6f, z + 1.5f), new Vector3(0.015f, 0.015f, 3f));
                }
            }
            Emit(statics, "CyclePath", path, mats["gravel"], C.origin, true);
            Emit(statics, "PathFence", fence, mats["planks"], C.origin, true);
            var spans = new List<Span>();
            const int n = 6; const float spanL = 10f, pier = 2.4f;
            float start = CwmZ - (n * spanL + (n - 1) * pier) * 0.5f;
            float deck = RailY + 0.4f, spring = deck - 1.7f - spanL * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float a = start + i * (spanL + pier);
                spans.Add(new Span { x0 = a, x1 = a + spanL, ySpring = spring, yCrown = spring + spanL * 0.5f });
            }
            Arches(valley, "Viaduct", L(RailX, 0, 0), -90f, vz0, vz1, 3.2f, spans, x => deck, x => Mathf.Min(GroundAt(RailX, x), spring) - 1.5f, mats["stoneWorks"], mats["stoneDark"], mats["gravel"], 1.0f);
            var sg = Sign("CyclePath", "Llwybr y Cwm", new Color(0.12f, 0.25f, 0.45f), new Color(0.92f, 0.92f, 0.9f), 2.4f, true, "Valley cycle path - Morriston 3");
            var post = BuildKit.Node(statics, "CycleSign", Vector3.zero).transform;
            post.position = L(RailX - 2.6f, RailY, vz0 - 6f); post.rotation = Quaternion.Euler(0, 180, 0);
            Part(post, "Post", Box(new Vector3(0.09f, 2.4f, 0.09f)), mats["galvanised"], new Vector3(0, 1.2f, 0));
            SignBoard(post, new Vector3(0, 2.0f, 0.06f), 1.2f, 0.5f, sg, mats["galvanised"], 0.03f);
            for (int i = 0; i < 4; i++)
            {
                float z = -300f + i * 190f;
                if (z > vz0 - 10 && z < vz1 + 10) continue;
                Model("painted_wooden_bench", statics, L(RailX + 2.6f, RailY + 0.05f, z), -90f, 0.85f);
            }
        }

        // ------------------------------------------------------------------ Gwaith Alcan: the tinplate works ruins
        Vector3 chimneyTop;

        void BuildWorks()
        {
            var works = BuildKit.Node(valley, "TinplateWorks", Vector3.zero).transform;
            // the hot mill: a long roofless brick hall with tall arched openings and broken wall tops
            RuinHall(works, new Vector2(176f, 222f), 18f, 56f, 9f, mats["brick"], true);
            // the tinning house, stone, lower
            RuinHall(works, new Vector2(232f, 205f), 14f, 22f, 6.5f, mats["stoneWorks"], false);
            // the boiler house by the chimney
            RuinHall(works, new Vector2(214f, 292f), 12f, 14f, 7f, mats["brick"], false);
            // the chimney: square stone plinth, round brick shaft with yellow bands, a corbelled cap
            var ch = BuildKit.Node(works, "Chimney", Vector3.zero).transform;
            var bp = W(234f, 284f, 0f);
            ch.position = bp;
            var plinth = new MB(); plinth.Box(new Vector3(0, 3f, 0), new Vector3(6.4f, 7f, 6.4f));
            plinth.Box(new Vector3(0, 6.7f, 0), new Vector3(6.9f, 0.5f, 6.9f));
            Emit(ch, "Plinth", plinth, mats["stoneWorks"], Vector3.zero, true);
            var shaft = new MB(); var bands = new MB();
            float h0 = 6.9f, top = 47f, r0 = 2.6f, r1 = 1.5f;
            int nb = 5;
            float segH = (top - h0) / nb;
            for (int i = 0; i < nb; i++)
            {
                float ya = h0 + i * segH, yb = ya + segH;
                float ra = Mathf.Lerp(r0, r1, (ya - h0) / (top - h0)), rb = Mathf.Lerp(r0, r1, (yb - h0) / (top - h0));
                shaft.Tube(new Vector3(0, ya, 0), ra, rb, segH - 0.9f, 28, false);
                bands.Tube(new Vector3(0, yb - 0.9f, 0), rb + 0.03f, rb + 0.02f, 0.9f, 28, false);
            }
            bands.Tube(new Vector3(0, top, 0), r1 + 0.05f, r1 + 0.45f, 0.6f, 28, false);
            bands.Tube(new Vector3(0, top + 0.6f, 0), r1 + 0.45f, r1 + 0.35f, 0.8f, 28, true);
            Emit(ch, "Shaft", shaft, mats["brickRed"], Vector3.zero, false);
            Emit(ch, "Bands", bands, mats["brickYellow"], Vector3.zero, false);
            ch.gameObject.AddComponent<CapsuleCollider>().height = top;
            var cap = ch.GetComponent<CapsuleCollider>(); cap.radius = r0; cap.center = new Vector3(0, top * 0.5f, 0);
            chimneyTop = bp + Vector3.up * top;
            // the works office by the gate: intact, enterable, with the company's ghost sign on the gable
            var off = KitRoot("Works_Office", new Vector2(222f, 168f), -90f, 10f, 8f, valley);
            var front = new List<Opening> { Opening.Door(5f, 1.2f, 2.3f), Opening.Window(2f), Opening.Window(8f) };
            Shell(off, 10f, 8f, 3f, ToonWall, front, new List<Opening> { Opening.Window(5f) }, new List<Opening> { Opening.Window(4f) }, new List<Opening> { Opening.Window(4f) }, ToonTrim, new Color(0.4f, 0.32f, 0.24f), 0.3f);
            Solid(off, "UpperFloor", new Vector3(0, 3.1f + 1.4f, 0), new Vector3(10f, 2.8f, 8f), ToonWall, 0.03f);
            kitStyle[off] = new KitStyle { wall = mats["stoneWorks"], trim = mats["brickYellow"], stack = mats["brick"], roof = mats["slate"] };
            Roof(off, 10f, 8f, 5.9f, 2.2f, 0.3f, mats["slate"], mats["stoneWorks"], mats["stoneWorks"], false);
            var ghost = Sign("WorksGhost", "PONT-YR-ALCAN TINPLATE Co.", new Color(0.38f, 0.34f, 0.3f), new Color(0.78f, 0.74f, 0.64f), 7.4f / 1.2f, false, "Est. 1872 - Steel & Tinplate");
            var gn = BuildKit.Node(off, "GhostSign", new Vector3(5.02f, 4.3f, 0), 90f).transform;
            SignBoard(gn, Vector3.zero, 7.4f, 1.2f, ghost, mats["stoneWorks"], 0.01f);
            var fur = UrbanKit.Furniture(off);
            for (int i = 0; i < 2; i++)
            {
                var desk = Table(fur, new Vector3(-2.5f + i * 4f, 0.07f, 0.5f), C.R(-10, 10), new Vector3(1.5f, 0.78f, 0.8f), new Color(0.3f, 0.22f, 0.15f));
                LootPoint(B, desk.transform, new Vector3(0, 0.85f, 0), "lt_hardware", 0.5f);
            }
            var files = Cabinet(fur, new Vector3(4.2f, 0.07f, -3.3f), 0, new Vector3(0.6f, 1.3f, 0.6f), new Color(0.45f, 0.47f, 0.45f));
            Container(B, files, "lt_hardware", "Works Locker", 1, 3, null, 0.15f);
            // yard clutter: rusted rolls, stacks of plate, rubble, rails, a skip
            for (int i = 0; i < 6; i++)
            {
                var p = W(C.R(190f, 250f), C.R(240f, 270f), 0.6f);
                var roll = new MB(); roll.Tube(new Vector3(0, -1.4f, 0), 0.55f, 0.55f, 2.8f, 18, true);
                var rg = Emit(works, "Roll", roll, mats["rust"], p, false);
                rg.transform.rotation = Quaternion.Euler(90, C.R(0, 180), 0);
                rg.AddComponent<CapsuleCollider>().radius = 0.55f;
                rg.GetComponent<CapsuleCollider>().height = 2.8f;
            }
            for (int i = 0; i < 5; i++)
            {
                var c = W(C.R(200f, 255f), C.R(175f, 195f), 0f);
                var stack = new MB();
                int layers = C.Ri(3, 9);
                for (int k = 0; k < layers; k++) stack.Box(new Vector3(C.R(-0.05f, 0.05f), 0.05f + k * 0.1f, C.R(-0.05f, 0.05f)), new Vector3(1.4f, 0.08f, 1.0f));
                var sg = Emit(works, "PlateStack", stack, mats["rust"], c, true);
                sg.transform.rotation = Quaternion.Euler(0, C.R(0, 90), 0);
            }
            for (int i = 0; i < 10; i++) KitProp("Rubble_Pile", W(C.R(160f, 255f), C.R(170f, 320f), 0f), C.R(0, 360));
            var rails = new MB();
            foreach (float off2 in new[] { -0.72f, 0.72f })
                for (float z = 150f; z < 330f; z += 3f)
                    rails.Box(new Vector3(150f + off2, GroundAt(150f, z) + 0.06f, z + 1.5f), new Vector3(0.08f, 0.12f, 3.02f));
            for (float z = 150f; z < 330f; z += 0.8f) rails.Box(new Vector3(150f, GroundAt(150f, z) + 0.02f, z), new Vector3(2.4f, 0.1f, 0.22f));
            Emit(works, "Sidings", rails, mats["rust"], C.origin, false);
            KitProp("Skip", W(208f, 182f, 0f), 30f);
            Collide(Model("covered_car", works, W(244f, 178f), 32f, 1.45f));
            for (int i = 0; i < 4; i++) Model("old_tyre", works, W(214f + i * 1.3f, 190f + C.R(-0.6f, 0.6f)), C.R(0, 360));
            KitProp("Fence_Heras", W(196f, 147f, 0f), 90f);
            KitProp("Fence_Heras", W(204f, 147f, 0f), 85f);
            var danger = Sign("Danger", "DANGER - UNSAFE STRUCTURE", new Color(0.85f, 0.75f, 0.12f), new Color(0.08f, 0.08f, 0.08f), 2.6f, true, "PERYGL - KEEP OUT");
            var dn = BuildKit.Node(works, "DangerSign", Vector3.zero).transform;
            dn.position = W(188f, 150f, 0f); dn.rotation = Quaternion.Euler(0, 180, 0);
            Part(dn, "Post", Box(new Vector3(0.08f, 1.8f, 0.08f)), mats["galvanised"], new Vector3(0, 0.9f, 0));
            SignBoard(dn, new Vector3(0, 1.5f, 0.05f), 1.2f, 0.46f, danger, mats["galvanised"], 0.02f);
        }

        /// <summary>A roofless ruin: brick/stone walls of piers and arched openings, broken tops, a few trusses
        /// and roof sheets left, rubble at the foot. Long axis along z.</summary>
        void RuinHall(Transform parent, Vector2 c, float w, float d, float h, Material wall, bool trusses)
        {
            var node = BuildKit.Node(parent, "Ruin", Vector3.zero).transform;
            node.position = W(c.x, c.y, 0f);
            var mb = new MB();
            float hw = w * 0.5f, hd = d * 0.5f, t = 0.6f;
            void Run(Vector3 a, Vector3 b, Vector3 outward)
            {
                var dir = b - a; float len = dir.magnitude; dir /= len;
                int bays = Mathf.Max(1, Mathf.RoundToInt(len / 6f));
                float bay = len / bays;
                for (int i = 0; i < bays; i++)
                {
                    float collapse = Mathf.PerlinNoise(c.x * 0.1f + i * 0.37f, c.y * 0.1f + outward.x * 3f + outward.z * 7f);
                    float topY = h * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(collapse * 1.8f - 0.3f));
                    var p0 = a + dir * (i * bay); var p1 = a + dir * ((i + 1) * bay);
                    float pierW = Mathf.Min(2.6f, bay * 0.45f), open = bay - pierW;
                    // pier
                    var pc = p0 + dir * (pierW * 0.5f);
                    mb.Box(pc + Vector3.up * topY * 0.5f, Abs(dir * pierW + outward * t) + Vector3.up * topY);
                    // tall window opening: a sill wall, the arch head and the wall above it (if the wall still stands that high)
                    var oc = p0 + dir * (pierW + open * 0.5f);
                    mb.Box(oc + Vector3.up * 0.75f, Abs(dir * open + outward * t) + Vector3.up * 1.5f);
                    float headY = Mathf.Min(topY, h * 0.62f);
                    if (topY > h * 0.62f)
                    {
                        mb.Box(oc + Vector3.up * (headY + (topY - headY) * 0.5f), Abs(dir * open + outward * t) + Vector3.up * (topY - headY));
                        // segmental arch head: three stepped courses
                        for (int k = 0; k < 3; k++)
                        {
                            float wk = open * (0.34f - k * 0.11f);
                            mb.Box(oc + Vector3.up * (headY - 0.25f - k * 0.3f) + dir * (open * 0.5f - wk * 0.5f), Abs(dir * wk + outward * t) + Vector3.up * 0.3f);
                            mb.Box(oc + Vector3.up * (headY - 0.25f - k * 0.3f) - dir * (open * 0.5f - wk * 0.5f), Abs(dir * wk + outward * t) + Vector3.up * 0.3f);
                        }
                    }
                    if (i == bays - 1)
                    {
                        var ec = p1 - dir * 0.3f;
                        mb.Box(ec + Vector3.up * topY * 0.5f, Abs(dir * 0.6f + outward * t) + Vector3.up * topY);
                    }
                    if (collapse < 0.42f) KitProp("Rubble_Pile", node.TransformPoint(oc + outward * 1.2f), C.R(0, 360));
                }
            }
            Run(new Vector3(-hw, 0, -hd), new Vector3(-hw, 0, hd), Vector3.right);
            Run(new Vector3(hw, 0, -hd), new Vector3(hw, 0, hd), Vector3.right);
            Run(new Vector3(-hw, 0, hd), new Vector3(hw, 0, hd), Vector3.forward);
            Run(new Vector3(-hw, 0, -hd), new Vector3(hw, 0, -hd), Vector3.forward);
            Emit(node, "RuinWalls", mb, wall, Vector3.zero, true);
            var floor = new MB(); floor.Box(new Vector3(0, 0.02f, 0), new Vector3(w - 0.4f, 0.1f, d - 0.4f), 8);
            Emit(node, "RuinFloor", floor, mats["flags"], Vector3.zero, true);
            if (!trusses) return;
            var steel = new MB(); var sheets = new MB();
            for (float z = -hd + 6f; z < hd - 3f; z += 6f)
            {
                if (Mathf.PerlinNoise(z * 0.2f, c.x) < 0.35f) continue;
                float rise = 3.2f;
                foreach (float s in new[] { -1f, 1f })
                {
                    var a = new Vector3(s * hw, h - 0.2f, z); var b = new Vector3(0, h + rise, z);
                    var mid = (a + b) * 0.5f; var dir = b - a;
                    var go = Part(node, "Rafter", Box(new Vector3(dir.magnitude, 0.25f, 0.18f)), mats["rust"], mid, new Vector3(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg));
                    _ = go;
                }
                Part(node, "Tie", Box(new Vector3(w, 0.16f, 0.14f)), mats["rust"], new Vector3(0, h - 0.2f, z));
                if (z > hd - 20f)
                    for (float s2 = -1f; s2 <= 1f; s2 += 2f)
                    {
                        float ang = Mathf.Atan2(rise, hw) * Mathf.Rad2Deg;
                        var sh = Part(node, "RoofSheet", Box(new Vector3(hw + 0.4f, 0.04f, 5.6f)), mats["corrugatedRust"], new Vector3(s2 * hw * 0.5f, h + rise * 0.5f + 0.12f, z - 3f), new Vector3(0, 0, -s2 * ang + C.R(-4f, 4f)));
                        sh.layer = ZS.Layers.IgnoreRaycast;
                    }
            }
            // fallen sheets inside
            for (int i = 0; i < 5; i++)
                Part(node, "FallenSheet", Box(new Vector3(2.2f, 0.03f, 0.9f)), mats["corrugatedRust"], new Vector3(C.R(-hw + 2f, hw - 2f), 0.15f + i * 0.02f, C.R(-hd + 3f, hd - 3f)), new Vector3(C.R(-8, 8), C.R(0, 180), C.R(-12, 12)));
            _ = steel; _ = sheets;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        // ------------------------------------------------------------------ Pont-yr-Alcan RFC
        void BuildRugbyClub()
        {
            var club = BuildKit.Node(valley, "RugbyClub", Vector3.zero).transform;
            var lines = new MB();
            float x0 = 155f, x1 = 225f, tryS = -268f, tryN = -168f;
            void LineZ(float z, float a, float b, bool dashed = false)
            {
                for (float x = a; x < b; x += dashed ? 4f : (b - a))
                {
                    float e = dashed ? Mathf.Min(x + 2f, b) : b;
                    lines.Quad(new Vector3(x, GroundAt(x, z) + 0.03f, z - 0.05f), new Vector3(e, GroundAt(e, z) + 0.03f, z - 0.05f), new Vector3(e, GroundAt(e, z) + 0.03f, z + 0.05f), new Vector3(x, GroundAt(x, z) + 0.03f, z + 0.05f), Vector3.up);
                }
            }
            void LineX(float x, float a, float b)
            {
                for (float z = a; z < b; z += 10f)
                {
                    float e = Mathf.Min(z + 10f, b);
                    lines.Quad(new Vector3(x - 0.05f, GroundAt(x, z) + 0.03f, z), new Vector3(x + 0.05f, GroundAt(x, z) + 0.03f, z), new Vector3(x + 0.05f, GroundAt(x, e) + 0.03f, e), new Vector3(x - 0.05f, GroundAt(x, e) + 0.03f, e), Vector3.up);
                }
            }
            LineX(x0, tryS - 8f, tryN + 8f); LineX(x1, tryS - 8f, tryN + 8f);
            foreach (float z in new[] { tryS - 8f, tryS, tryS + 22f, -218f, tryN - 22f, tryN, tryN + 8f }) LineZ(z, x0, x1);
            foreach (float z in new[] { -228f, -208f }) LineZ(z, x0, x1, true);
            Emit(club, "PitchLines", lines, mats["pitchLine"], C.origin, false, false);
            // H posts at both try lines
            foreach (float z in new[] { tryS, tryN })
            {
                var g = BuildKit.Node(club, "Posts", Vector3.zero).transform; g.position = W(190f, z, 0f);
                foreach (float s in new[] { -2.8f, 2.8f })
                {
                    var post = new MB(); post.Tube(new Vector3(s, 0, 0), 0.08f, 0.06f, 12f, 10, true);
                    Emit(g, "Upright", post, mats["whitePaint"], Vector3.zero, false);
                    Block(g, "Pad", new Vector3(s, 1f, 0), new Vector3(0.45f, 2f, 0.45f), mats["paint1"]);
                }
                Part(g, "Crossbar", Box(new Vector3(5.6f, 0.12f, 0.12f)), mats["whitePaint"], new Vector3(0, 3f, 0));
            }
            // floodlights: four galvanised columns with dead lamp heads; one has come down across the in-goal
            int k = 0;
            foreach (var (fx, fz) in new[] { (x0 - 6f, tryS + 10f), (x1 + 6f, tryS + 10f), (x0 - 6f, tryN - 10f), (x1 + 6f, tryN - 10f) })
            {
                var fl = BuildKit.Node(club, "Floodlight", Vector3.zero).transform;
                fl.position = W(fx, fz, 0f);
                bool fallen = k++ == 3;
                var col = new MB(); col.Tube(Vector3.zero, 0.32f, 0.18f, 18f, 12, true);
                var head = new MB();
                for (int i = 0; i < 4; i++) head.Box(new Vector3(-1.2f + i * 0.8f, 18.2f, 0.3f), new Vector3(0.7f, 0.55f, 0.35f));
                head.Box(new Vector3(0, 17.8f, 0), new Vector3(3.4f, 0.12f, 0.12f));
                var cg = Emit(fl, "Column", col, mats["galvanised"], Vector3.zero, false);
                var hg = Emit(fl, "LampHead", head, mats["ironDark"], Vector3.zero, false);
                fl.rotation = Quaternion.Euler(0, fx < 190f ? 90f : -90f, 0);
                if (fallen) fl.rotation = Quaternion.Euler(0, 200f, 0) * Quaternion.Euler(84f, 0, 0);
                fl.gameObject.AddComponent<CapsuleCollider>().height = 18f;
                var cc = fl.GetComponent<CapsuleCollider>(); cc.radius = 0.35f; cc.center = new Vector3(0, 9f, 0);
                _ = cg; _ = hg;
            }
            // the stand along the west touchline
            var stand = BuildKit.Node(club, "Stand", Vector3.zero).transform;
            stand.position = W(146f, -218f, 0f); stand.rotation = Quaternion.Euler(0, 90f, 0);
            var steps = new MB();
            for (int i = 0; i < 4; i++) steps.Box(new Vector3(0, 0.25f + i * 0.45f, -i * 0.8f), new Vector3(30f, 0.5f + i * 0.9f, 0.8f));
            Emit(stand, "Terrace", steps, mats["concrete"], Vector3.zero, true);
            for (int i = 0; i < 4; i++)
                Part(stand, "Bench", Box(new Vector3(29f, 0.06f, 0.35f)), mats["paint1"], new Vector3(0, 0.95f + i * 0.45f * 1f + i * 0.45f, -i * 0.8f - 0.1f));
            var roofMb = new MB(); roofMb.Box(new Vector3(0, 5.4f, -1.6f), new Vector3(31f, 0.08f, 5f));
            Emit(stand, "StandRoof", roofMb, mats["corrugated"], Vector3.zero, false).transform.localRotation = Quaternion.Euler(-6f, 0, 0);
            for (int i = 0; i < 6; i++) Part(stand, "Post", Box(new Vector3(0.16f, 5.3f, 0.16f)), mats["steelGreen"], new Vector3(-15f + i * 6f, 2.65f, -3.6f));
            // the clubhouse
            float w = 24f, d = 10f, h = 3.3f;
            var ch = KitRoot("RFC_Clubhouse", new Vector2(190f, -147f), 180f, w, d, valley);
            var front = new List<Opening> { Opening.Door(6f, 1.6f, 2.3f), Opening.Window(10f, 2.4f, 1.3f, 0.9f), Opening.Window(14f, 2.4f, 1.3f, 0.9f), Opening.Window(18f, 2.4f, 1.3f, 0.9f), Opening.Door(21.5f, 1.2f, 2.2f) };
            var back = new List<Opening> { Opening.Door(4f, 1.2f), Opening.Window(12f), Opening.Window(18f) };
            Shell(ch, w, d, h, ToonWall, front, back, new List<Opening> { Opening.Window(5f) }, new List<Opening>(), ToonTrim, new Color(0.45f, 0.38f, 0.3f), 0.3f);
            kitStyle[ch] = new KitStyle { wall = mats["render5"], trim = mats["trimWhite"], stack = mats["brick"], roof = mats["slate"] };
            Roof(ch, w, d, h + 0.1f, 1.6f, 0.4f, mats["slateDark"], mats["render5"], mats["render5"], false);
            var f = BuildKit.Node(ch, "Facade", new Vector3(0, 0, d * 0.5f)).transform;
            var cs = Sign("RFC", "PONT-YR-ALCAN RFC", new Color(0.42f, 0.1f, 0.1f), new Color(0.95f, 0.92f, 0.85f), 9f / 0.8f, true, "Clwb Rygbi - Est. 1888");
            SignBoard(f, new Vector3(-2f, h - 0.1f, 0.15f), 9f, 0.8f, cs, mats["paint1"]);
            var fur = UrbanKit.Furniture(ch);
            Counter(fur, new Vector3(4f, 0.07f, -2.5f), 0, 5f, new Color(0.35f, 0.12f, 0.1f), new Color(0.2f, 0.2f, 0.22f), B, "lt_kitchen", "Club Bar");
            for (int i = 0; i < 6; i++)
            {
                var locker = Cabinet(fur, new Vector3(-w * 0.5f + 0.8f + i * 0.55f, 0.07f, -d * 0.5f + 0.4f), 0, new Vector3(0.5f, 1.9f, 0.5f), new Color(0.42f, 0.1f, 0.1f));
                locker.name = "Locker";
                Container(B, locker, i % 2 == 0 ? "lt_house" : "lt_clinic", "Changing Room Locker", 0, 2, null, 0.3f);
            }
            var trophy = Cabinet(fur, new Vector3(w * 0.5f - 0.6f, 0.07f, 1f), -90, new Vector3(1.8f, 1.9f, 0.5f), new Color(0.3f, 0.2f, 0.12f));
            Container(B, trophy, "lt_store", "Trophy Cabinet", 0, 2, null, 0.4f);
            for (int i = 0; i < 4; i++)
            {
                var tb = Model("round_wooden_table_02", fur, ch.TransformPoint(new Vector3(-2f + i * 2.4f, 0.07f, 1.6f)), C.R(0, 90), 0.74f);
                Collide(tb);
                Model("plastic_monobloc_chair_01", fur, ch.TransformPoint(new Vector3(-2f + i * 2.4f + 0.8f, 0.07f, 1.6f)), C.R(0, 360), 0.8f);
            }
            LootPoint(B, ch, new Vector3(0f, 0.12f, 0f), "lt_kitchen", 0.5f);
            DoorLane(ch, -w * 0.5f + 6f, d * 0.5f);
        }

        // ------------------------------------------------------------------ allotments
        void BuildAllotments()
        {
            var al = BuildKit.Node(valley, "Allotments", Vector3.zero).transform;
            float x0 = 12f, x1 = 57f, z0 = -338f, z1 = -248f;
            var fence = new MB();
            void FenceLine(Vector2 a, Vector2 b)
            {
                float len = (b - a).magnitude; var dir = (b - a) / len;
                for (float s = 0; s < len; s += 2.5f)
                {
                    var p = a + dir * s;
                    if (Mathf.Abs(p.y + 292f) < 2.2f && Mathf.Abs(p.x - x0) < 0.5f) continue;   // gate from the lane
                    float y = GroundAt(p.x, p.y);
                    fence.Box(new Vector3(p.x, y + 0.65f, p.y), new Vector3(0.12f, 1.3f, 0.12f));
                    var q = a + dir * Mathf.Min(s + 2.5f, len);
                    foreach (float hh in new[] { 0.45f, 0.85f, 1.2f })
                    {
                        var m = (p + q) * 0.5f;
                        var seg = new Vector3(q.x - p.x, 0, q.y - p.y);
                        fence.Box(new Vector3(m.x, y + hh, m.y), new Vector3(Mathf.Max(Mathf.Abs(seg.x), 0.02f), 0.02f, Mathf.Max(Mathf.Abs(seg.z), 0.02f)));
                    }
                }
            }
            FenceLine(new Vector2(x0, z0), new Vector2(x1, z0)); FenceLine(new Vector2(x1, z0), new Vector2(x1, z1));
            FenceLine(new Vector2(x1, z1), new Vector2(x0, z1)); FenceLine(new Vector2(x0, z1), new Vector2(x0, z0));
            Emit(al, "AllotmentFence", fence, mats["planks"], C.origin, true);
            var beds = new MB(); var soil = new MB(); var canes = new MB();
            int plot = 0;
            for (float z = z0 + 3f; z < z1 - 8f; z += 11f)
                for (float x = x0 + 3f; x < x1 - 8f; x += 14f)
                {
                    plot++;
                    var pc = new Vector2(x + 6f, z + 5f);
                    if (Mathf.Abs(pc.y + 292f) < 5f) continue;     // the central path
                    for (int r = 0; r < 3; r++)
                    {
                        float bz = z + 1.5f + r * 2.6f, y = GroundAt(x + 4f, bz);
                        beds.Box(new Vector3(x + 4f, y + 0.12f, bz), new Vector3(7f, 0.24f, 1.5f), 4);
                        soil.Box(new Vector3(x + 4f, y + 0.2f, bz), new Vector3(6.8f, 0.08f, 1.3f), 8);
                        if ((plot + r) % 3 == 0)
                            for (int c2 = 0; c2 < 4; c2++)
                            {
                                var bp = new Vector3(x + 1.6f + c2 * 1.6f, y + 0.2f, bz);
                                for (int q = 0; q < 4; q++)
                                {
                                    float a = q * Mathf.PI * 0.5f;
                                    var foot = bp + new Vector3(Mathf.Cos(a) * 0.35f, 0, Mathf.Sin(a) * 0.35f);
                                    var tip = bp + Vector3.up * 1.8f;
                                    var mid = (foot + tip) * 0.5f; var dir = tip - foot;
                                    var go = Part(al, "Cane", Box(new Vector3(0.025f, dir.magnitude, 0.025f)), mats["planks"], mid + C.origin, Quaternion.FromToRotation(Vector3.up, dir).eulerAngles, false);
                                    _ = go;
                                }
                            }
                        else if ((plot + r) % 3 == 1)
                            for (int c2 = 0; c2 < 6; c2++)
                                Part(al, "Cabbage", MeshFactory.Sphere, mats["leafGreen"], C.origin + new Vector3(x + 1.2f + c2 * 1.1f, y + 0.32f, bz + C.R(-0.3f, 0.3f)), default, false).transform.localScale = new Vector3(0.45f, 0.3f, 0.45f);
                    }
                    // a shed on most plots
                    if (plot % 4 != 0) Shed(al, new Vector2(x + 10.5f, z + 4f), C.R(-8f, 8f) + (plot % 2 == 0 ? 0f : 180f), plot);
                    if (plot % 3 == 0) { var b = Model("plastic_monobloc_chair_01", al, W(x + 9f, z + 8.5f), C.R(0, 360), 0.8f); _ = b; }
                    if (plot % 5 == 1) Model("watering_can_metal_01", al, W(x + 8f, z + 7.8f), C.R(0, 360), 0.38f);
                    if (plot % 5 == 2) Model("rusted_spade_01", al, W(x + 7.5f, z + 0.6f, 0.0f), C.R(0, 360), 1.05f, 1f, new Vector3(0, 0, 80));
                    if (plot % 4 == 3) Model("compost_bags", al, W(x + 11f, z + 8.6f), C.R(0, 360), 0.45f);
                    if (plot % 3 == 1) { var cr = Model("wooden_crate_01", al, W(x + 8.6f, z + 0.8f), C.R(0, 360), 0.5f); Collide(cr); if (cr) Container(B, cr, "lt_farm", "Allotment Crate", 0, 2, null, 0.3f); }
                    var butt = new MB(); butt.Tube(Vector3.zero, 0.38f, 0.4f, 1.0f, 14, true);
                    Emit(al, "WaterButt", butt, mats["paint0"], W(x + 12.5f, z + 9f), false).AddComponent<CapsuleCollider>().radius = 0.4f;
                }
            Emit(al, "RaisedBeds", beds, mats["planks"], C.origin, true);
            Emit(al, "Soil", soil, mats["dirt"], C.origin, false);
            // the polytunnel with its torn skin
            var pt = BuildKit.Node(al, "Polytunnel", Vector3.zero).transform; pt.position = W(48f, -325f, 0f);
            for (int i = 0; i < 6; i++)
            {
                var hoop = new MB();
                for (int s = 0; s < 12; s++)
                {
                    float a0 = Mathf.PI * s / 12f, a1 = Mathf.PI * (s + 1) / 12f;
                    var p0 = new Vector3(Mathf.Cos(a0) * 2.6f, Mathf.Sin(a0) * 2.4f, -6f + i * 2.4f); var p1 = new Vector3(Mathf.Cos(a1) * 2.6f, Mathf.Sin(a1) * 2.4f, -6f + i * 2.4f);
                    var mid = (p0 + p1) * 0.5f; var dir = p1 - p0;
                    Part(pt, "Hoop", Box(new Vector3(0.05f, dir.magnitude, 0.05f)), mats["galvanised"], mid, Quaternion.FromToRotation(Vector3.up, dir).eulerAngles, false);
                }
            }
            for (int s = 0; s < 12; s++)
            {
                if (s == 4 || s == 5 || s == 9) continue;   // the torn panels
                float a0 = Mathf.PI * s / 12f, a1 = Mathf.PI * (s + 1) / 12f;
                var skin = new MB();
                var p0 = new Vector3(Mathf.Cos(a0) * 2.62f, Mathf.Sin(a0) * 2.42f, -6.2f); var p1 = new Vector3(Mathf.Cos(a1) * 2.62f, Mathf.Sin(a1) * 2.42f, -6.2f);
                skin.QuadUV(p0, p1, p1 + Vector3.forward * 12.4f, p0 + Vector3.forward * 12.4f, Vector2.zero, new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), ((p0 + p1) * 0.5f).normalized);
                var go = Emit(pt, "Polythene", skin, mats["mist"], Vector3.zero, false, false);
                _ = go;
            }
            Props.Scarecrow(al, W(30f, -270f) - C.origin + C.origin, C.R(0, 360));
            LootPoint(B, al, al.InverseTransformPoint(W(48f, -325f, 0.1f)), "lt_farm", 0.6f);
        }

        void Shed(Transform parent, Vector2 c, float yaw, int seed)
        {
            var s = BuildKit.Node(parent, "Shed", Vector3.zero).transform;
            s.position = W(c.x, c.y, 0f); s.rotation = Quaternion.Euler(0, yaw, 0);
            bool tin = seed % 3 == 0;
            var walls = new MB();
            float w = 2.4f, d = 1.9f, h0 = 2.1f, h1 = 1.8f;
            walls.Box(new Vector3(0, h1 * 0.5f, -d * 0.5f), new Vector3(w, h1, 0.06f));
            walls.Box(new Vector3(-w * 0.5f, (h0 + h1) * 0.25f, 0), new Vector3(0.06f, (h0 + h1) * 0.5f, d));
            walls.Box(new Vector3(w * 0.5f, (h0 + h1) * 0.25f, 0), new Vector3(0.06f, (h0 + h1) * 0.5f, d));
            walls.Box(new Vector3(-0.75f, h0 * 0.5f, d * 0.5f), new Vector3(0.9f, h0, 0.06f));
            walls.Box(new Vector3(0.85f, h0 * 0.5f, d * 0.5f), new Vector3(0.7f, h0, 0.06f));
            Emit(s, "ShedWalls", walls, tin ? mats["corrugated"] : mats["planks"], Vector3.zero, true);
            var roof = new MB(); roof.Box(new Vector3(0, (h0 + h1) * 0.5f + 0.06f, 0), new Vector3(w + 0.3f, 0.05f, d + 0.4f));
            Emit(s, "ShedRoof", roof, mats["corrugatedRust"], Vector3.zero, false).transform.localRotation = Quaternion.Euler(Mathf.Atan2(h0 - h1, d) * Mathf.Rad2Deg, 0, 0);
            var door = Part(s, "Door", Box(new Vector3(0.7f, 1.9f, 0.04f)), tin ? mats["paint0"] : mats["planks"], new Vector3(0.1f, 0.97f, d * 0.5f + 0.35f), new Vector3(0, -55, 0));
            _ = door;
            var bench = Table(s, new Vector3(0, 0, -d * 0.5f + 0.35f), 0, new Vector3(2f, 0.85f, 0.55f), new Color(0.42f, 0.3f, 0.2f));
            Container(B, bench, seed % 2 == 0 ? "lt_farm" : "lt_hardware", "Shed Bench", 0, 2, null, 0.35f);
        }

        // ------------------------------------------------------------------ the park, the playground, the memorial
        void BuildPark()
        {
            var park = BuildKit.Node(valley, "Parc_yr_Afon", Vector3.zero).transform;
            var paths = new MB();
            void PathSeg(Vector2 a, Vector2 b, float w)
            {
                var dir = (b - a).normalized; var nrm = new Vector2(dir.y, -dir.x) * w * 0.5f;
                float len = (b - a).magnitude;
                for (float s = 0; s < len; s += 2f)
                {
                    var p0 = a + dir * s; var p1 = a + dir * Mathf.Min(s + 2f, len);
                    float y0 = GroundAt(p0.x, p0.y) + 0.035f, y1 = GroundAt(p1.x, p1.y) + 0.035f;
                    paths.Quad(new Vector3(p0.x - nrm.x, y0, p0.y - nrm.y), new Vector3(p0.x + nrm.x, y0, p0.y + nrm.y), new Vector3(p1.x + nrm.x, y1, p1.y + nrm.y), new Vector3(p1.x - nrm.x, y1, p1.y - nrm.y), Vector3.up);
                }
            }
            PathSeg(new Vector2(6.5f, -8f), new Vector2(RiverX(-8f) - RiverHalf - 3.2f, -8f), 2.4f);
            float walkX(float z) => RiverX(z) - RiverHalf - 3.4f;
            for (float z = -160f; z < 200f; z += 6f)
            {
                if (Mathf.Abs(z - BridgeZ) < 7f) continue;
                PathSeg(new Vector2(walkX(z), z), new Vector2(walkX(z + 6f), z + 6f), 2.2f);
            }
            Emit(park, "Paths", paths, mats["gravel"], C.origin, true);
            // benches looking at the weir, litter bins, the memorial
            foreach (float z in new[] { -30f, -18f, 2f, 22f })
            {
                float x = walkX(z) + 0.2f;
                Model("painted_wooden_bench", park, W(x - 1.6f, z), 90f, 0.85f);
            }
            var mem = BuildKit.Node(park, "WarMemorial", Vector3.zero).transform; mem.position = W(30f, 18f, 0f);
            var ob = new MB();
            ob.Box(new Vector3(0, 0.25f, 0), new Vector3(3.2f, 0.5f, 3.2f)); ob.Box(new Vector3(0, 0.75f, 0), new Vector3(2.4f, 0.5f, 2.4f));
            ob.Box(new Vector3(0, 1.6f, 0), new Vector3(1.4f, 1.2f, 1.4f));
            ob.Tube(new Vector3(0, 2.2f, 0), 0.55f, 0.25f, 4.2f, 4, true);
            Emit(mem, "Memorial", ob, mats["trimStone"], Vector3.zero, true);
            var plaque = Sign("Memorial", "ER COF", new Color(0.2f, 0.22f, 0.2f), new Color(0.82f, 0.78f, 0.6f), 1.4f, true, "1914-1918   1939-1945");
            SignBoard(mem, new Vector3(0, 1.6f, -0.72f), 1.0f, 0.72f, plaque, mats["trimStone"], 0.02f).transform.localRotation = Quaternion.Euler(0, 180, 0);
            Model("ceramic_vase_01", mem, mem.TransformPoint(new Vector3(0.7f, 0.5f, -1.35f)), 0f, 0.38f);
            for (int i = 0; i < 5; i++) Part(mem, "Wreath", MeshFactory.Sphere, mats[i % 2 == 0 ? "flowerPink" : "leafGreen"], new Vector3(C.R(-0.8f, 0.8f), 0.55f, -1.3f), default, false).transform.localScale = new Vector3(0.35f, 0.12f, 0.35f);
            // the playground: soft surface, swings, slide, roundabout, see-saw, a green railing fence
            var pg = BuildKit.Node(park, "Playground", Vector3.zero).transform;
            pg.position = W(40f, -30f, 0f);
            var surf = new MB(); surf.Box(new Vector3(0, 0.03f, 0), new Vector3(18f, 0.06f, 14f), 8);
            Emit(pg, "SafetySurface", surf, Plain("rubberGreen", new Color(0.18f, 0.26f, 0.2f), 0.15f), Vector3.zero, true);
            var frame = new MB(); var seats = new MB(); var bright = new MB(); var chains = new MB();
            // swings
            foreach (float s in new[] { -1f, 1f })
            {
                var a = new Vector3(-4.5f, 0, -4f + s * 0.9f); var top = new Vector3(-4.5f, 2.4f, -4f);
                foreach (float e in new[] { -2.2f, 2.2f })
                {
                    var foot = a + new Vector3(e, 0, 0); var tp = top + new Vector3(e, 0, 0);
                    Part(pg, "SwingLeg", Box(new Vector3(0.08f, (tp - foot).magnitude, 0.08f)), mats["galvanised"], (foot + tp) * 0.5f, Quaternion.FromToRotation(Vector3.up, tp - foot).eulerAngles);
                }
            }
            frame.Box(new Vector3(-4.5f, 2.42f, -4f), new Vector3(4.6f, 0.1f, 0.1f));
            foreach (float x in new[] { -5.5f, -3.5f })
            {
                bool broken = x > -4f;
                foreach (float o in new[] { -0.22f, 0.22f }) chains.Box(new Vector3(x + o, broken ? 1.9f : 1.45f, -4f), new Vector3(0.02f, broken ? 1.0f : 1.9f, 0.02f));
                seats.Box(new Vector3(x, broken ? 0.06f : 0.48f, broken ? -3.4f : -4f), new Vector3(0.5f, 0.05f, 0.22f));
            }
            // slide: ladder, platform, chute
            bright.Box(new Vector3(3.5f, 1.5f, -4f), new Vector3(1.0f, 0.08f, 1.0f));
            for (int i = 0; i < 6; i++) frame.Box(new Vector3(3.5f, 0.25f + i * 0.25f, -4.65f - i * 0.05f), new Vector3(0.6f, 0.04f, 0.08f));
            foreach (float x in new[] { 3.05f, 3.95f }) frame.Box(new Vector3(x, 0.75f, -4.5f), new Vector3(0.06f, 1.5f, 0.06f));
            var chute = Part(pg, "Chute", Box(new Vector3(0.6f, 0.05f, 3.4f)), Plain("playRed", new Color(0.7f, 0.12f, 0.08f), 0.55f), new Vector3(3.5f, 0.8f, -2.0f), new Vector3(27f, 0, 0));
            chute.AddComponent<BoxCollider>();
            // roundabout and see-saw
            var rb = new MB(); rb.Tube(new Vector3(-1f, 0.1f, 3f), 1.5f, 1.5f, 0.12f, 20, true);
            Emit(pg, "Roundabout", rb, Plain("playYellow", new Color(0.85f, 0.62f, 0.1f), 0.5f), Vector3.zero, true);
            frame.Box(new Vector3(-1f, 0.6f, 3f), new Vector3(0.06f, 0.9f, 0.06f));
            bright.Box(new Vector3(4f, 0.4f, 3.5f), new Vector3(3.6f, 0.08f, 0.3f));
            frame.Box(new Vector3(4f, 0.2f, 3.5f), new Vector3(0.3f, 0.4f, 0.4f));
            Emit(pg, "Frames", frame, mats["galvanised"], Vector3.zero, true);
            Emit(pg, "Chains", chains, mats["ironDark"], Vector3.zero, false);
            Emit(pg, "Seats", seats, mats["rubber"], Vector3.zero, false);
            Emit(pg, "Painted", bright, Plain("playBlue", new Color(0.12f, 0.3f, 0.6f), 0.5f), Vector3.zero, true);
            var rail = new MB();
            for (float x = -9f; x <= 9f; x += 0.3f) foreach (float z in new[] { -7f, 7f }) if (!(z > 0 && Mathf.Abs(x) < 1f)) rail.Box(new Vector3(x, 0.5f, z), new Vector3(0.03f, 1.0f, 0.03f));
            for (float z = -7f; z <= 7f; z += 0.3f) foreach (float x in new[] { -9f, 9f }) rail.Box(new Vector3(x, 0.5f, z), new Vector3(0.03f, 1.0f, 0.03f));
            foreach (float z in new[] { -7f, 7f }) rail.Box(new Vector3(0, 1.0f, z), new Vector3(18f, 0.05f, 0.05f));
            foreach (float x in new[] { -9f, 9f }) rail.Box(new Vector3(x, 1.0f, 0), new Vector3(0.05f, 0.05f, 14f));
            Emit(pg, "Railings", rail, Plain("railGreen", new Color(0.14f, 0.3f, 0.18f), 0.45f, 0.5f), Vector3.zero, true);
            // a pushchair on its side and a lost teddy by the gate
            Part(pg, "Teddy", MeshFactory.Sphere, Plain("teddy", new Color(0.55f, 0.38f, 0.22f), 0.1f), new Vector3(0.6f, 0.15f, 7.8f), default, false).transform.localScale = new Vector3(0.25f, 0.3f, 0.2f);
        }

        // ------------------------------------------------------------------ trees: real ones near the paths, a merged forest on the hills
        void PlantTrees()
        {
            int near = 0, far = 0;
            var farGroups = new Dictionary<(int, int, Material), List<CombineInstance>>();
            var rng = C.rng;
            var skipped = new int[4];
            for (float z = -500f; z < 500f; z += 7f)
            for (float x = -500f; x < 500f; x += 7f)
            {
                float jx = x + (float)rng.NextDouble() * 6f, jz = z + (float)rng.NextDouble() * 6f;
                float h = GroundAt(jx, jz);
                bool hill = h > 1.5f;
                float cwm = Mathf.Abs(jz - CwmZ - (jx - 300f) * 0.08f);
                bool inCwm = jx > 285f && cwm < 32f;
                if (!hill && !inCwm) continue;
                if (Mathf.Abs(jx - RailX) < 6.5f && Mathf.Abs(h - RailY) < 2f) continue;
                if (jx > 138f && jx < 268f && jz > 145f && jz < 338f) continue;
                if (Mathf.Abs(jx - RiverX(jz)) < RiverHalf + 2f) continue;
                if (InBuilding(new Vector2(jx, jz), 4f) || OnRoad(new Vector2(jx, jz), 3f)) continue;
                float dens = Mathf.PerlinNoise(jx * 0.02f + 50f, jz * 0.02f) * 1.2f + (inCwm ? 0.5f : 0f) + Mathf.Clamp01((h - 1.5f) / 10f) * 0.2f;
                if (rng.NextDouble() > dens * 0.8f) continue;
                // near the valley floor: real trees with LODs; up the hills: the far detail level merged
                bool close = h < 9f || inCwm && h < 16f || Mathf.Abs(jx - RailX) < 22f;
                string kind = jx < 0f ? (Mathf.PerlinNoise(jx * 0.01f, jz * 0.01f) > 0.55f ? "Spruce" : "Oak") : (Mathf.PerlinNoise(jx * 0.013f + 9f, jz * 0.013f) > 0.6f ? "Birch" : "Sycamore");
                if (close && near < 170)
                {
                    var tr = Tree(kind, W(jx, jz, -0.15f));
                    if (tr) near++;
                    continue;
                }
                var list = treePrefabs.FindAll(p => p.name.Contains(kind) && !p.name.Contains("Autumn") && !p.name.StartsWith("Shrub"));
                if (list.Count == 0) list = treePrefabs;
                if (list.Count == 0) { skipped[0]++; continue; }
                var pre = list[rng.Next(list.Count)];
                var lod = pre.GetComponent<LODGroup>();
                if (!lod) { skipped[1]++; continue; }
                var lods = lod.GetLODs();
                var r = lods[Mathf.Min(1, lods.Length - 1)].renderers;
                if (r.Length == 0 || !r[0]) { skipped[2]++; continue; }
                var mf = r[0].GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) { skipped[3]++; continue; }
                var pos = W(jx, jz, -0.2f);
                float s = 0.85f + (float)rng.NextDouble() * 0.45f;
                var key = (Mathf.FloorToInt(jx / 160f), Mathf.FloorToInt(jz / 160f), r[0].sharedMaterial);
                if (!farGroups.TryGetValue(key, out var gl)) farGroups[key] = gl = new List<CombineInstance>();
                gl.Add(new CombineInstance { mesh = mf.sharedMesh, transform = Matrix4x4.TRS(pos, Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0), new Vector3(s, s, s)) * mf.transform.localToWorldMatrix * pre.transform.worldToLocalMatrix });
                far++;
            }
            var forest = BuildKit.Node(root, "Forest", Vector3.zero).transform;
            foreach (var kv in farGroups)
            {
                var mesh = new Mesh { name = "RiversideForest", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject("ForestChunk");
                go.transform.SetParent(forest, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key.Item3;
                mr.shadowCastingMode = ShadowCastingMode.On;
            }
            // village trees: yews in the graveyard, a few sycamores in the park and by the river
            foreach (var (x, z) in new[] { (-60f, 70f), (-70f, 120f), (-48f, 140f), (-66f, 95f), (30f, -10f), (55f, 30f), (24f, 32f), (58f, -40f), (20f, -40f) })
                if (Tree(x < 0 ? "Spruce" : "Sycamore", W(x, z, -0.1f))) near++;
            Debug.Log($"[Riverside] trees: {near} with LODs, {far} merged on the hills in {farGroups.Count} chunks (skipped: no prefab {skipped[0]}, no LODGroup {skipped[1]}, no renderer {skipped[2]}, no mesh {skipped[3]})");
        }
    }
}
