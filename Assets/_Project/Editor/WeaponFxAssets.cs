using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools
{
    /// <summary>
    /// The blood the hits leave (remaster, weapons stream; the lead's review: "flat, bright-red, low-poly paper
    /// cut-outs"): the textures made by Tools/Blender/fx_blood.py (our own, procedural) set up for use, and the
    /// materials Effects loads from Resources/RemasterWeapons: a URP decal for splatters on walls and floors (four
    /// splatters in one atlas, a normal map for the wet rim) and lit, alpha-blended particles for the spray and drops.
    /// Kept in Resources so a player build includes the shaders. Run by ViewmodelImporter.BuildAll and RebuildAll.
    /// </summary>
    public static class WeaponFxAssets
    {
        const string TexDir = "Assets/_Project/Art/Remaster/weapons/Blood";
        const string MatDir = "Assets/_Project/Resources/RemasterWeapons";

        public static void Ensure()
        {
            var atlas = Tex("BloodSplatAtlas", false);
            var normal = Tex("BloodSplatNormal", true);
            var mist = Tex("BloodMist", false);
            var drop = Tex("BloodDrop", false);
            if (!atlas || !mist || !drop) { Debug.LogError($"[WeaponFx] blood textures missing in {TexDir} (Tools/Blender/fx_blood.py)"); return; }
            PrototypeBuilder.EnsureFolder(MatDir);

            var decalShader = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Decal.shadergraph") ?? Shader.Find("Shader Graphs/Decal");
            if (decalShader)
            {
                var m = Mat("BloodDecal", decalShader);
                m.SetTexture("Base_Map", atlas);
                if (normal) m.SetTexture("Normal_Map", normal);
                m.SetFloat("Normal_Blend", 0.7f);
                m.enableInstancing = true;                                   // decals don't batch through the SRP Batcher
                EditorUtility.SetDirty(m);
            }
            else Debug.LogError("[WeaponFx] no URP decal shader graph; blood splatters fall back to flat meshes");

            var particles = Shader.Find("Universal Render Pipeline/Particles/Lit");
            if (particles)
            {
                foreach (var (name, tex) in new[] { ("BloodSpray", mist), ("BloodDrops", drop) })
                {
                    var m = Mat(name, particles);
                    m.SetTexture("_BaseMap", tex);
                    m.SetColor("_BaseColor", Color.white);
                    // transparent, alpha blended, lit, no depth write; soft against what it touches
                    m.SetFloat("_Surface", 1f);
                    m.SetFloat("_Blend", 0f);
                    // plain alpha, not premultiplied: URP's material check turned "preserve specular" into
                    // premultiplied blending, and the textures' white outside the puff showed as a square (2026-11-30)
                    m.SetFloat("_BlendModePreserveSpecular", 0f);
                    m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0f);
                    m.SetFloat("_Smoothness", 0.75f);                         // wet
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    m.SetOverrideTag("RenderType", "Transparent");
                    EditorUtility.SetDirty(m);
                }
            }
            else Debug.LogError("[WeaponFx] no URP particle shader");
            EnsureMuzzleFlash();
            AssetDatabase.SaveAssets();
            EnableDecalsHere();
            Debug.Log($"[WeaponFx] blood materials ready in {MatDir}");
        }

        // ------------------------------------------------------------------ muzzle flash (rework 2, WPN007)
        // Eighth playtest: "the AK's muzzle flash covers the whole screen, aimed and not: make it realistic (it looks
        // like a flat colour) and the right size". The textures are drawn here from noise (our own, nothing to credit):
        // an atlas of four front stars (the flash seen down the bore: a hot core and ragged petals) and four side
        // flames (seen across the bore: narrow at the muzzle, a turbulent plume, a ragged tip), coloured from a white-
        // yellow core through orange to a dull red edge, and four soft smoke puffs. Effects builds each shot from them.
        const string FlashTexDir = "Assets/_Project/Art/Rework2/weapons/MuzzleFlash";
        const string FlashMatDir = "Assets/_Project/Resources/Rework2Weapons";

        static void EnsureMuzzleFlash()
        {
            PrototypeBuilder.EnsureFolder(FlashTexDir);
            PrototypeBuilder.EnsureFolder(FlashMatDir);
            var flash = WriteTex("MuzzleFlashAtlas", 1024, 512, FlashPixel);
            var smoke = WriteTex("MuzzleSmokeAtlas", 512, 512, SmokePixel);
            var unlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var lit = Shader.Find("Universal Render Pipeline/Particles/Lit");
            if (!unlit || !lit || !flash || !smoke) { Debug.LogError("[WeaponFx] muzzle flash: shader or texture missing"); return; }
            var m = MatAt(FlashMatDir, "MuzzleFlash", unlit);
            m.SetTexture("_BaseMap", flash);
            m.SetColor("_BaseColor", Color.white);
            // premultiplied, not additive: additive blows out to white on a bright sky; premultiplied keeps the flash's
            // shape over any background (research P0-1)
            Transparent(m, premultiply: true);
            EditorUtility.SetDirty(m);
            var s = MatAt(FlashMatDir, "MuzzleSmoke", lit);
            s.SetTexture("_BaseMap", smoke);
            s.SetColor("_BaseColor", Color.white);
            s.SetFloat("_Smoothness", 0f);
            Transparent(s, premultiply: false);
            EditorUtility.SetDirty(s);
            Debug.Log($"[WeaponFx] muzzle flash and smoke materials ready in {FlashMatDir}");
        }

        static void Transparent(Material m, bool premultiply)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", premultiply ? 1f : 0f);                    // 1: premultiply, 0: alpha
            m.SetFloat("_BlendModePreserveSpecular", 0f);
            if (premultiply) m.EnableKeyword("_ALPHAPREMULTIPLY_ON"); else m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetFloat("_SrcBlend", (float)(premultiply ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.SrcAlpha));
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);                                          // both sides: the side flames turn with the gun
            m.DisableKeyword("_ALPHAMODULATE_ON");                           // that one is the multiply mode
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + (premultiply ? 10 : 0);
            m.SetOverrideTag("RenderType", "Transparent");
        }

        static Material MatAt(string dir, string name, Shader shader)
        {
            string path = $"{dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m && m.shader != shader) { AssetDatabase.DeleteAsset(path); m = null; }
            if (!m) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, path); }
            return m;
        }

        /// <summary>Draws a texture with f(x, y) -> RGBA and saves it, only when its bytes change (the lessons index:
        /// rewriting generated files on every build raced Unity's importer).</summary>
        static Texture2D WriteTex(string name, int w, int h, System.Func<int, int, int, int, Color> f)
        {
            string path = $"{FlashTexDir}/{name}.png";
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f(x, y, w, h);
            tex.SetPixels(px);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            string full = Path.GetFullPath(path);
            if (!File.Exists(full) || !File.ReadAllBytes(full).SequenceEqual(png))
            {
                File.WriteAllBytes(full, png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti && (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp || !ti.sRGBTexture || ti.textureCompression != TextureImporterCompression.Uncompressed))
            {
                ti.alphaIsTransparency = true;
                ti.sRGBTexture = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.Uncompressed;   // soft gradients band under BC7 at this size
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Fbm(float x, float y, int oct = 4)
        {
            float s = 0f, a = 0.5f, norm = 0f;
            for (int i = 0; i < oct; i++) { s += Mathf.PerlinNoise(x, y) * a; norm += a; x *= 2.03f; y *= 2.03f; a *= 0.5f; }
            return s / norm;
        }

        /// <summary>White-yellow core, orange body, dull red edge (about 1800-2600 K), by intensity 0..1.</summary>
        static Color FlashRamp(float i)
        {
            var edge = new Color(0.55f, 0.13f, 0.03f);
            var body = new Color(1f, 0.52f, 0.14f);
            var hot = new Color(1f, 0.83f, 0.45f);
            var core = new Color(1f, 0.97f, 0.86f);
            Color c = i < 0.35f ? Color.Lerp(edge, body, i / 0.35f) : i < 0.7f ? Color.Lerp(body, hot, (i - 0.35f) / 0.35f) : Color.Lerp(hot, core, (i - 0.7f) / 0.3f);
            c.a = Mathf.Pow(Mathf.Clamp01(i), 1.15f);
            // stored premultiplied: the colour goes to black where the flash fades, so the card's square never shows,
            // whatever the blend (the first photos showed salmon squares: the material's premultiply keyword was off)
            c.r *= c.a; c.g *= c.a; c.b *= c.a;
            return c;
        }

        /// <summary>The flash atlas: 4 x 2 cells of 256 px. Top row (cells 0-3): front stars; bottom row (4-7): side flames
        /// running from the muzzle at the cell's left edge to its right.</summary>
        static Color FlashPixel(int x, int y, int w, int h)
        {
            int cw = w / 4, ch = h / 2;
            int col = x / cw, row = 1 - y / ch;                                 // row 0 is the top of the image
            int cell = row * 4 + col;
            float u = (x % cw + 0.5f) / cw, v = (y % ch + 0.5f) / ch;
            var rnd = new System.Random(1000 + cell * 7919);
            float seed = cell * 13.37f;
            float i;
            if (row == 0)
            {
                float dx = u * 2f - 1f, dy = v * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy), th = Mathf.Atan2(dy, dx);
                int petals = 4 + (cell % 3);
                float star = 0f;
                for (int k = 0; k < petals; k++)
                {
                    float phi = (k + 0.25f * (float)rnd.NextDouble()) * Mathf.PI * 2f / petals;
                    float len = 0.55f + 0.4f * (float)rnd.NextDouble();
                    float wid = 0.16f + 0.14f * (float)rnd.NextDouble();
                    float d = Mathf.DeltaAngle(th * Mathf.Rad2Deg, phi * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    float narrow = wid * Mathf.Lerp(1.1f, 0.35f, Mathf.Clamp01(r / len));
                    float ang = Mathf.Exp(-(d / narrow) * (d / narrow));
                    float rad = Mathf.Pow(Mathf.Clamp01(1f - r / len), 1.2f);
                    star = Mathf.Max(star, ang * rad);
                }
                float streak = 0.5f + 0.5f * Fbm(th * 3.2f + seed, r * 5f + seed, 3);
                float core = Mathf.Exp(-(r / 0.14f) * (r / 0.14f)) + 0.35f * Mathf.Exp(-(r / 0.32f) * (r / 0.32f));
                // a ragged edge: the noise eats the thin tips
                float rag = Mathf.Clamp01((Fbm(dx * 5f + seed, dy * 5f - seed, 3) - 0.28f) * 3f);
                i = Mathf.Clamp01(core + star * streak * Mathf.Lerp(0.55f, 1f, rag));
                i *= Mathf.Clamp01((1f - r) * 4f);                              // nothing reaches the cell's edge
            }
            else
            {
                float along = u, across = v * 2f - 1f;
                float wob = (Fbm(along * 4f + seed, seed, 3) - 0.5f) * 0.45f * along;
                float maxW = 0.42f + 0.18f * (float)rnd.NextDouble();
                float half = maxW * Mathf.Pow(Mathf.Clamp01(along * 1.15f + 0.04f), 0.5f) * Mathf.Pow(Mathf.Clamp01(1f - along), 0.55f) * 1.7f;
                float a = Mathf.Abs(across - wob) / Mathf.Max(0.02f, half);
                float body = Mathf.Exp(-a * a * 2.2f) * Mathf.Pow(Mathf.Clamp01(1f - along), 0.7f);
                float turb = 0.45f + 0.55f * Fbm(along * 9f + seed, across * 3f + seed * 0.5f, 4);
                float hotBase = Mathf.Exp(-(along / 0.14f) * (along / 0.14f)) * Mathf.Exp(-(across / 0.22f) * (across / 0.22f));
                float rag = Mathf.Clamp01((Fbm(along * 12f - seed, across * 6f + seed, 3) - along * 0.55f) * 2.6f);
                i = Mathf.Clamp01(hotBase + body * turb * rag);
                i *= Mathf.Clamp01(along * 30f) * Mathf.Clamp01((1f - along) * 8f) * Mathf.Clamp01((1f - Mathf.Abs(across)) * 6f);
            }
            return FlashRamp(i);
        }

        /// <summary>Four soft grey puffs, 2 x 2 cells of 256 px; colour is the material's, alpha the puff.</summary>
        static Color SmokePixel(int x, int y, int w, int h)
        {
            int cw = w / 2, ch = h / 2;
            int cell = (y / ch) * 2 + x / cw;
            float u = (x % cw + 0.5f) / cw * 2f - 1f, v = (y % ch + 0.5f) / ch * 2f - 1f;
            float seed = 31.7f * (cell + 1);
            float r = Mathf.Sqrt(u * u + v * v);
            float warp = (Fbm(u * 2.5f + seed, v * 2.5f, 3) - 0.5f) * 0.5f;
            float puff = Mathf.Exp(-Mathf.Pow((r + warp) / 0.62f, 2f) * 2f);
            float detail = 0.35f + 0.65f * Fbm(u * 4f + seed, v * 4f - seed, 4);
            float a = Mathf.Clamp01(puff * detail * 1.25f) * Mathf.Clamp01((1f - r) * 5f);
            float shade = 0.82f + 0.18f * Fbm(u * 3f - seed, v * 3f + seed, 3);
            return new Color(shade, shade, shade, a);
        }

        static Texture2D Tex(string name, bool normal)
        {
            string path = $"{TexDir}/{name}.png";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) return null;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!normal && (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp)) { ti.alphaIsTransparency = true; ti.sRGBTexture = true; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (dirty) { ti.mipmapEnabled = true; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Mat(string name, Shader shader)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m && m.shader != shader) { AssetDatabase.DeleteAsset(path); m = null; }
            if (!m) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, path); }
            return m;
        }

        /// <summary>
        /// The URP decal renderer feature on the PC renderer, so the splatters draw in this worktree's photos and tests.
        /// The renderer asset belongs to the graphics stream: this change is not committed (STREAMS.md); the
        /// integration pass keeps graphics' renderer and must have the decal feature on it.
        /// </summary>
        static void EnableDecalsHere()
        {
            var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            if (!rd || rd.rendererFeatures.Any(f => f is DecalRendererFeature)) return;
            var feature = ScriptableObject.CreateInstance<DecalRendererFeature>();
            feature.name = "Decal";
            AssetDatabase.AddObjectToAsset(feature, rd);
            rd.rendererFeatures.Add(feature);
            rd.SetDirty();
            EditorUtility.SetDirty(rd);
            AssetDatabase.SaveAssets();
            Debug.Log("[WeaponFx] decal renderer feature added to PC_Renderer (this worktree only; not committed)");
        }
    }
}
