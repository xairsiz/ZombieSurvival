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

        public static void Reset() => mats.Clear();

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
    }
}
