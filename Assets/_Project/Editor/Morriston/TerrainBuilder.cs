using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Builds a normal Unity Terrain (sculpt/paint it with the Terrain tools afterwards) from the real
    /// Morriston elevation, with grass / dirt / pavement / rubble layers.
    /// </summary>
    public class TerrainBuilder
    {
        public const float Size = 1024f;
        public const int HeightRes = 1025;
        public const int AlphaRes = 1024;
        public const float ReliefScale = 0.4f;   // real hills are 120 m tall; squash them so streets stay walkable
        public const float MaxHeight = 90f;

        public enum Layer { Grass = 0, Dirt = 1, Pavement = 2, Rubble = 3, Lawn = 4 }

        public Terrain terrain;
        public TerrainData data;
        public float[,] heights;      // in meters (not normalized) while building
        public float[,,] alpha;
        readonly OsmData.Elevation elev;
        readonly float baseElevation;

        public TerrainBuilder(OsmData.Elevation elevation)
        {
            elev = elevation;
            baseElevation = elevation.min - 4f;
        }

        public static float CellSize => Size / (HeightRes - 1);

        // ------------------------------------------------------------------ coordinate helpers
        public static Vector2Int ToCell(float x, float z) =>
            new Vector2Int(Mathf.RoundToInt((x + Size * 0.5f) / CellSize), Mathf.RoundToInt((z + Size * 0.5f) / CellSize));
        public static Vector2 CellToWorld(int ix, int iz) => new Vector2(ix * CellSize - Size * 0.5f, iz * CellSize - Size * 0.5f);

        public float NaturalHeight(float x, float z)
        {
            float h = (elev.Sample(x, z) - baseElevation) * ReliefScale;
            // a little small-scale bumpiness so lawns aren't billiard tables
            h += (Mathf.PerlinNoise(x * 0.05f + 11f, z * 0.05f + 7f) - 0.5f) * 0.5f;
            return h;
        }

        /// <summary>Current (possibly flattened) height, bilinear in meters.</summary>
        public float Height(float x, float z)
        {
            float fx = Mathf.Clamp((x + Size * 0.5f) / CellSize, 0, HeightRes - 1.001f);
            float fz = Mathf.Clamp((z + Size * 0.5f) / CellSize, 0, HeightRes - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            float a = heights[iz, ix], b = heights[iz, ix + 1], c = heights[iz + 1, ix], d = heights[iz + 1, ix + 1];
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz);
        }

        public void InitHeights()
        {
            heights = new float[HeightRes, HeightRes];
            for (int iz = 0; iz < HeightRes; iz++)
            for (int ix = 0; ix < HeightRes; ix++)
            {
                var p = CellToWorld(ix, iz);
                heights[iz, ix] = NaturalHeight(p.x, p.y);
            }
            alpha = new float[AlphaRes, AlphaRes, 5];
            for (int iz = 0; iz < AlphaRes; iz++)
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                float x = ix + 0.5f - Size * 0.5f, z = iz + 0.5f - Size * 0.5f;
                float n = Mathf.PerlinNoise(x * 0.04f, z * 0.04f);
                float dirt = Mathf.Clamp01((Mathf.PerlinNoise(x * 0.02f + 40f, z * 0.02f + 40f) - 0.62f) * 4f);
                alpha[iz, ix, (int)Layer.Grass] = 1f - dirt * 0.8f;
                alpha[iz, ix, (int)Layer.Dirt] = dirt * 0.8f;
                if (n > 0.8f) { alpha[iz, ix, (int)Layer.Rubble] = 0.3f; alpha[iz, ix, (int)Layer.Grass] -= 0.3f; }
            }
        }

        // ------------------------------------------------------------------ editing
        /// <summary>Sets cells inside a polygon-ish region (callback gives target height + weight 0..1).</summary>
        public void Modify(Rect worldBounds, System.Func<Vector2, (float height, float weight)> f)
        {
            var a = ToCell(worldBounds.xMin, worldBounds.yMin);
            var b = ToCell(worldBounds.xMax, worldBounds.yMax);
            for (int iz = Mathf.Max(0, a.y); iz <= Mathf.Min(HeightRes - 1, b.y); iz++)
            for (int ix = Mathf.Max(0, a.x); ix <= Mathf.Min(HeightRes - 1, b.x); ix++)
            {
                var (h, w) = f(CellToWorld(ix, iz));
                if (w > 0f) heights[iz, ix] = Mathf.Lerp(heights[iz, ix], h, w);
            }
        }

        public void FlattenFootprint(Footprint fp, float height, float margin = 1.2f, float falloff = 3f)
        {
            float r = Mathf.Max(fp.hx, fp.hy) + margin + falloff + 2f;
            Modify(new Rect(fp.c.x - r, fp.c.y - r, r * 2, r * 2), p =>
            {
                var d = p - fp.c;
                float dx = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, fp.ax)) - fp.hx - margin);
                float dy = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, fp.ay)) - fp.hy - margin);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float w = 1f - Mathf.SmoothStep(0f, 1f, dist / falloff);
                return (height, w);
            });
        }

        public void Paint(Rect worldBounds, Layer layer, System.Func<Vector2, float> weight)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(worldBounds.xMin + Size * 0.5f));
            int x1 = Mathf.Min(AlphaRes - 1, Mathf.CeilToInt(worldBounds.xMax + Size * 0.5f));
            int z0 = Mathf.Max(0, Mathf.FloorToInt(worldBounds.yMin + Size * 0.5f));
            int z1 = Mathf.Min(AlphaRes - 1, Mathf.CeilToInt(worldBounds.yMax + Size * 0.5f));
            int li = (int)layer;
            for (int iz = z0; iz <= z1; iz++)
            for (int ix = x0; ix <= x1; ix++)
            {
                float w = weight(new Vector2(ix + 0.5f - Size * 0.5f, iz + 0.5f - Size * 0.5f));
                if (w <= 0f) continue;
                w = Mathf.Clamp01(w);
                for (int l = 0; l < 5; l++) alpha[iz, ix, l] *= 1f - w;
                alpha[iz, ix, li] += w;
            }
        }

        /// <summary>Current (un-normalized) splat weight of a layer at a world point.</summary>
        public float Weight(Vector2 p, Layer layer)
        {
            int ix = Mathf.Clamp(Mathf.FloorToInt(p.x + Size * 0.5f), 0, AlphaRes - 1);
            int iz = Mathf.Clamp(Mathf.FloorToInt(p.y + Size * 0.5f), 0, AlphaRes - 1);
            return alpha[iz, ix, (int)layer];
        }

        public void PaintPolygon(List<Vector2> poly, Layer layer, float strength = 1f)
        {
            var b = Bounds(poly);
            Paint(b, layer, p => OsmData.PointInPolygon(p, poly) ? strength : 0f);
        }

        public static Rect Bounds(List<Vector2> poly)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var p in poly) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
            return new Rect(x0, z0, x1 - x0, z1 - z0);
        }

        // ------------------------------------------------------------------ create the Terrain object
        public Terrain Create(string genDir)
        {
            // The asset must exist BEFORE the splat maps are written; otherwise the alphamap textures
            // are re-created on save and every pixel falls back to layer 0 (grass everywhere).
            var layers = CreateLayers(genDir);
            data = new TerrainData();
            data.heightmapResolution = HeightRes;
            data.alphamapResolution = AlphaRes;
            data.size = new Vector3(Size, MaxHeight, Size);
            AssetDatabase.CreateAsset(data, genDir + "/MorristonTerrain.asset");
            data.terrainLayers = layers;
            var norm = new float[HeightRes, HeightRes];
            for (int iz = 0; iz < HeightRes; iz++)
            for (int ix = 0; ix < HeightRes; ix++)
                norm[iz, ix] = Mathf.Clamp01(heights[iz, ix] / MaxHeight);
            data.SetHeights(0, 0, norm);
            // macro variation (rework 2, the same world-space noise as the open world's tiles): part of the plain grass
            // becomes lush lawn or worn dirt in patches, so the town's verges and parks are not one flat sheet
            for (int iz = 0; iz < AlphaRes; iz++)
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                float gw = Mathf.Max(0f, alpha[iz, ix, (int)Layer.Grass]);
                if (gw <= 0.01f) continue;
                float x = (ix + 0.5f) * Size / AlphaRes - Size * 0.5f, z = (iz + 0.5f) * Size / AlphaRes - Size * 0.5f;
                var (lush, dry) = World.WorldTerrain.GrassMacro(x, z);
                float toLawn = gw * lush * 0.6f, toDirt = gw * dry * 0.3f;
                alpha[iz, ix, (int)Layer.Grass] = gw - toLawn - toDirt;
                alpha[iz, ix, (int)Layer.Lawn] += toLawn;
                alpha[iz, ix, (int)Layer.Dirt] += toDirt;
            }
            // normalize splat weights
            for (int iz = 0; iz < AlphaRes; iz++)
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                float sum = 0f;
                for (int l = 0; l < 5; l++) sum += Mathf.Max(0f, alpha[iz, ix, l]);
                for (int l = 0; l < 5; l++) alpha[iz, ix, l] = sum > 0 ? Mathf.Max(0f, alpha[iz, ix, l]) / sum : (l == 0 ? 1 : 0);
            }
            data.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(data);
            foreach (var t in data.alphamapTextures) EditorUtility.SetDirty(t);
            AssetDatabase.SaveAssets();
            int painted = 0;
            var check = data.GetAlphamaps(0, 0, AlphaRes, AlphaRes);
            for (int iz = 0; iz < AlphaRes; iz += 4)
            for (int ix = 0; ix < AlphaRes; ix += 4)
                if (check[iz, ix, (int)Layer.Pavement] > 0.5f) painted++;
            Debug.Log($"[Terrain] splat check: {painted} sampled pixels are pavement");

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain (sculpt & paint me)";
            go.transform.position = new Vector3(-Size * 0.5f, 0f, -Size * 0.5f);
            terrain = go.GetComponent<Terrain>();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")) { name = "TerrainMaterial" };
            AssetDatabase.CreateAsset(mat, genDir + "/TerrainMaterial.mat");
            terrain.materialTemplate = mat;
            terrain.basemapDistance = 220f;
            terrain.heightmapPixelError = 4f;
            terrain.treeDistance = 260f;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.isStatic = true;
            return terrain;
        }

        // ------------------------------------------------------------------ grass
        /// <summary>
        /// Plants swaying grass clumps (Terrain detail meshes, GPU instanced) wherever the ground is painted
        /// grass or lawn, never on pavement, roads or under buildings. Edit it afterwards with the Terrain's
        /// "Paint Details" tool.
        /// </summary>
        public void PlantGrass(string genDir, System.Func<Vector2, bool> blocked)
        {
            var mat = new Material(Shader.Find("ZS/Grass")) { name = "Grass", enableInstancing = true };
            AssetDatabase.CreateAsset(mat, genDir + "/Grass.mat");
            var shortGrass = GrassPrefab(genDir, "GrassClump", mat, 9, new Vector2(0.28f, 0.5f), 0.22f, 101);
            var tallGrass = GrassPrefab(genDir, "TallGrass", mat, 7, new Vector2(0.55f, 0.95f), 0.18f, 202);

            data.detailPrototypes = new[]
            {
                new DetailPrototype { prototype = shortGrass, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true,
                    minWidth = 0.8f, maxWidth = 1.35f, minHeight = 0.75f, maxHeight = 1.3f, noiseSpread = 0.35f, alignToGround = 0.7f,
                    healthyColor = Color.white, dryColor = Color.white },
                new DetailPrototype { prototype = tallGrass, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true,
                    minWidth = 0.9f, maxWidth = 1.4f, minHeight = 0.8f, maxHeight = 1.35f, noiseSpread = 0.5f, alignToGround = 0.4f,
                    healthyColor = Color.white, dryColor = Color.white },
            };
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            data.SetDetailResolution(AlphaRes, 32);
            var shortMap = new int[AlphaRes, AlphaRes];
            var tallMap = new int[AlphaRes, AlphaRes];
            int planted = 0;
            for (int iz = 0; iz < AlphaRes; iz++)
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                var p = new Vector2(ix + 0.5f - Size * 0.5f, iz + 0.5f - Size * 0.5f);
                float sum = 0f;
                for (int l = 0; l < 5; l++) sum += Mathf.Max(0f, alpha[iz, ix, l]);
                if (sum <= 0f) continue;
                float g = (alpha[iz, ix, (int)Layer.Grass] + alpha[iz, ix, (int)Layer.Lawn] * 1.15f) / sum;
                float hard = (alpha[iz, ix, (int)Layer.Pavement] + alpha[iz, ix, (int)Layer.Rubble]) / sum;
                if (hard > 0.25f || g < 0.35f) continue;
                if (blocked(p)) continue;
                float n = Mathf.PerlinNoise(ix * 0.07f + 3f, iz * 0.07f + 9f);
                shortMap[iz, ix] = Mathf.RoundToInt(g * (1.2f + n * 3.2f));
                // overgrown patches: nobody has mown anything for months
                if (g > 0.7f && Mathf.PerlinNoise(ix * 0.12f + 50f, iz * 0.12f + 20f) > 0.6f) tallMap[iz, ix] = n > 0.65f ? 2 : 1;
                planted += shortMap[iz, ix] + tallMap[iz, ix];
            }
            data.SetDetailLayer(0, 0, 0, shortMap);
            data.SetDetailLayer(0, 0, 1, tallMap);
            terrain.detailObjectDistance = 65f;
            terrain.detailObjectDensity = 1f;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Terrain] planted {planted} grass clumps");
        }

        /// <summary>A clump of tapered, slightly bent blades. Roots start just below the ground so they grow out of it.</summary>
        static GameObject GrassPrefab(string genDir, string name, Material mat, int blades, Vector2 height, float spread, int seed)
        {
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var cols = new List<Color>(); var tris = new List<int>();
            const int segs = 3;
            for (int b = 0; b < blades; b++)
            {
                float ang = R(0f, Mathf.PI * 2f);
                var basePos = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * R(0f, spread);
                float h = R(height.x, height.y), w = R(0.035f, 0.055f), facing = R(0f, 360f), lean = R(0.05f, 0.25f);
                var side = Quaternion.Euler(0f, facing, 0f) * Vector3.right;
                var bendDir = Quaternion.Euler(0f, facing + 90f, 0f) * Vector3.forward;
                float shade = R(0f, 1f);
                int start = verts.Count;
                for (int s = 0; s <= segs; s++)
                {
                    float t = s / (float)segs;
                    float width = w * (1f - t * 0.92f);
                    var c = basePos + Vector3.up * (h * t - 0.05f) + bendDir * lean * t * t * h;
                    verts.Add(c - side * width * 0.5f); verts.Add(c + side * width * 0.5f);
                    uvs.Add(new Vector2(0f, t)); uvs.Add(new Vector2(1f, t));
                    cols.Add(new Color(shade, 0, 0, 1)); cols.Add(new Color(shade, 0, 0, 1));
                }
                for (int s = 0; s < segs; s++)
                {
                    int i = start + s * 2;
                    tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                    tris.Add(i + 1); tris.Add(i + 2); tris.Add(i + 3);
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            PrototypeBuilder.EnsureFolder(genDir + "/Meshes/Nature");
            AssetDatabase.CreateAsset(mesh, $"{genDir}/Meshes/Nature/{name}.asset");
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            PrototypeBuilder.EnsureFolder(PrefabBaker.PrefabDir + "/Nature");
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabBaker.PrefabDir}/Nature/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ------------------------------------------------------------------ procedural layer textures
        TerrainLayer[] CreateLayers(string genDir)
        {
            string dir = genDir + "/TerrainLayers";
            PrototypeBuilder.EnsureFolder(dir);
            // photo texture (CC0, Poly Haven) when available, else procedural noise; tint keeps the cartoon palette
            var specs = new (string name, Color a, Color b, float grain, float tile, int pattern, string photo, float sat)[]
            {
                // grass, dirt and pavement come from FreeStylized sets with normal maps since ART005 (smaller tiles:
                // the painted textures carry more detail per metre); rubble keeps its photo
                ("Grass", new Color(0.36f, 0.42f, 0.24f), new Color(0.46f, 0.5f, 0.3f), 0.5f, 4f, 0, "leafy_grass", 0.55f),
                ("Dirt", new Color(0.36f, 0.3f, 0.22f), new Color(0.47f, 0.4f, 0.3f), 0.6f, 4f, 0, "brown_mud_leaves_01", 0.6f),
                ("Pavement", new Color(0.5f, 0.5f, 0.48f), new Color(0.58f, 0.58f, 0.55f), 0.25f, 2.8f, 1, "concrete_pavement_02", 0.3f),
                ("Rubble", new Color(0.32f, 0.31f, 0.3f), new Color(0.45f, 0.43f, 0.4f), 0.9f, 3f, 2, "rubble", 0.45f),
                ("Lawn", new Color(0.4f, 0.48f, 0.27f), new Color(0.48f, 0.55f, 0.32f), 0.35f, 4f, 0, "leafy_grass", 0.7f),
            };
            var layers = new TerrainLayer[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                var s = specs[i];
                string texPath = $"{dir}/{s.name}.png";
                var photo = DetailTextures.TerrainTexture(s.photo, Color.Lerp(s.a, s.b, 0.5f), s.sat, 0.55f);
                File.WriteAllBytes(texPath, (photo ? photo : MakeTexture(s.a, s.b, s.grain, s.pattern, 1000 + i)).EncodeToPNG());
                if (photo) Object.DestroyImmediate(photo);
                AssetDatabase.ImportAsset(texPath);
                var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
                var layer = new TerrainLayer
                {
                    diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath),
                    tileSize = new Vector2(s.tile, s.tile),
                    smoothness = 0f,
                    metallic = 0f
                };
                // the set's OpenGL normal map, so the ground has relief under the sun (ART005)
                if (DetailTextures.Stylized.TryGetValue(s.photo, out var set))
                {
                    string nSrc = DetailTextures.StylizedPath(set, "normal_gl"), nPath = $"{dir}/{s.name}_normal.png";
                    if (File.Exists(nSrc))
                    {
                        File.Copy(nSrc, nPath, true);
                        AssetDatabase.ImportAsset(nPath);
                        var ni = (TextureImporter)AssetImporter.GetAtPath(nPath);
                        ni.textureType = TextureImporterType.NormalMap;
                        ni.wrapMode = TextureWrapMode.Repeat;
                        ni.maxTextureSize = 1024;
                        ni.SaveAndReimport();
                        layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(nPath);
                        layer.normalScale = 0.8f;
                    }
                }
                AssetDatabase.CreateAsset(layer, $"{dir}/{s.name}.terrainlayer");
                layers[i] = layer;
            }
            return layers;
        }

        /// <summary>Tileable noise texture; pattern 1 = paving slabs, 2 = chunky rubble.</summary>
        static Texture2D MakeTexture(Color a, Color b, float grain, int pattern, int seed)
        {
            const int N = 128;
            var rng = new System.Random(seed);
            var noise = new float[N, N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) noise[y, x] = (float)rng.NextDouble();
            // wrap-around blur => tileable soft noise
            var soft = new float[N, N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float s = 0; int c = 0;
                for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++) { s += noise[(y + dy + N) % N, (x + dx + N) % N]; c++; }
                soft[y, x] = s / c;
            }
            var tex = new Texture2D(N, N, TextureFormat.RGB24, true);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float v = Mathf.Clamp01((soft[y, x] - 0.5f) * 4f + 0.5f);
                v = Mathf.Lerp(v, noise[y, x], grain * 0.35f);
                var col = Color.Lerp(a, b, v);
                if (pattern == 1)
                {
                    // paving slab joints every 32 px, offset rows
                    int ox = (y / 32) % 2 == 0 ? 0 : 16;
                    if (y % 32 < 1 || (x + ox) % 32 < 1) col *= 0.78f;
                }
                else if (pattern == 2 && noise[y, x] > 0.93f) col *= 0.7f;
                col.a = 1;
                tex.SetPixel(x, y, col);
            }
            tex.Apply();
            return tex;
        }
    }
}
