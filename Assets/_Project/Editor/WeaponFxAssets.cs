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
            AssetDatabase.SaveAssets();
            EnableDecalsHere();
            Debug.Log($"[WeaponFx] blood materials ready in {MatDir}");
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
