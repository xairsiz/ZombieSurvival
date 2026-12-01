using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Ground surfaces of the street (rework 2, MAP008): the pavement (concrete flags on the shopping streets,
    /// bitmac footway on the terraces, block paving in places) and the granite kerbs, as URP/Lit materials from CC0
    /// Poly Haven sets in SourceAssets/Rework2/world/textures (mask maps packed by Tools/Blender/arm_to_mask.py).
    /// Meshes using them carry UVs in metres; the material's tiling sets how many metres one texture covers.
    /// </summary>
    public static class GroundKit
    {
        const string SourceDir = "SourceAssets/Rework2/world/textures";
        const string ArtDir = "Assets/_Project/Art/Rework2/world/Ground";
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        public static void Reset() { mats.Clear(); roadPaint = null; }

        static Texture2D Tex(string set, string file, bool normal, bool srgb)
        {
            string from = Path.Combine(SourceDir, set, file);
            if (!File.Exists(from)) return null;
            string to = $"{ArtDir}/{set}/{file}";
            if (!File.Exists(to) || new FileInfo(from).Length != new FileInfo(to).Length)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = AssetImporter.GetAtPath(to) as TextureImporter;
            var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti && (ti.textureType != want || ti.sRGBTexture != srgb || ti.anisoLevel < 8))
            {
                ti.textureType = want;
                ti.sRGBTexture = srgb;
                ti.anisoLevel = 8;   // pavements are seen at grazing angles
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        /// <summary>A ground material from a Poly Haven set, one texture repeat every tileMetres, tinted.</summary>
        public static Material Get(string set, float tileMetres, Color? tint = null, float smoothScale = 1f)
        {
            string key = set + "_" + tileMetres.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            if (mats.TryGetValue(key, out var m) && m) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Ground_" + key, enableInstancing = true };
            var a = Tex(set, $"{set}_diff_2k.jpg", false, true);
            var n = Tex(set, $"{set}_nor_gl_2k.jpg", true, false);
            var k = Tex(set, $"{set}_mask.png", false, false);
            if (!a) Debug.LogError($"[GroundKit] {set}: textures missing");
            m.SetTexture("_BaseMap", a);
            m.SetColor("_BaseColor", tint ?? Color.white);
            if (n) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            if (k)
            {
                m.SetTexture("_MetallicGlossMap", k);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetFloat("_Smoothness", smoothScale);
                m.SetTexture("_OcclusionMap", k);
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            var sc = new Vector2(1f / tileMetres, 1f / tileMetres);
            m.SetTextureScale("_BaseMap", sc);
            m.mainTextureScale = sc;
            mats[key] = m;
            return m;
        }

        static Texture2D roadPaint;

        /// <summary>
        /// Worn road paint (white or yellow lines): bright paint with a little grain, scuffed off in small pits where the
        /// tarmac shows through (alpha-clipped). The style audit counted the old flat-colour lines as FLAT surfaces.
        /// Line meshes carry planar UVs in metres; one texture covers 2 m. Not named "Ground_": the map test tells the
        /// carriageway from the pavement by that prefix.
        /// </summary>
        public static Material RoadPaint(string name, Color colour, string genDir)
        {
            string key = "RoadPaint_" + name;
            if (mats.TryGetValue(key, out var m) && m) return m;
            if (!roadPaint)
            {
                string path = $"{genDir}/Materials/RoadPaint.png";
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                const int N = 512;
                var rnd = new System.Random(1008);
                var waves = new List<(float fx, float fy, float ph)>();
                for (int k = 0; k < 8; k++) waves.Add((rnd.Next(3, 24), rnd.Next(3, 24) * (rnd.Next(2) == 0 ? 1 : -1), (float)rnd.NextDouble() * 6.283f));
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N, wear = 0f;
                    foreach (var w in waves) wear += Mathf.Sin(6.283f * (w.fx * u + w.fy * v) + w.ph);
                    wear = wear / waves.Count + ((float)rnd.NextDouble() - 0.5f) * 0.35f;
                    bool pit = wear > 0.36f;                                   // about one part in eight scuffed off
                    float l = 0.88f + ((float)rnd.NextDouble() - 0.5f) * 0.08f - Mathf.Max(0f, wear) * 0.12f;
                    byte b = (byte)Mathf.RoundToInt(Mathf.Pow(Mathf.Clamp01(l), 1f / 2.2f) * 255f);
                    px[y * N + x] = new Color32(b, b, b, pit ? (byte)0 : (byte)255);
                }
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
                tex.SetPixels32(px);
                File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti) { ti.sRGBTexture = true; ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 8; ti.SaveAndReimport(); }
                roadPaint = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = key, enableInstancing = true };
            m.SetTexture("_BaseMap", roadPaint);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", 0.3f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            m.SetTextureScale("_BaseMap", new Vector2(0.5f, 0.5f));
            mats[key] = m;
            return m;
        }
    }
}
