using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Hands out shared lit/unlit materials by color so the whole game uses a small set of materials.
    /// Base materials live in Resources so the shaders are always included in builds.
    /// Graphics remaster (2026-11-30): "Toon" keeps its name and signature but the ZS/Toon shader behind it is now
    /// physically based (URP's GGX lighting, shadows, SSAO, reflections, decals). spec maps to smoothness (0 = matte
    /// 0.2, 1 = glossy 0.92), emission is an HDR glow (values above ~1 bloom), outline is ignored. Merged meshes take
    /// their surface (brick, render, slate, asphalt...) from the texture arrays in Editor/DetailTextures.cs.
    /// </summary>
    public static class MaterialLibrary
    {
        public static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        public static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        public static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        public static readonly int SpecId = Shader.PropertyToID("_SpecStrength");
        public static readonly int RimId = Shader.PropertyToID("_RimStrength");
        public static readonly int VertexColorId = Shader.PropertyToID("_UseVertexColor");
        public static readonly int EmissionId = Shader.PropertyToID("_Emission");

        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Material toonBase, unlitBase;

        public static IEnumerable<KeyValuePair<string, Material>> Cached => cache;
        public static void ClearCache() { cache.Clear(); toonBase = null; unlitBase = null; }

        static Material ToonBase
        {
            get
            {
                if (toonBase) return toonBase;
                toonBase = Resources.Load<Material>("ZS_ToonBase");
                if (!toonBase)
                {
                    var sh = Shader.Find("ZS/Toon") ?? Shader.Find("Universal Render Pipeline/Lit");
                    toonBase = new Material(sh) { name = "ZS_ToonBase_Runtime" };
                }
                return toonBase;
            }
        }

        static Material UnlitBase
        {
            get
            {
                if (unlitBase) return unlitBase;
                unlitBase = Resources.Load<Material>("ZS_UnlitBase");
                if (!unlitBase)
                {
                    var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                    unlitBase = new Material(sh) { name = "ZS_UnlitBase_Runtime" };
                }
                return unlitBase;
            }
        }

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>Lit (PBR) material of one colour. spec = glossiness 0-1, emission = glow; outline is kept for old callers and ignored.</summary>
        public static Material Toon(Color color, float outline = 1f, float spec = 0f, float emission = 0f)
        {
            string key = $"Toon_{Hex(color)}_o{Mathf.RoundToInt(outline * 10)}_s{Mathf.RoundToInt(spec * 10)}_e{Mathf.RoundToInt(emission * 10)}";
            if (cache.TryGetValue(key, out var m) && m) return m;
            m = new Material(ToonBase) { name = key, enableInstancing = true };
            m.SetColor(BaseColorId, color);
            m.SetFloat(OutlineWidthId, 1.5f * outline);
            m.SetFloat(SpecId, spec);
            m.SetFloat(EmissionId, emission);
            // darker, colored outline reads softer than pure black
            m.SetColor(OutlineColorId, Color.Lerp(color * 0.25f, new Color(0.1f, 0.08f, 0.08f), 0.6f));
            if (outline <= 0f) m.SetShaderPassEnabled("SRPDefaultUnlit", false);
            cache[key] = m;
            return m;
        }

        /// <summary>Lit material that multiplies by mesh vertex colors (terrain, combined meshes; alpha picks a surface layer).</summary>
        public static Material VertexColorToon(float outline = 0f)
        {
            string key = $"ToonVC_o{Mathf.RoundToInt(outline * 10)}";
            if (cache.TryGetValue(key, out var m) && m) return m;
            m = new Material(ToonBase) { name = key, enableInstancing = true };
            m.SetColor(BaseColorId, Color.white);
            m.SetFloat(VertexColorId, 1f);
            m.SetFloat(OutlineWidthId, 1.5f * outline);
            m.SetFloat(RimId, 0.06f);
            if (outline <= 0f) m.SetShaderPassEnabled("SRPDefaultUnlit", false);
            cache[key] = m;
            return m;
        }

        /// <summary>Flat bright material (eyes, muzzle flash, tracers, lamps).</summary>
        public static Material Unlit(Color color)
        {
            string key = $"Unlit_{Hex(color)}";
            if (cache.TryGetValue(key, out var m) && m) return m;
            m = new Material(UnlitBase) { name = key, enableInstancing = true };
            m.SetColor(BaseColorId, color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            cache[key] = m;
            return m;
        }
    }
}
