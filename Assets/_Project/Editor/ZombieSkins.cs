using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// More looks from the same seven Mixamo bodies (remaster; horde research #7: "variety at the horde level", done
    /// with a handful of material variants, not per-instance property blocks, so the SRP Batcher keeps working).
    ///
    /// For each character and each look it bakes a new colour map from the original: every texel of the map is found
    /// on the body (the mesh's triangles are rasterised in UV space, so each texel knows its rest-pose position and
    /// normal), and 3D masks are painted from that position, so they run across UV seams:
    ///   - grime everywhere (cavity-like darkening from 3D noise), mud rising from the feet;
    ///   - blood from the mouth and chin running down the chest in drips, and old wounds as dark, drying patches;
    ///   - skin turned pallid, bruised or jaundiced (skin texels picked by colour), clothes tinted and faded.
    /// Wetness is the material's specular (per look). Files go to Generated/ZombieSkins and are only rewritten when
    /// their bytes change (QA: rewriting every build raced the importer).
    /// </summary>
    public static class ZombieSkins
    {
        public const string Dir = "Assets/_Project/Generated/ZombieSkins";
        public const int Size = 1024;
        const int Mask = 512;

        /// <summary>One look's recipe.</summary>
        public class Look
        {
            public string name;
            public float grime, mud, mouthBlood, wounds, drips, spec;
            public Color skinTint; public float skinPale, bruise;
            public Color clothTint; public float clothFade;
            public int seed;
            // second pass: clothing swaps painted over the clothes (not the skin), all in body space
            public bool hiVis;                         // a fluorescent yellow vest with two reflective bands
            public bool gown;                          // a pale hospital gown from the chest to the knees, with a print
            public Color hairTint = Color.white; public float hairAmount;   // cut-out slots (hair cards)

            /// <summary>
            /// The look as it suits this body: no hospital gown over a uniform or on a mutant (the first gown on the
            /// police body still read "POLICE" across the chest), no hi-vis vest on the mutant or the skinless blind one.
            /// </summary>
            public Look For(string character)
            {
                bool uniform = character == "Copzombie" || character == "Warzombie";
                bool monster = character == "Parasite" || character == "Skeletonzombie";
                if (!(gown && (uniform || monster)) && !(hiVis && monster)) return this;
                var l = (Look)MemberwiseClone();
                l.gown = false; l.hiVis = false;
                l.seed += 101;                       // a different pattern of blood and grime than the other looks
                return l;
            }
        }

        public static readonly Look[] Looks =
        {
            // fresh: recently turned, blood round the mouth, a little grime
            new Look { name = "fresh", grime = 0.35f, mud = 0.35f, mouthBlood = 0.9f, wounds = 0.35f, drips = 0.6f, spec = 0.16f,
                       skinTint = new Color(0.93f, 0.9f, 0.88f), skinPale = 0.35f, bruise = 0.25f, clothTint = new Color(0.95f, 0.95f, 0.97f), clothFade = 0.1f, seed = 11 },
            // gored: a lot of blood, wet
            new Look { name = "gored", grime = 0.45f, mud = 0.4f, mouthBlood = 1f, wounds = 0.85f, drips = 1f, spec = 0.3f,
                       skinTint = new Color(0.86f, 0.88f, 0.84f), skinPale = 0.55f, bruise = 0.45f, clothTint = new Color(0.88f, 0.85f, 0.85f), clothFade = 0.2f, seed = 23 },
            // long dead: filthy, mud to the knees, jaundiced and grey, dried blood
            new Look { name = "rotten", grime = 0.8f, mud = 0.85f, mouthBlood = 0.55f, wounds = 0.55f, drips = 0.45f, spec = 0.08f,
                       skinTint = new Color(0.9f, 0.88f, 0.7f), skinPale = 0.6f, bruise = 0.6f, clothTint = new Color(0.86f, 0.82f, 0.74f), clothFade = 0.35f, seed = 37,
                       hairTint = new Color(0.55f, 0.55f, 0.55f), hairAmount = 0.6f },
            // a council worker or a paramedic: a filthy hi-vis vest, dark hair
            new Look { name = "hivis", grime = 0.55f, mud = 0.5f, mouthBlood = 0.8f, wounds = 0.5f, drips = 0.7f, spec = 0.18f,
                       skinTint = new Color(0.92f, 0.9f, 0.86f), skinPale = 0.4f, bruise = 0.35f, clothTint = new Color(0.8f, 0.82f, 0.88f), clothFade = 0.2f, seed = 53,
                       hiVis = true, hairTint = new Color(0.22f, 0.17f, 0.13f), hairAmount = 0.7f },
            // from the hospital: a pale printed gown, grey skin, a lot of blood down the front
            new Look { name = "gown", grime = 0.4f, mud = 0.3f, mouthBlood = 1f, wounds = 0.7f, drips = 1f, spec = 0.24f,
                       skinTint = new Color(0.84f, 0.86f, 0.86f), skinPale = 0.7f, bruise = 0.5f, clothTint = Color.white, clothFade = 0f, seed = 71,
                       gown = true, hairTint = new Color(0.62f, 0.5f, 0.36f), hairAmount = 0.5f },
        };

        /// <summary>Material slot of a submesh (the importer's own matching), given the renderer's material and index.</summary>
        public delegate int SlotOf(Material imported, int index);

        /// <summary>
        /// Bakes (or reuses) every look of a character. Returns [look, slot] textures; null entries where a slot has no
        /// source map. <paramref name="sources"/> are the original colour PNGs per slot (full paths).
        /// </summary>
        public static Texture2D[,] Build(string character, GameObject asset, string[] sources, bool[] alpha, SlotOf slotOf)
        {
            var result = new Texture2D[Looks.Length, sources.Length];
            var inst = (GameObject)UnityEngine.Object.Instantiate(asset);
            try
            {
                // the near-detail meshes, in the model's own space (rest pose)
                var smrs = new List<SkinnedMeshRenderer>();
                foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (!r.name.EndsWith("_LOD1") && !r.name.EndsWith("_LOD2") && r.sharedMesh) smrs.Add(r);
                if (smrs.Count == 0) { Debug.LogError($"[Skins] {character}: no mesh"); return result; }
                var bounds = new Bounds();
                bool any = false;
                foreach (var r in smrs)
                    foreach (var v in r.sharedMesh.vertices)
                    {
                        var p = inst.transform.InverseTransformPoint(r.transform.TransformPoint(v));
                        if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                    }
                float height = Mathf.Max(0.1f, bounds.size.y);

                // where the mouth is: the front-most point of the face, at about 90% of the height
                Vector3 mouth = new Vector3(bounds.center.x, bounds.min.y + height * 0.9f, bounds.max.z);
                float best = float.MinValue;
                foreach (var r in smrs)
                    foreach (var v in r.sharedMesh.vertices)
                    {
                        var p = inst.transform.InverseTransformPoint(r.transform.TransformPoint(v));
                        float h = (p.y - bounds.min.y) / height;
                        if (h < 0.87f || h > 0.93f || Mathf.Abs(p.x - bounds.center.x) > height * 0.03f) continue;
                        if (p.z > best) { best = p.z; mouth = p; }
                    }

                for (int slot = 0; slot < sources.Length; slot++)
                {
                    if (string.IsNullOrEmpty(sources[slot]) || !File.Exists(sources[slot])) continue;
                    // position and normal of every mask texel on the body
                    var pos = new Vector3[Mask * Mask];
                    var nrm = new Vector3[Mask * Mask];
                    var hit = new bool[Mask * Mask];
                    foreach (var r in smrs)
                    {
                        var mesh = r.sharedMesh;
                        var verts = mesh.vertices; var norms = mesh.normals; var uvs = mesh.uv;
                        if (uvs.Length != verts.Length) continue;
                        var mats = r.sharedMaterials;
                        var toModel = inst.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                        for (int sm = 0; sm < mesh.subMeshCount; sm++)
                        {
                            if (slotOf(sm < mats.Length ? mats[sm] : null, sm) != slot) continue;
                            var tris = mesh.GetTriangles(sm);
                            for (int t = 0; t < tris.Length; t += 3)
                                Raster(uvs[tris[t]], uvs[tris[t + 1]], uvs[tris[t + 2]],
                                       toModel.MultiplyPoint3x4(verts[tris[t]]), toModel.MultiplyPoint3x4(verts[tris[t + 1]]), toModel.MultiplyPoint3x4(verts[tris[t + 2]]),
                                       norms.Length == verts.Length ? toModel.MultiplyVector(norms[tris[t]]) : Vector3.up,
                                       norms.Length == verts.Length ? toModel.MultiplyVector(norms[tris[t + 1]]) : Vector3.up,
                                       norms.Length == verts.Length ? toModel.MultiplyVector(norms[tris[t + 2]]) : Vector3.up,
                                       pos, nrm, hit);
                        }
                    }
                    var src = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                    src.LoadImage(File.ReadAllBytes(sources[slot]));
                    for (int li = 0; li < Looks.Length; li++)
                    {
                        string path = $"{Dir}/{character}/{character}_s{slot}_{Looks[li].name}.png";
                        var look = Looks[li].For(character);
                        var masks = Masks(look, pos, nrm, hit, bounds, mouth);
                        var bytes = Compose(src, masks, look, alpha[slot]);
                        result[li, slot] = Save(path, bytes, alpha[slot]);
                    }
                    UnityEngine.Object.DestroyImmediate(src);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(inst); }
            return result;
        }

        // ------------------------------------------------------------------ rasterising the UV layout
        static void Raster(Vector2 a, Vector2 b, Vector2 c, Vector3 pa, Vector3 pb, Vector3 pc, Vector3 na, Vector3 nb, Vector3 nc,
                           Vector3[] pos, Vector3[] nrm, bool[] hit)
        {
            // UVs may wrap (tiling); the Mixamo bodies use 0-1
            a = Wrap(a); b = Wrap(b); c = Wrap(c);
            Vector2 A = a * Mask, B = b * Mask, C = c * Mask;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(A.x, Mathf.Min(B.x, C.x))) - 1), x1 = Mathf.Min(Mask - 1, Mathf.CeilToInt(Mathf.Max(A.x, Mathf.Max(B.x, C.x))) + 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(A.y, Mathf.Min(B.y, C.y))) - 1), y1 = Mathf.Min(Mask - 1, Mathf.CeilToInt(Mathf.Max(A.y, Mathf.Max(B.y, C.y))) + 1);
            float area = (B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y);
            if (Mathf.Abs(area) < 1e-8f || x1 - x0 > Mask / 2 || y1 - y0 > Mask / 2) return;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 P = new Vector2(x + 0.5f, y + 0.5f);
                    float w0 = ((B.x - P.x) * (C.y - P.y) - (C.x - P.x) * (B.y - P.y)) / area;
                    float w1 = ((C.x - P.x) * (A.y - P.y) - (A.x - P.x) * (C.y - P.y)) / area;
                    float w2 = 1f - w0 - w1;
                    // a little outside the triangle too (half a texel), so edges are covered
                    if (w0 < -0.02f || w1 < -0.02f || w2 < -0.02f) continue;
                    int i = y * Mask + x;
                    pos[i] = pa * w0 + pb * w1 + pc * w2;
                    nrm[i] = (na * w0 + nb * w1 + nc * w2).normalized;
                    hit[i] = true;
                }
        }

        static Vector2 Wrap(Vector2 uv) => new Vector2(uv.x - Mathf.Floor(uv.x), uv.y - Mathf.Floor(uv.y));

        // ------------------------------------------------------------------ masks
        class MaskSet { public float[] grime, mud, blood, skinShift, vest, band, gown, print; }

        static float Noise(Vector3 p)
        {
            // cheap 3D value from three Perlin planes
            return (Mathf.PerlinNoise(p.x, p.y) + Mathf.PerlinNoise(p.y + 31.7f, p.z) + Mathf.PerlinNoise(p.z + 57.1f, p.x + 13.3f)) / 3f;
        }

        static float Fbm(Vector3 p)
        {
            return Noise(p) * 0.55f + Noise(p * 2.13f + Vector3.one * 7.7f) * 0.3f + Noise(p * 4.37f + Vector3.one * 3.1f) * 0.15f;
        }

        static MaskSet Masks(Look look, Vector3[] pos, Vector3[] nrm, bool[] hit, Bounds b, Vector3 mouth)
        {
            int n = Mask * Mask;
            var m = new MaskSet { grime = new float[n], mud = new float[n], blood = new float[n], skinShift = new float[n], vest = new float[n], band = new float[n], gown = new float[n], print = new float[n] };
            float cx = (b.center.x - b.min.x) / b.size.y;
            float H = b.size.y;
            Vector3 so = new Vector3(look.seed * 1.7f, look.seed * 0.9f, look.seed * 2.3f);
            for (int i = 0; i < n; i++)
            {
                if (!hit[i]) continue;
                Vector3 p = pos[i], q = (p - b.min) / H;          // q: body space, height 0-1
                Vector3 nn = nrm[i];
                float h = q.y;
                // grime: darker in noisy patches, more on the lower body and under the arms (down-facing)
                float g = Fbm(q * 9f + so);
                m.grime[i] = look.grime * Mathf.Clamp01((g - 0.35f) * 2.2f + Mathf.Clamp01(-nn.y) * 0.25f + (1f - h) * 0.2f);
                // mud: rising from the feet, ragged edge
                float edge = 0.18f + 0.22f * look.mud + (Fbm(q * 14f + so * 2f) - 0.5f) * 0.12f;
                m.mud[i] = look.mud * Mathf.Clamp01((edge - h) / 0.08f) * (0.55f + 0.45f * Fbm(q * 30f + so));
                // blood: round the mouth and chin...
                float dm = Vector3.Distance(p, mouth) / H;
                float bl = look.mouthBlood * Mathf.Clamp01(1f - dm / 0.045f) * (0.7f + 0.3f * Noise(q * 60f + so));
                // ...drips running down the front from the chin to the belly (thin vertical streaks)
                if (nn.z > 0.1f && h < (mouth.y - b.min.y) / H && h > 0.45f)
                {
                    float streak = Mathf.PerlinNoise(q.x * 38f + so.x, q.y * 2.2f + so.y);
                    float reach = Mathf.Clamp01(1f - ((mouth.y - b.min.y) / H - h) / (0.16f + 0.25f * Fbm(new Vector3(q.x * 12f, 0f, so.z))));
                    float width = Mathf.Clamp01(1f - Mathf.Abs(q.x - (mouth.x - b.min.x) / H) / 0.12f);
                    bl = Mathf.Max(bl, look.drips * Mathf.Clamp01((streak - 0.58f) * 6f) * reach * width);
                }
                // ...old wounds: dark patches anywhere, a few large, many small
                float w = Fbm(q * 6f + so * 3f);
                bl = Mathf.Max(bl, look.wounds * Mathf.Clamp01((w - 0.64f) * 9f) * (0.75f + 0.25f * Noise(q * 70f)));
                m.blood[i] = bl;
                // skin shift: bruised blotches
                m.skinShift[i] = Mathf.Clamp01((Fbm(q * 5f + so * 0.5f) - 0.45f) * 3f);
                float ax = Mathf.Abs(q.x - cx);
                // clothing swaps (second pass). In the rest (T) pose the arms are out at shoulder height, so a band of the
                // body below 0.79 of the height and near its middle is the torso (and, lower, the legs)
                if (look.hiVis)
                {
                    float torso = Mathf.Clamp01((0.79f - h) / 0.015f) * Mathf.Clamp01((h - 0.5f) / 0.015f) * Mathf.Clamp01((0.13f - ax) / 0.01f);
                    m.vest[i] = torso;
                    m.band[i] = torso * Mathf.Max(Mathf.Clamp01(1f - Mathf.Abs(h - 0.585f) / 0.012f), Mathf.Clamp01(1f - Mathf.Abs(h - 0.668f) / 0.012f));
                }
                if (look.gown)
                {
                    m.gown[i] = Mathf.Clamp01((0.8f - h) / 0.015f) * Mathf.Clamp01((h - 0.3f) / 0.02f) * Mathf.Clamp01((0.17f - ax) / 0.012f);
                    // a small repeating print, in body space so it runs across seams
                    m.print[i] = Mathf.Clamp01((Mathf.Sin(q.x * 240f) * Mathf.Sin(q.y * 240f + q.z * 240f) - 0.55f) * 4f);
                }
            }
            // grow every mask a few texels past its island so mips and filtering don't show seams
            Dilate(m.grime, hit, 4); Dilate(m.mud, hit, 4); Dilate(m.blood, hit, 4); Dilate(m.skinShift, hit, 4);
            if (look.hiVis) { Dilate(m.vest, hit, 4); Dilate(m.band, hit, 4); }
            if (look.gown) { Dilate(m.gown, hit, 4); Dilate(m.print, hit, 4); }
            return m;
        }

        static void Dilate(float[] v, bool[] hit, int steps)
        {
            var covered = (bool[])hit.Clone();
            for (int s = 0; s < steps; s++)
            {
                var add = new List<int>();
                for (int y = 0; y < Mask; y++)
                    for (int x = 0; x < Mask; x++)
                    {
                        int i = y * Mask + x;
                        if (covered[i]) continue;
                        float sum = 0f; int cnt = 0;
                        if (x > 0 && covered[i - 1]) { sum += v[i - 1]; cnt++; }
                        if (x < Mask - 1 && covered[i + 1]) { sum += v[i + 1]; cnt++; }
                        if (y > 0 && covered[i - Mask]) { sum += v[i - Mask]; cnt++; }
                        if (y < Mask - 1 && covered[i + Mask]) { sum += v[i + Mask]; cnt++; }
                        if (cnt > 0) { v[i] = sum / cnt; add.Add(i); }
                    }
                foreach (int i in add) covered[i] = true;
            }
        }

        static float SampleMask(float[] m, float u, float v)
        {
            float x = u * Mask - 0.5f, y = v * Mask - 0.5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(x), 0, Mask - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(y), 0, Mask - 1);
            int x1 = Mathf.Min(Mask - 1, x0 + 1), y1 = Mathf.Min(Mask - 1, y0 + 1);
            float fx = Mathf.Clamp01(x - x0), fy = Mathf.Clamp01(y - y0);
            float a = Mathf.Lerp(m[y0 * Mask + x0], m[y0 * Mask + x1], fx), b = Mathf.Lerp(m[y1 * Mask + x0], m[y1 * Mask + x1], fx);
            return Mathf.Lerp(a, b, fy);
        }

        // ------------------------------------------------------------------ painting
        static byte[] Compose(Texture2D src, MaskSet m, Look look, bool alpha)
        {
            var dst = new Texture2D(Size, Size, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false, false);
            var px = new Color[Size * Size];
            var mudCol = new Color(0.2f, 0.16f, 0.11f);
            var bloodWet = new Color(0.25f, 0.018f, 0.02f);
            var bloodDry = new Color(0.2f, 0.07f, 0.045f);
            for (int y = 0; y < Size; y++)
            {
                float v = (y + 0.5f) / Size;
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    Color c = src.GetPixelBilinear(u, v);
                    float a = c.a;
                    Color.RGBToHSV(c, out float hh, out float ss, out float vv);
                    // skin: warm hues, moderate saturation, not too dark
                    float skin = Mathf.Clamp01(1f - Mathf.Min(Mathf.Abs(hh - 0.05f), Mathf.Abs(hh - 1.05f)) / 0.07f) * Mathf.Clamp01((ss - 0.12f) * 6f) * Mathf.Clamp01((0.75f - ss) * 6f) * Mathf.Clamp01((vv - 0.18f) * 5f);
                    float shift = SampleMask(m.skinShift, u, v);
                    if (skin > 0f)
                    {
                        // dead skin: paler and greyer, tinted, with bruises in blotches
                        float grey = (c.r + c.g + c.b) / 3f;
                        Color dead = Color.Lerp(c, new Color(grey, grey, grey), look.skinPale) * look.skinTint;
                        Color bruise = new Color(dead.r * 0.78f, dead.g * 0.72f, dead.b * 0.9f);
                        dead = Color.Lerp(dead, bruise, look.bruise * shift);
                        c = Color.Lerp(c, dead, skin);
                    }
                    else
                    {
                        // clothes: tinted and faded towards grey
                        float grey = (c.r + c.g + c.b) / 3f;
                        Color worn = Color.Lerp(c, new Color(grey, grey, grey), look.clothFade) * look.clothTint;
                        c = Color.Lerp(c, worn, 1f - skin);
                    }
                    // clothing swaps go on before the dirt and blood, so they get dirty too
                    float lum = vv;
                    if (look.hiVis)
                    {
                        float vest = SampleMask(m.vest, u, v) * (1f - skin);
                        if (vest > 0.01f)
                        {
                            Color vc = new Color(0.74f, 0.82f, 0.1f) * (0.45f + 0.7f * lum);
                            vc = Color.Lerp(vc, new Color(0.7f, 0.72f, 0.7f) * (0.65f + 0.4f * lum), SampleMask(m.band, u, v));
                            c = Color.Lerp(c, vc, vest);
                        }
                    }
                    if (look.gown)
                    {
                        float gown = SampleMask(m.gown, u, v) * (1f - skin);
                        if (gown > 0.01f)
                        {
                            Color gc = new Color(0.55f, 0.66f, 0.66f) * (0.6f + 0.55f * lum) * (1f - 0.16f * SampleMask(m.print, u, v));
                            c = Color.Lerp(c, gc, gown);
                        }
                    }
                    if (alpha && look.hairAmount > 0f)
                        c = Color.Lerp(c, look.hairTint * (0.35f + 1.3f * lum), look.hairAmount * (1f - skin));
                    float g = SampleMask(m.grime, u, v);
                    c *= 1f - 0.45f * g;
                    float mud = SampleMask(m.mud, u, v);
                    c = Color.Lerp(c, mudCol * (0.8f + 0.4f * vv), mud * 0.85f);
                    float bl = SampleMask(m.blood, u, v);
                    if (bl > 0.01f)
                    {
                        // wet in the middle, dried brown at the edges; it darkens what is under it
                        Color blood = Color.Lerp(bloodDry, bloodWet, Mathf.Clamp01(bl * 1.6f - 0.3f));
                        c = Color.Lerp(c, blood * (0.75f + 0.5f * vv), Mathf.Clamp01(bl * 1.15f));
                    }
                    // PBR range: never pure black (art bible: albedo 30-220 sRGB)
                    c.r = Mathf.Max(c.r, 0.035f); c.g = Mathf.Max(c.g, 0.03f); c.b = Mathf.Max(c.b, 0.03f);
                    c.a = a;
                    px[y * Size + x] = c;
                }
            }
            dst.SetPixels(px);
            dst.Apply(false);
            var bytes = dst.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(dst);
            return bytes;
        }

        static Texture2D Save(string path, byte[] bytes, bool alpha)
        {
            PrototypeBuilder.EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            bool same = File.Exists(path) && new FileInfo(path).Length == bytes.Length && SameBytes(File.ReadAllBytes(path), bytes);
            if (!same)
            {
                File.WriteAllBytes(path, bytes);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti && (ti.maxTextureSize != Size || ti.alphaIsTransparency != alpha || ti.textureCompression != TextureImporterCompression.CompressedHQ))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.alphaIsTransparency = alpha;
                ti.maxTextureSize = Size;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
