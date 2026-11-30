using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Riverside kit: real PBR materials from the CC0 Poly Haven textures in SourceAssets/Remaster/riverside (copied to
    /// Art/Remaster/riverside with a smoothness map made from each roughness map), Poly Haven models, painted shop
    /// signs rasterised from Barlow Condensed, the procedural water/foam/mist textures, and a small mesh builder with
    /// metre UVs so stone and slate keep a steady texel density.
    /// </summary>
    public partial class RiversideRegion
    {
        const string SrcDir = "SourceAssets/Remaster/riverside";
        const string ArtDir = "Assets/_Project/Art/Remaster/riverside";

        static Shader lit, unlit;
        readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        readonly List<GameObject> treePrefabs = new List<GameObject>();
        readonly Dictionary<string, List<GameObject>> carPrefabs = new Dictionary<string, List<GameObject>>();
        Transform trees, cars, kitProps;

        // id, metres one texture repeat covers, resolution
        static readonly (string id, string res)[] TextureSets =
        {
            ("castle_wall_varriation", "2k"), ("stone_brick_wall_001", "2k"), ("rock_wall_08", "2k"), ("stone_wall_04", "2k"),
            ("roof_slates_03", "2k"), ("painted_plaster_wall", "2k"), ("river_small_rocks", "2k"), ("dry_river_pebbles", "2k"),
            ("mossy_rock", "2k"), ("asphalt_02", "2k"), ("pavement_03", "2k"), ("concrete_wall_008", "2k"), ("leafy_grass", "2k"),
            ("sparse_grass", "2k"), ("forest_leaves_02", "2k"), ("factory_brick", "2k"), ("red_brick", "2k"), ("yellow_bricks", "2k"),
            ("weathered_planks", "2k"), ("distressed_painted_planks", "2k"), ("worn_corrugated_iron", "2k"), ("rusty_corrugated_iron", "2k"),
            ("cobblestone_floor_04", "2k"), ("gravel_floor", "2k"), ("park_dirt", "2k"), ("rough_linen", "2k"), ("rusty_metal_02", "2k"),
            ("grassy_cobblestone", "2k"),
        };

        public static readonly string[] ModelIds =
        {
            "painted_wooden_chair_01", "round_wooden_table_02", "ceramic_vase_01", "dartboard", "wine_barrel_01", "wooden_crate_01",
            "watering_can_metal_01", "rusted_spade_01", "old_tyre", "trashbag", "painted_wooden_bench", "plastic_monobloc_chair_01",
            "shrub_03", "fern_02", "rock_07", "planter_box_01", "utility_box_01", "covered_car", "bar_chair_round_01", "compost_bags",
        };
        static readonly HashSet<string> Foliage = new HashSet<string> { "shrub_03", "fern_02" };

        // ------------------------------------------------------------------ preparation
        void PrepareKit()
        {
            lit = Shader.Find("Universal Render Pipeline/Lit");
            unlit = Shader.Find("Universal Render Pipeline/Unlit");
            mats.Clear(); models.Clear(); treePrefabs.Clear(); carPrefabs.Clear();
            PrototypeBuilder.EnsureFolder(ArtDir);
            PrototypeBuilder.EnsureFolder(C.genDir + "/Materials");
            PrototypeBuilder.EnsureFolder(C.genDir + "/Textures");
            CopySources();
            BuildMaterials();
            ImportModels();
            // the shared surface textures the toon kit (furniture, Blender props) uses; the full build already made them
            if (!MeshCombiner.DetailArray && DetailTextures.Available)
            {
                MeshCombiner.DetailArray = DetailTextures.BuildDetailArray(PrototypeBuilder.GenDir);
                MeshCombiner.DetailNormalArray = DetailTextures.BuildNormalArray(PrototypeBuilder.GenDir);
                PropImporter.ClearCache();
            }
            if (!GraffitiKit.Ready) GraffitiKit.Bake(PrefabBaker.GenDir);
            trees = BuildKit.Node(root, "Trees", Vector3.zero).transform;
            cars = BuildKit.Node(root, "Cars", Vector3.zero).transform;
            kitProps = BuildKit.Node(root, "KitProps", Vector3.zero).transform;
            LoadTreesAndCars();
        }

        /// <summary>Copies the colour and normal maps into the project and makes the smoothness maps (once).</summary>
        void CopySources()
        {
            var fresh = new List<string>();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var (id, res) in TextureSets) CopySet(id, res, false, fresh);
                foreach (var id in ModelIds)
                {
                    CopySet(id, "1k", Foliage.Contains(id), fresh);
                    string fbxFrom = $"{SrcDir}/{id}/{id}.fbx", fbxTo = $"{ArtDir}/{id}/{id}.fbx";
                    if (File.Exists(fbxFrom) && !File.Exists(fbxTo)) { File.Copy(fbxFrom, fbxTo); fresh.Add(fbxTo); }
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var (id, res) in TextureSets) ConfigureSet(id, res == "2k" ? 2048 : 1024);
            foreach (var id in ModelIds) ConfigureSet(id, 1024);
            if (fresh.Count > 0) Debug.Log($"[Riverside] copied {fresh.Count} source files into {ArtDir}");
        }

        void CopySet(string id, string res, bool alpha, List<string> fresh)
        {
            string dir = $"{ArtDir}/{id}";
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            foreach (var map in new[] { "diff", "nor_gl" })
            {
                string from = $"{SrcDir}/{id}/{id}_{map}_{res}.jpg", to = $"{dir}/{id}_{map}.jpg";
                if (File.Exists(from) && !File.Exists(to)) { File.Copy(from, to); fresh.Add(to); }
            }
            // metallic/smoothness map: black, smoothness (1 - roughness) in alpha, at most 1K
            string gloss = $"{dir}/{id}_gloss.png", rough = $"{SrcDir}/{id}/{id}_rough_{res}.jpg";
            if (!File.Exists(gloss) && File.Exists(rough))
            {
                var t = new Texture2D(2, 2, TextureFormat.RGB24, false, true);
                t.LoadImage(File.ReadAllBytes(rough));
                int size = Mathf.Min(1024, t.width);
                var small = size == t.width ? t : DetailTextures.Resize(t, size, true);
                var px = small.GetPixels32();
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, (byte)(255 - px[i].g));
                var o = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                o.SetPixels32(px); o.Apply();
                File.WriteAllBytes(gloss, o.EncodeToPNG());
                Object.DestroyImmediate(o); if (small != t) Object.DestroyImmediate(small); Object.DestroyImmediate(t);
                fresh.Add(gloss);
            }
            // foliage: colour with the cut-out mask in alpha
            if (alpha)
            {
                string cut = $"{dir}/{id}_cutout.png", diffSrc = $"{SrcDir}/{id}/{id}_diff_{res}.jpg", aSrc = $"{SrcDir}/{id}/{id}_alpha_{res}.jpg";
                if (!File.Exists(cut) && File.Exists(diffSrc) && File.Exists(aSrc))
                {
                    var d = new Texture2D(2, 2, TextureFormat.RGB24, false, false); d.LoadImage(File.ReadAllBytes(diffSrc));
                    var a = new Texture2D(2, 2, TextureFormat.RGB24, false, true); a.LoadImage(File.ReadAllBytes(aSrc));
                    var dp = d.GetPixels32(); var ap = a.width == d.width ? a.GetPixels32() : DetailTextures.Resize(a, d.width, true).GetPixels32();
                    for (int i = 0; i < dp.Length; i++) dp[i].a = ap[i].g;
                    var o = new Texture2D(d.width, d.height, TextureFormat.RGBA32, true, false);
                    o.SetPixels32(dp); o.Apply();
                    File.WriteAllBytes(cut, o.EncodeToPNG());
                    Object.DestroyImmediate(o); Object.DestroyImmediate(d); Object.DestroyImmediate(a);
                    fresh.Add(cut);
                }
            }
        }

        static void ConfigureSet(string id, int maxSize)
        {
            string dir = $"{ArtDir}/{id}";
            void Set(string path, bool normal, bool srgb, bool alphaTransparent)
            {
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!ti) return;
                bool dirty = false;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type) { ti.textureType = type; dirty = true; }
                if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
                if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
                if (ti.mipmapEnabled != true) { ti.mipmapEnabled = true; dirty = true; }
                if (alphaTransparent && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.45f; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            Set($"{dir}/{id}_diff.jpg", false, true, false);
            Set($"{dir}/{id}_nor_gl.jpg", true, false, false);
            Set($"{dir}/{id}_gloss.png", false, false, false);
            Set($"{dir}/{id}_cutout.png", false, true, true);
        }

        static Texture2D LoadTex(string id, string map) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/{id}/{id}_{map}");

        // ------------------------------------------------------------------ materials
        Material SaveMat(Material m)
        {
            string path = $"{C.genDir}/Materials/{m.name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>URP Lit with a Poly Haven texture set; metres = size of one texture repeat.</summary>
        Material Pbr(string key, string id, float metres, Color tint, float smooth = 1f, float bump = 1f)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = new Material(lit) { name = "Riv_" + key, enableInstancing = true };
            var diff = LoadTex(id, "diff.jpg");
            if (!diff) Debug.LogError($"[Riverside] texture set {id} missing: {key} is untextured");
            m.SetTexture("_BaseMap", diff); m.SetTexture("_MainTex", diff);
            m.SetColor("_BaseColor", tint); m.SetColor("_Color", tint);
            var nor = LoadTex(id, "nor_gl.jpg");
            if (nor) { m.SetTexture("_BumpMap", nor); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
            var gloss = LoadTex(id, "gloss.png");
            if (gloss) { m.SetTexture("_MetallicGlossMap", gloss); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", smooth); }
            else m.SetFloat("_Smoothness", 0.25f * smooth);
            m.SetFloat("_Metallic", 0f);
            var s = new Vector2(1f / metres, 1f / metres);
            m.SetTextureScale("_BaseMap", s); m.SetTextureScale("_MainTex", s);
            mats[key] = SaveMat(m);
            return m;
        }

        Material Plain(string key, Color c, float smooth = 0.3f, float metal = 0f, Color? emission = null)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = new Material(lit) { name = "Riv_" + key, enableInstancing = true };
            m.SetColor("_BaseColor", c); m.SetColor("_Color", c);
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            mats[key] = SaveMat(m);
            return m;
        }

        /// <summary>Transparent unlit (mist, foam): colour times texture alpha.</summary>
        Material Fade(string key, Texture2D tex, Color c, bool unlitShader = true)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = new Material(unlitShader ? unlit : lit) { name = "Riv_" + key };
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            mats[key] = SaveMat(m);
            return m;
        }

        Material Cutout(string key, string id, Color tint)
        {
            if (mats.TryGetValue(key, out var have)) return have;
            var m = new Material(lit) { name = "Riv_" + key, enableInstancing = true };
            var tex = LoadTex(id, "cutout.png");
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", tint);
            var nor = LoadTex(id, "nor_gl.jpg");
            if (nor) { m.SetTexture("_BumpMap", nor); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_Smoothness", 0.12f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            mats[key] = SaveMat(m);
            return m;
        }

        // the palette: every big surface in the section is one of these
        public static readonly Color[] RenderTints =
        {
            new Color(0.93f, 0.9f, 0.82f), new Color(0.84f, 0.86f, 0.84f), new Color(0.74f, 0.82f, 0.86f), new Color(0.78f, 0.84f, 0.74f),
            new Color(0.9f, 0.8f, 0.74f), new Color(0.72f, 0.72f, 0.7f), new Color(0.9f, 0.86f, 0.7f),
        };
        public static readonly Color[] PaintTints =
        {
            new Color(0.2f, 0.32f, 0.24f), new Color(0.45f, 0.14f, 0.13f), new Color(0.17f, 0.22f, 0.36f), new Color(0.16f, 0.16f, 0.17f),
            new Color(0.82f, 0.8f, 0.72f), new Color(0.32f, 0.45f, 0.5f), new Color(0.55f, 0.42f, 0.2f),
        };

        void BuildMaterials()
        {
            var one = Color.white;
            Pbr("stone", "castle_wall_varriation", 2.6f, new Color(0.9f, 0.9f, 0.92f), 0.9f, 1.2f);
            Pbr("stoneDark", "stone_brick_wall_001", 2.4f, new Color(0.85f, 0.85f, 0.86f), 0.9f, 1.2f);
            Pbr("stoneBlock", "rock_wall_08", 2.2f, new Color(0.95f, 0.94f, 0.92f), 0.9f, 1.3f);
            Pbr("stoneWorks", "stone_wall_04", 3f, one, 0.9f, 1.2f);
            Pbr("slate", "roof_slates_03", 2.4f, new Color(0.82f, 0.84f, 0.88f), 1.1f, 1.2f);
            Pbr("slateDark", "roof_slates_03", 2.4f, new Color(0.55f, 0.56f, 0.6f), 1f, 1f);
            for (int i = 0; i < RenderTints.Length; i++) Pbr("render" + i, "painted_plaster_wall", 3.2f, RenderTints[i], 0.8f, 1.4f);
            Pbr("trimWhite", "painted_plaster_wall", 1.4f, new Color(0.92f, 0.91f, 0.87f), 0.9f, 1f);
            Pbr("trimCream", "painted_plaster_wall", 1.4f, new Color(0.88f, 0.82f, 0.66f), 0.9f, 1f);
            Pbr("trimBlack", "painted_plaster_wall", 1.4f, new Color(0.16f, 0.16f, 0.17f), 1.2f, 1f);
            Pbr("trimStone", "stone_brick_wall_001", 1.2f, new Color(0.95f, 0.93f, 0.88f), 0.8f, 0.8f);
            Pbr("asphalt", "asphalt_02", 4f, new Color(0.88f, 0.88f, 0.88f), 1.15f, 1f);
            Pbr("paving", "pavement_03", 2.2f, new Color(0.78f, 0.74f, 0.7f), 1f, 1f);
            Pbr("kerb", "concrete_wall_008", 1.2f, new Color(0.66f, 0.66f, 0.64f), 0.9f, 1f);
            Pbr("concrete", "concrete_wall_008", 3f, new Color(0.75f, 0.75f, 0.73f), 0.9f, 1f);
            Pbr("brick", "factory_brick", 2.2f, one, 0.9f, 1.2f);
            Pbr("brickRed", "red_brick", 2f, new Color(0.85f, 0.8f, 0.78f), 0.9f, 1.2f);
            Pbr("brickYellow", "yellow_bricks", 2f, new Color(0.9f, 0.86f, 0.75f), 0.9f, 1.2f);
            Pbr("planks", "weathered_planks", 2f, one, 0.9f, 1f);
            for (int i = 0; i < PaintTints.Length; i++) Pbr("paint" + i, "distressed_painted_planks", 1.6f, PaintTints[i] * 1.25f, 1f, 1f);
            Pbr("corrugated", "worn_corrugated_iron", 2f, one, 1f, 1f);
            Pbr("corrugatedRust", "rusty_corrugated_iron", 2f, one, 1f, 1f);
            Pbr("cobbles", "cobblestone_floor_04", 2f, new Color(0.85f, 0.85f, 0.85f), 1f, 1f);
            Pbr("flags", "grassy_cobblestone", 3f, one, 0.9f, 1f);
            Pbr("gravel", "gravel_floor", 3f, new Color(0.9f, 0.88f, 0.85f), 0.9f, 1f);
            Pbr("dirt", "park_dirt", 3f, new Color(0.8f, 0.74f, 0.66f), 0.9f, 1f);
            Pbr("linen", "rough_linen", 0.8f, new Color(1.25f, 1.25f, 1.22f), 0.6f, 0.6f);
            Pbr("canvas", "rough_linen", 2.2f, new Color(1.2f, 1.18f, 1.12f), 0.5f, 0.8f);
            Pbr("rust", "rusty_metal_02", 2f, one, 1f, 1f);
            Pbr("steelGreen", "rusty_metal_02", 2f, new Color(0.45f, 0.62f, 0.5f), 1f, 1f);
            Pbr("rockMoss", "mossy_rock", 4f, one, 0.9f, 1.2f);
            Pbr("riverbed", "river_small_rocks", 3f, new Color(0.7f, 0.68f, 0.62f), 1.2f, 1.2f);
            Pbr("grass", "leafy_grass", 3f, one, 0.9f, 1f);
            Plain("glass", new Color(0.09f, 0.11f, 0.12f), 0.93f, 0.1f);
            // lit windows: unlit HDR warm (about 2700 K, +2 EV) so they read as the beacon in any light and bloom at dusk
            var glow = new Material(unlit) { name = "Riv_glassLit", enableInstancing = true };
            glow.SetColor("_BaseColor", new Color(2.3f, 1.45f, 0.72f));
            mats["glassLit"] = SaveMat(glow);
            Plain("terracotta", new Color(0.52f, 0.3f, 0.22f), 0.25f);
            Plain("bronze", new Color(0.55f, 0.4f, 0.22f), 0.6f, 1f);
            Plain("ironDark", new Color(0.12f, 0.12f, 0.13f), 0.35f, 0.7f);
            Plain("galvanised", new Color(0.55f, 0.56f, 0.57f), 0.45f, 0.8f);
            Plain("whitePaint", new Color(0.85f, 0.85f, 0.82f), 0.35f);
            Plain("yellowPaint", new Color(0.85f, 0.68f, 0.12f), 0.35f);
            // art bible: fresh blood #6A0E0E at 0.65 smoothness, dried #3B1A12 at 0.3
            Plain("blood", new Color(0.416f, 0.055f, 0.055f), 0.65f);
            Plain("bloodDry", new Color(0.231f, 0.102f, 0.071f), 0.3f);
            // 2700 K practicals at about +2 EV (the chapel's windows, candles, the safehouse lantern)
            var bulb = new Material(unlit) { name = "Riv_bulbWarm", enableInstancing = true };
            bulb.SetColor("_BaseColor", new Color(4.0f, 2.6f, 1.36f));
            mats["bulbWarm"] = SaveMat(bulb);
            Plain("flowerWhite", new Color(0.86f, 0.84f, 0.8f), 0.3f);
            Plain("flowerPink", new Color(0.62f, 0.25f, 0.3f), 0.3f);
            Plain("leafGreen", new Color(0.2f, 0.26f, 0.14f), 0.25f);
            Plain("rubber", new Color(0.16f, 0.16f, 0.16f), 0.3f);
            Plain("pitchLine", new Color(0.84f, 0.84f, 0.8f), 0.2f);
            Plain("water", new Color(0.1f, 0.105f, 0.08f), 0.94f);
            var waterTex = WaterNormal();
            var water = mats["water"];
            water.SetTexture("_BumpMap", waterTex); water.SetFloat("_BumpScale", 0.55f); water.EnableKeyword("_NORMALMAP");
            water.SetTextureScale("_BaseMap", new Vector2(1f / 7f, 1f / 18f));
            water.SetTexture("_DetailNormalMap", waterTex); water.SetFloat("_DetailNormalMapScale", 0.4f);
            water.SetTextureScale("_DetailAlbedoMap", new Vector2(1f / 3.1f, 1f / 4.3f));
            water.EnableKeyword("_DETAIL_MULX2");
            var mistTex = NoiseTexture("Mist", 256, 3, 0.55f, true);
            Fade("mist", mistTex, new Color(0.86f, 0.84f, 0.78f, 0.36f));
            var foamTex = NoiseTexture("Foam", 256, 5, 0.42f, false);
            Fade("foam", foamTex, new Color(0.92f, 0.92f, 0.88f, 0.85f));
            Cutout("shrub", "shrub_03", new Color(0.85f, 0.9f, 0.8f));
            Cutout("fern", "fern_02", new Color(0.8f, 0.88f, 0.72f));
        }

        // ------------------------------------------------------------------ generated textures
        Texture2D SaveTex(string name, Texture2D t, bool normal, bool linear)
        {
            string path = $"{C.genDir}/Textures/{name}.png";
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (!normal) { ti.sRGBTexture = !linear; ti.alphaIsTransparency = true; }
            ti.wrapMode = TextureWrapMode.Repeat; ti.mipmapEnabled = true; ti.anisoLevel = 4;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Fbm(float x, float y, int oct, int size)
        {
            // tileable fractal noise: Perlin on a torus via wrapped lattice blending
            float sum = 0f, amp = 0.5f, f = 1f;
            for (int o = 0; o < oct; o++)
            {
                float px = x * f, py = y * f, per = size * f / 64f;
                float a = Mathf.PerlinNoise(px / 64f * 4f + o * 17.3f, py / 64f * 4f + o * 5.1f);
                float b = Mathf.PerlinNoise((px - size * f) / 64f * 4f + o * 17.3f, py / 64f * 4f + o * 5.1f);
                float c = Mathf.PerlinNoise(px / 64f * 4f + o * 17.3f, (py - size * f) / 64f * 4f + o * 5.1f);
                float d = Mathf.PerlinNoise((px - size * f) / 64f * 4f + o * 17.3f, (py - size * f) / 64f * 4f + o * 5.1f);
                float u = x / size, v = y / size;
                sum += amp * Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
                amp *= 0.5f; f *= 2f;
                _ = per;
            }
            return sum;
        }

        /// <summary>Tileable rippled water normal map: stretched noise (flow along +V) plus small cross ripples.</summary>
        Texture2D WaterNormal()
        {
            const int N = 512;
            var h = new float[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                h[y * N + x] = Fbm(x, y * 0.5f, 4, N) + 0.25f * Mathf.Sin((x + Fbm(y, x, 2, N) * 60f) / N * Mathf.PI * 2f * 9f);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = h[y * N + (x + 1) % N] - h[y * N + (x - 1 + N) % N];
                float dy = h[((y + 1) % N) * N + x] - h[((y - 1 + N) % N) * N + x];
                var n = new Vector3(-dx * 6f, -dy * 6f, 1f).normalized;
                px[y * N + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false, true);
            t.SetPixels(px); t.Apply();
            return SaveTex("RiverNormal", t, true, true);
        }

        /// <summary>Soft white noise in alpha (mist banks, foam). edgeFade: fade to nothing at the edges (cards).</summary>
        Texture2D NoiseTexture(string name, int N, int oct, float cut, bool edgeFade)
        {
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float v = Fbm(x, y, oct, N);
                float a = Mathf.Clamp01((v - cut) / (1f - cut) * 2.2f);
                if (edgeFade)
                {
                    float ex = Mathf.Min(x, N - 1 - x) / (N * 0.5f), ey = Mathf.Min(y, N - 1 - y) / (N * 0.5f);
                    a *= Mathf.SmoothStep(0f, 1f, ex * 1.6f) * Mathf.SmoothStep(0f, 1f, ey * 1.6f);
                }
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false, false);
            t.SetPixels32(px); t.Apply();
            return SaveTex(name, t, false, false);
        }

        // ------------------------------------------------------------------ painted signs
        Font signFont;
        Texture2D signFontTex;

        /// <summary>A painted sign board: lettering rasterised from Barlow Condensed over a paint colour with a fine
        /// border, grime and wear. Returns a material whose texture maps 0-1 over the board.</summary>
        Material Sign(string key, string text, Color board, Color letters, float aspect, bool border = true, string sub = null)
        {
            if (mats.TryGetValue("sign_" + key, out var have)) return have;
            if (!signFont)
            {
                signFont = Resources.Load<Font>("Fonts/BarlowCondensed-SemiBold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            const int size = 96;
            signFont.RequestCharactersInTexture(text + (sub ?? "") + "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'&.-/", size, FontStyle.Normal);
            signFontTex = ReadableCopy(signFont.material.mainTexture);
            int H = 192, Wd = Mathf.Clamp(Mathf.RoundToInt(H * aspect), 128, 2048);
            var px = new Color[Wd * H];
            var rng = new System.Random(key.GetHashCode());
            for (int y = 0; y < H; y++)
            for (int x = 0; x < Wd; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.03f + 3f, y * 0.03f) * 0.12f + Mathf.PerlinNoise(x * 0.4f, y * 0.4f) * 0.05f;
                var c = board * (0.92f + n);
                // grime gathers at the bottom edge
                c *= Mathf.Lerp(0.78f, 1f, Mathf.Clamp01(y / (H * 0.35f)));
                c.a = 1f;
                px[y * Wd + x] = c;
            }
            if (border)
            {
                int b0 = 9, b1 = 13;
                for (int y = 0; y < H; y++)
                for (int x = 0; x < Wd; x++)
                {
                    int e = Mathf.Min(Mathf.Min(x, Wd - 1 - x), Mathf.Min(y, H - 1 - y));
                    if (e >= b0 && e < b1) px[y * Wd + x] = Color.Lerp(px[y * Wd + x], letters, 0.85f);
                }
            }
            DrawText(px, Wd, H, text, letters, sub == null ? 0.5f : 0.6f, sub == null ? 0.62f : 0.46f);
            if (sub != null) DrawText(px, Wd, H, sub, letters, 0.2f, 0.2f);
            // wear: flecks where the paint has gone
            for (int i = 0; i < Wd * H / 900; i++)
            {
                int cx = rng.Next(Wd), cy = rng.Next(H), r = rng.Next(1, 4);
                for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                    if (x >= 0 && y >= 0 && x < Wd && y < H) px[y * Wd + x] = Color.Lerp(px[y * Wd + x], new Color(0.45f, 0.42f, 0.38f), 0.6f);
            }
            var t = new Texture2D(Wd, H, TextureFormat.RGBA32, true, false);
            t.SetPixels(px); t.Apply();
            var tex = SaveTex("Sign_" + key, t, false, false);
            var m = new Material(lit) { name = "Riv_sign_" + key };
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0.35f);
            mats["sign_" + key] = SaveMat(m);
            return m;
        }

        void DrawText(Color[] px, int Wd, int H, string text, Color col, float centreY, float heightFrac)
        {
            const int size = 96;
            int pen = 0, minY = int.MaxValue, maxY = int.MinValue;
            var glyphs = new List<(CharacterInfo ci, int x)>();
            foreach (char ch in text)
            {
                if (!signFont.GetCharacterInfo(ch, out var ci, size)) { pen += size / 3; continue; }
                glyphs.Add((ci, pen)); pen += ci.advance;
                minY = Mathf.Min(minY, ci.minY); maxY = Mathf.Max(maxY, ci.maxY);
            }
            if (glyphs.Count == 0) return;
            float textH = maxY - minY, textW = pen;
            float scale = Mathf.Min(H * heightFrac / textH, Wd * 0.88f / textW);
            float ox = (Wd - textW * scale) * 0.5f, oy = H * centreY - (textH * scale) * 0.5f - minY * scale;
            foreach (var (ci, gx) in glyphs)
            {
                int gw = ci.maxX - ci.minX, gh = ci.maxY - ci.minY;
                if (gw <= 0 || gh <= 0) continue;
                int x0 = Mathf.FloorToInt(ox + (gx + ci.minX) * scale), x1 = Mathf.CeilToInt(ox + (gx + ci.maxX) * scale);
                int y0 = Mathf.FloorToInt(oy + ci.minY * scale), y1 = Mathf.CeilToInt(oy + ci.maxY * scale);
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(H, y1); y++)
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(Wd, x1); x++)
                {
                    float fx = ((x + 0.5f - ox) / scale - gx - ci.minX) / gw, fy = ((y + 0.5f - oy) / scale - ci.minY) / gh;
                    if (fx < 0f || fx > 1f || fy < 0f || fy > 1f) continue;
                    Vector2 uv = Vector2.Lerp(Vector2.Lerp(ci.uvBottomLeft, ci.uvBottomRight, fx), Vector2.Lerp(ci.uvTopLeft, ci.uvTopRight, fx), fy);
                    float a = signFontTex.GetPixelBilinear(uv.x, uv.y).a;
                    if (a <= 0f) continue;
                    px[y * Wd + x] = Color.Lerp(px[y * Wd + x], col, a);
                }
            }
        }

        static Texture2D ReadableCopy(Texture src)
        {
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return t;
        }

        /// <summary>A sign board quad (and a thin backing board) facing the parent's +Z at local centre c.</summary>
        GameObject SignBoard(Transform p, Vector3 c, float w, float h, Material face, Material back = null, float depth = 0.06f)
        {
            var n = BuildKit.Node(p, "SignBoard", c).transform;
            Part(n, "SignBack", Box(new Vector3(w, h, depth)), back ?? mats["paint3"], new Vector3(0, 0, -depth * 0.5f - 0.005f));
            var mb = new MB();
            mb.QuadUV(new Vector3(w * 0.5f, -h * 0.5f, 0.002f), new Vector3(w * 0.5f, h * 0.5f, 0.002f), new Vector3(-w * 0.5f, h * 0.5f, 0.002f), new Vector3(-w * 0.5f, -h * 0.5f, 0.002f),
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), Vector3.forward);
            Part(n, "SignFace", mb.Build("SignFace"), face, Vector3.zero);
            return n.gameObject;
        }

        // ------------------------------------------------------------------ models
        void ImportModels()
        {
            foreach (var id in ModelIds)
            {
                string path = $"{ArtDir}/{id}/{id}.fbx";
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (!mi) { Debug.LogError($"[Riverside] model {id} missing at {path}"); continue; }
                if (mi.materialImportMode != ModelImporterMaterialImportMode.None || !mi.isReadable || mi.importAnimation || mi.importCameras || mi.importLights)
                {
                    mi.materialImportMode = ModelImporterMaterialImportMode.None;
                    mi.isReadable = true; mi.importAnimation = false; mi.importCameras = false; mi.importLights = false;
                    mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.CalculateMikk;
                    mi.SaveAndReimport();
                }
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!go) continue;
                models[id] = go;
                if (!Foliage.Contains(id)) Pbr("m_" + id, id, 1f, Color.white, 1f, 1f);
            }
            // model texture sets map 0-1 over their own UVs
            foreach (var id in ModelIds)
                if (mats.TryGetValue("m_" + id, out var m)) { m.SetTextureScale("_BaseMap", Vector2.one); m.SetTextureScale("_MainTex", Vector2.one); }
        }

        /// <summary>One Poly Haven model at a world position, its height scaled to targetHeight when given.</summary>
        GameObject Model(string id, Transform parent, Vector3 pos, float yaw, float targetHeight = 0f, float scale = 1f, Vector3? tilt = null)
        {
            if (!models.TryGetValue(id, out var src)) return null;
            var go = Object.Instantiate(src);
            go.name = id;
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            // keep the FBX root's own axis conversion (Blender exports come in turned -90 about X)
            go.transform.rotation = Quaternion.Euler(tilt ?? Vector3.zero) * Quaternion.Euler(0, yaw, 0) * src.transform.rotation;
            var mat = Foliage.Contains(id) ? mats[id == "fern_02" ? "fern" : "shrub"] : mats["m_" + id];
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) ms[i] = mat;
                r.sharedMaterials = ms;
                if (Foliage.Contains(id)) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (targetHeight > 0f)
            {
                var b = ModelBuilder.GetBounds(go);
                if (b.size.y > 0.001f) scale *= targetHeight / b.size.y;
            }
            go.transform.localScale *= scale;
            return go;
        }

        void Collide(GameObject go)
        {
            if (!go) return;
            var b = ModelBuilder.GetBounds(go);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = go.transform.InverseTransformPoint(b.center);
            var s = go.transform.InverseTransformVector(b.size);
            bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        }

        // ------------------------------------------------------------------ trees and cars from the shared kit
        void LoadTreesAndCars()
        {
            string treeDir = PrefabBaker.PrefabDir + "/Trees";
            // rebuild the shared trees when they are missing or their meshes are gone (a sandbox run can find prefabs
            // whose Generated/Meshes were cleared by another build step: every tree then drew nothing)
            bool treesOk = AssetDatabase.IsValidFolder(treeDir) && AssetDatabase.FindAssets("t:Prefab", new[] { treeDir }).Length > 0;
            if (treesOk)
                foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { treeDir }))
                {
                    var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                    foreach (var mf in p ? p.GetComponentsInChildren<MeshFilter>(true) : new MeshFilter[0]) if (!mf.sharedMesh) treesOk = false;
                    if (!treesOk) break;
                }
            if (!treesOk) TreeImporter.BuildAll(PrefabBaker.PrefabDir, PrefabBaker.GenDir, (n, p, l) => { });
            if (AssetDatabase.IsValidFolder(treeDir))
                foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { treeDir }))
                {
                    var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                    if (p) treePrefabs.Add(p);
                }
            string carDir = PrefabBaker.PrefabDir + "/Props/Cars";
            bool carsOk = AssetDatabase.IsValidFolder(carDir) && AssetDatabase.FindAssets("t:Prefab", new[] { carDir }).Length > 0;
            if (carsOk)
            {
                var first = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:Prefab", new[] { carDir })[0]));
                foreach (var mf in first ? first.GetComponentsInChildren<MeshFilter>(true) : new MeshFilter[0]) if (!mf.sharedMesh) carsOk = false;
            }
            if (!carsOk)
            {
                try { CarImporter.BuildAll(B, PrefabBaker.GenDir, (n, p, l) => { }); }
                catch (System.Exception e) { Debug.LogWarning("[Riverside] cars could not be built: " + e.Message); }
            }
            if (AssetDatabase.IsValidFolder(carDir))
                foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { carDir }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(g);
                    var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (!p) continue;
                    string kind = path.Contains("Burnt") ? "burnt" : path.Contains("Police") ? "police" : path.Contains("Wreck") ? "wreck" : path.Contains("Worn") ? "worn" : "good";
                    if (!carPrefabs.TryGetValue(kind, out var l)) carPrefabs[kind] = l = new List<GameObject>();
                    l.Add(p);
                }
            Debug.Log($"[Riverside] kit: {treePrefabs.Count} tree prefabs, {carPrefabs.Count} car kinds, {models.Count} Poly Haven models");
        }

        GameObject Tree(string kind, Vector3 pos)
        {
            // autumn crowns only now and then: it is late summer in the valley
            bool autumn = C.rng.NextDouble() < 0.06;
            var list = treePrefabs.FindAll(p => p.name.Contains(kind) && p.name.Contains("Autumn") == autumn && !p.name.StartsWith("Shrub"));
            if (list.Count == 0) list = treePrefabs.FindAll(p => p.name.StartsWith("Tree") && !p.name.Contains("Autumn"));
            if (list.Count == 0) list = treePrefabs;
            if (list.Count == 0) return null;
            var p = list[C.rng.Next(list.Count)];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p, trees);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, (float)C.rng.NextDouble() * 360f, 0));
            float s = 0.85f + (float)C.rng.NextDouble() * 0.35f;
            go.transform.localScale = new Vector3(s, s * (0.9f + (float)C.rng.NextDouble() * 0.2f), s);
            return go;
        }

        GameObject Car(string kind, Vector3 pos, float yaw, string nameFilter = null)
        {
            if (!carPrefabs.TryGetValue(kind, out var list) || list.Count == 0)
            {
                if (!carPrefabs.TryGetValue("wreck", out list) || list.Count == 0) return null;
            }
            var pick = nameFilter != null ? list.Find(p => p.name.Contains(nameFilter)) : null;
            if (!pick) pick = list[C.rng.Next(list.Count)];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pick, cars);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            return go;
        }

        GameObject KitProp(string name, Vector3 pos, float yaw)
        {
            var holder = BuildKit.Node(kitProps, name, Vector3.zero).transform;
            holder.position = pos;
            if (!PropImporter.Place(holder, name, Vector3.zero, yaw)) { Object.DestroyImmediate(holder.gameObject); return null; }
            return holder.gameObject;
        }

        // ------------------------------------------------------------------ mesh helpers
        static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 euler = default, bool shadows = true)
        {
            var go = ModelBuilder.Part(parent, name, mesh, mat, localPos, euler, Vector3.one, shadows);
            return go;
        }

        /// <summary>Plain box with metre UVs on every face (UV origin at the box centre).</summary>
        static Mesh Box(Vector3 size) => MeshFactory.RoundedBox(size, Mathf.Min(0.012f, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.2f), 1);

        /// <summary>Box part with collider.</summary>
        static GameObject Block(Transform p, string name, Vector3 c, Vector3 size, Material m, Vector3 euler = default, bool collider = true)
        {
            var go = Part(p, name, Box(size), m, c, euler);
            if (collider) go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        /// <summary>Small mesh builder: quads and triangles with flat normals and planar metre UVs (world-continuous).</summary>
        public sealed class MB
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
            public float uvScale = 1f;
            public Vector2 uvOffset;

            static void Axes(Vector3 nrm, out Vector3 U, out Vector3 V)
            {
                if (Mathf.Abs(nrm.y) > 0.75f) { U = Vector3.right; V = Vector3.forward; return; }
                V = Vector3.ProjectOnPlane(Vector3.up, nrm).normalized;
                U = Vector3.Cross(V, nrm).normalized;
            }

            /// <summary>Quad a-b-c-d (any winding); hint = the side it should face. Planar UVs in metres.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 hint)
            {
                var nrm = Vector3.Cross(b - a, c - a);
                if (nrm.sqrMagnitude < 1e-10f) nrm = Vector3.Cross(c - a, d - a);
                if (Vector3.Dot(nrm, hint) < 0f) { var tmp = b; b = d; d = tmp; nrm = -nrm; }
                nrm.Normalize();
                Axes(nrm, out var U, out var V);
                int s = v.Count;
                foreach (var p in new[] { a, b, c, d })
                {
                    v.Add(p); n.Add(nrm);
                    uv.Add(new Vector2(Vector3.Dot(p, U), Vector3.Dot(p, V)) * uvScale + uvOffset);
                }
                t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 hint)
            {
                var nrm = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(nrm, hint) < 0f) { var tmp = b; b = c; c = tmp; nrm = -nrm; }
                nrm.Normalize();
                Axes(nrm, out var U, out var V);
                int s = v.Count;
                foreach (var p in new[] { a, b, c })
                {
                    v.Add(p); n.Add(nrm);
                    uv.Add(new Vector2(Vector3.Dot(p, U), Vector3.Dot(p, V)) * uvScale + uvOffset);
                }
                t.Add(s); t.Add(s + 1); t.Add(s + 2);
            }

            /// <summary>Quad with explicit UVs (signs, water strips).</summary>
            public void QuadUV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 hint)
            {
                var nrm = Vector3.Cross(b - a, c - a);
                bool flip = Vector3.Dot(nrm, hint) < 0f;
                nrm = (flip ? -nrm : nrm).normalized;
                int s = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                for (int i = 0; i < 4; i++) n.Add(nrm);
                if (!flip) { t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3); }
                else { t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s); t.Add(s + 3); t.Add(s + 2); }
            }

            /// <summary>Axis-aligned box (in this builder's space) with planar UVs; skip faces with the mask (1=+x,2=-x,4=+y,8=-y,16=+z,32=-z).</summary>
            public void Box(Vector3 c, Vector3 size, int skip = 0)
            {
                Vector3 h = size * 0.5f;
                Vector3 P(float x, float y, float z) => c + new Vector3(x * h.x, y * h.y, z * h.z);
                if ((skip & 1) == 0) Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), Vector3.right);
                if ((skip & 2) == 0) Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), Vector3.left);
                if ((skip & 4) == 0) Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), Vector3.up);
                if ((skip & 8) == 0) Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), Vector3.down);
                if ((skip & 16) == 0) Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), Vector3.forward);
                if ((skip & 32) == 0) Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), Vector3.back);
            }

            /// <summary>Tapered tube along +Y with smooth normals and UVs in metres (u around, v up).</summary>
            public void Tube(Vector3 baseC, float r0, float r1, float height, int seg, bool cap = true)
            {
                int s = v.Count;
                float circ = Mathf.PI * (r0 + r1);
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var nrm = new Vector3(dir.x, (r0 - r1) / height, dir.z).normalized;
                    v.Add(baseC + dir * r0); n.Add(nrm); uv.Add(new Vector2(i / (float)seg * circ, 0f) * uvScale);
                    v.Add(baseC + dir * r1 + Vector3.up * height); n.Add(nrm); uv.Add(new Vector2(i / (float)seg * circ, height) * uvScale);
                }
                for (int i = 0; i < seg; i++)
                {
                    int a0 = s + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    t.Add(a0); t.Add(a1); t.Add(b1); t.Add(a0); t.Add(b1); t.Add(b0);
                }
                if (cap)
                {
                    int ci = v.Count;
                    v.Add(baseC + Vector3.up * height); n.Add(Vector3.up); uv.Add(Vector2.zero);
                    for (int i = 0; i <= seg; i++)
                    {
                        float a = i / (float)seg * Mathf.PI * 2f;
                        var p = baseC + Vector3.up * height + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r1;
                        v.Add(p); n.Add(Vector3.up); uv.Add(new Vector2(p.x, p.z) * uvScale);
                    }
                    for (int i = 0; i < seg; i++) { t.Add(ci); t.Add(ci + i + 2); t.Add(ci + i + 1); }
                }
            }

            public bool Empty => v.Count == 0;

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                return m;
            }
        }

        /// <summary>Builds the mesh into a child with the material; with collider = a non-convex mesh collider.</summary>
        static GameObject Emit(Transform parent, string name, MB mb, Material mat, Vector3 pos, bool collider = false, bool shadows = true)
        {
            if (mb.Empty) return null;
            var go = Part(parent, name, mb.Build(name), mat, pos, default, shadows);
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            return go;
        }
    }

    /// <summary>The section's own random stream (the context's seeded rng), so other sections never reshuffle it.</summary>
    static class RiversideRng
    {
        public static bool Chance(this RegionContext c, float p) => c.rng.NextDouble() < p;
        public static int Ri(this RegionContext c, int a, int bExclusive) => c.rng.Next(a, bExclusive);
    }
}
