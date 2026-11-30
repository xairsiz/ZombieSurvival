using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Turns the CC0 photo textures in SourceAssets/Textures (Poly Haven) into
    ///  - a Texture2DArray of grey "detail" layers the toon shader multiplies over merged meshes
    ///    (each vertex picks a layer: brick, render, slate, wood...), and
    ///  - toned-down colour textures for the terrain layers.
    /// Add a new surface: drop a tileable JPG in SourceAssets/Textures, add it to <see cref="Layers"/>,
    /// and map part names to it in <see cref="DetailRules"/>.
    /// </summary>
    public static class DetailTextures
    {
        public const string SourceDir = "SourceAssets/Textures";
        public const string StylizedDir = "SourceAssets/Textures/FreeStylized";
        // 1024 since the overhaul (ART005): the detail reads up close now that it also carries normals
        public const int Size = 1024;

        /// <summary>
        /// Layers that take a FreeStylized texture set (hand-painted PBR, custom CC0) instead of the Poly Haven photo:
        /// its colour map gives the detail and its OpenGL normal map the relief. Asphalt, slate, the interior floor,
        /// fabric, wallpaper and rubble keep their photos (the stylised asphalt has road lines baked in and the roof
        /// tiles are fantasy fish-scales; see the References note on the asset sites).
        /// </summary>
        public static readonly System.Collections.Generic.Dictionary<string, string> Stylized = new System.Collections.Generic.Dictionary<string, string>
        {
            { "red_brick_03", "bricks_wall_02" },
            { "gravel_embedded_concrete", "plaster_wall_01" },
            { "concrete_pavement_02", "concrete_slabs_01" },
            { "weathered_planks", "wood_planks_18" },
            { "rusty_metal_02", "rusted_metal_paint_01" },
            { "castle_wall_slates", "bricks_wall_13" },
            { "brown_mud_leaves_01", "ground_08" },
            { "leafy_grass", "grass_04" },
        };

        public static string StylizedPath(string set, string map) => Path.Combine(StylizedDir, set, $"{set}_{map}.png");

        static Texture2D LoadPng(string path, bool linear)
        {
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        /// <summary>The colour source for a layer: the stylised set when there is one, else the photo.</summary>
        public static Texture2D LoadLayerColour(string id)
        {
            if (Stylized.TryGetValue(id, out var set))
            {
                var t = LoadPng(StylizedPath(set, "color"), false);
                if (t) return t;
            }
            return LoadSource(id);
        }

        // order = layer index used by the shader (keep in sync with DetailRules and Toon.shader's scale table)
        public static readonly string[] Layers =
        {
            "red_brick_03", "gravel_embedded_concrete", "roof_slates_03", "asphalt_02", "concrete_pavement_02",
            "wood_floor_worn", "weathered_planks", "rusty_metal_02", "poly_wool_herringbone", "decrepit_wallpaper",
            "castle_wall_slates", "rubble", "brown_mud_leaves_01", "leafy_grass",
        };

        public static string SourcePath(string id) => Path.Combine(SourceDir, id + "_diff_1k.jpg");
        public static bool Available => File.Exists(SourcePath(Layers[0]));

        public static Texture2D LoadSource(string id)
        {
            string p = SourcePath(id);
            if (!File.Exists(p)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGB24, false, false);
            t.LoadImage(File.ReadAllBytes(p));
            return t;
        }

        /// <summary>Bilinear resize via the GPU. linear: keep the values as they are (normal maps).</summary>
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

        /// <summary>Builds Generated/DetailArray.asset. Returns null when the source textures are missing.</summary>
        public static Texture2DArray BuildDetailArray(string genDir)
        {
            if (!Available) { Debug.LogWarning("[Detail] SourceAssets/Textures missing: buildings stay untextured"); return null; }
            var arr = new Texture2DArray(Size, Size, Layers.Length, TextureFormat.R8, true, true)
            {
                name = "DetailArray", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4
            };
            for (int i = 0; i < Layers.Length; i++)
            {
                var src = LoadLayerColour(Layers[i]);
                var small = Resize(src, Size);
                var px = small.GetPixels();
                // luminance, then normalise to mean 0.5 with a fixed contrast so every layer has the same strength
                double mean = 0, sq = 0;
                var lum = new float[px.Length];
                for (int k = 0; k < px.Length; k++)
                {
                    var c = px[k].linear;
                    lum[k] = c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
                    mean += lum[k]; sq += lum[k] * lum[k];
                }
                mean /= px.Length;
                double std = System.Math.Sqrt(System.Math.Max(1e-6, sq / px.Length - mean * mean));
                var outPx = new Color[px.Length];
                for (int k = 0; k < px.Length; k++)
                {
                    float d = Mathf.Clamp01(0.5f + (float)((lum[k] - mean) / std) * 0.17f);
                    outPx[k] = new Color(d, d, d, 1f);
                }
                arr.SetPixels(outPx, i, 0);
                Object.DestroyImmediate(src); Object.DestroyImmediate(small);
            }
            arr.Apply(true, false);
            AssetDatabase.CreateAsset(arr, genDir + "/DetailArray.asset");
            return arr;
        }

        /// <summary>
        /// Builds Generated/DetailNormalArray.asset (ART005): one tangent-space normal map per detail layer, stored as
        /// RG (x, y; the shader rebuilds z). Stylised sets bring their own OpenGL normal map; photo layers get a normal
        /// derived from their luminance, so every surface gets relief under the sun.
        /// </summary>
        public static Texture2DArray BuildNormalArray(string genDir)
        {
            if (!Available) return null;
            var arr = new Texture2DArray(Size, Size, Layers.Length, TextureFormat.RG16, true, true)
            {
                name = "DetailNormalArray", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4
            };
            int fromSets = 0;
            for (int i = 0; i < Layers.Length; i++)
            {
                Color[] outPx = null;
                if (Stylized.TryGetValue(Layers[i], out var set))
                {
                    var nm = LoadPng(StylizedPath(set, "normal_gl"), true);
                    if (nm)
                    {
                        var small = Resize(nm, Size, true);
                        var px = small.GetPixels();
                        outPx = new Color[px.Length];
                        for (int k = 0; k < px.Length; k++) outPx[k] = new Color(px[k].r, px[k].g, 0f, 1f);
                        Object.DestroyImmediate(nm); Object.DestroyImmediate(small);
                        fromSets++;
                    }
                }
                if (outPx == null)
                {
                    // derive: luminance as height, central differences with wrap-around (the textures tile)
                    var src = LoadSource(Layers[i]);
                    var small = Resize(src, Size);
                    var px = small.GetPixels();
                    var h = new float[px.Length];
                    for (int k = 0; k < px.Length; k++) { var c = px[k].linear; h[k] = c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f; }
                    outPx = new Color[px.Length];
                    const float strength = 3.2f;
                    for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = h[y * Size + (x + 1) % Size] - h[y * Size + (x - 1 + Size) % Size];
                        float dy = h[((y + 1) % Size) * Size + x] - h[((y - 1 + Size) % Size) * Size + x];
                        var n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                        outPx[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, 0f, 1f);
                    }
                    Object.DestroyImmediate(src); Object.DestroyImmediate(small);
                }
                arr.SetPixels(outPx, i, 0);
            }
            arr.Apply(true, false);
            AssetDatabase.CreateAsset(arr, genDir + "/DetailNormalArray.asset");
            Debug.Log($"[Detail] normal array: {Layers.Length} layers at {Size}, {fromSets} from FreeStylized sets, the rest derived from their photos");
            return arr;
        }

        /// <summary>
        /// Stylised colour texture for a terrain layer: the photo, desaturated and pulled towards the palette
        /// colour so it sits with the cartoon buildings. Returns null when the source is missing.
        /// </summary>
        public static Texture2D TerrainTexture(string id, Color tint, float saturation, float tintAmount)
        {
            var src = LoadLayerColour(id);       // the FreeStylized set when the layer has one (ART005)
            if (!src) return null;
            var small = Resize(src, 1024);
            var px = small.GetPixels();
            double mean = 0;
            for (int k = 0; k < px.Length; k++) mean += px[k].grayscale;
            mean /= px.Length;
            for (int k = 0; k < px.Length; k++)
            {
                var c = px[k];
                float g = c.grayscale;
                var desat = Color.Lerp(new Color(g, g, g), c, saturation);
                // keep the texture's light/dark detail but move its average colour to the palette tint
                var shifted = desat * (float)(1.0 / System.Math.Max(0.05, mean)) * 0.5f;
                var tinted = new Color(tint.r * shifted.r * 2f, tint.g * shifted.g * 2f, tint.b * shifted.b * 2f);
                var o = Color.Lerp(desat, tinted, tintAmount);
                o.a = 1f;
                px[k] = o;
            }
            var t = new Texture2D(1024, 1024, TextureFormat.RGB24, true);
            t.SetPixels(px);
            t.Apply();
            Object.DestroyImmediate(src); Object.DestroyImmediate(small);
            return t;
        }
    }

    /// <summary>Which detail layer a merged part gets, from its name, colour and what kind of prefab it's in.</summary>
    public static class DetailRules
    {
        public const int None = -1, Brick = 0, Render = 1, Slate = 2, Asphalt = 3, Concrete = 4, Wood = 5, Planks = 6,
            Metal = 7, Fabric = 8, Wallpaper = 9, Stone = 10, Rubble = 11, Mud = 12, Grass = 13;

        static bool Has(string n, params string[] keys) { foreach (var k in keys) if (n.Contains(k)) return true; return false; }

        public static int Index(string part, Color c, string context)
        {
            string n = (part ?? "").ToLowerInvariant();
            float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            bool brownish = c.r > c.b * 1.35f && c.g > c.b * 1.05f && lum < 0.7f;
            bool reddish = c.r > c.g * 1.3f && c.r > c.b * 1.35f && lum < 0.55f;
            bool grey = Mathf.Abs(c.r - c.g) < 0.06f && Mathf.Abs(c.g - c.b) < 0.08f;

            if (Has(n, "glass", "pane", "windshield", "windscreen", "bulb", "lamp", "light", "glow", "lens", "spray", "sign", "letter",
                    "grime", "blood", "stain", "hole", "tv", "screen", "stripe", "eye", "tooth")) return None;

            // appliances and anything named clean keep a plain painted surface
            if (Has(n, "fridge", "freezer", "cooker", "washer", "microwave", "till", "locker", "clean", "smoke", "puff")) return None;
            if (Has(n, "rusty")) return Metal;

            if (context == "Roads")
            {
                if (lum < 0.42f) return Asphalt;     // the overhaul's road grey has luminance 0.356; kerbs (0.55) stay concrete
                return grey && lum < 0.75f ? Concrete : None;
            }

            if (context == "Props")
            {
                if (Has(n, "wheel", "tyre", "tire", "hub", "rim")) return None;
                if (Has(n, "body", "cab", "hood", "bonnet", "roof", "trunk", "bumper", "door", "panel", "fender", "chassis", "lightbar")) return Metal;
                if (Has(n, "tent", "canvas", "groundsheet", "sandbag", "bag", "cushion", "seat", "mattress", "cot")) return Fabric;
                if (Has(n, "rubble", "debris", "chunk", "pile", "rock")) return Rubble;
                if (Has(n, "plank", "board", "slat", "crate", "pallet", "log", "pegboard", "barricade")) return Planks;
                if (brownish) return Wood;
                return Metal; // car bodies, bins, lamp posts, barriers, containers
            }

            // buildings, landmarks and their furniture
            if (Has(n, "wallpaper")) return Wallpaper;
            if (Has(n, "carpet", "sleepingbag", "blanket")) return Fabric;
            if (Has(n, "lino", "tile", "mirror", "poster", "map", "paper", "candle", "screen")) return None;
            if (Has(n, "pallet", "cardboard")) return Planks;
            if (Has(n, "rollerdoor", "cladding", "racking", "pump", "canopy")) return Has(n, "canopy") ? None : Metal;
            if (Has(n, "roofslab", "ridge", "spire", "steeple", "dome") || n == "roof") return Slate;
            if (Has(n, "board", "plank", "pew", "brokendoor", "door", "shutter")) return Planks;
            if (Has(n, "couch", "sofa", "cushion", "bed", "cot", "curtain", "rug", "mattress", "armchair")) return Fabric;
            if (Has(n, "rail", "pipe", "acunit", "radiator", "gutter")) return Metal;
            if (Has(n, "floor") && !Has(n, "upperfloor")) return Wood;
            if (Has(n, "table", "shelf", "cabinet", "counter", "drawer", "stair", "bench", "pegboard", "desk", "wardrobe", "bookcase")) return Wood;
            if (Has(n, "chimney", "stack", "brick")) return Brick;
            if (Has(n, "debris", "rubble")) return Rubble;
            if (Has(n, "foundation", "step", "sill", "lintel", "kerb", "parapet", "column", "pillar", "pilaster", "gravestone", "cornice", "quoin", "portico", "arch"))
                return grey ? Concrete : Stone;
            if (Has(n, "gardenwall")) return reddish ? Brick : Stone;
            if (Has(n, "wall", "shell", "upperfloor", "gable", "facade", "nave", "tower", "belfry", "body", "block"))
                return reddish ? Brick : (grey && lum < 0.6f ? Stone : Render);
            return None;
        }

        /// <summary>Vertex-colour alpha that tells the shader which layer to use (1 = no detail).</summary>
        public static float Alpha(int index) => index < 0 ? 1f : (index + 0.5f) / 16f;
    }
}
