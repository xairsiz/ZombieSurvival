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

        // ================================================================== rework 2: the surface library (ART008)
        // One style for every stream: grimy, photo-sourced, painted-realism surfaces with calibrated values (research
        // "One coherent art style", S4/S10; the art-direction note, P0-1; master plan ART4). Every entry is ZS/Toon with one of
        // the Poly Haven surface layers (triplanar in world space at the photo's real size, so no UVs are needed),
        // a palette colour (how much it replaces the photo's own colour is per layer), smoothness, metal and a grime
        // amount (leak streaks, cloudy wash, dirt at the base). Use these instead of MaterialLibrary.Toon(colour) for
        // anything bigger than a hand: a flat colour on a big surface fails the style audit (Editor/StyleAudit.cs).
        //   var wall = MaterialLibrary.Surface(MaterialLibrary.Surf.BrickRed);
        //   var door = MaterialLibrary.Surface(MaterialLibrary.Surf.WoodPainted, MaterialLibrary.Paint.DoorGreen);
        // The arrays are built by Editor/DetailTextures.cs (Generated/DetailArray.asset, DetailNormalArray.asset).

        /// <summary>Surface layer indices: the order of DetailTextures.Layers (keep in sync with Toon.shader's tables).</summary>
        public enum Layer
        {
            Brick = 0, Render = 1, Slate = 2, Asphalt = 3, Paving = 4, WoodFloor = 5, Planks = 6, PaintedMetal = 7,
            Fabric = 8, Wallpaper = 9, Stone = 10, Rubble = 11, Mud = 12, Grass = 13, Plaster = 14, PaintedWood = 15,
            Rust = 16, Kerb = 17, ConcreteWall = 18, FloorTiles = 19,
        }

        /// <summary>The library's surfaces. Each has a fixed layer, palette, smoothness, metal and grime.</summary>
        public enum Surf
        {
            BrickRed, BrickDark, BrickSooted, RenderRoughcast, RenderPainted, Pebbledash, SlateRoof, StoneWelsh,
            Tarmac, TarmacPatched, PavingSlabs, KerbConcrete, ConcreteWall, ConcreteStained,
            WoodPainted, WoodPlanks, WoodFloor, MetalPainted, MetalRusted, MetalCorrugated,
            PlasterInterior, WallpaperOld, CarpetDirty, FloorTiles, Mud, Grass, Rubble,
        }

        /// <summary>Weathered paint colours (sRGB, kept inside the albedo range: no paint whiter than 220).</summary>
        public static class Paint
        {
            public static readonly Color Cream = new Color32(0xC9, 0xBF, 0xA4, 0xFF);
            public static readonly Color Magnolia = new Color32(0xC4, 0xB8, 0x9E, 0xFF);
            public static readonly Color PaleBlue = new Color32(0x8E, 0xA3, 0xAE, 0xFF);
            public static readonly Color DustyPink = new Color32(0xB0, 0x8C, 0x86, 0xFF);
            public static readonly Color SageGreen = new Color32(0x8D, 0x98, 0x80, 0xFF);
            public static readonly Color StoneGrey = new Color32(0x96, 0x94, 0x8C, 0xFF);
            public static readonly Color DoorGreen = new Color32(0x2F, 0x4A, 0x3A, 0xFF);
            public static readonly Color DoorRed = new Color32(0x6E, 0x22, 0x1E, 0xFF);
            public static readonly Color DoorBlue = new Color32(0x26, 0x38, 0x52, 0xFF);
            public static readonly Color GlossBlack = new Color32(0x26, 0x26, 0x28, 0xFF);
            public static readonly Color CouncilGreen = new Color32(0x3C, 0x52, 0x3E, 0xFF);   // railings, bins, cabinets
            public static readonly Color PostRed = new Color32(0x8A, 0x1E, 0x18, 0xFF);        // post boxes, phone boxes
            public static readonly Color SafetyYellow = new Color32(0xC8, 0xA0, 0x1E, 0xFF);
        }

        public struct SurfaceSpec
        {
            public Layer layer; public Color palette; public float smoothness, metallic, grime; public string use;
            public SurfaceSpec(Layer l, Color p, float s, float m, float g, string u) { layer = l; palette = p; smoothness = s; metallic = m; grime = g; use = u; }
        }

        /// <summary>The library: layer, palette (sRGB), smoothness (-1 = the photo's own roughness), metal, grime, use.</summary>
        public static readonly Dictionary<Surf, SurfaceSpec> Surfaces = new Dictionary<Surf, SurfaceSpec>
        {
            { Surf.BrickRed,        new SurfaceSpec(Layer.Brick, new Color32(0x9A, 0x5E, 0x48, 0xFF), -1f, 0f, 1.0f, "terrace and shop walls, chimneys, garden walls") },
            { Surf.BrickDark,       new SurfaceSpec(Layer.Brick, new Color32(0x6E, 0x4A, 0x3E, 0xFF), -1f, 0f, 1.1f, "older terraces, railway arches, back lanes") },
            { Surf.BrickSooted,     new SurfaceSpec(Layer.Brick, new Color32(0x4A, 0x3C, 0x36, 0xFF), -1f, 0f, 1.6f, "burnt-out buildings, industrial units, the city fire") },
            { Surf.RenderRoughcast, new SurfaceSpec(Layer.Render, new Color32(0xB4, 0xAE, 0xA0, 0xFF), -1f, 0f, 1.2f, "rendered terraces (weathered whitewash)") },
            { Surf.RenderPainted,   new SurfaceSpec(Layer.Render, Paint.Cream, -1f, 0f, 1.0f, "painted render: pass a Paint colour (pastel Welsh terraces)") },
            { Surf.Pebbledash,      new SurfaceSpec(Layer.Render, new Color32(0x8E, 0x8A, 0x80, 0xFF), -1f, 0f, 1.3f, "1950s-70s semis, council houses, bungalows") },
            { Surf.SlateRoof,       new SurfaceSpec(Layer.Slate, new Color32(0x4E, 0x52, 0x58, 0xFF), -1f, 0f, 0.5f, "every Welsh roof, ridge and porch roof") },
            { Surf.StoneWelsh,      new SurfaceSpec(Layer.Stone, new Color32(0x7C, 0x76, 0x6C, 0xFF), -1f, 0f, 1.0f, "chapels, boundary walls, bridges, the riverside village") },
            { Surf.Tarmac,          new SurfaceSpec(Layer.Asphalt, new Color32(0x56, 0x56, 0x56, 0xFF), -1f, 0f, 0.0f, "roads and car parks (wetness darkens it to the bible's 35-55 sRGB)") },
            { Surf.TarmacPatched,   new SurfaceSpec(Layer.Asphalt, new Color32(0x48, 0x48, 0x4A, 0xFF), -1f, 0f, 0.0f, "repairs, trenches, darker patches in a road") },
            { Surf.PavingSlabs,     new SurfaceSpec(Layer.Paving, new Color32(0x8C, 0x8A, 0x84, 0xFF), -1f, 0f, 0.0f, "pavements, shop forecourts, the precinct") },
            { Surf.KerbConcrete,    new SurfaceSpec(Layer.Kerb, new Color32(0x96, 0x94, 0x8E, 0xFF), -1f, 0f, 0.4f, "kerbs, sills, steps, lintels, bollards, blocks") },
            { Surf.ConcreteWall,    new SurfaceSpec(Layer.ConcreteWall, new Color32(0x8A, 0x88, 0x82, 0xFF), -1f, 0f, 1.2f, "multi-storeys, underpasses, the shopping centre, barriers") },
            { Surf.ConcreteStained, new SurfaceSpec(Layer.ConcreteWall, new Color32(0x6C, 0x6A, 0x64, 0xFF), -1f, 0f, 1.8f, "damp, rain-streaked concrete (docks, flats, the tower)") },
            { Surf.WoodPainted,     new SurfaceSpec(Layer.PaintedWood, Paint.DoorGreen, -1f, 0f, 0.7f, "doors, window frames, fences, sheds: pass a Paint colour") },
            { Surf.WoodPlanks,      new SurfaceSpec(Layer.Planks, new Color32(0x7A, 0x68, 0x52, 0xFF), -1f, 0f, 0.6f, "boarded windows, barricades, pallets, crates, huts") },
            { Surf.WoodFloor,       new SurfaceSpec(Layer.WoodFloor, new Color32(0x7C, 0x62, 0x48, 0xFF), -1f, 0f, 0.0f, "floors, tables, counters, shelves") },
            { Surf.MetalPainted,    new SurfaceSpec(Layer.PaintedMetal, Paint.CouncilGreen, 0.45f, 0f, 0.8f, "bins, railings, shutters, cabinets, abandoned cars: pass a Paint colour") },
            { Surf.MetalRusted,     new SurfaceSpec(Layer.Rust, new Color32(0x70, 0x4A, 0x34, 0xFF), -1f, 0f, 0.5f, "skips, containers, scrap, old gates (paint gone; rust is not metal)") },
            { Surf.MetalCorrugated, new SurfaceSpec(Layer.PaintedMetal, new Color32(0x84, 0x88, 0x88, 0xFF), 0.35f, 0f, 1.2f, "warehouse cladding, garage doors, fences on the scrapyard") },
            { Surf.PlasterInterior, new SurfaceSpec(Layer.Plaster, Paint.Magnolia, -1f, 0f, 0.6f, "inside walls and ceilings") },
            { Surf.WallpaperOld,    new SurfaceSpec(Layer.Wallpaper, new Color32(0xA0, 0x96, 0x80, 0xFF), -1f, 0f, 0.5f, "living rooms, bedrooms, hallways") },
            { Surf.CarpetDirty,     new SurfaceSpec(Layer.Fabric, new Color32(0x6A, 0x58, 0x4C, 0xFF), -1f, 0f, 0.0f, "carpets, sofas, mattresses, seats") },
            { Surf.FloorTiles,      new SurfaceSpec(Layer.FloorTiles, new Color32(0xA8, 0xA4, 0x9A, 0xFF), -1f, 0f, 0.0f, "shops, kitchens, toilets, the hospital, lino") },
            { Surf.Mud,             new SurfaceSpec(Layer.Mud, new Color32(0x5A, 0x4C, 0x3C, 0xFF), -1f, 0f, 0.0f, "verges, building sites, the bog paths, field gates") },
            { Surf.Grass,           new SurfaceSpec(Layer.Grass, new Color32(0x5E, 0x6A, 0x3E, 0xFF), -1f, 0f, 0.0f, "verges and lawns on meshes (terrain has its own layers)") },
            { Surf.Rubble,          new SurfaceSpec(Layer.Rubble, new Color32(0x84, 0x7E, 0x74, 0xFF), -1f, 0f, 0.0f, "collapsed walls, debris piles, demolition sites") },
        };

        /// <summary>The surface arrays (set by Editor/DetailTextures.cs when it builds them; loaded from Generated in the editor).</summary>
        public static Texture2DArray SurfaceAlbedo, SurfaceNormal;

        static void EnsureSurfaceArrays()
        {
#if UNITY_EDITOR
            if (!SurfaceAlbedo) SurfaceAlbedo = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2DArray>("Assets/_Project/Generated/DetailArray.asset");
            if (!SurfaceNormal) SurfaceNormal = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2DArray>("Assets/_Project/Generated/DetailNormalArray.asset");
#endif
        }

        /// <summary>A library surface, shared per (surface, paint). paint replaces the palette (doors, render, bins).</summary>
        public static Material Surface(Surf surf, Color? paint = null)
        {
            var spec = Surfaces[surf];
            Color pal = paint ?? spec.palette;
            string key = $"DV_{surf}_{Hex(pal)}";
            if (cache.TryGetValue(key, out var m) && m) return m;
            EnsureSurfaceArrays();
            m = new Material(ToonBase) { name = key, enableInstancing = true };
            m.SetColor(BaseColorId, pal);
            m.SetFloat(OutlineWidthId, 0f);
            m.SetFloat(RimId, 0f);
            m.SetFloat("_Smoothness", spec.smoothness);
            m.SetFloat("_Metallic", spec.metallic);
            m.SetFloat("_Grime", spec.grime);
            m.SetFloat("_DetailLayer", (float)spec.layer);
            if (SurfaceAlbedo)
            {
                m.SetTexture("_DetailArray", SurfaceAlbedo);
                m.SetFloat("_HasDetail", 1f);
            }
            else Debug.LogError($"[MaterialLibrary] {key}: the surface arrays are not built yet (DetailTextures): this material draws flat");
            if (SurfaceNormal)
            {
                m.SetTexture("_DetailNormalArray", SurfaceNormal);
                m.SetFloat("_HasDetailNormal", 1f);
            }
            m.SetShaderPassEnabled("SRPDefaultUnlit", false);
            cache[key] = m;
            return m;
        }

        /// <summary>Glass with dirt on it: dark, glossy, never a flat light-blue pane.</summary>
        public static Material GlassDirty()
        {
            const string key = "DV_GlassDirty";
            if (cache.TryGetValue(key, out var m) && m) return m;
            m = new Material(ToonBase) { name = key, enableInstancing = true };
            m.SetColor(BaseColorId, new Color32(0x2C, 0x33, 0x36, 0xFF));
            m.SetFloat("_Smoothness", 0.82f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat(RimId, 0f);
            m.SetFloat(OutlineWidthId, 0f);
            m.SetShaderPassEnabled("SRPDefaultUnlit", false);
            cache[key] = m;
            return m;
        }

        /// <summary>Rubber and black plastic (tyres, hoses, bins' lids): sRGB 50, not black.</summary>
        public static Material Rubber() => Toon(new Color32(0x32, 0x32, 0x32, 0xFF), 0f, 0.15f);

        // ------------------------------------------------------------------ grime decals (URP decal projectors)
        /// <summary>The grime decal atlas cells (Editor/DetailTextures.EnsureGrimeDecals, 2 x 2).</summary>
        public enum GrimeDecal { Leaks = 0, Soot = 1, Moss = 2, Oil = 3 }

        public const string GrimeDecalMaterialPath = "Assets/_Project/Art/Rework2/art/Decals/DV_GrimeDecals.mat";
        public static Texture2D GrimeDecalAtlas;
        static Material grimeDecalMaterial;

        /// <summary>The shared decal material (built and saved by DetailTextures.EnsureGrimeDecals at map build time).</summary>
        public static Material GrimeDecalMaterial()
        {
            if (grimeDecalMaterial) return grimeDecalMaterial;
#if UNITY_EDITOR
            grimeDecalMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(GrimeDecalMaterialPath);
#endif
            return grimeDecalMaterial;
        }

        /// <summary>
        /// Puts one grime decal (DBuffer, albedo only) on whatever is inside its box: leak streaks under a sill or
        /// gutter end (size about 1 x 2 x 0.5 m, projecting into the wall), soot above a burnt opening, moss on a north
        /// face or under a downpipe, an oil stain on tarmac (projecting down). Draws to 40 m and fades at grazing
        /// angles (research P1-11). Returns null when the atlas is not built.
        /// </summary>
        public static UnityEngine.Rendering.Universal.DecalProjector PlaceGrimeDecal(Transform parent, GrimeDecal kind, Vector3 position, Quaternion rotation, Vector3 size, float opacity = 0.85f)
        {
            var mat = GrimeDecalMaterial();
            if (!mat) { Debug.LogError("[MaterialLibrary] grime decal material missing (DetailTextures.EnsureGrimeDecals)"); return null; }
            var go = new GameObject("Grime_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            var d = go.AddComponent<UnityEngine.Rendering.Universal.DecalProjector>();
            d.material = mat;
            d.size = size;
            d.pivot = new Vector3(0f, 0f, size.z * 0.5f);
            d.fadeFactor = Mathf.Clamp01(opacity);
            d.drawDistance = 40f;
            d.fadeScale = 0.3f;
            d.startAngleFade = 60f;
            d.endAngleFade = 85f;
            int k = (int)kind;
            d.uvScale = new Vector2(0.5f, 0.5f);
            d.uvBias = new Vector2((k % 2) * 0.5f, (k / 2) * 0.5f);
            return d;
        }
    }
}
