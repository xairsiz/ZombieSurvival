using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The city section's building kit (remaster 2026-11-30): physically based materials made from the real photo
    /// textures in Art/Remaster/city, mesh batches whose UVs are projected in world metres (so a wall split around
    /// fifty windows still reads as one brick wall, and every block becomes a handful of meshes), colliders, signs,
    /// lights that flicker or strobe without any runtime script (legacy Animation clips), fire and smoke particles,
    /// decal quads and the downloaded glTF props.
    /// </summary>
    public static class CityKit
    {
        public const string Art = "Assets/_Project/Art/Remaster/city";
        public static string GenDir;
        public static Font Font;
        public static int LightCount, ShadowLights;

        static Shader lit, particles;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<Material, float> tile = new Dictionary<Material, float>();
        static readonly HashSet<Material> rot90 = new HashSet<Material>();
        public static readonly HashSet<Material> NoShadow = new HashSet<Material>();
        static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        static readonly List<Object> toSave = new List<Object>();

        public static void Begin(string genDir, Font font)
        {
            GenDir = genDir; Font = font;
            mats.Clear(); tile.Clear(); rot90.Clear(); NoShadow.Clear(); models.Clear(); toSave.Clear();
            paintGrain = null;
            LightCount = 0; ShadowLights = 0;
            lit = Shader.Find("Universal Render Pipeline/Lit");
            particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!lit) throw new Exception("[City] URP Lit shader not found");
            PrototypeBuilder.EnsureFolder(GenDir + "/Materials");
            PrototypeBuilder.EnsureFolder(GenDir + "/Anim");
        }

        static string Inv(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);

        // ================================================================== materials
        struct Def
        {
            public string set; public float tile; public Color tint; public float s0, s1, metal, bump; public bool rot;
            public Def(string set, float tile, Color tint, float s0, float s1, float metal = 0f, float bump = 1f, bool rot = false)
            { this.set = set; this.tile = tile; this.tint = tint; this.s0 = s0; this.s1 = s1; this.metal = metal; this.bump = bump; this.rot = rot; }
        }

        static readonly Color W = new Color(0.86f, 0.86f, 0.86f);
        /// <summary>Surface name -> texture set, metres per repeat, tint, smoothness range (from the roughness map), metal.</summary>
        static readonly Dictionary<string, Def> Defs = new Dictionary<string, Def>
        {
            // the art bible's city: night just after rain, wetness 0.8 outside (smoothness ranges from its house table),
            // tarmac at 45-55 sRGB, the fire and the blue strobes reflected in the streets
            { "asphalt", new Def("asphalt_02", 3.0f, new Color(0.5f, 0.5f, 0.52f), 0.55f, 0.86f) },
            { "paving", new Def("PavingStones136", 2.4f, new Color(0.66f, 0.65f, 0.62f), 0.38f, 0.72f) },
            { "plaza", new Def("PavingStones111", 2.2f, new Color(0.72f, 0.72f, 0.72f), 0.4f, 0.74f) },
            { "kerb", new Def("concrete_floor_02", 1.4f, new Color(0.7f, 0.69f, 0.66f), 0.3f, 0.6f) },
            { "brick", new Def("red_bricks_04", 2.5f, new Color(0.8f, 0.78f, 0.78f), 0.3f, 0.58f) },
            { "brick2", new Def("red_brick_03", 1.1f, new Color(0.8f, 0.78f, 0.78f), 0.3f, 0.58f) },
            { "brick3", new Def("brick_4", 0.9f, new Color(0.8f, 0.78f, 0.78f), 0.3f, 0.58f) },
            { "render", new Def("painted_plaster_wall", 2.0f, new Color(0.78f, 0.75f, 0.67f), 0.3f, 0.52f) },
            { "renderWhite", new Def("white_rough_plaster", 1.6f, new Color(0.76f, 0.76f, 0.74f), 0.15f, 0.4f) },
            { "renderGrey", new Def("grey_plaster_02", 1.6f, W, 0.12f, 0.35f) },
            { "concrete", new Def("concrete_wall_008", 2.7f, new Color(0.74f, 0.73f, 0.7f), 0.3f, 0.55f) },
            { "concreteFloor", new Def("concrete_floor_worn_001", 3.0f, W, 0.1f, 0.55f) },
            { "stone", new Def("stone_brick_wall_001", 2.5f, new Color(0.84f, 0.82f, 0.77f), 0.3f, 0.52f) },
            { "wood", new Def("wood_floor_worn", 2.0f, W, 0.15f, 0.5f) },
            { "plywood", new Def("plywood", 1.2f, W, 0.05f, 0.3f) },
            { "planks", new Def("weathered_planks", 2.0f, W, 0.05f, 0.3f) },
            { "carpet", new Def("dirty_carpet", 1.2f, W, 0.0f, 0.15f) },
            { "wallpaper", new Def("decrepit_wallpaper", 2.5f, W, 0.05f, 0.3f) },
            { "rust", new Def("rusty_metal_02", 1.0f, W, 0.15f, 0.5f, 0.6f) },
            { "corrugated", new Def("corrugated_iron", 1.12f, W, 0.2f, 0.55f, 0.6f) },
            { "shutter", new Def("CorrugatedSteel005", 1.4f, new Color(0.78f, 0.79f, 0.8f), 0.25f, 0.6f, 0.75f, 1f, true) },
            { "gravel", new Def("gravel_embedded_concrete", 2.0f, new Color(0.7f, 0.7f, 0.7f), 0.05f, 0.4f) },
            { "concretePave", new Def("concrete_pavement_02", 1.8f, W, 0.15f, 0.6f) },
            { "tilesFloor", new Def("large_floor_tiles_02", 3.0f, W, 0.35f, 0.85f) },
            { "terrazzo", new Def("Terrazzo005", 2.0f, new Color(0.82f, 0.82f, 0.82f), 0.45f, 0.88f) },
            { "tilesWhite", new Def("Tiles107", 1.2f, new Color(0.85f, 0.85f, 0.85f), 0.45f, 0.9f) },
            { "ceiling", new Def("OfficeCeiling005", 1.2f, new Color(0.8f, 0.8f, 0.78f), 0.05f, 0.3f) },
            { "greenMetal", new Def("green_metal_rust", 1.0f, W, 0.15f, 0.5f, 0.5f) },
        };

        static Texture2D Tex(string set, string map) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Textures/{set}/{set}_{map}_2k.jpg");

        /// <summary>
        /// URP Lit reads smoothness from the alpha of its metallic map: build that map once from the photo set's
        /// roughness (1024 px, smoothness remapped into the surface's range) and keep it next to the source.
        /// </summary>
        static Texture2D Mask(Def d)
        {
            string path = $"{Art}/Textures/{d.set}/{d.set}_mask_{Mathf.RoundToInt(d.s0 * 100)}_{Mathf.RoundToInt(d.s1 * 100)}_{Mathf.RoundToInt(d.metal * 100)}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing) return existing;
            string rough = Path.GetFullPath($"{Art}/Textures/{d.set}/{d.set}_rough_2k.jpg");
            if (!File.Exists(rough)) return null;
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            src.LoadImage(File.ReadAllBytes(rough));
            const int N = 1024;
            var px = new Color32[N * N];
            byte metal = (byte)Mathf.RoundToInt(d.metal * 255f);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = src.GetPixelBilinear((x + 0.5f) / N, (y + 0.5f) / N).r;
                float s = Mathf.Lerp(d.s0, d.s1, 1f - r);
                px[y * N + x] = new Color32(metal, 255, 0, (byte)Mathf.RoundToInt(Mathf.Clamp01(s) * 255f));
            }
            Object.DestroyImmediate(src);
            var dst = new Texture2D(N, N, TextureFormat.RGBA32, false, true);
            dst.SetPixels32(px);
            File.WriteAllBytes(Path.GetFullPath(path), dst.EncodeToPNG());
            Object.DestroyImmediate(dst);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material NewLit(string name)
        {
            var m = new Material(lit) { name = "City_" + name, enableInstancing = true };
            m.SetFloat("_EnvironmentReflections", 1f);
            m.SetFloat("_SpecularHighlights", 1f);
            return m;
        }

        /// <summary>Textured surface by name, optionally tinted (multiplied with the surface's own tint).</summary>
        public static Material Mat(string key, Color? tint = null)
        {
            string ck = key + (tint.HasValue ? "_" + ColorUtility.ToHtmlStringRGB(tint.Value) : "");
            if (mats.TryGetValue(ck, out var m) && m) return m;
            if (!Defs.TryGetValue(key, out var d)) throw new Exception("[City] unknown surface " + key);
            m = NewLit(ck);
            var albedo = Tex(d.set, "diff");
            if (!albedo) Debug.LogError($"[City] texture missing: {d.set}");
            m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", tint.HasValue ? d.tint * tint.Value : d.tint);
            var nrm = Tex(d.set, "nor_gl");
            if (nrm) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", d.bump); m.EnableKeyword("_NORMALMAP"); }
            var mask = Mask(d);
            if (mask)
            {
                m.SetTexture("_MetallicGlossMap", mask);
                m.SetFloat("_Smoothness", 1f);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else { m.SetFloat("_Smoothness", (d.s0 + d.s1) * 0.5f); m.SetFloat("_Metallic", d.metal); }
            Register(ck, m, d.tile, d.rot);
            return m;
        }

        static void Register(string key, Material m, float tileMetres, bool rotate = false)
        {
            mats[key] = m;
            tile[m] = tileMetres;
            if (rotate) rot90.Add(m);
            toSave.Add(m);
        }

        /// <summary>Plain painted / plastic / metal surface.</summary>
        public static Material Paint(Color c, float smooth = 0.45f, float metal = 0f)
        {
            // near-identical colours share one material
            c = new Color(Mathf.Round(c.r * 64f) / 64f, Mathf.Round(c.g * 64f) / 64f, Mathf.Round(c.b * 64f) / 64f, 1f);
            string ck = $"Paint_{ColorUtility.ToHtmlStringRGB(c)}_{Mathf.RoundToInt(smooth * 100)}_{Mathf.RoundToInt(metal * 100)}";
            if (mats.TryGetValue(ck, out var m) && m) return m;
            m = NewLit(ck);
            // rework 2 stopgap (lead, until the buildings stream's kit reaches the city): paint goes on a surface. The
            // style audit's biggest FLAT errors were these, thousands of m2 of one colour on the blocks, the "Unity
            // polys" the owner meant. A fine grain (linear mean 0.78) under the colour, lifted to keep its brightness,
            // and the relief of a concrete wall's normal map.
            var grain = PaintGrain();
            if (grain)
            {
                m.SetTexture("_BaseMap", grain);
                const float lift = 1.12f;   // (1 / 0.78) ^ (1 / 2.2): the colour is set in gamma space
                c = new Color(Mathf.Min(1f, c.r * lift), Mathf.Min(1f, c.g * lift), Mathf.Min(1f, c.b * lift), 1f);
            }
            var nrm = Tex("concrete_wall_008", "nor_gl");
            if (nrm) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 0.5f); m.EnableKeyword("_NORMALMAP"); }
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            Register(ck, m, 2.7f);
            return m;
        }

        static Texture2D paintGrain;

        /// <summary>
        /// A tiling grain for painted surfaces, made once per build: linear brightness about 0.78 with soft mottling,
        /// pinholes and faint vertical streaks (periodic sums, so it tiles), 512 px, sRGB.
        /// </summary>
        static Texture2D PaintGrain()
        {
            if (paintGrain) return paintGrain;
            string path = $"{GenDir}/Materials/PaintGrain.png";
            const int N = 512;
            var rnd = new System.Random(2027);
            var waves = new List<(float fx, float fy, float ph, float a)>();
            for (int k = 0; k < 10; k++) waves.Add((rnd.Next(1, 9), rnd.Next(1, 9) * (rnd.Next(2) == 0 ? 1 : -1), (float)rnd.NextDouble() * 6.283f, 0.012f + 0.01f * (float)rnd.NextDouble()));
            var streaks = new List<(float fx, float ph)>();
            for (int k = 0; k < 6; k++) streaks.Add((rnd.Next(12, 40), (float)rnd.NextDouble() * 6.283f));
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N, l = 0.78f;
                foreach (var w in waves) l += w.a * Mathf.Sin(6.283f * (w.fx * u + w.fy * v) + w.ph);
                float s = 0f;
                foreach (var st in streaks) s += Mathf.Max(0f, Mathf.Sin(6.283f * st.fx * u + st.ph) - 0.85f);
                l -= s * 0.12f * (0.6f + 0.4f * Mathf.Sin(6.283f * v * 2f));
                l += ((float)rnd.NextDouble() - 0.5f) * 0.035f;
                if (rnd.NextDouble() < 0.0015) l -= 0.18f;   // pinholes and chips
                byte b = (byte)Mathf.RoundToInt(Mathf.Pow(Mathf.Clamp01(l), 1f / 2.2f) * 255f);
                px[y * N + x] = new Color32(b, b, b, 255);
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
            tex.SetPixels32(px);
            File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti) { ti.sRGBTexture = true; ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 4; ti.SaveAndReimport(); }
            paintGrain = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            return paintGrain;
        }

        /// <summary>Self-lit surface (lit windows, neon, beacons, screens): drives bloom, lights nothing.</summary>
        public static Material Glow(Color c, float intensity, Color? baseColor = null)
        {
            string ck = $"Glow_{ColorUtility.ToHtmlStringRGB(c)}_{Mathf.RoundToInt(intensity * 100)}";
            if (mats.TryGetValue(ck, out var m) && m) return m;
            m = NewLit(ck);
            m.SetColor("_BaseColor", baseColor ?? c * 0.35f);
            m.SetFloat("_Smoothness", 0.6f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            Register(ck, m, 1f);
            NoShadow.Add(m);
            return m;
        }

        /// <summary>See-through glass (plain alpha blending, reflections kept, casts no shadow).</summary>
        public static Material Glass(Color c, float alpha, float smooth = 0.95f)
        {
            string ck = $"Glass_{ColorUtility.ToHtmlStringRGB(c)}_{Mathf.RoundToInt(alpha * 100)}";
            if (mats.TryGetValue(ck, out var m) && m) return m;
            m = NewLit(ck);
            c.a = alpha;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            MakeTransparent(m);
            Register(ck, m, 1f);
            NoShadow.Add(m);
            return m;
        }

        static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
        }

        /// <summary>
        /// A decal surface on a quad lying on a wall or the ground. Wet decals (puddles, blood) are alpha-tested opaque, so
        /// they keep their reflections and lose nothing at the edges; soft ones (grime, soot, scorch, paper) blend, with
        /// specular and reflections off: URP keeps a transparent surface's reflection at zero alpha, and the first build's
        /// puddles showed as bright rectangles.
        /// </summary>
        public static Material Decal(string name, Texture2D tex, Color tint, float smooth, bool emissive = false)
        {
            string ck = "Decal_" + name + "_" + ColorUtility.ToHtmlStringRGB(tint);
            if (mats.TryGetValue(ck, out var m) && m) return m;
            m = NewLit(ck);
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smooth);
            bool wet = name == "puddle" || name == "blood" || name == "trail";
            if (wet)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.45f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)RenderQueue.AlphaTest + 10;
                m.SetOverrideTag("RenderType", "TransparentCutout");
            }
            else
            {
                MakeTransparent(m);
                m.SetFloat("_EnvironmentReflections", 0f);
                m.SetFloat("_SpecularHighlights", 0f);
                m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                m.SetFloat("_Smoothness", 0f);
                m.renderQueue = (int)RenderQueue.Transparent - 50;   // under glass and particles
            }
            if (emissive) { m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", tint * 2f); }
            Register(ck, m, 1f);
            NoShadow.Add(m);
            return m;
        }

        /// <summary>A pool of light painted on the ground or a wall (additive, unlit): street lamps that still work get one
        /// instead of a real light, so the streets have pools of light without blowing the light budget.</summary>
        public static Material LightPool(Color c, float strength)
        {
            string ck = $"Pool_{ColorUtility.ToHtmlStringRGB(c)}_{Mathf.RoundToInt(strength * 100)}";
            if (mats.TryGetValue(ck, out var m) && m) return m;
            m = ParticleMatRaw(ck, FxTex("pool"), true);
            m.SetColor("_BaseColor", new Color(c.r * strength, c.g * strength, c.b * strength, 1f));
            m.renderQueue = (int)RenderQueue.Transparent - 40;
            return m;
        }

        public static float TileOf(Material m) => tile.TryGetValue(m, out var t) ? t : 1f;
        public static bool Rotated(Material m) => rot90.Contains(m);

        // ================================================================== generated textures
        /// <summary>Procedural alpha textures (smoke puff, flame, blood, scorch, puddle, grime streaks), written once into
        /// Art/Remaster/city/Textures/FX so they are ordinary assets afterwards.</summary>
        public static Texture2D FxTex(string name)
        {
            string path = $"{Art}/Textures/FX/{name}.png";
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t) return t;
            PrototypeBuilder.EnsureFolder($"{Art}/Textures/FX");
            const int N = 256;
            var px = new Color[N * N];
            var rng = new System.Random(name.GetHashCode());
            float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
            float Fbm(float x, float y, int oct)
            {
                float a = 0.5f, s = 0f, f = 1f;
                for (int o = 0; o < oct; o++) { s += a * Mathf.PerlinNoise(ox + x * f, oy + y * f); a *= 0.5f; f *= 2.03f; }
                return s;
            }
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                Color c = Color.clear;
                switch (name)
                {
                    case "smoke":
                    {
                        float n = Fbm(u * 5f, v * 5f, 5);
                        float a = Mathf.Clamp01((1f - r) * 1.6f) * Mathf.Clamp01(n * 1.9f - 0.35f);
                        float shade = 0.75f + n * 0.35f;
                        c = new Color(shade, shade, shade, a * a * (3f - 2f * a));
                        break;
                    }
                    case "flame":
                    {
                        // a tongue of flame: wide at the bottom, licking up, noisy edges; white core for additive blending
                        float w = Mathf.Lerp(0.42f, 0.04f, Mathf.Pow(v, 0.8f));
                        float n = Fbm(u * 6f, v * 3f - 0.5f, 4);
                        float edge = 1f - Mathf.Abs(dx) / Mathf.Max(0.001f, w + (n - 0.5f) * 0.25f);
                        float a = Mathf.Clamp01(edge * 2.2f) * Mathf.Clamp01((1f - v) * 1.4f) * Mathf.Clamp01(v * 8f);
                        float hot = Mathf.Clamp01(edge * 1.6f - v * 0.6f);
                        c = new Color(1f, 0.55f + hot * 0.45f, 0.15f + hot * 0.7f, a);
                        break;
                    }
                    case "blood":
                    {
                        // a splat: lumpy centre plus droplets
                        float n = Fbm(u * 4f, v * 4f, 5);
                        float a = Mathf.Clamp01((0.62f + n * 0.5f - r) * 6f);
                        for (int k = 0; k < 14; k++)
                        {
                            float ang = k * 2.4f + ox, dist = 0.55f + 0.35f * Mathf.PerlinNoise(k * 1.7f, oy);
                            float cx = 0.5f + Mathf.Cos(ang) * dist * 0.5f, cy = 0.5f + Mathf.Sin(ang) * dist * 0.5f;
                            float dr = Mathf.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy));
                            a = Mathf.Max(a, Mathf.Clamp01((0.035f + 0.02f * Mathf.PerlinNoise(k, 3f) - dr) * 60f));
                        }
                        // the bible's blood: fresh #6A0E0E-#7A1010 in the middle, drying to #3B1A12 at the edges
                        float dark = 0.75f + 0.25f * Fbm(u * 9f, v * 9f, 3);
                        float dry = Mathf.Clamp01(r * 1.2f - 0.2f);
                        c = Color.Lerp(new Color(0.44f, 0.058f, 0.058f), new Color(0.23f, 0.1f, 0.07f), dry) * dark;
                        c.a = a * 0.95f;
                        break;
                    }
                    case "trail":
                    {
                        // a drag mark along v: smeared, broken, darker at the edges
                        float n = Fbm(u * 3f, v * 10f, 4);
                        float band = 1f - Mathf.Abs(dx) * 2f / (0.55f + n * 0.4f);
                        float a = Mathf.Clamp01(band * 2.5f) * Mathf.Clamp01(Fbm(u * 2f, v * 14f, 3) * 2.2f - 0.5f);
                        c = new Color(0.25f, 0.09f, 0.065f, a * 0.9f);
                        break;
                    }
                    case "scorch":
                    {
                        float n = Fbm(u * 4f, v * 4f, 5);
                        float a = Mathf.Clamp01((1f - r) * 1.4f + (n - 0.5f) * 0.8f);
                        c = new Color(0.05f, 0.045f, 0.04f, a * 0.92f);
                        break;
                    }
                    case "puddle":
                    {
                        float n = Fbm(u * 3f, v * 3f, 4);
                        float a = Mathf.Clamp01((0.78f - r + (n - 0.5f) * 0.6f) * 5f);
                        c = new Color(0.12f, 0.12f, 0.13f, a * 0.85f);
                        break;
                    }
                    case "grime":
                    {
                        // rain streaks running down from a ledge (top of the texture)
                        float col = Fbm(u * 18f, 0.3f, 3);
                        float run = Mathf.Clamp01(1f - (1f - v) / (0.35f + col * 0.9f));
                        float a = run * Mathf.Clamp01(col * 1.6f - 0.3f) * (0.6f + 0.4f * Fbm(u * 40f, v * 6f, 2));
                        a *= Mathf.Clamp01(Mathf.Min(u, 1f - u) * 12f);
                        c = new Color(0.08f, 0.075f, 0.065f, a * 0.8f);
                        break;
                    }
                    case "soot":
                    {
                        // smoke stain licking up out of a window (bottom of the texture is the window head)
                        float n = Fbm(u * 4f, v * 3f, 4);
                        float w = Mathf.Lerp(0.5f, 0.2f, v);
                        float a = Mathf.Clamp01(1f - Mathf.Abs(dx) / (w + (n - 0.5f) * 0.3f)) * Mathf.Clamp01(1f - v * 0.9f + (n - 0.5f) * 0.4f);
                        c = new Color(0.03f, 0.028f, 0.025f, Mathf.Clamp01(a * 1.3f));
                        break;
                    }
                    case "pool":
                    {
                        // a soft pool of light, slightly uneven like light on wet tarmac
                        float n = Fbm(u * 3f, v * 3f, 3);
                        float a = Mathf.Clamp01(1f - r);
                        a = a * a * (0.85f + 0.3f * n);
                        c = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                        break;
                    }
                    case "paper":
                    {
                        float n = Fbm(u * 6f, v * 6f, 4);
                        float a = (Mathf.Abs(dx) < 0.46f && Mathf.Abs(dy) < 0.48f) ? 1f : 0f;
                        float s = 0.85f + n * 0.15f - (Fbm(u * 2f, v * 2f, 2) > 0.62f ? 0.15f : 0f);
                        c = new Color(s, s * 0.97f, s * 0.88f, a);
                        break;
                    }
                }
                px[y * N + x] = c;
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
            tex.SetPixels(px);
            File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ================================================================== signs
        /// <summary>Lettering: a TextMesh (crisp at any size). Reads from the node's -Z side... turned so it reads
        /// from the side the outward normal points to.</summary>
        public static GameObject Text(Transform parent, string text, Vector3 worldPos, Vector3 facing, float height, Color color, string name = null)
        {
            var go = new GameObject(name ?? "Sign_" + text);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            // a TextMesh reads correctly when looked at along its +Z: face it opposite to the outward normal
            go.transform.rotation = Quaternion.LookRotation(-facing.normalized, Mathf.Abs(facing.y) > 0.9f ? Vector3.forward : Vector3.up);
            var tm = go.AddComponent<TextMesh>();
            tm.font = Font;
            tm.text = text;
            tm.fontSize = 96;
            tm.characterSize = height / 9.6f * 1.35f;   // cap height ~ height
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            var mr = go.GetComponent<MeshRenderer>();
            if (Font) mr.sharedMaterial = TextMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        /// <summary>
        /// The font's own material (GUI/Text Shader) takes its depth test from unity_GUIZTestMode, which the immediate-mode
        /// GUI leaves at "always": the first photos showed every shop sign in the city through the walls. This copy sets
        /// the property on the material itself, so signs are hidden behind walls like everything else.
        /// </summary>
        static Material TextMaterial()
        {
            const string ck = "Text";
            if (mats.TryGetValue(ck, out var m) && m) return m;
            // (setting unity_GUIZTestMode on a copy of the font material was tried first: the GUI global still won)
            var sh = AssetDatabase.LoadAssetAtPath<Shader>($"{Art}/Shaders/CityText.shader");
            if (sh)
            {
                m = new Material(sh) { name = "City_Text" };
                m.SetTexture("_MainTex", Font.material.mainTexture);
                m.SetColor("_Color", Color.white);
            }
            else
            {
                Debug.LogError("[City] ZS/CityText shader missing: signs will show through walls");
                m = new Material(Font.material) { name = "City_Text" };
            }
            m.renderQueue = (int)RenderQueue.Transparent - 20;
            mats[ck] = m;
            toSave.Add(m);
            return m;
        }

        // ================================================================== lights
        public static Light Point(Transform parent, Vector3 pos, Color c, float range, float intensity, bool shadows = false, string name = "Light")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c; l.range = range; l.intensity = intensity;
            l.shadows = shadows && ShadowLights < 3 ? LightShadows.Soft : LightShadows.None;
            if (l.shadows != LightShadows.None) ShadowLights++;
            l.renderMode = LightRenderMode.Auto;
            LightCount++;
            return l;
        }

        public static Light Spot(Transform parent, Vector3 pos, Vector3 target, Color c, float range, float angle, float intensity, bool shadows)
        {
            var l = Point(parent, pos, c, range, intensity, shadows, "SpotLight");
            l.type = LightType.Spot;
            l.spotAngle = angle; l.innerSpotAngle = angle * 0.6f;
            l.transform.rotation = Quaternion.LookRotation(target - pos);
            return l;
        }

        static AnimationClip SaveClip(AnimationClip c)
        {
            AssetDatabase.CreateAsset(c, $"{GenDir}/Anim/{c.name}.anim");
            return c;
        }

        static void Play(GameObject go, AnimationClip clip)
        {
            var a = go.GetComponent<Animation>();
            if (!a) a = go.AddComponent<Animation>();
            a.AddClip(clip, clip.name);
            a.clip = clip;
            a.playAutomatically = true;
            a.wrapMode = WrapMode.Loop;
            a.cullingType = AnimationCullingType.AlwaysAnimate;
        }

        static int clipId;
        /// <summary>Fire light: intensity wanders like flames (legacy Animation clip, no script).</summary>
        public static void Flicker(Light l, float amount, float speed, int seed)
        {
            var rng = new System.Random(seed);
            var clip = new AnimationClip { legacy = true, name = $"Flicker_{clipId++}", wrapMode = WrapMode.Loop };
            var keys = new List<Keyframe>();
            float t = 0f, len = 4f;
            float baseI = l.intensity;
            while (t < len)
            {
                keys.Add(new Keyframe(t, baseI * (1f - amount * 0.5f + amount * (float)rng.NextDouble())));
                t += (0.05f + 0.14f * (float)rng.NextDouble()) / speed;
            }
            keys.Add(new Keyframe(len, keys[0].value));
            clip.SetCurve("", typeof(Light), "m_Intensity", new AnimationCurve(keys.ToArray()));
            Play(l.gameObject, SaveClip(clip));
        }

        /// <summary>Emergency beacons: the light pulses and the two beacon halves blink in turn.</summary>
        public static void Strobe(GameObject root, Light l, string beaconA, string beaconB, float period, float phase)
        {
            var clip = new AnimationClip { legacy = true, name = $"Strobe_{clipId++}", wrapMode = WrapMode.Loop };
            AnimationCurve Step(params (float t, float v)[] k)
            {
                var c = new AnimationCurve();
                foreach (var (t, v) in k) c.AddKey(new Keyframe(t, v, float.PositiveInfinity, float.PositiveInfinity));
                return c;
            }
            float p = period, h = period * 0.5f, q = period * 0.25f;
            if (phase >= 0.5f) (beaconA, beaconB) = (beaconB, beaconA);   // neighbouring vehicles blink out of step
            if (l)
            {
                string path = AnimationUtility.CalculateTransformPath(l.transform, root.transform);
                float i = l.intensity;
                var keys = new List<(float, float)> { (0f, i), (q * 0.5f, 0.1f), (q, i), (q * 1.5f, 0.1f), (h, i * 0.8f), (h + q * 0.5f, 0.1f), (h + q, i * 0.8f), (h + q * 1.5f, 0.1f), (p, i) };
                clip.SetCurve(path, typeof(Light), "m_Intensity", Step(keys.ToArray()));
            }
            if (beaconA != null) clip.SetCurve(beaconA, typeof(GameObject), "m_IsActive", Step((0f, 1f), (h, 0f), (p, 1f)));
            if (beaconB != null) clip.SetCurve(beaconB, typeof(GameObject), "m_IsActive", Step((0f, 0f), (h, 1f), (p, 0f)));
            Play(root, SaveClip(clip));
        }

        // ================================================================== particles
        static Material ParticleMat(string name, Texture2D tex, bool additive)
        {
            string ck = "Fx_" + name;
            if (mats.TryGetValue(ck, out var m) && m) return m;
            return ParticleMatRaw(ck, tex, additive);
        }

        static Material ParticleMatRaw(string ck, Texture2D tex, bool additive)
        {
            var m = new Material(particles ? particles : lit) { name = "City_" + ck };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            Register(ck, m, 1f);
            NoShadow.Add(m);
            return m;
        }

        static ParticleSystem NewSystem(Transform parent, string name, Vector3 pos, Material mat, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // emit along +Y
            var ps = go.AddComponent<ParticleSystem>();
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.playOnAwake = true;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            return ps;
        }

        static Gradient Grad(params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[keys.Length];
            var ak = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++) { ck[i] = new GradientColorKey(keys[i].c, keys[i].t); ak[i] = new GradientAlphaKey(keys[i].c.a, keys[i].t); }
            g.SetKeys(ck, ak);
            return g;
        }

        /// <summary>A fire: licking flames, sparks, and a smoke plume. scale 1 = a burning car; light optional.</summary>
        public static GameObject Fire(Transform parent, Vector3 pos, float scale, bool light, float smokeHeight = 1f, int seed = 0, Vector3? box = null, float yaw = 0f)
        {
            var root = new GameObject("Fire");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var flameMat = ParticleMat("flame", FxTex("flame"), true);
            var smokeMat = ParticleMat("smoke", FxTex("smoke"), false);

            var f = NewSystem(root.transform, "Flames", pos, flameMat, Mathf.RoundToInt(70 * Mathf.Clamp(scale, 0.5f, 2.5f)));
            var main = f.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f * scale, 2.2f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f * scale, 1.6f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            main.startColor = new Color(1f, 0.85f, 0.6f, 1f);
            var em = f.emission; em.rateOverTime = 45f * Mathf.Clamp(scale, 0.6f, 2f);
            var sh = f.shape;
            if (box.HasValue) { sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(box.Value.x, box.Value.z, 0.1f); }
            else { sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8f; sh.radius = 0.45f * scale; }
            var col = f.colorOverLifetime; col.enabled = true;
            col.color = Grad((0f, new Color(1f, 0.9f, 0.6f, 0f)), (0.12f, new Color(1f, 0.75f, 0.35f, 1f)), (0.55f, new Color(1f, 0.38f, 0.08f, 0.8f)), (1f, new Color(0.5f, 0.1f, 0.02f, 0f)));
            var sz = f.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0.35f)));
            var fr = f.GetComponent<ParticleSystemRenderer>(); fr.renderMode = ParticleSystemRenderMode.VerticalBillboard; fr.sortingFudge = -10f;

            var sparks = NewSystem(root.transform, "Embers", pos, flameMat, 60);
            var sm = sparks.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(2f * scale, 5f * scale);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            sm.startColor = new Color(1f, 0.55f, 0.15f, 1f);
            var se = sparks.emission; se.rateOverTime = 16f * scale;
            var ss = sparks.shape; ss.shapeType = ParticleSystemShapeType.Cone; ss.angle = 25f; ss.radius = 0.3f * scale;
            var sn = sparks.noise; sn.enabled = true; sn.strength = 1.2f; sn.frequency = 0.6f;

            if (smokeHeight > 0f)
            {
                var s = NewSystem(root.transform, "Smoke", pos + Vector3.up * scale, smokeMat, Mathf.RoundToInt(70 * smokeHeight));
                var m2 = s.main;
                m2.startLifetime = new ParticleSystem.MinMaxCurve(6f * smokeHeight, 10f * smokeHeight);
                m2.startSpeed = new ParticleSystem.MinMaxCurve(1.5f * scale, 2.8f * scale);
                m2.startSize = new ParticleSystem.MinMaxCurve(1.5f * scale, 3f * scale);
                m2.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                m2.startColor = new Color(0.16f, 0.155f, 0.15f, 0.85f);
                var e2 = s.emission; e2.rateOverTime = 6f * Mathf.Clamp(smokeHeight, 0.6f, 2f);
                var s2 = s.shape; s2.shapeType = ParticleSystemShapeType.Cone; s2.angle = 12f; s2.radius = 0.6f * scale;
                var c2 = s.colorOverLifetime; c2.enabled = true;
                // lit from below by the flames: orange-brown low down, grey as it climbs out of the firelight
                c2.color = Grad((0f, new Color(0.62f, 0.3f, 0.12f, 0f)), (0.08f, new Color(0.42f, 0.22f, 0.12f, 0.85f)), (0.3f, new Color(0.2f, 0.17f, 0.15f, 0.7f)), (0.7f, new Color(0.26f, 0.26f, 0.27f, 0.4f)), (1f, new Color(0.32f, 0.32f, 0.34f, 0f)));
                var z2 = s.sizeOverLifetime; z2.enabled = true;
                z2.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.5f), new Keyframe(1f, 4f)));
                var v2 = s.velocityOverLifetime; v2.enabled = true; v2.space = ParticleSystemSimulationSpace.World;
                v2.x = new ParticleSystem.MinMaxCurve(0.6f, 1.6f); v2.y = new ParticleSystem.MinMaxCurve(0f, 0f); v2.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
                var n2 = s.noise; n2.enabled = true; n2.strength = 0.5f; n2.frequency = 0.15f;
                var r2 = s.GetComponent<ParticleSystemRenderer>(); r2.sortingFudge = 10f;
            }
            if (light)
            {
                // 1900 K; URP point lights fall off with the square of distance, so a fire needs tens, not units
                var l = Point(root.transform, pos + Vector3.up * (0.9f * scale + 0.4f), new Color(1f, 0.5f, 0.03f), 10f + 8f * scale, 8f + 12f * scale, false, "FireLight");
                Flicker(l, 0.55f, 1.2f, seed);
            }
            return root;
        }

        /// <summary>A tall plume over a big fire: visible across the map as a landmark.</summary>
        public static void SmokePlume(Transform parent, Vector3 pos, float size)
        {
            var smokeMat = ParticleMat("smoke", FxTex("smoke"), false);
            var s = NewSystem(parent, "SmokePlume", pos, smokeMat, 90);
            var m = s.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(14f, 20f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * size, 4f * size);
            m.startSize = new ParticleSystem.MinMaxCurve(4f * size, 7f * size);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            m.startColor = new Color(0.12f, 0.115f, 0.11f, 0.9f);
            var e = s.emission; e.rateOverTime = 4.5f;
            var sh = s.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8f; sh.radius = 2f * size;
            var c = s.colorOverLifetime; c.enabled = true;
            c.color = Grad((0f, new Color(0.7f, 0.32f, 0.12f, 0f)), (0.06f, new Color(0.45f, 0.22f, 0.1f, 0.9f)), (0.22f, new Color(0.16f, 0.14f, 0.13f, 0.8f)), (0.6f, new Color(0.2f, 0.2f, 0.21f, 0.55f)), (1f, new Color(0.3f, 0.31f, 0.33f, 0f)));
            var z = s.sizeOverLifetime; z.enabled = true;
            z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(1f, 3.2f)));
            var v = s.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(1.5f, 3f); v.y = new ParticleSystem.MinMaxCurve(0f, 0f); v.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var n = s.noise; n.enabled = true; n.strength = 0.8f; n.frequency = 0.08f;
        }

        /// <summary>Particles do not run in edit mode: step every system so photos show fire and smoke mid-burn.</summary>
        public static void WarmParticles(Transform root, float seconds)
        {
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
                ps.Simulate(seconds, false, true, true);
        }

        // ================================================================== downloaded props (glTF, Poly Haven)
        public static GameObject Model(string id)
        {
            if (models.TryGetValue(id, out var g)) return g;
            string dir = $"{Art}/Models/{id}";
            GameObject asset = null;
            if (AssetDatabase.IsValidFolder(dir))
                foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { dir }))
                {
                    var p = AssetDatabase.GUIDToAssetPath(guid);
                    if (p.EndsWith(".gltf") || p.EndsWith(".glb")) { asset = AssetDatabase.LoadAssetAtPath<GameObject>(p); break; }
                }
            if (!asset) Debug.LogError($"[City] model missing or not imported: {id}");
            models[id] = asset;
            return asset;
        }

        /// <summary>Places a downloaded prop with its base on pos; a box collider from its bounds when solid.</summary>
        public static GameObject Prop(Transform parent, string id, Vector3 pos, float yaw, float scale = 1f, bool solid = true, Vector3? tilt = null)
        {
            var asset = Model(id);
            if (!asset) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            if (!go) go = Object.Instantiate(asset);
            go.name = id;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(tilt ?? Vector3.zero) * Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            if (solid)
            {
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = go.transform.InverseTransformPoint(b.center);
                    var s = go.transform.InverseTransformVector(b.size);
                    bc.size = new Vector3(Mathf.Max(0.05f, Mathf.Abs(s.x)), Mathf.Max(0.05f, Mathf.Abs(s.y)), Mathf.Max(0.05f, Mathf.Abs(s.z)));
                }
            }
            return go;
        }

        // ================================================================== saving
        /// <summary>Everything made here that is not an asset yet (materials, meshes) is written to the section's folder,
        /// so the saved scene keeps it.</summary>
        public static void SaveAll(Transform root)
        {
            int nm = 0;
            foreach (var o in toSave)
            {
                if (!o || AssetDatabase.Contains(o)) continue;
                AssetDatabase.CreateAsset(o, $"{GenDir}/Materials/{o.name}.mat");
                nm++;
            }
            var meshes = new HashSet<Mesh>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh && !AssetDatabase.Contains(mf.sharedMesh)) meshes.Add(mf.sharedMesh);
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
                if (mc.sharedMesh && !AssetDatabase.Contains(mc.sharedMesh)) meshes.Add(mc.sharedMesh);
            if (meshes.Count > 0)
            {
                var container = new Mesh { name = "CityMeshes" };
                AssetDatabase.CreateAsset(container, $"{GenDir}/CityMeshes.asset");
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[City] saved {nm} materials and {meshes.Count} meshes into {GenDir}");
        }
    }

    /// <summary>
    /// Box-and-cylinder geometry collected per material and flushed as one mesh per material: a whole city block is a
    /// few draw calls. UVs are projected from world position in metres divided by the surface's real-world repeat,
    /// so textures keep their true scale on every part and run on across neighbouring parts.
    /// </summary>
    public sealed class MeshBatch
    {
        sealed class Buf
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        readonly Dictionary<Material, Buf> bufs = new Dictionary<Material, Buf>();
        readonly List<(Vector3 c, Vector3 size, Quaternion r, int layer)> cols = new List<(Vector3, Vector3, Quaternion, int)>();
        public readonly Vector3 Origin;
        /// <summary>Local frame -> world. Push a building's frame here, then work in its own coordinates.</summary>
        public Matrix4x4 M;
        /// <summary>The default frame: the section's own coordinates (tile centre at pad height).</summary>
        public readonly Matrix4x4 Home;
        public int Boxes;

        public MeshBatch(Vector3 origin, Matrix4x4 home) { Origin = origin; Home = home; M = home; }

        public void Frame(Vector3 pos, float yaw) => M = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
        public void ResetFrame() => M = Home;
        public Vector3 P(Vector3 local) => M.MultiplyPoint3x4(local);
        public Vector3 D(Vector3 local) => M.MultiplyVector(local);
        public Quaternion R => M.rotation;

        Buf Get(Material m)
        {
            if (!bufs.TryGetValue(m, out var b)) bufs[m] = b = new Buf();
            return b;
        }

        Vector2 UV(Material m, Vector3 w, Vector3 n)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            Vector2 uv = ay >= ax && ay >= az ? new Vector2(w.x, w.z) : ax >= az ? new Vector2(w.z, w.y) : new Vector2(w.x, w.y);
            if (CityKit.Rotated(m)) uv = new Vector2(uv.y, uv.x);
            return uv / CityKit.TileOf(m);
        }

        void Face(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            var buf = Get(m);
            int i = buf.v.Count;
            foreach (var p in new[] { a, b, c, d })
            {
                buf.v.Add(p - Origin);
                buf.n.Add(n);
                buf.uv.Add(UV(m, p, n));
            }
            buf.t.Add(i); buf.t.Add(i + 1); buf.t.Add(i + 2);
            buf.t.Add(i); buf.t.Add(i + 2); buf.t.Add(i + 3);
        }

        /// <summary>Box in the current frame (centre, size, extra local rotation). bottom=false skips the underside.</summary>
        public void Box(Material m, Vector3 c, Vector3 size, Quaternion? rot = null, bool bottom = false, bool top = true)
        {
            if (!m) return;
            Boxes++;
            var r = rot ?? Quaternion.identity;
            Vector3 h = size * 0.5f;
            Vector3 C(float x, float y, float z) => P(c + r * new Vector3(x * h.x, y * h.y, z * h.z));
            Vector3 N(Vector3 ln) => (R * (r * ln)).normalized;
            // each face listed counter-clockwise seen from outside
            Face(m, C(-1, -1, 1), C(1, -1, 1), C(1, 1, 1), C(-1, 1, 1), N(Vector3.forward));
            Face(m, C(1, -1, -1), C(-1, -1, -1), C(-1, 1, -1), C(1, 1, -1), N(Vector3.back));
            Face(m, C(1, -1, 1), C(1, -1, -1), C(1, 1, -1), C(1, 1, 1), N(Vector3.right));
            Face(m, C(-1, -1, -1), C(-1, -1, 1), C(-1, 1, 1), C(-1, 1, -1), N(Vector3.left));
            if (top) Face(m, C(-1, 1, 1), C(1, 1, 1), C(1, 1, -1), C(-1, 1, -1), N(Vector3.up));
            if (bottom) Face(m, C(-1, -1, -1), C(1, -1, -1), C(1, -1, 1), C(-1, -1, 1), N(Vector3.down));
        }

        /// <summary>Box plus a matching box collider (layer: Default unless told otherwise).</summary>
        public void Solid(Material m, Vector3 c, Vector3 size, Quaternion? rot = null, bool bottom = false, int layer = 0)
        {
            Box(m, c, size, rot, bottom);
            Col(c, size, rot, layer);
        }

        public void Col(Vector3 c, Vector3 size, Quaternion? rot = null, int layer = 0)
        {
            var r = rot ?? Quaternion.identity;
            cols.Add((P(c), size, R * r, layer));
        }

        /// <summary>A flat quad with its own 0..1 UVs (signs, posters, decals). centre, outward normal, up, width, height.</summary>
        public void Quad(Material m, Vector3 c, Vector3 normal, Vector3 up, float w, float h, bool flipU = false)
        {
            var buf = Get(m);
            Vector3 n = D(normal).normalized, u = D(up).normalized, pc = P(c);
            Vector3 right = Vector3.Cross(n, u).normalized;    // the viewer's right, looking at the quad against its normal
            int i = buf.v.Count;
            Vector3[] p = { pc - right * w * 0.5f - u * h * 0.5f, pc + right * w * 0.5f - u * h * 0.5f, pc + right * w * 0.5f + u * h * 0.5f, pc - right * w * 0.5f + u * h * 0.5f };
            Vector2[] t = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            for (int k = 0; k < 4; k++)
            {
                buf.v.Add(p[k] - Origin); buf.n.Add(n);
                buf.uv.Add(flipU ? new Vector2(1f - t[k].x, t[k].y) : t[k]);
            }
            buf.t.Add(i); buf.t.Add(i + 2); buf.t.Add(i + 1);
            buf.t.Add(i); buf.t.Add(i + 3); buf.t.Add(i + 2);
        }

        /// <summary>Cylinder from a to b (frame coordinates).</summary>
        public void Cyl(Material m, Vector3 a, Vector3 b, float radius, int seg = 12, bool caps = true)
        {
            var buf = Get(m);
            Vector3 wa = P(a), wb = P(b);
            Vector3 axis = (wb - wa); float len = axis.magnitude; if (len < 1e-4f) return;
            axis /= len;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 side2 = Vector3.Cross(axis, side);
            float tl = CityKit.TileOf(m);
            int i0 = buf.v.Count;
            for (int s = 0; s <= seg; s++)
            {
                float ang = s * Mathf.PI * 2f / seg;
                Vector3 dir = side * Mathf.Cos(ang) + side2 * Mathf.Sin(ang);
                float u = ang * radius / tl;
                buf.v.Add(wa + dir * radius - Origin); buf.n.Add(dir); buf.uv.Add(new Vector2(u, 0));
                buf.v.Add(wb + dir * radius - Origin); buf.n.Add(dir); buf.uv.Add(new Vector2(u, len / tl));
            }
            for (int s = 0; s < seg; s++)
            {
                int k = i0 + s * 2;
                buf.t.Add(k); buf.t.Add(k + 3); buf.t.Add(k + 1);
                buf.t.Add(k); buf.t.Add(k + 2); buf.t.Add(k + 3);
            }
            if (!caps) return;
            foreach (var (pc, nn) in new[] { (wa, -axis), (wb, axis) })
            {
                int c0 = buf.v.Count;
                buf.v.Add(pc - Origin); buf.n.Add(nn); buf.uv.Add(Vector2.zero);
                for (int s = 0; s <= seg; s++)
                {
                    float ang = s * Mathf.PI * 2f / seg;
                    Vector3 dir = side * Mathf.Cos(ang) + side2 * Mathf.Sin(ang);
                    buf.v.Add(pc + dir * radius - Origin); buf.n.Add(nn); buf.uv.Add(new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius / tl);
                }
                for (int s = 0; s < seg; s++)
                {
                    if (nn == axis) { buf.t.Add(c0); buf.t.Add(c0 + 1 + s); buf.t.Add(c0 + 2 + s); }
                    else { buf.t.Add(c0); buf.t.Add(c0 + 2 + s); buf.t.Add(c0 + 1 + s); }
                }
            }
        }

        /// <summary>Writes one mesh per material under parent (plus the collected colliders) and clears the batch.</summary>
        public Transform Flush(Transform parent, string name, bool shadows = true)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.position = Origin;
            foreach (var kv in bufs)
            {
                var b = kv.Value;
                if (b.v.Count == 0) continue;
                var mesh = new Mesh { name = $"{name}_{kv.Key.name}", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(b.v); mesh.SetNormals(b.n); mesh.SetUVs(0, b.uv); mesh.SetTriangles(b.t, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                var go = new GameObject(kv.Key.name.Replace("City_", ""));
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = shadows && !CityKit.NoShadow.Contains(kv.Key) ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            if (cols.Count > 0)
            {
                var cr = new GameObject("Colliders").transform;
                cr.SetParent(root, false);
                int k = 0;
                foreach (var (c, size, r, layer) in cols)
                {
                    var go = new GameObject("Col" + (k++));
                    go.layer = layer;
                    go.transform.SetParent(cr, false);
                    go.transform.SetPositionAndRotation(c, r);
                    go.AddComponent<BoxCollider>().size = size;
                }
            }
            bufs.Clear(); cols.Clear();
            return root;
        }
    }
}
