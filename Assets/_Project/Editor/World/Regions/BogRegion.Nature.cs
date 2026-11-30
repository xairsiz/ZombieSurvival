using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools.World
{
    /// <summary>Crymlyn Bog: materials, ground paint, water, reeds, carr, mist and the section's grade.</summary>
    public partial class BogRegion
    {
        // ==================================================================== materials
        void DefineMaterials()
        {
            LitSet("Planks", "weathered_brown_planks", 2.0f, new Color(0.78f, 0.74f, 0.68f), 0.85f);
            Variant("PlanksWet", "Planks", new Color(0.5f, 0.47f, 0.42f), 0.9f);
            LitSet("Siding", "weathered_plank_siding", 2.4f, new Color(0.72f, 0.74f, 0.68f), 0.8f);
            LitSet("Rust", "rusty_metal_02", 2.0f, new Color(0.85f, 0.82f, 0.78f), 1f);
            LitSet("TankPaint", "rusty_painted_metal", 4.0f, new Color(0.86f, 0.86f, 0.82f), 0.9f);
            Variant("TankDark", "TankPaint", new Color(0.42f, 0.43f, 0.4f));
            LitSet("Corrugated", "rusty_corrugated_iron", 2.0f, new Color(0.8f, 0.78f, 0.74f), 1f, 1.2f);
            Variant("CorrugatedDark", "Corrugated", new Color(0.45f, 0.47f, 0.44f));
            LitSet("BoatGreen", "green_metal_rust", 2.4f, new Color(0.8f, 0.85f, 0.78f), 1f);
            Variant("BoatRed", "TankPaint", new Color(0.52f, 0.2f, 0.17f));
            Variant("BoatCream", "TankPaint", new Color(0.78f, 0.74f, 0.62f));
            LitSet("Brick", "factory_brick", 2.6f, new Color(0.82f, 0.78f, 0.74f), 0.9f);
            LitSet("Concrete", "dirty_concrete", 3.0f, new Color(0.8f, 0.8f, 0.77f), 0.9f);
            LitSet("ConcreteMoss", "concrete_moss", 3.0f, new Color(0.82f, 0.82f, 0.78f), 1f);
            LitSet("Stone", "mossy_stone_wall", 2.6f, new Color(0.8f, 0.8f, 0.76f), 1f);
            LitSet("Bark", "bark_willow", 1.4f, new Color(0.62f, 0.6f, 0.56f), 0.8f, 1.3f);
            Variant("BarkDead", "Bark", new Color(0.78f, 0.77f, 0.72f));
            // the gravel set is orange quarry stone: ballast and paths are recoloured to grey limestone
            var greyGravel = Recoloured("rocky_gravel", "grey", 0.18f, new Color(0.96f, 0.98f, 1.02f), 1.05f);
            LitSet("Ballast", "rocky_gravel", 2.2f, new Color(0.8f, 0.8f, 0.78f), 0.9f, 1f, "2k", greyGravel);
            LitSet("Steel", "metal_plate", 2.0f, new Color(0.62f, 0.64f, 0.62f), 0.9f);
            Variant("SteelDark", "Steel", new Color(0.3f, 0.31f, 0.3f));
            Variant("Olive", "Steel", new Color(0.34f, 0.37f, 0.25f), 0.45f);
            Variant("Yellow", "Steel", new Color(0.72f, 0.58f, 0.14f), 0.5f);
            LitSet("Asphalt", "worn_asphalt", 4.0f, new Color(0.78f, 0.78f, 0.76f), 0.9f);
            LitSet("Gravel", "gravel_road", 3.0f, new Color(0.8f, 0.79f, 0.76f), 0.8f);
            LitSet("MudGeo", "mud_forest", 3.0f, new Color(0.75f, 0.73f, 0.7f), 1f);
            LitColor("Glass", new Color(0.09f, 0.1f, 0.1f), 0.92f);
            LitColor("BodyBag", new Color(0.075f, 0.08f, 0.075f), 0.55f);
            LitColor("Rubber", new Color(0.06f, 0.06f, 0.06f), 0.3f);
            LitColor("SignWhite", new Color(0.78f, 0.78f, 0.74f), 0.35f);
            LitColor("SignYellow", new Color(0.8f, 0.64f, 0.1f), 0.4f);
            LitColor("SignRed", new Color(0.5f, 0.08f, 0.06f), 0.4f);
            LitColor("SignGreen", new Color(0.12f, 0.26f, 0.16f), 0.35f);
            LitColor("Black", new Color(0.07f, 0.07f, 0.07f), 0.3f);
            LitColor("Cloth", new Color(0.42f, 0.4f, 0.34f), 0.1f);
            // army canvas: hessian weave in olive drab (the flat colour read as plastic)
            LitSet("Canvas", "hessian_230", 1.1f, new Color(0.5f, 0.54f, 0.36f), 0.35f, 1.2f);
            // landmarks on the skyline rule (art bible WR3): fog scaled to about 0.3, beacons further
            Skyline("PylonSteel", "metal_plate", 2f, new Color(0.42f, 0.43f, 0.42f), 0.38f);
            Skyline("SkylineDark", "rusty_metal_02", 2f, new Color(0.36f, 0.35f, 0.33f), 0.32f);
            Skyline("SkylinePaint", "rusty_painted_metal", 4f, new Color(0.7f, 0.7f, 0.67f), 0.4f);
            // at x18 the flame tonemapped to white: x5 keeps it orange and still blooms
            Skyline("Beacon", null, 1f, new Color(1f, 0.45f, 0.1f), 0.1f, new Color(1f, 0.28f, 0.03f) * 3.2f);
            Skyline("AviationRed", null, 1f, new Color(0.6f, 0.05f, 0.04f), 0.08f, new Color(1f, 0.04f, 0.02f) * 14f);
            Skyline("TorchLens", null, 1f, new Color(1f, 0.95f, 0.85f), 0.6f, new Color(1f, 0.92f, 0.75f) * 8f);
            GrimeMaterial();
            LitColor("Lamp", new Color(0.9f, 0.8f, 0.6f), 0.5f, 0f, new Color(1f, 0.72f, 0.42f) * 5f);
            LitColor("Flame", new Color(1f, 0.6f, 0.2f), 0f, 0f, new Color(1f, 0.45f, 0.12f) * 14f);
            LitColor("RedLamp", new Color(0.6f, 0.1f, 0.08f), 0.5f, 0f, new Color(1f, 0.08f, 0.04f) * 6f);
            LitColor("Sodium", new Color(0.9f, 0.7f, 0.4f), 0.5f, 0f, new Color(1f, 0.55f, 0.2f) * 6f);
            WaterMaterial();
            ChainLinkMaterial();
            var net = Variant("MistNet", "ChainLink", new Color(0.16f, 0.16f, 0.15f), 0.2f);    // the ringers' fine black mist net
            net.SetTextureScale("_BaseMap", Vector2.one / 0.04f);
            net.SetFloat("_Metallic", 0f);
            Variant("CarPaint", "TankPaint", new Color(0.26f, 0.32f, 0.4f), 0.55f);
            if (File.Exists($"{Art}/Textures/canvas/canvas_diff_2k.jpg"))
                mats["Bog_Canvas"] = LitSet("Canvas2", "canvas", 1.5f, new Color(0.5f, 0.52f, 0.4f), 0.5f);

            var reed = new Material(Shader.Find("ZS/BogReeds")) { name = "Bog_Reeds" };
            if (!reed.shader || reed.shader.name != "ZS/BogReeds") Debug.LogError("[Bog] ZS/BogReeds shader missing");
            SaveMat(reed);
        }

        /// <summary>Black fen water: a scum-blotched base (alpha = gloss) and a procedural ripple normal.</summary>
        void WaterMaterial()
        {
            string dir = ctx.genDir + "/Textures";
            PrototypeBuilder.EnsureFolder(dir);
            const int N = 512;
            var col = new Texture2D(N, N, TextureFormat.RGBA32, true);
            var nrm = new Texture2D(N, N, TextureFormat.RGBA32, true, true);
            var hgt = new float[N, N];
            // tileable, direction-free noise: sums of waves with whole-number frequencies across the tile
            var wr = new System.Random(99);
            (Vector2 k, float ph)[] Waves(int count, int fMin, int fMax)
            {
                var w = new (Vector2, float)[count];
                for (int i = 0; i < count; i++)
                {
                    int kx = wr.Next(-fMax, fMax + 1), ky = wr.Next(-fMax, fMax + 1);
                    if (Mathf.Abs(kx) + Mathf.Abs(ky) < fMin) { kx += fMin; }
                    w[i] = (new Vector2(kx, ky), (float)wr.NextDouble() * Mathf.PI * 2f);
                }
                return w;
            }
            var wScum = Waves(14, 1, 4); var wFine = Waves(28, 6, 22); var wOil = Waves(10, 2, 6);
            float Sum((Vector2 k, float ph)[] w, float px, float py)
            {
                float s = 0f;
                foreach (var (k, ph) in w) s += Mathf.Sin((k.x * px + k.y * py) / N * Mathf.PI * 2f + ph);
                return s / Mathf.Sqrt(w.Length) * 0.35f + 0.5f;
            }
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float Tor(float s, float o) => Sum(o > 20f ? wOil : wScum, x + o, y + o * 0.7f);
                float scum = Sum(wScum, x, y);
                hgt[y, x] = Sum(wFine, x, y);
                float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.66f, 0.8f, scum)) * 0.8f;
                var water = new Color(0.118f, 0.11f, 0.086f);          // peat-black #1E1C16
                var green = new Color(0.27f, 0.27f, 0.15f);
                var c = Color.Lerp(water, green, s * 0.8f);
                // the refinery's history: a faint oil sheen, thin-film colours where the scum thins out
                float oil = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.7f, Tor(2.4f, 31f))) * (1f - s);
                var sheen = Color.HSVToRGB(Mathf.Repeat(hgt[y, x] * 2.2f + Tor(6f, 5f), 1f), 0.55f, 0.24f);
                c = Color.Lerp(c, sheen, oil * 0.45f);
                c.a = Mathf.Lerp(0.96f, 0.62f, s);
                col.SetPixel(x, y, c);
            }
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = hgt[y, (x + 1) % N] - hgt[y, (x + N - 1) % N];
                float dy = hgt[(y + 1) % N, x] - hgt[(y + N - 1) % N, x];
                var n = new Vector3(-dx * 3f, -dy * 3f, 1f).normalized;
                nrm.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
            }
            string cp = dir + "/BogWater_col.png", np = dir + "/BogWater_nrm.png";
            File.WriteAllBytes(cp, col.EncodeToPNG());
            File.WriteAllBytes(np, nrm.EncodeToPNG());
            Object.DestroyImmediate(col); Object.DestroyImmediate(nrm);
            AssetDatabase.ImportAsset(cp, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(np, ImportAssetOptions.ForceSynchronousImport);
            var m = new Material(LitShader) { name = "Bog_Water" };
            m.SetTexture("_BaseMap", Tex(cp, TexKind.Color, 512));
            m.SetTextureScale("_BaseMap", Vector2.one / 26f);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", Tex(np, TexKind.Normal, 512));
            m.SetFloat("_BumpScale", 0.16f);
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", 0.93f);
            m.SetFloat("_SmoothnessTextureChannel", 1f);
            m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_EnvironmentReflections", 1f);
            m.SetFloat("_SpecularHighlights", 1f);
            SaveMat(m);
        }

        /// <summary>Galvanised chain-link: a diamond lattice cut out of a texture, so you see the tanks through it.</summary>
        void ChainLinkMaterial()
        {
            string path = ctx.genDir + "/Textures/BogChainLink.png";
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float a = Mathf.Abs(((x + y) % 64) - 32) , b = Mathf.Abs(((x - y + 640) % 64) - 32);
                float wire = Mathf.Min(Mathf.Min(a, 32 - a), Mathf.Min(b, 32 - b));
                float alpha = wire < 2.2f ? 1f : 0f;
                float shade = 0.55f + 0.1f * Mathf.PerlinNoise(x * 0.2f, y * 0.2f);
                t.SetPixel(x, y, new Color(shade, shade * 0.98f, shade * 0.93f, alpha));
            }
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f; ti.SaveAndReimport();
            var m = new Material(LitShader) { name = "Bog_ChainLink" };
            m.SetTexture("_BaseMap", Tex(path, TexKind.Color, 128));
            m.SetTextureScale("_BaseMap", Vector2.one / 0.12f);
            m.SetColor("_BaseColor", new Color(0.75f, 0.75f, 0.72f));
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_Metallic", 0.6f); m.SetFloat("_Smoothness", 0.45f);
            m.renderQueue = (int)RenderQueue.AlphaTest;
            SaveMat(m);
        }

        /// <summary>
        /// Weathering without decals (art bible A7): a transparent overlay laid 1 cm off every outside wall, its v
        /// running from the floor (0) to the eaves (1). The texture carries a damp splash band at the foot, green
        /// algae low down, and leak streaks running down from the top.
        /// </summary>
        void GrimeMaterial()
        {
            string path = ctx.genDir + "/Textures/BogGrime.png";
            PrototypeBuilder.EnsureFolder(ctx.genDir + "/Textures");
            const int W = 512, H = 512;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true);
            var r = new System.Random(17);
            var streakX = new float[24]; var streakLen = new float[24]; var streakW = new float[24];
            for (int i = 0; i < streakX.Length; i++) { streakX[i] = (float)r.NextDouble() * W; streakLen[i] = 0.15f + (float)r.NextDouble() * 0.55f; streakW[i] = 2f + (float)r.NextDouble() * 7f; }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float v = y / (float)(H - 1);
                float n = Mathf.PerlinNoise(x * 0.03f, y * 0.05f) * 0.6f + Mathf.PerlinNoise(x * 0.12f + 7f, y * 0.12f) * 0.4f;
                // splash band: strongest at the foot, ragged top edge
                float band = Mathf.Clamp01(1f - v / (0.16f + n * 0.1f));
                band = band * band * 0.9f;
                // leak streaks from the top edge, thinning as they run down
                float streak = 0f;
                for (int i = 0; i < streakX.Length; i++)
                {
                    float dx = Mathf.Abs(Mathf.Repeat(x - streakX[i] + W * 0.5f, W) - W * 0.5f);
                    float run = 1f - v;   // distance from the top
                    if (run > streakLen[i]) continue;
                    float k = Mathf.Clamp01(1f - dx / (streakW[i] * (1f - run / streakLen[i] * 0.6f)));
                    streak = Mathf.Max(streak, k * (1f - run / streakLen[i]) * 0.55f);
                }
                streak *= 0.6f + n * 0.6f;
                float a = Mathf.Clamp01(Mathf.Max(band, streak) + n * 0.06f);
                var c = Color.Lerp(new Color(0.16f, 0.15f, 0.11f), new Color(0.2f, 0.24f, 0.13f), Mathf.Clamp01(band * 1.2f - v * 2f) * n);
                c.a = a;
                t.SetPixel(x, y, c);
            }
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.alphaIsTransparency = true; ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp; ti.SaveAndReimport();
            var m = new Material(LitShader) { name = "Bog_Grime" };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            // no reflections or highlights: URP keeps them on a transparent surface where its alpha is zero, which
            // washed every grimed wall out to pale grey (first polish run)
            m.SetFloat("_Smoothness", 0.2f);
            m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.SetFloat("_BlendModePreserveSpecular", 0f); m.DisableKeyword("_BLENDMODE_PRESERVE_SPECULAR_LIGHTING");
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent - 10;
            SaveMat(m);
        }

        // ==================================================================== ground paint
        Terrain FindTerrain()
        {
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                var p = t.transform.position; var s = t.terrainData.size;
                if (ctx.origin.x >= p.x && ctx.origin.x <= p.x + s.x && ctx.origin.z >= p.z && ctx.origin.z <= p.z + s.z) return t;
            }
            return Terrain.activeTerrain;
        }

        TerrainLayer TLayer(string name, string set, float tile, float smooth, float normal = 1f, Texture2D diffOverride = null)
        {
            string dir = $"{Art}/Textures/{set}";
            var tl = new TerrainLayer
            {
                name = name,
                diffuseTexture = diffOverride ? diffOverride : Tex($"{dir}/{set}_diff_2k.jpg", TexKind.Color),
                normalMapTexture = Tex($"{dir}/{set}_nor_gl_2k.jpg", TexKind.Normal),
                tileSize = new Vector2(tile, tile),
                smoothness = smooth,
                metallic = 0f,
                normalScale = normal,
            };
            PrototypeBuilder.EnsureFolder(ctx.genDir + "/TerrainLayers");
            AssetDatabase.CreateAsset(tl, $"{ctx.genDir}/TerrainLayers/{name}.terrainlayer");
            return tl;
        }

        int layerBase;
        Terrain terrain;

        /// <summary>
        /// Paints the tile with the bog's own layers (wet black mud, withered fen grass, carr leaf litter, path gravel,
        /// dry rough grass), blended back into whatever the world painted over the outer 35 m of the pad.
        /// </summary>
        void PaintGround()
        {
            terrain = FindTerrain();
            if (!terrain) { Debug.LogError("[Bog] no terrain under the bog tile"); return; }
            var data = terrain.terrainData;
            var keep = data.terrainLayers.Where(l => l && !l.name.StartsWith("Bog_")).ToList();
            layerBase = keep.Count;
            // wet but not glassy: at 0.6 the mud caught the low sun as white sparkle that read as frost
            keep.Add(TLayer("Bog_Mud", "mud_forest", 3.2f, 0.34f, 1.1f));
            // the fen's dead grass held near the bible's dead-sedge value (#8C7F55); the raw set read pale from the air
            var fenGrass = Recoloured("withered_grass", "fen", 0.85f, new Color(1f, 0.97f, 0.9f), 0.78f);
            keep.Add(TLayer("Bog_Fen", "withered_grass", 3.6f, 0.1f, 1f, fenGrass));
            // carr floor: dark peaty ground with twigs (the orange leaf litter read as pale sand discs from the air)
            keep.Add(TLayer("Bog_Litter", "forest_ground_04", 3.2f, 0.2f, 1f, Recoloured("forest_ground_04", "carr", 0.7f, new Color(0.92f, 0.95f, 0.88f), 0.85f)));
            // grey limestone gravel: the set's orange quarry stone recoloured (it read as a running track along the canal)
            keep.Add(TLayer("Bog_Gravel", "rocky_gravel", 2.6f, 0.14f, 1f, Recoloured("rocky_gravel", "grey", 0.18f, new Color(0.96f, 0.98f, 1.02f), 1.05f)));
            // the dry ground: the fen's withered grass at a larger scale (sparse_grass is red earth: it read as a desert)
            keep.Add(TLayer("Bog_Dry", "withered_grass", 5.4f, 0.06f, 1f, fenGrass));
            keep.Add(TLayer("Bog_SoftMud", "brown_mud_02", 3.0f, 0.28f));
            data.terrainLayers = keep.ToArray();
            int res = data.alphamapResolution;
            var a = data.GetAlphamaps(0, 0, res, res);
            var tp = terrain.transform.position; var size = data.size;
            var w = new float[6];
            for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float lx = tp.x + ix / (float)(res - 1) * size.x - ctx.origin.x;
                float lz = tp.z + iz / (float)(res - 1) * size.z - ctx.origin.z;
                float edge = Mathf.Max(Mathf.Abs(lx), Mathf.Abs(lz));
                if (edge > 420f) continue;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(420f, 385f, edge));
                GroundWeights(lx, lz, w);
                float sum = 0f; for (int i = 0; i < 6; i++) sum += w[i];
                for (int l = 0; l < layerBase; l++) a[iz, ix, l] *= 1f - k;
                for (int i = 0; i < 6; i++) a[iz, ix, layerBase + i] = w[i] / Mathf.Max(1e-4f, sum) * k;
            }
            data.SetAlphamaps(0, 0, a);
            EditorUtility.SetDirty(data);
        }

        /// <summary>Raw layer weights at a local point: 0 mud, 1 fen grass, 2 litter, 3 gravel, 4 dry grass, 5 soft mud.</summary>
        void GroundWeights(float x, float z, float[] w)
        {
            float h = shaper.Offset(x, z);
            float fen = BogGround.Fen(x, z);
            var p = new Vector2(x, z);
            float n1 = Mathf.PerlinNoise(x * 0.09f + 2f, z * 0.09f + 5f), n2 = Mathf.PerlinNoise(x * 0.025f + 9f, z * 0.025f + 1f);
            float n3 = Mathf.PerlinNoise(x * 0.3f + 4f, z * 0.3f + 8f);
            float wet = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.1f, -0.36f, h + (n3 - 0.5f) * 0.08f));
            float island = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.5f, h)) * fen;
            w[0] = wet;
            w[5] = (1f - wet) * fen * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.72f, n1)) * (1f - island);
            w[1] = (1f - wet) * fen * (1f - island) * (0.6f + n2 * 0.6f);
            // islands: patchy carr floor broken by fen grass and soft mud, so they don't read as clean discs
            float patchy = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.7f, n1 * 0.7f + n3 * 0.3f));
            // (straw grass on the islands read as pale discs from the air: the carr floor and soft mud carry them)
            w[2] = island * (0.55f + patchy * 0.6f) + (1f - fen) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.75f, n2)) * 0.5f;
            w[1] += island * (1f - patchy) * 0.25f;
            w[5] += island * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.75f, n2)) * 0.6f;
            w[4] = (1f - fen) * (1f - wet) * (0.7f + n3 * 0.3f);
            float gravel = 0f;
            foreach (var path in Paths)
            {
                float d = PolyDist(p, path.pts, out _);
                gravel = Mathf.Max(gravel, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(path.w * 0.5f + 0.9f, path.w * 0.5f - 0.2f, d + (n3 - 0.5f) * 0.6f)));
            }
            float rd = PolyDist(p, Road, out _);
            gravel = Mathf.Max(gravel, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6.5f, 4.5f, rd)) * 0.8f);
            if (CarPark.Contains(p)) gravel = Mathf.Max(gravel, 0.9f);
            if (x > 254f && z > -246f && z < 316f) gravel = Mathf.Max(gravel, 0.45f + n1 * 0.5f);
            float rail = Mathf.Abs(z - RailZ);
            if (rail < 5f && Mathf.Abs(x) < 380f) gravel = Mathf.Max(gravel, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 3.8f, rail)));
            // the canal bed and its walls: mud
            if (Mathf.Abs(z - CanalZ) < CanalHalf && Mathf.Abs(x) < CanalEnd) { w[0] = 1f; gravel = 0f; }
            for (int i = 0; i < 6; i++) if (i != 3) w[i] *= 1f - gravel;
            w[3] = gravel;
        }

        // ==================================================================== water
        void BuildWater()
        {
            var g = new Geo("Water", 64f);
            const float S = 16f;
            int cells = 0;
            for (float x = -216f; x < 264f; x += S)
            for (float z = -244f; z < 384f; z += S)
            {
                bool wet = false;
                for (int i = 0; i <= 4 && !wet; i++)
                for (int j = 0; j <= 4 && !wet; j++)
                    if (shaper.Offset(x + i * S / 4f, z + j * S / 4f) < FenWater - 0.02f) wet = true;
                if (!wet) continue;
                var c = L(x + S * 0.5f, z + S * 0.5f, FenWater);
                g.anchor = c;
                g.Face("Water", c, Vector3.up, Vector3.forward, S * 0.5f, S * 0.5f, 1f, new Vector2(x, z));
                cells++;
            }
            // the canal, either side of the lock, and the half-empty lock chamber
            for (float x = -CanalEnd; x < CanalEnd; x += 24f)
            {
                float x1 = Mathf.Min(x + 24f, CanalEnd);
                float a = x, b = x1;
                if (b > LockX0 && a < LockX1) { if (a < LockX0) b = LockX0; else if (b > LockX1) a = LockX1; else continue; }
                var c = L((a + b) * 0.5f, CanalZ, CanalWater);
                g.anchor = c;
                g.Face("Water", c, Vector3.up, Vector3.forward, (b - a) * 0.5f, CanalHalf, 1f, new Vector2(a, CanalZ - CanalHalf));
            }
            var lc = L((LockX0 + LockX1) * 0.5f, CanalZ, LockWater);
            g.anchor = lc;
            g.Face("Water", lc, Vector3.up, Vector3.forward, (LockX1 - LockX0) * 0.5f, LockHalf, 1f, new Vector2(LockX0, CanalZ - LockHalf));
            g.Emit(root, Mat, false);
            // the black water mirrors the fog and the reeds, not the blue of the sky dome: a box probe over the fen,
            // rendered once on load (and here in the sandbox)
            var probeGo = new GameObject("BogReflectionProbe");
            probeGo.transform.SetParent(root, false);
            probeGo.transform.position = L(20f, 40f, 6f);
            probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.size = new Vector3(760f, 80f, 760f);
            probe.boxProjection = false;
            probe.resolution = 128;
            probe.importance = 1;
            probe.intensity = 0.9f;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.shadowDistance = 0f;
            probe.farClipPlane = 600f;
            // the water heights, for the integration pass (wading: slow movement below these)
            Node(gameplay, $"WaterLevel_Fen_y{ctx.origin.y + FenWater:0.00}", L(0f, 0f, FenWater));
            Node(gameplay, $"WaterLevel_Canal_y{ctx.origin.y + CanalWater:0.00}", L(0f, CanalZ, CanalWater));
            Debug.Log($"[Bog] water: {cells} fen cells of {S} m");
        }

        // ==================================================================== reeds and sedges
        // the art bible's "Sea Fret over the Reeds": straw-gold reeds #B49A5E, dead sedge #8C7F55, willow grey-green #7E8A70
        static readonly Color[] StrawPalette =
        {
            new Color(0.71f, 0.6f, 0.37f), new Color(0.66f, 0.55f, 0.34f), new Color(0.6f, 0.52f, 0.36f), new Color(0.76f, 0.66f, 0.45f),
            new Color(0.55f, 0.5f, 0.33f), new Color(0.68f, 0.62f, 0.46f),
        };
        static readonly Color[] PlumePalette = { new Color(0.56f, 0.5f, 0.44f), new Color(0.62f, 0.56f, 0.48f), new Color(0.5f, 0.45f, 0.41f), new Color(0.66f, 0.6f, 0.5f) };
        static readonly Color[] SedgePalette = { new Color(0.55f, 0.5f, 0.33f), new Color(0.49f, 0.54f, 0.44f), new Color(0.47f, 0.45f, 0.3f), new Color(0.62f, 0.56f, 0.38f) };
        static readonly Color[] RushPalette = { new Color(0.3f, 0.34f, 0.2f), new Color(0.36f, 0.37f, 0.22f), new Color(0.42f, 0.38f, 0.26f) };

        sealed class Blades
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Color32> c = new List<Color32>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Vector2> root = new List<Vector2>();
            public readonly List<int> t = new List<int>();

            /// <summary>A tapered ribbon from a along a curve; uv.y is the height (wind weight) at each level.</summary>
            public void Ribbon(Vector3 a, Vector3 dir, float len, Vector3 side, float w0, float w1, Vector3 bend, int segs, Color col, Vector2 rootXZ, float h0, float h1)
            {
                int start = v.Count;
                var c32 = (Color32)col.linear;
                for (int s = 0; s <= segs; s++)
                {
                    float t01 = s / (float)segs;
                    var p = a + dir * (len * t01) + bend * (t01 * t01);
                    float w = Mathf.Lerp(w0, w1, t01) * 0.5f;
                    v.Add(p - side * w); v.Add(p + side * w);
                    float hy = Mathf.Lerp(h0, h1, t01);
                    uv.Add(new Vector2(0, hy)); uv.Add(new Vector2(1, hy));
                    c.Add(c32); c.Add(c32);
                    root.Add(rootXZ); root.Add(rootXZ);
                }
                for (int s = 0; s < segs; s++)
                {
                    int i = start + s * 2;
                    t.Add(i); t.Add(i + 2); t.Add(i + 1);
                    t.Add(i + 1); t.Add(i + 2); t.Add(i + 3);
                }
            }

            public Mesh ToMesh(string name, Vector3 offset, bool worldRoots)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                var vs = new Vector3[v.Count];
                for (int i = 0; i < vs.Length; i++) vs[i] = v[i] - offset;
                m.SetVertices(vs);
                m.SetColors(c);
                m.SetUVs(0, uv);
                if (worldRoots) m.SetUVs(1, root); else m.SetUVs(1, new Vector2[v.Count]);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                // normals aren't read by the reed shader; up keeps the bounds and any fallback sane
                var n = new Vector3[v.Count];
                for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
                m.SetNormals(n);
                return m;
            }
        }

        /// <summary>One Phragmites clump: straw stems with a drooping leaf and a purple-brown plume each.</summary>
        static void ReedClump(Blades b, Vector3 at, System.Random r, int stems, float hMin, float hMax, float widthMul, bool leaves, float spread, bool worldRoot)
        {
            float R(float lo, float hi) => lo + (float)r.NextDouble() * (hi - lo);
            for (int i = 0; i < stems; i++)
            {
                float ang = R(0f, Mathf.PI * 2f), rad = Mathf.Sqrt(R(0f, 1f)) * spread;
                var basePos = at + new Vector3(Mathf.Cos(ang) * rad, -0.08f, Mathf.Sin(ang) * rad);
                float H = R(hMin, hMax);
                float yaw = R(0f, Mathf.PI * 2f);
                var side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var leanDir = new Vector3(Mathf.Cos(ang + R(-0.6f, 0.6f)), 0f, Mathf.Sin(ang + R(-0.6f, 0.6f)));
                var bend = leanDir * H * R(0.04f, 0.16f);
                var col = StrawPalette[r.Next(StrawPalette.Length)] * R(0.88f, 1.08f);
                col.a = 1f;
                var rootXZ = worldRoot ? new Vector2(basePos.x, basePos.z) : Vector2.zero;
                b.Ribbon(basePos, Vector3.up, H, side, 0.026f * widthMul, 0.012f * widthMul, bend, 3, col, rootXZ, 0f, 1f);
                if (leaves)
                {
                    // a leaf off the stem, arching out and down
                    float lt = R(0.3f, 0.62f);
                    var lp = basePos + Vector3.up * (H * lt) + bend * (lt * lt);
                    var ld = (leanDir * 0.8f + side * R(-0.5f, 0.5f) + Vector3.up * 0.55f).normalized;
                    float ll = R(0.28f, 0.45f);
                    var lc = col * 1.04f; lc.a = 1f;
                    b.Ribbon(lp, ld, ll, Vector3.Cross(ld, Vector3.up).normalized, 0.016f * widthMul, 0.003f, Vector3.down * ll * 0.4f, 2, lc, rootXZ, lt, lt + 0.25f);
                }
                // the plume: a slim, soft buff-grey head nodding to one side (two crossed strips read as a feather)
                var top = basePos + Vector3.up * H + bend;
                var pd = (Vector3.up * 0.85f + leanDir * 0.45f).normalized;
                var pc = Color.Lerp(PlumePalette[r.Next(PlumePalette.Length)], col, 0.35f) * R(0.95f, 1.12f);
                pc.a = 1f;
                float pl = R(0.18f, 0.28f);
                b.Ribbon(top - pd * 0.03f, pd, pl, side, 0.04f * widthMul, 0.008f, Vector3.down * pl * 0.22f + leanDir * 0.04f, 2, pc, rootXZ, 0.95f, 1.05f);
                b.Ribbon(top - pd * 0.03f, pd, pl * 0.9f, Vector3.Cross(side, pd).normalized, 0.032f * widthMul, 0.008f, Vector3.down * pl * 0.2f, 2, pc * 0.96f, rootXZ, 0.95f, 1.05f);
            }
        }

        /// <summary>A grassy tussock (sedge, rush or dead grass): many thin blades fanning out of one root.</summary>
        static void Tussock(Blades b, Vector3 at, System.Random r, int blades, float hMin, float hMax, Color[] palette, float fan, float width)
        {
            float R(float lo, float hi) => lo + (float)r.NextDouble() * (hi - lo);
            for (int i = 0; i < blades; i++)
            {
                float ang = R(0f, Mathf.PI * 2f);
                var dir2 = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var basePos = at + dir2 * R(0f, 0.08f) + Vector3.down * 0.04f;
                float H = R(hMin, hMax);
                var d = (Vector3.up + dir2 * R(0.05f, fan)).normalized;
                var side = Vector3.Cross(d, dir2).normalized;
                if (side.sqrMagnitude < 0.5f) side = Vector3.right;
                var col = palette[r.Next(palette.Length)] * R(0.85f, 1.12f);
                col.a = 1f;
                b.Ribbon(basePos, d, H, side, width * R(0.8f, 1.2f), 0.002f, dir2 * H * R(0.1f, 0.45f) + Vector3.down * H * 0.15f, 3, col, Vector2.zero, 0f, 1f);
            }
        }

        /// <summary>Far reedbeds: a sparse, broad-bladed version of every reedbed, merged per 32 m cell and drawn only
        /// beyond the terrain's detail distance (its near level is empty), so the fen reads as reeds to the horizon.</summary>
        void PlantReeds()
        {
            const float cell = 32f, step = 3.1f;
            var buckets = new Dictionary<Vector2Int, Blades>();
            var r = new System.Random(4242);
            int clumps = 0;
            for (float x = -214f; x < 262f; x += step)
            for (float z = -250f; z < 372f; z += step)
            {
                float jx = x + (Hash(x, z) - 0.5f) * step, jz = z + (Hash(z, x) - 0.5f) * step;
                float d = ReedDensity(jx, jz);
                if (d <= 0.02f || Hash(jx * 1.7f, jz * 2.3f) > d) continue;
                var p = new Vector2(jx, jz);
                if (Blocked(p, 1.6f)) continue;
                var key = new Vector2Int(Mathf.FloorToInt(jx / cell), Mathf.FloorToInt(jz / cell));
                if (!buckets.TryGetValue(key, out var b)) buckets[key] = b = new Blades();
                var at = P(jx, jz);
                at.y = Mathf.Max(at.y, ctx.origin.y + FenWater - 0.25f);
                ReedClump(b, at, r, 5, 1.7f, 2.6f, 2.1f, false, 0.6f, true);
                clumps++;
            }
            var holder = Node(root, "ReedsFar", Vector3.zero).transform;
            var mat = Mat("Reeds");
            int i = 0;
            foreach (var kv in buckets)
            {
                var centre = new Vector3((kv.Key.x + 0.5f) * cell + ctx.origin.x, ctx.origin.y, (kv.Key.y + 0.5f) * cell + ctx.origin.z);
                var mesh = kv.Value.ToMesh("ReedsFar_" + i++, centre, true);
                var go = new GameObject(mesh.name);
                go.transform.SetParent(holder, false);
                go.transform.position = centre;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                var lg = go.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(0.62f, new Renderer[0]), new LOD(0.045f, new Renderer[] { mr }) });
                lg.RecalculateBounds();
            }
            Debug.Log($"[Bog] far reeds: {clumps} clumps in {buckets.Count} cells");
        }

        /// <summary>0..1 chance of a reed clump here: wet ground in reedbed patches, open water in the pools.</summary>
        float ReedDensity(float x, float z)
        {
            float h = shaper.Offset(x, z);
            if (h < -1.05f || h > 0.32f) return 0f;
            float wet = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.02f, h)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.05f, -0.8f, h));
            float patch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.34f, 0.56f, Mathf.PerlinNoise(x * 0.021f + 1.7f, z * 0.021f + 8.3f)));
            float fen = Mathf.Max(BogGround.Fen(x, z), PolyDist(new Vector2(x, z), Drain, out _) < 10f ? 1f : 0f);
            if (Mathf.Abs(z - CanalZ) < CanalHalf + 1f) return 0f;
            return wet * fen * Mathf.Max(patch, 0.18f);
        }

        // ------------------------------------------------------------------ terrain details: the near reeds, sedge, rush, grass
        GameObject DetailPrefab(string name, System.Action<Blades, System.Random> build, int seed)
        {
            var b = new Blades();
            build(b, new System.Random(seed));
            var mesh = b.ToMesh(name, Vector3.zero, false);
            PrototypeBuilder.EnsureFolder(ctx.genDir + "/Detail");
            AssetDatabase.CreateAsset(mesh, $"{ctx.genDir}/Detail/{name}.asset");
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mat("Reeds");
            mr.shadowCastingMode = ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{ctx.genDir}/Detail/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        void PlantDetails()
        {
            if (!terrain) return;
            var data = terrain.terrainData;
            var reed = DetailPrefab("BogReedClump", (b, r) => ReedClump(b, Vector3.zero, r, 13, 1.7f, 2.7f, 1f, true, 0.42f, false), 11);
            var sedge = DetailPrefab("BogSedge", (b, r) => Tussock(b, Vector3.zero, r, 26, 0.45f, 0.85f, SedgePalette, 0.9f, 0.03f), 12);
            var rush = DetailPrefab("BogRush", (b, r) => Tussock(b, Vector3.zero, r, 22, 0.7f, 1.1f, RushPalette, 0.25f, 0.016f), 13);
            var grass = DetailPrefab("BogGrass", (b, r) => Tussock(b, Vector3.zero, r, 18, 0.22f, 0.45f, StrawPalette, 1.2f, 0.035f), 14);

            var protos = data.detailPrototypes.Where(dp => !dp.prototype || !dp.prototype.name.StartsWith("Bog")).ToList();
            bool fresh = protos.Count == 0;
            int baseIdx = protos.Count;
            DetailPrototype Proto(GameObject pf, float minW, float maxW, float minH, float maxH, float align) => new DetailPrototype
            {
                prototype = pf, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true,
                minWidth = minW, maxWidth = maxW, minHeight = minH, maxHeight = maxH, noiseSpread = 0.4f, alignToGround = align,
                healthyColor = Color.white, dryColor = Color.white,
            };
            protos.Add(Proto(reed, 0.85f, 1.25f, 0.85f, 1.2f, 0f));
            protos.Add(Proto(sedge, 0.8f, 1.3f, 0.8f, 1.3f, 0.3f));
            protos.Add(Proto(rush, 0.8f, 1.2f, 0.8f, 1.25f, 0.1f));
            protos.Add(Proto(grass, 0.9f, 1.4f, 0.8f, 1.3f, 0.6f));
            data.detailPrototypes = protos.ToArray();
            if (fresh)
            {
                data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
                data.SetDetailResolution(1024, 32);
            }
            int res = data.detailResolution;
            // the world's terrain may scatter by coverage (0-255) rather than by instance count
            int k = data.detailScatterMode == DetailScatterMode.CoverageMode ? 60 : 1;
            var tp = terrain.transform.position; var size = data.size;
            var maps = new int[4][,];
            for (int l = 0; l < 4; l++) maps[l] = data.GetDetailLayer(0, 0, res, res, baseIdx + l);
            int planted = 0;
            for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float lx = tp.x + (ix + 0.5f) / res * size.x - ctx.origin.x;
                float lz = tp.z + (iz + 0.5f) / res * size.z - ctx.origin.z;
                if (Mathf.Abs(lx) > 392f || Mathf.Abs(lz) > 392f) continue;
                for (int l = 0; l < 4; l++) maps[l][iz, ix] = 0;
                var p = new Vector2(lx, lz);
                if (Blocked(p, 0.3f)) continue;
                float h = shaper.Offset(lx, lz);
                float rd = ReedDensity(lx, lz);
                float hsh = Hash(lx * 3.1f, lz * 1.9f);
                // reeds keep a clear metre either side of a boardwalk (their heads still lean over it)
                if (rd > 0.05f && !Blocked(p, 1.2f))
                {
                    maps[0][iz, ix] = rd > 0.55f ? (hsh < rd - 0.4f ? 2 : 1) : (hsh < rd * 1.6f ? 1 : 0);
                    planted += maps[0][iz, ix];
                }
                float fen = BogGround.Fen(lx, lz);
                float n = Mathf.PerlinNoise(lx * 0.07f + 6f, lz * 0.07f + 2f);
                if (h > -0.42f && h < 0.9f)
                {
                    // sedge tussocks on the wet margins and in the fen, rush in the damp hollows, dead grass on the dry
                    // clumped, not planted in rows: each kind thins out and thickens with its own noise
                    float h2 = Hash(lz * 1.3f, lx * 2.7f), h3 = Hash(lx * 0.7f + 5f, lz * 4.1f);
                    float n2 = Mathf.PerlinNoise(lx * 0.19f + 11f, lz * 0.19f + 3f);
                    if (fen > 0.3f && n > 0.38f && rd < 0.5f && h2 < n * n2 * 1.6f) maps[1][iz, ix] = n2 > 0.62f ? 2 : 1;
                    if (h < -0.1f && n < 0.45f && h3 < 0.35f + n2 * 0.3f) maps[2][iz, ix] = 1;
                    if (h > -0.15f && (fen < 0.6f || h > 0.25f) && h3 < 0.25f + n2 * 0.7f) maps[3][iz, ix] = n2 > 0.55f ? 3 : n2 > 0.35f ? 2 : 1;
                }
                else if (h >= 0.9f && hsh < 0.7f) maps[3][iz, ix] = hsh < 0.3f ? 3 : 2;   // the railway embankment's slopes
                planted += maps[1][iz, ix] + maps[2][iz, ix] + maps[3][iz, ix];
                if (k != 1) for (int l = 0; l < 4; l++) maps[l][iz, ix] = Mathf.Min(255, maps[l][iz, ix] * k);
            }
            for (int l = 0; l < 4; l++) data.SetDetailLayer(0, 0, baseIdx + l, maps[l]);
            terrain.detailObjectDensity = 1f;
            terrain.detailObjectDistance = Mathf.Max(terrain.detailObjectDistance, 75f);
            EditorUtility.SetDirty(data);
            Debug.Log($"[Bog] terrain details: {planted} reeds, sedges, rushes and grass tufts");
        }

        // ==================================================================== carr: bare alder, willow, drowned snags
        /// <summary>Winter carr: bare branching trees of real bark, merged per cell (the thick wood casts shadows,
        /// the twigs don't). kind 0 alder (one trunk), 1 willow (a crown of stems from the base), 2 dead snag.</summary>
        void BareTree(Geo wood, Geo twigs, Vector3 at, float height, System.Random r, int kind)
        {
            float R(float lo, float hi) => lo + (float)r.NextDouble() * (hi - lo);
            wood.anchor = at; twigs.anchor = at;
            void Branch(Vector3 start, Vector3 dir, float len, float rad, int depth, int maxDepth, bool broken)
            {
                int segs = depth == 0 ? 5 : 3;
                var pts = new List<Vector3> { start };
                var radii = new List<float> { rad };
                var d = dir.normalized;
                for (int s = 1; s <= segs; s++)
                {
                    d = (d + new Vector3(R(-0.22f, 0.22f), R(-0.08f, 0.14f) - depth * 0.03f, R(-0.22f, 0.22f))).normalized;
                    pts.Add(pts[s - 1] + d * (len / segs));
                    radii.Add(Mathf.Lerp(rad, broken && s == segs ? rad * 0.7f : rad * 0.25f, s / (float)segs));
                }
                int sides = depth == 0 ? 8 : depth == 1 ? 6 : depth == 2 ? 4 : 3;
                var g = rad < 0.03f ? twigs : wood;
                g.Tube(kind == 2 ? "BarkDead" : "Bark", pts, radii, sides, 1f, broken);
                if (broken || depth >= maxDepth)
                {
                    if (!broken && depth >= maxDepth)
                        for (int k = 0; k < 3; k++)
                        {
                            var td = (d + new Vector3(R(-0.7f, 0.7f), R(-0.1f, 0.6f), R(-0.7f, 0.7f))).normalized;
                            var tp = pts[pts.Count - 1 - r.Next(2)];
                            twigs.Tube(kind == 2 ? "BarkDead" : "Bark", new[] { tp, tp + td * R(0.25f, 0.6f) }, new[] { 0.008f, 0.002f }, 3, 1f);
                        }
                    return;
                }
                int kids = depth == 0 ? r.Next(3, 6) : r.Next(2, 4);
                for (int k = 0; k < kids; k++)
                {
                    float t = R(depth == 0 ? 0.35f : 0.3f, 0.95f);
                    int si = Mathf.Clamp(Mathf.RoundToInt(t * segs), 1, segs);
                    var sp = pts[si];
                    var perp = Vector3.Cross(d, new Vector3(R(-1f, 1f), R(-0.2f, 0.2f), R(-1f, 1f))).normalized;
                    var cd = Vector3.Slerp(d, perp, R(0.35f, 0.7f)) + Vector3.up * (kind == 1 ? 0.45f : 0.2f);
                    bool snap = kind == 2 || (depth > 0 && r.NextDouble() < 0.12);
                    Branch(sp, cd, len * R(0.5f, 0.72f), radii[si] * R(0.55f, 0.75f), depth + 1, maxDepth, snap);
                }
            }
            if (kind == 1)
            {
                int stems = r.Next(4, 8);
                for (int s = 0; s < stems; s++)
                {
                    float a = R(0f, Mathf.PI * 2f);
                    var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Branch(at + o * R(0.05f, 0.35f) + Vector3.down * 0.2f, Vector3.up + o * R(0.25f, 0.7f), height * R(0.55f, 0.8f), height * R(0.012f, 0.02f), 1, 3, false);
                }
            }
            else if (kind == 0)
                Branch(at + Vector3.down * 0.3f, Vector3.up + new Vector3(R(-0.08f, 0.08f), 0f, R(-0.08f, 0.08f)), height * 0.6f, height * 0.024f, 0, 3, false);
            else
                Branch(at + Vector3.down * 0.4f, Vector3.up + new Vector3(R(-0.15f, 0.15f), 0f, R(-0.15f, 0.15f)), height * R(0.6f, 0.9f), height * 0.03f, 0, 1, true);
        }

        void PlantCarr()
        {
            var wood = new Geo("CarrWood", 48f);
            var twigs = new Geo("CarrTwigs", 48f);
            var r = new System.Random(777);
            var planted = new List<Vector2>();
            bool Free(Vector2 p, float gap) { foreach (var q in planted) if ((q - p).sqrMagnitude < gap * gap) return false; return true; }
            int trees = 0, snags = 0;
            for (int i = 0; i < 26000 && trees < 230; i++)
            {
                var p = new Vector2((float)r.NextDouble() * 470f - 215f, (float)r.NextDouble() * 610f - 250f);
                float h = shaper.Offset(p.x, p.y);
                float fen = BogGround.Fen(p.x, p.y);
                float chance = 0f;
                if (h > 0.25f && fen > 0.3f) chance = 0.5f;                                   // islands: carr
                else if (fen < 0.75f && fen > 0.05f && h > -0.3f) chance = 0.12f;             // the basin's rim
                else if (PolyDist(p, Drain, out _) < 9f && h > -0.5f) chance = 0.1f;          // drain banks
                else if (p.y < -236f && p.y > -249f) chance = 0.08f;                          // between fen and towpath
                if (chance <= 0f || r.NextDouble() > chance) continue;
                if (Blocked(p, 3f) || !Free(p, 4.2f)) continue;
                int kind = h > 0.25f ? (r.NextDouble() < 0.55 ? 0 : 1) : (r.NextDouble() < 0.7 ? 1 : 0);
                float height = kind == 0 ? 7f + (float)r.NextDouble() * 6f : 4.5f + (float)r.NextDouble() * 3.5f;
                BareTree(wood, twigs, P(p.x, p.y), height, r, kind);
                planted.Add(p);
                trees++;
            }
            // drowned trees standing in the pools: the bog's silhouettes in the fog
            for (int i = 0; i < 6000 && snags < 42; i++)
            {
                var p = new Vector2((float)r.NextDouble() * 450f - 200f, (float)r.NextDouble() * 540f - 230f);
                float h = shaper.Offset(p.x, p.y);
                if (h > -0.5f || h < -1.2f || Blocked(p, 2.5f) || !Free(p, 6f)) continue;
                BareTree(wood, twigs, P(p.x, p.y), 4f + (float)r.NextDouble() * 7f, r, 2);
                planted.Add(p);
                snags++;
            }
            wood.Emit(root, Mat, true, 0.012f);
            twigs.Emit(root, Mat, false, 0.03f);
            // trunk colliders for the trees (not the twigs)
            foreach (var p in planted) Col(colliders, "TreeTrunk", P(p.x, p.y, 1.5f), Quaternion.identity, new Vector3(0.45f, 3f, 0.45f));

            // stumps, fallen trunks and dead brash from Poly Haven on the islands
            var nat = Node(props, "NatureProps", Vector3.zero).transform;
            int placed = 0;
            for (int i = 0; i < 4000 && placed < 34; i++)
            {
                var p = new Vector2((float)r.NextDouble() * 460f - 210f, (float)r.NextDouble() * 560f - 240f);
                float h = shaper.Offset(p.x, p.y);
                if (h < -0.35f || Blocked(p, 2f) || !Free(p, 3f)) continue;
                string id = placed % 6 == 0 ? "dead_tree_trunk" : placed % 6 == 1 ? "tree_stump_01" : placed % 6 == 2 ? "tree_stump_02" : placed % 6 == 3 ? "dry_branches_medium_01" : placed % 6 == 4 ? "shrub_03" : "fern_02";
                if (id == "dead_tree_trunk" && placed > 20) continue;
                var go = Prop(id, nat, P(p.x, p.y, -0.05f), (float)r.NextDouble() * 360f, id == "shrub_03" ? 1.3f : 1f, id.StartsWith("tree_stump") || id == "dead_tree_trunk", null, id.Contains("stump") || id.Contains("trunk") ? "Log_" + id : null);
                if (go) { planted.Add(p); placed++; }
            }
            Debug.Log($"[Bog] carr: {trees} trees, {snags} drowned snags, {placed} stumps/logs/shrubs");
        }

        // ==================================================================== mist
        void BuildMist()
        {
            string tp = ctx.genDir + "/Textures/BogMist.png";
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x - N * 0.5f) / (N * 0.5f), dy = (y - N * 0.5f) / (N * 0.5f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float n = Mathf.PerlinNoise(x * 0.06f + 3f, y * 0.06f + 7f) * 0.6f + Mathf.PerlinNoise(x * 0.15f, y * 0.15f) * 0.4f;
                float a = Mathf.Clamp01(1f - d) ;
                a = a * a * (0.55f + n * 0.7f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
            }
            File.WriteAllBytes(tp, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(tp, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(tp);
            ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();

            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "Bog_Mist" };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
            m.SetColor("_BaseColor", new Color(0.86f, 0.89f, 0.87f, 1f));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetFloat("_SoftParticlesEnabled", 1f); m.EnableKeyword("_SOFTPARTICLES_ON");
            m.SetFloat("_SoftParticlesNearFadeDistance", 0f); m.SetFloat("_SoftParticlesFarFadeDistance", 3f);
            m.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 3f, 0f, 0f));
            m.SetFloat("_CameraFadingEnabled", 1f); m.EnableKeyword("_FADING_ON");
            m.SetFloat("_CameraNearFadeDistance", 2f); m.SetFloat("_CameraFarFadeDistance", 12f);
            m.SetVector("_CameraFadeParams", new Vector4(2f, 1f / 10f, 0f, 0f));
            m.renderQueue = (int)RenderQueue.Transparent;
            SaveMat(m);

            // fog cards over the pools, channels and the canal (art bible A4.3: soft, depth-faded, alpha 0.05-0.15, 4-12 m)
            var banks = new (Vector2 c, Vector2 size, int count)[]
            {
                (Pools[0].c, new Vector2(110f, 60f), 45), (Pools[1].c, new Vector2(80f, 50f), 30), (Pools[2].c, new Vector2(90f, 60f), 35),
                (Pools[3].c, new Vector2(70f, 46f), 28), (new Vector2(-100f, CanalZ), new Vector2(500f, 14f), 60), (new Vector2(250f, CanalZ), new Vector2(250f, 14f), 30),
                (new Vector2(40f, 80f), new Vector2(40f, 160f), 35), (new Vector2(120f, -130f), new Vector2(60f, 160f), 35), (new Vector2(-20f, 260f), new Vector2(30f, 140f), 25),
            };
            var holder = Node(root, "Mist", Vector3.zero).transform;
            int i = 0;
            foreach (var bank in banks)
            {
                var go = new GameObject("MistBank_" + i++);
                go.transform.SetParent(holder, false);
                go.transform.position = L(bank.c.x, bank.c.y, FenWater + 1.1f);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true; main.prewarm = true; main.playOnAwake = true;
                main.duration = 30f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(45f, 70f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
                main.startSize = new ParticleSystem.MinMaxCurve(5f, 12f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.83f, 0.81f, 0.07f), new Color(0.76f, 0.79f, 0.77f, 0.15f));
                main.maxParticles = bank.count;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Shape;
                var em = ps.emission; em.rateOverTime = bank.count / 55f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(bank.size.x, 1.4f, bank.size.y);
                var col = ps.colorOverLifetime; col.enabled = true;
                var gr = new Gradient();
                gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                           new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
                col.color = gr;
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0.15f, 0.3f); vel.y = new ParticleSystem.MinMaxCurve(-0.01f, 0.01f); vel.z = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
                var pr = go.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = m;
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.sortMode = ParticleSystemSortMode.Distance;
                pr.maxParticleSize = 4f;
                pr.minParticleSize = 0f;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.receiveShadows = false;
                ps.Simulate(60f, true, true);
            }
        }

        // ==================================================================== grade
        /// <summary>The bog's colour script: low and murky, olive-brown and desaturated, a sickly yellow-grey light.
        /// A local Volume over the tile, blended in over 60 m; global fog and the sky belong to the graphics pass.</summary>
        void BuildGrade()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ctx.genDir + "/BogGrade.asset");
            // the art bible's day column for the bog ("Sea Fret over the Reeds")
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.7f); ca.contrast.Override(8f); ca.saturation.Override(-8f); ca.colorFilter.Override(Color.white);
            var curves = profile.Add<ColorCurves>(true);
            curves.satVsSat.Override(new TextureCurve(new[]
            {
                new Keyframe(0f, 0.25f), new Keyframe(0.2f, 0.27f), new Keyframe(0.4f, 0.38f), new Keyframe(0.55f, 0.5f), new Keyframe(0.75f, 0.56f), new Keyframe(1f, 0.58f),
            }, 0.5f, false, new Vector2(0f, 1f)));
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(2f); wb.tint.Override(0f);
            var st = profile.Add<SplitToning>(true);
            st.shadows.Override(new Color(0.29f, 0.353f, 0.27f)); st.highlights.Override(new Color(0.9f, 0.886f, 0.824f)); st.balance.Override(-20f);
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.98f, 1f, 1.02f, -0.03f));
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.24f); vig.smoothness.Override(0.45f); vig.center.Override(new Vector2(0.5f, 0.42f)); vig.color.Override(Color.black);
            var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(0.1f); bloom.threshold.Override(1f); bloom.scatter.Override(0.65f);
            var grain = profile.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin2); grain.intensity.Override(0.2f); grain.response.Override(0.9f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var go = new GameObject("BogGradeVolume");
            go.transform.SetParent(root, false);
            go.transform.position = L(0f, 0f, 60f);
            go.layer = Layers.IgnoreRaycast;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(800f, 400f, 800f);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = false;
            vol.blendDistance = 60f;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        ReflectionProbe probe;

        /// <summary>Bakes the fen's reflection cubemap once everything stands (a static cubemap: no cost at runtime).</summary>
        void BakeProbe()
        {
            if (!probe) return;
            string path = ctx.genDir + "/BogReflection.exr";
            if (Lightmapping.BakeReflectionProbe(probe, path))
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Texture>(path);
            }
            else Debug.LogError("[Bog] reflection probe bake failed");
        }

        /// <summary>
        /// Fog, ambient and sun are the graphics pass's (its section-atmosphere script blends them by section). The
        /// region sandbox has no such script, so here, and only in the sandbox, the bog's atmosphere is set by hand
        /// from the art bible (fog #C8CEC9, ambient #C9CFCB / #A9AE9B / #3B3A2C, a pale 5500 K sun with weak shadows)
        /// so the photos show the intended look. The fog is thinner than the bible's ground value because Unity's
        /// fog has no height falloff yet: the bible's 0.0315 belongs below 3 m, with the mist cards doing that layer.
        /// </summary>
        void SandboxAtmosphere()
        {
            if (!GameObject.Find("SandboxTerrain")) return;
            RenderSettings.fogColor = new Color(0.784f, 0.808f, 0.788f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0125f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.79f, 0.81f, 0.8f) * 0.85f;
            RenderSettings.ambientEquatorColor = new Color(0.66f, 0.68f, 0.61f) * 0.85f;
            RenderSettings.ambientGroundColor = new Color(0.23f, 0.227f, 0.17f);
            var sun = RenderSettings.sun;
            if (sun)
            {
                sun.color = new Color(1f, 0.93f, 0.87f);
                sun.intensity = 1.0f;
                sun.shadowStrength = 0.45f;
                // low in the south-east, behind the refinery: the pale disc sits over the flare stack and the way on
                sun.transform.rotation = Quaternion.Euler(18f, -60f, 0f);
            }
            Debug.Log("[Bog] sandbox atmosphere applied (fog, ambient, sun): the graphics pass owns these in the world build");
        }
    }
}
