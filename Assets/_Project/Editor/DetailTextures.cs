using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The world's surfaces (graphics remaster 2026-11-30): CC0 Poly Haven PBR sets (2K photos with roughness, OpenGL
    /// normal and ambient-occlusion maps) packed into two Texture2DArrays that ZS/Toon samples triplanar on every
    /// merged building, road and prop mesh:
    ///  - DetailArray: albedo RGB (sRGB) + roughness A, BC7
    ///  - DetailNormalArray: tangent normal RG + AO B + height A (linear), BC7
    /// Each vertex picks a layer (vertex alpha, see <see cref="DetailRules"/>); the vertex colour still tints it.
    /// Sources: SourceAssets/Textures/PolyHaven (sets already in the project) and SourceAssets/Remaster/graphics
    /// (sets and AO maps downloaded for the remaster; see Credits/graphics.md).
    /// Add a surface: put the set's 2K maps in one of those folders, add its id to <see cref="Layers"/>, add its row
    /// to the tables at the top of Shaders/Toon.shader (size, tint, wetness, grime, metal, normal) and map part names
    /// to it in <see cref="DetailRules"/>.
    /// </summary>
    public static class DetailTextures
    {
        public const string PolyHavenDir = "SourceAssets/Textures/PolyHaven";
        public const string RemasterDir = "SourceAssets/Remaster/graphics";
        /// <summary>Terrain normal maps converted to PNG at build time (read by TerrainBuilder through StylizedPath).</summary>
        public const string StylizedDir = "Library/ZSGraphicsCache";
        public const int Size = 2048;

        /// <summary>
        /// Terrain layers that get a normal map (TerrainBuilder looks the id up here and copies StylizedPath(set,
        /// "normal_gl")). Since the remaster these are the Poly Haven photo sets themselves, converted to PNG.
        /// </summary>
        public static readonly Dictionary<string, string> Stylized = new Dictionary<string, string>
        {
            { "leafy_grass", "leafy_grass" },
            { "brown_mud_leaves_01", "brown_mud_leaves_01" },
            { "concrete_pavement_02", "concrete_pavement_02" },
            { "rubble", "rubble" },
        };

        public static string StylizedPath(string set, string map) => Path.Combine(StylizedDir, set, $"{set}_{map}.png");

        // order = layer index used by the shader (keep in sync with DetailRules and Toon.shader's tables)
        public static readonly string[] Layers =
        {
            "red_brick_03",                 //  0 Brick
            "white_stucco_02",              //  1 Render (roughcast / pebbledash)
            "roof_slates_03",               //  2 Slate roof
            "asphalt_02",                   //  3 Asphalt
            "concrete_pavement_02",         //  4 Paving slabs
            "wood_floor_worn",              //  5 Wood (floors, furniture)
            "weathered_planks",             //  6 Planks
            "painted_metal_shutter",        //  7 Painted metal
            "dirty_carpet",                 //  8 Fabric
            "decrepit_wallpaper",           //  9 Wallpaper
            "castle_wall_slates",           // 10 Stone wall
            "rubble",                       // 11 Rubble
            "brown_mud_leaves_01",          // 12 Mud
            "leafy_grass",                  // 13 Grass
            "painted_plaster_wall",         // 14 Plaster (interiors, ceilings)
            "wood_peeling_paint_weathered", // 15 Painted wood (doors, frames, fences)
            "rust_coarse_01",               // 16 Rust
            "rough_concrete",               // 17 Kerb / raw concrete
            "concrete_wall_008",            // 18 Concrete wall
            "large_floor_tiles_02",         // 19 Floor tiles (shops, kitchens, lino)
        };

        /// <summary>A set's 2K map (map = diff, nor_gl, rough, ao), from the remaster folder or the older Poly Haven one.</summary>
        public static string MapPath(string set, string map)
        {
            foreach (var dir in new[] { RemasterDir, PolyHavenDir })
            {
                string p = Path.Combine(dir, set, $"{set}_{map}_2k.jpg");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static bool Available => MapPath(Layers[0], "diff") != null;

        static Texture2D LoadJpg(string path, bool linear)
        {
            if (path == null) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        /// <summary>The colour photo of a layer (2K), or null.</summary>
        public static Texture2D LoadLayerColour(string id) => LoadJpg(MapPath(id, "diff"), false);
        public static Texture2D LoadSource(string id) => LoadLayerColour(id);

        /// <summary>Bilinear resize via the GPU. linear: keep the values as they are (normal maps, masks).</summary>
        public static Texture2D Resize(Texture2D src, int size, bool linear = false)
        {
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, linear);
            t.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return t;
        }

        /// <summary>The map's pixels at Size x Size (resized when the file is another size); null when missing.</summary>
        static Color32[] Pixels(string set, string map, bool linear)
        {
            var t = LoadJpg(MapPath(set, map), linear);
            if (!t) return null;
            if (t.width != Size || t.height != Size)
            {
                var r = Resize(t, Size, linear);
                Object.DestroyImmediate(t);
                t = r;
            }
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        /// <summary>Packs one layer per element into a BC7 Texture2DArray with mips and saves it in genDir.</summary>
        static Texture2DArray PackArray(string genDir, string name, bool linear, System.Func<int, Color32[]> layer)
        {
            var arr = new Texture2DArray(Size, Size, Layers.Length, TextureFormat.BC7, true, linear)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8
            };
            for (int i = 0; i < Layers.Length; i++)
            {
                var px = layer(i);
                var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true, linear);
                t.SetPixels32(px);
                t.Apply(true);
                EditorUtility.CompressTexture(t, TextureFormat.BC7, TextureCompressionQuality.Fast);
                for (int mip = 0; mip < t.mipmapCount && mip < arr.mipmapCount; mip++)
                    arr.SetPixelData(t.GetPixelData<byte>(mip), mip, i);
                Object.DestroyImmediate(t);
            }
            arr.Apply(false, false);
            AssetDatabase.CreateAsset(arr, $"{genDir}/{name}.asset");
            return arr;
        }

        /// <summary>Builds Generated/DetailArray.asset (albedo + roughness). Returns null when the sources are missing.</summary>
        public static Texture2DArray BuildDetailArray(string genDir)
        {
            if (!Available) { Debug.LogError("[Detail] Poly Haven texture sets missing (SourceAssets/Textures/PolyHaven, SourceAssets/Remaster/graphics): the world stays untextured"); return null; }
            var t0 = System.DateTime.Now;
            int missing = 0;
            var arr = PackArray(genDir, "DetailArray", false, i =>
            {
                string set = Layers[i];
                var col = Pixels(set, "diff", false);
                var rough = Pixels(set, "rough", true);
                if (col == null) { missing++; Debug.LogError($"[Detail] {set}: no colour map"); col = Fill(new Color32(128, 128, 128, 255)); }
                for (int k = 0; k < col.Length; k++) col[k].a = rough != null ? rough[k].r : (byte)200;
                return col;
            });
            Debug.Log($"[Detail] albedo+roughness array: {Layers.Length} layers at {Size} (BC7) in {(System.DateTime.Now - t0).TotalSeconds:0.0}s, {missing} missing");
            MaterialLibrary.SurfaceAlbedo = arr;   // the rework-2 material library (MaterialLibrary.Surface)
            return arr;
        }

        /// <summary>
        /// Builds Generated/DetailNormalArray.asset: normal RG (OpenGL maps), AO in B, height in A (the colour map's
        /// luminance, normalised: puddles collect in the dark joints). Also writes the terrain's normal maps as PNG.
        /// </summary>
        public static Texture2DArray BuildNormalArray(string genDir)
        {
            if (!Available) return null;
            var t0 = System.DateTime.Now;
            int withAo = 0;
            var arr = PackArray(genDir, "DetailNormalArray", true, i =>
            {
                string set = Layers[i];
                var nrm = Pixels(set, "nor_gl", true) ?? Fill(new Color32(128, 128, 255, 255));
                var ao = Pixels(set, "ao", true);
                var col = Pixels(set, "diff", false);
                if (ao != null) withAo++;
                // height from luminance, normalised to mean 0.5
                var h = new float[nrm.Length];
                double mean = 0, sq = 0;
                for (int k = 0; k < h.Length; k++)
                {
                    float l = col != null ? (col[k].r * 0.2126f + col[k].g * 0.7152f + col[k].b * 0.0722f) / 255f : 0.5f;
                    h[k] = l; mean += l; sq += l * l;
                }
                mean /= h.Length;
                double std = System.Math.Sqrt(System.Math.Max(1e-6, sq / h.Length - mean * mean));
                for (int k = 0; k < nrm.Length; k++)
                {
                    nrm[k].b = ao != null ? ao[k].r : (byte)255;
                    nrm[k].a = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + (float)((h[k] - mean) / std) * 0.18f) * 255f);
                }
                return nrm;
            });
            // the terrain's normal maps (TerrainBuilder copies StylizedPath(set, "normal_gl"))
            foreach (var set in Stylized.Values)
            {
                string dst = StylizedPath(set, "normal_gl");
                if (File.Exists(dst)) continue;
                var t = LoadJpg(MapPath(set, "nor_gl"), true);
                if (!t) continue;
                var small = Resize(t, 1024, true);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.WriteAllBytes(dst, small.EncodeToPNG());
                Object.DestroyImmediate(t); Object.DestroyImmediate(small);
            }
            Debug.Log($"[Detail] normal+AO+height array: {Layers.Length} layers at {Size} (BC7), {withAo} with AO maps, in {(System.DateTime.Now - t0).TotalSeconds:0.0}s");
            return arr;
        }

        static Color32[] Fill(Color32 c)
        {
            var px = new Color32[Size * Size];
            for (int k = 0; k < px.Length; k++) px[k] = c;
            return px;
        }

        /// <summary>
        /// Colour texture for a terrain layer: the photo, kept close to its natural colour (the remaster's realism) and
        /// only nudged towards the palette colour. Returns null when the source is missing.
        /// </summary>
        public static Texture2D TerrainTexture(string id, Color tint, float saturation, float tintAmount)
        {
            var src = LoadLayerColour(id);
            if (!src) return null;
            const int n = 2048;
            var small = src.width == n ? src : Resize(src, n);
            var px = small.GetPixels();
            double mean = 0;
            for (int k = 0; k < px.Length; k++) mean += px[k].grayscale;
            mean /= px.Length;
            float sat = Mathf.Lerp(saturation, 1f, 0.55f) * 0.92f;
            float amount = tintAmount * 0.3f;
            for (int k = 0; k < px.Length; k++)
            {
                var c = px[k];
                float g = c.grayscale;
                var desat = Color.Lerp(new Color(g, g, g), c, sat);
                var shifted = desat * (float)(1.0 / System.Math.Max(0.05, mean)) * 0.5f;
                var tinted = new Color(tint.r * shifted.r * 2f, tint.g * shifted.g * 2f, tint.b * shifted.b * 2f);
                var o = Color.Lerp(desat, tinted, amount);
                o.a = 1f;
                px[k] = o;
            }
            var t = new Texture2D(n, n, TextureFormat.RGB24, true);
            t.SetPixels(px);
            t.Apply();
            if (small != src) Object.DestroyImmediate(small);
            Object.DestroyImmediate(src);
            return t;
        }

        // ------------------------------------------------------------------ grime map
        public const string GrimeMapPath = "Assets/_Project/Art/Remaster/graphics/GrimeMap.png";

        /// <summary>
        /// The world shader's grime and weather mask (1024, tileable, linear): R and B leak streaks (from the ambientCG
        /// Leaking 012A / 017A roughness maps: the streaks are the smoother lines), G a cloudy fBm noise for dirt and
        /// puddles. Written only when its bytes change, imported once.
        /// </summary>
        public static Texture2D EnsureGrimeMap()
        {
            const int n = 1024;
            float[] Streaks(string id)
            {
                var t = LoadJpg(Path.Combine(RemasterDir, id, "files", $"{id}_2K-JPG_Roughness.jpg"), true);
                if (!t) return null;
                var s = Resize(t, n, true);
                var px = s.GetPixels32();
                Object.DestroyImmediate(t); Object.DestroyImmediate(s);
                var v = new float[px.Length];
                double mean = 0, sq = 0;
                for (int k = 0; k < px.Length; k++) { v[k] = px[k].r / 255f; mean += v[k]; sq += v[k] * v[k]; }
                mean /= v.Length;
                double std = System.Math.Sqrt(System.Math.Max(1e-6, sq / v.Length - mean * mean));
                for (int k = 0; k < v.Length; k++) v[k] = Mathf.Clamp01((float)((mean - v[k]) / (2.2 * std)));
                return v;
            }
            var a = Streaks("Leaking012A");
            var b = Streaks("Leaking017A");
            if (a == null) Debug.LogError("[Grime] SourceAssets/Remaster/graphics/Leaking012A missing: walls get no leak streaks");
            var outPx = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int k = y * n + x;
                    float cloud = Fbm(x / (float)n, y / (float)n);
                    outPx[k] = new Color32((byte)((a != null ? a[k] : 0f) * 255f), (byte)(cloud * 255f), (byte)((b != null ? b[k] : 0f) * 255f), 255);
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(outPx);
            tex.Apply();
            var bytes = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            Directory.CreateDirectory(Path.GetDirectoryName(GrimeMapPath));
            bool changed = !File.Exists(GrimeMapPath) || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(GrimeMapPath), bytes);
            if (changed)
            {
                File.WriteAllBytes(GrimeMapPath, bytes);
                AssetDatabase.ImportAsset(GrimeMapPath, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = (TextureImporter)AssetImporter.GetAtPath(GrimeMapPath);
            if (ti && (ti.sRGBTexture || ti.wrapMode != TextureWrapMode.Repeat || ti.textureCompression != TextureImporterCompression.CompressedHQ))
            {
                ti.sRGBTexture = false;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(GrimeMapPath);
        }

        // ------------------------------------------------------------------ rework 2: grime decals (ART008)
        public const string GrimeDecalPath = "Assets/_Project/Art/Rework2/art/Decals/DV_GrimeDecals.png";

        /// <summary>
        /// The grime decal atlas for URP decal projectors (research: the environment-art note's P1-7, families 1-2; plan ART10), 2048,
        /// 2 x 2 cells: 0 leak streaks (from the ambientCG leak scans the walls already use), 1 soot plume, 2 moss and
        /// damp, 3 oil stain. Alpha carries the shape; colour is the dirt itself. MaterialLibrary.GrimeDecal places
        /// them. Written only when its bytes change.
        /// </summary>
        public static Texture2D EnsureGrimeDecals()
        {
            const int n = 2048, c = 1024;
            var px = new Color32[n * n];
            var grime = EnsureGrimeMap();
            Color32[] g = null; int gw = 0;
            if (grime)
            {
                var rt = RenderTexture.GetTemporary(1024, 1024, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                Graphics.Blit(grime, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var t = new Texture2D(1024, 1024, TextureFormat.RGBA32, false, true);
                t.ReadPixels(new Rect(0, 0, 1024, 1024), 0, 0); t.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                g = t.GetPixels32(); gw = 1024;
                Object.DestroyImmediate(t);
            }
            float Noise(float u, float v, int seed) => TileableFbm(u, v, 5, seed);
            for (int cell = 0; cell < 4; cell++)
            {
                int ox = (cell % 2) * c, oy = (cell / 2) * c;
                for (int y = 0; y < c; y++)
                    for (int x = 0; x < c; x++)
                    {
                        float u = x / (float)c, v = y / (float)c;           // v = 0 at the bottom of the cell
                        float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v)) * 12f);
                        float a = 0f; Color col = Color.black;
                        float nz = Noise(u, v, 11 + cell);
                        switch (cell)
                        {
                            case 0:   // leaks: the wall scans' streaks, strongest at the top, fading down
                                float s = g != null ? g[(y % gw) * gw + (x % gw)].r / 255f : nz;
                                a = Mathf.Clamp01(s * 1.4f) * Mathf.SmoothStep(0f, 1f, v * 1.2f) * (0.6f + 0.4f * nz);
                                col = new Color(0.16f, 0.14f, 0.11f);
                                break;
                            case 1:   // soot: a plume rising from the bottom middle (above a burnt window or door)
                                float dx = (u - 0.5f) / (0.18f + 0.32f * v), dy = v;
                                a = Mathf.Clamp01(1f - dx * dx) * Mathf.Clamp01(1.15f - dy) * (0.55f + 0.6f * nz);
                                a = Mathf.Clamp01(a * 1.3f);
                                col = new Color(0.035f, 0.032f, 0.03f);
                                break;
                            case 2:   // moss and damp: blotches, thicker low (north faces, under downpipes)
                                float m = Mathf.SmoothStep(0.48f, 0.68f, nz + (0.35f - v) * 0.35f);
                                a = m * 0.9f;
                                col = Color.Lerp(new Color(0.10f, 0.13f, 0.05f), new Color(0.20f, 0.24f, 0.10f), Noise(u * 3f % 1f, v * 3f % 1f, 77));
                                break;
                            default:  // oil: a dark pool with a darker rim and a few drips
                                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) / (0.30f + 0.12f * (nz - 0.5f));
                                a = Mathf.Clamp01((1f - r) * 6f) * 0.85f + Mathf.Clamp01(1f - Mathf.Abs(r - 0.95f) * 12f) * 0.1f;
                                col = new Color(0.025f, 0.024f, 0.026f);
                                break;
                        }
                        a *= edge;
                        px[(oy + y) * n + ox + x] = new Color32((byte)(col.r * 255), (byte)(col.g * 255), (byte)(col.b * 255), (byte)(Mathf.Clamp01(a) * 255));
                    }
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(px); tex.Apply();
            var bytes = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            Directory.CreateDirectory(Path.GetDirectoryName(GrimeDecalPath));
            if (!File.Exists(GrimeDecalPath) || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(GrimeDecalPath), bytes))
            {
                File.WriteAllBytes(GrimeDecalPath, bytes);
                AssetDatabase.ImportAsset(GrimeDecalPath, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = (TextureImporter)AssetImporter.GetAtPath(GrimeDecalPath);
            if (ti && (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp))
            {
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(GrimeDecalPath);
            MaterialLibrary.GrimeDecalAtlas = atlas;
            // the shared decal material, saved next to the atlas (a projector keeps a reference to an asset only)
            var sh = Shader.Find("Shader Graphs/Decal");
            if (!sh) { Debug.LogError("[Grime] URP decal shader (Shader Graphs/Decal) not found: no grime decals"); return atlas; }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialLibrary.GrimeDecalMaterialPath);
            if (!mat) { mat = new Material(sh) { name = "DV_GrimeDecals" }; AssetDatabase.CreateAsset(mat, MaterialLibrary.GrimeDecalMaterialPath); }
            mat.shader = sh;
            mat.enableInstancing = true;
            if (mat.HasProperty("Base_Map")) mat.SetTexture("Base_Map", atlas);
            if (mat.HasProperty("_AffectNormal")) mat.SetFloat("_AffectNormal", 0f);
            EditorUtility.SetDirty(mat);
            return atlas;
        }

        // tileable value-noise fBm on the unit square (each octave's lattice wraps)
        static float Fbm(float u, float v) => TileableFbm(u, v, 6, 0);

        /// <summary>Tileable value-noise fBm on the unit square, 5 octaves from basePeriod cells (each lattice wraps).</summary>
        public static float TileableFbm(float u, float v, int basePeriod, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int period = basePeriod;
            for (int o = 0; o < 5; o++)
            {
                sum += amp * ValueNoise(u * period, v * period, period, o + seed * 17);
                norm += amp; amp *= 0.5f; period *= 2;
            }
            return Mathf.Clamp01(sum / norm);
        }

        static float ValueNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float H(int ix, int iy)
            {
                ix = ((ix % period) + period) % period; iy = ((iy % period) + period) % period;
                uint h = (uint)(ix * 374761393 + iy * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
            float a = Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), fx);
            float b = Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), fx);
            return Mathf.Lerp(a, b, fy);
        }
    }

    /// <summary>Which surface layer a merged part gets, from its name, colour and what kind of prefab it's in.</summary>
    public static class DetailRules
    {
        public const int None = -1, Brick = 0, Render = 1, Slate = 2, Asphalt = 3, Concrete = 4, Wood = 5, Planks = 6,
            Metal = 7, Fabric = 8, Wallpaper = 9, Stone = 10, Rubble = 11, Mud = 12, Grass = 13,
            Plaster = 14, PaintedWood = 15, Rust = 16, Kerb = 17, ConcreteWall = 18, FloorTiles = 19;

        static bool Has(string n, params string[] keys) { foreach (var k in keys) if (n.Contains(k)) return true; return false; }

        public static int Index(string part, Color c, string context)
        {
            string n = (part ?? "").ToLowerInvariant();
            float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            bool brownish = c.r > c.b * 1.35f && c.g > c.b * 1.05f && lum < 0.7f;
            bool reddish = c.r > c.g * 1.3f && c.r > c.b * 1.35f && lum < 0.55f;
            bool grey = Mathf.Abs(c.r - c.g) < 0.06f && Mathf.Abs(c.g - c.b) < 0.08f;

            // the building kit (rework 2, Editor/Buildings): a part named "Piece#surface" says its surface itself
            int tag = n.IndexOf('#');
            if (tag >= 0)
            {
                int end = n.IndexOf('|', tag);
                int k = TagLayer(end > tag ? n.Substring(tag + 1, end - tag - 1) : n.Substring(tag + 1));
                if (k > -2) return k;
            }

            if (Has(n, "glass", "pane", "windshield", "windscreen", "bulb", "lamp", "light", "glow", "lens", "spray", "sign", "letter",
                    "grime", "blood", "stain", "hole", "tv", "screen", "stripe", "eye", "tooth")) return None;

            // small things named clean, smoke and puffs keep a plain colour
            if (Has(n, "clean", "smoke", "puff")) return None;
            // MAP010 (tenth playtest, flat panels in the houses): appliances and lockers were kept "plain painted", which
            // drew 1-2 m² doors and sides in one flat colour (the green staff-room lockers, every white fridge); they take
            // the painted-metal surface now, tinted by their own colour
            if (Has(n, "fridge", "freezer", "cooker", "washer", "microwave", "till", "locker")) return Metal;
            if (Has(n, "pulpit", "lectern")) return Wood;
            if (Has(n, "rusty")) return Rust;

            if (context == "Roads")
            {
                if (lum < 0.42f) return Asphalt;     // the road grey has luminance 0.356; kerbs and pavements (0.55) are slabs
                return grey && lum < 0.75f ? Concrete : None;
            }

            if (context == "Props")
            {
                if (Has(n, "wheel", "tyre", "tire", "hub", "rim")) return None;
                if (Has(n, "body", "cab", "hood", "bonnet", "roof", "trunk", "bumper", "door", "panel", "fender", "chassis", "lightbar")) return Metal;
                if (Has(n, "tent", "canvas", "groundsheet", "sandbag", "bag", "cushion", "seat", "mattress", "cot")) return Fabric;
                if (Has(n, "rubble", "debris", "chunk", "pile", "rock")) return Rubble;
                if (Has(n, "plank", "board", "slat", "crate", "pallet", "log", "pegboard", "barricade")) return Planks;
                if (Has(n, "fence", "gate", "picket")) return PaintedWood;
                if (Has(n, "block", "barrier", "bollard", "kerb", "slab", "concrete")) return grey ? Kerb : Metal;
                if (brownish) return Wood;
                return Metal; // car bodies, bins, lamp posts, barriers, containers
            }

            // buildings, landmarks and their furniture
            if (Has(n, "wallpaper")) return Wallpaper;
            if (Has(n, "carpet", "sleepingbag", "blanket")) return Fabric;
            if (Has(n, "lino", "tile")) return FloorTiles;   // shop floors were large flat-white slabs
            // MAP010 (rework 3b): the board a printed map hangs on is wood ("MapBacking" fell under "map": flat); the
            // safehouse's supply crate is boarded (it was a flat olive box, 0.9 x 0.75 m)
            if (Has(n, "backing")) return Wood;
            if (Has(n, "crate")) return Planks;
            if (Has(n, "mirror", "poster", "map", "paper", "candle", "screen")) return None;
            if (Has(n, "pallet", "cardboard")) return Planks;
            if (Has(n, "rollerdoor", "cladding", "racking", "pump", "canopy")) return Metal;   // the petrol canopy was a big flat white slab
            if (Has(n, "sandbag", "sack")) return Fabric;
            if (Has(n, "roofslab", "ridge", "spire", "steeple", "dome") || n == "roof" || n.StartsWith("roof|")) return Slate;
            if (Has(n, "door", "shutter", "frame", "fence", "gate")) return PaintedWood;
            if (Has(n, "board", "plank", "pew", "brokendoor")) return Planks;
            if (Has(n, "couch", "sofa", "cushion", "bed", "cot", "curtain", "rug", "mattress", "armchair")) return Fabric;
            if (Has(n, "rail", "pipe", "acunit", "radiator", "gutter")) return Metal;
            if (Has(n, "ceiling")) return Plaster;
            if (Has(n, "floor") && !Has(n, "upperfloor")) return Wood;
            if (Has(n, "table", "shelf", "cabinet", "counter", "drawer", "stair", "bench", "pegboard", "desk", "wardrobe", "bookcase")) return Wood;
            if (Has(n, "chimney", "stack", "brick")) return Brick;
            if (Has(n, "debris", "rubble")) return Rubble;
            if (Has(n, "foundation", "step", "sill", "lintel", "kerb", "parapet", "column", "pillar", "pilaster", "gravestone", "cornice", "quoin", "portico", "arch"))
                return grey ? Kerb : Stone;
            if (Has(n, "gardenwall")) return reddish ? Brick : Stone;
            // interior partitions (parts under a "Walls" node) are plastered, outside walls are brick, stone or render
            if (n.EndsWith("|walls")) return reddish ? Brick : Plaster;
            if (Has(n, "wall", "shell", "upperfloor", "gable", "facade", "nave", "tower", "belfry", "body", "block"))
                return reddish ? Brick : (grey && lum < 0.6f ? Stone : Render);
            return None;
        }

        /// <summary>Layer for a kit surface tag (-1 = none, -2 = unknown tag: fall back to the name rules).</summary>
        public static int TagLayer(string tag)
        {
            switch (tag)
            {
                case "none": return None;
                case "brick": return Brick;
                case "render": return Render;
                case "slate": return Slate;
                case "concrete": return Concrete;
                case "asphalt": return Asphalt;
                case "grass": return Grass;
                case "mud": return Mud;
                case "wood": return Wood;
                case "planks": return Planks;
                case "metal": return Metal;
                case "fabric": return Fabric;
                case "stone": return Stone;
                case "rubble": return Rubble;
                case "plaster": return Plaster;
                case "paint": return Plaster;             // the peeling-paint photo read as camouflage on joinery
                case "paintedwood": return PaintedWood;
                case "rust": return Rust;
                case "kerb": return Kerb;
                case "concretewall": return ConcreteWall;
                case "tiles": return FloorTiles;
                default: return -2;
            }
        }

        /// <summary>Vertex-colour alpha that tells the shader which layer to use (1 = no detail); 32 levels.</summary>
        public static float Alpha(int index) => index < 0 ? 1f : (index + 0.5f) / 32f;
    }
}
