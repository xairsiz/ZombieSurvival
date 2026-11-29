using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Spray-painted writing for walls. Each phrase is rasterised from an open-licence graffiti font (Sedgwick Ave
    /// for marker-style tags, Rubik Spray Paint for stencil-style warnings, both SIL OFL), roughened up with
    /// overspray, fading and paint runs, and packed into one alpha atlas. A tag in the world is a single quad with
    /// the paint colour in its vertex colours, drawn by the ZS/Decal shader, so a whole street of graffiti is one
    /// material. Add or change phrases in <see cref="Phrases"/>.
    /// </summary>
    public static class GraffitiKit
    {
        const string SourceDir = "SourceAssets/Fonts";
        const string FontDir = "Assets/_Project/Art/Fonts";
        const int AtlasSize = 2048, Pad = 10;

        public struct Phrase
        {
            public string text; public bool stencil; public int size;
            public Phrase(string text, bool stencil = false, int size = 110) { this.text = text; this.stencil = stencil; this.size = size; }
        }

        /// <summary>What survivors wrote. Index 0 is the search-and-rescue cross.</summary>
        public static readonly Phrase[] Phrases =
        {
            new Phrase("X", true, 190),
            new Phrase("HELP US"), new Phrase("NO FOOD", true), new Phrase("DEAD INSIDE", true), new Phrase("God forgive us"),
            new Phrase("they bite"), new Phrase("KEEP OUT", true), new Phrase("INFECTED", true), new Phrase("sorry mam"),
            new Phrase("RUN"), new Phrase("SOS", true, 150), new Phrase("gone to Swansea"), new Phrase("4 alive inside"),
            new Phrase("NO ENTRY", true), new Phrase("Cymru am byth"), new Phrase("DIM BWYD", true), new Phrase("Duw helpa ni"),
            new Phrase("don't open"), new Phrase("the army lied"), new Phrase("stay quiet"), new Phrase("SAFE", true, 150),
            new Phrase("not safe"), new Phrase("Dai was here"), new Phrase("LOOTED", true), new Phrase("they hear you"),
        };
        public const int Cross = 0;
        public static readonly int Safe = System.Array.FindIndex(Phrases, p => p.text == "SAFE");

        static readonly Color[] Paints =
        {
            new Color(0.72f, 0.10f, 0.08f), new Color(0.72f, 0.10f, 0.08f), new Color(0.90f, 0.89f, 0.84f), new Color(0.08f, 0.08f, 0.09f),
            new Color(0.85f, 0.62f, 0.10f), new Color(0.15f, 0.32f, 0.62f),
        };

        static Rect[] rects;
        static float[] aspect;
        static Material material;
        static readonly Dictionary<(int, int), Mesh> meshes = new Dictionary<(int, int), Mesh>();

        public static bool Ready => material && rects != null;

        static Font LoadFont(string file)
        {
            string from = Path.Combine(SourceDir, file), to = $"{FontDir}/{file}";
            if (!File.Exists(from)) return null;
            PrototypeBuilder.EnsureFolder(FontDir);
            if (!File.Exists(to)) { File.Copy(from, to); AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport); }
            return AssetDatabase.LoadAssetAtPath<Font>(to);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 974634293);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        static float Noise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(xi, yi, seed), Hash(xi + 1, yi, seed), fx), Mathf.Lerp(Hash(xi, yi + 1, seed), Hash(xi + 1, yi + 1, seed), fx), fy);
        }

        /// <summary>One phrase as an alpha image (row-major, origin bottom-left).</summary>
        static float[] Rasterise(Font font, Texture2D fontTex, Phrase ph, int seed, out int w, out int h)
        {
            int size = ph.size;
            int pen = Pad, minY = 0, maxY = size;
            var glyphs = new List<(CharacterInfo ci, int x)>();
            foreach (char ch in ph.text)
            {
                if (!font.GetCharacterInfo(ch, out var ci, size)) { pen += size / 3; continue; }
                glyphs.Add((ci, pen));
                pen += ci.advance;
                minY = Mathf.Min(minY, ci.minY); maxY = Mathf.Max(maxY, ci.maxY);
            }
            int drip = ph.stencil ? size / 4 : size / 2;        // room underneath for paint runs
            w = pen + Pad; h = maxY - minY + Pad * 2 + drip;
            int baseY = Pad + drip - minY;
            var a = new float[w * h];
            foreach (var (ci, gx) in glyphs)
            {
                int gw = ci.maxX - ci.minX, gh = ci.maxY - ci.minY;
                if (gw <= 0 || gh <= 0) continue;
                for (int py = 0; py < gh; py++)
                for (int px = 0; px < gw; px++)
                {
                    float fx = (px + 0.5f) / gw, fy = (py + 0.5f) / gh;
                    Vector2 uv = Vector2.Lerp(Vector2.Lerp(ci.uvBottomLeft, ci.uvBottomRight, fx), Vector2.Lerp(ci.uvTopLeft, ci.uvTopRight, fx), fy);
                    float v = fontTex.GetPixelBilinear(uv.x, uv.y).a;
                    int x = gx + ci.minX + px, y = baseY + ci.minY + py;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    a[y * w + x] = Mathf.Max(a[y * w + x], v);
                }
            }
            // soften the edge (spray, not print)
            var b = new float[a.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                    b[y * w + x] = (a[y * w + x] * 4f + a[y * w + x - 1] + a[y * w + x + 1] + a[(y - 1) * w + x] + a[(y + 1) * w + x]) / 8f;
                var t = a; a = b; b = t;
            }
            // paint runs from the bottom edge of the letters
            var rng = new System.Random(seed);
            int runs = ph.stencil ? 2 : 4 + ph.text.Length / 3;
            for (int i = 0; i < runs; i++)
            {
                int x = rng.Next(Pad + 4, w - Pad - 4);
                int y = -1;
                for (int yy = 0; yy < h; yy++) if (a[yy * w + x] > 0.6f) { y = yy; break; }   // lowest painted pixel in this column
                if (y < 0) continue;
                int len = rng.Next(size / 8, drip);
                int thick = rng.Next(2, 5);
                for (int k = 0; k < len && y - k >= 0; k++)
                {
                    float fade = 1f - k / (float)len;
                    for (int dx = -thick; dx <= thick; dx++)
                    {
                        int xx = x + dx;
                        if (xx < 0 || xx >= w) continue;
                        float edge = 1f - Mathf.Abs(dx) / (thick + 0.5f);
                        a[(y - k) * w + xx] = Mathf.Max(a[(y - k) * w + xx], Mathf.Clamp01(edge * 1.6f) * (0.35f + 0.65f * fade));
                    }
                }
            }
            // patchy coverage and speckle
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float worn = Mathf.Lerp(0.62f, 1f, Noise(x / 37f, y / 37f, seed)) * Mathf.Lerp(0.8f, 1f, Hash(x, y, seed + 1));
                a[y * w + x] = Mathf.Clamp01(a[y * w + x] * 1.15f) * worn;
            }
            return a;
        }

        /// <summary>Builds the atlas and material. Returns false (and tags fall back to block letters) when the fonts are missing.</summary>
        public static bool Bake(string genDir)
        {
            rects = null; material = null; meshes.Clear();
            var marker = LoadFont("sedgwickave_SedgwickAve-Regular.ttf");
            var spray = LoadFont("rubikspraypaint_RubikSprayPaint-Regular.ttf");
            if (!marker || !spray) { Debug.LogWarning("[Graffiti] fonts missing in SourceAssets/Fonts: using block letters"); return false; }

            // every glyph must be in the font's dynamic texture before any is read (requests can rebuild it)
            foreach (var group in Phrases.GroupBy(p => (p.stencil, p.size)))
                (group.Key.stencil ? spray : marker).RequestCharactersInTexture(string.Concat(group.Select(p => p.text)), group.Key.size, FontStyle.Normal);
            var texMarker = WeaponImporter.Readable(marker.material.mainTexture);
            var texSpray = WeaponImporter.Readable(spray.material.mainTexture);

            var atlas = new Color32[AtlasSize * AtlasSize];
            rects = new Rect[Phrases.Length]; aspect = new float[Phrases.Length];
            int cx = 0, cy = 0, rowH = 0, placedCount = 0;
            for (int i = 0; i < Phrases.Length; i++)
            {
                var a = Rasterise(Phrases[i].stencil ? spray : marker, Phrases[i].stencil ? texSpray : texMarker, Phrases[i], 100 + i * 17, out int w, out int h);
                if (w > AtlasSize) { Debug.LogWarning($"[Graffiti] '{Phrases[i].text}' is too wide for the atlas"); continue; }
                if (cx + w > AtlasSize) { cx = 0; cy += rowH; rowH = 0; }
                if (cy + h > AtlasSize) { Debug.LogWarning("[Graffiti] atlas full at phrase " + i); break; }
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    atlas[(cy + y) * AtlasSize + cx + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a[y * w + x] * 255f));
                rects[i] = new Rect(cx / (float)AtlasSize, cy / (float)AtlasSize, w / (float)AtlasSize, h / (float)AtlasSize);
                aspect[i] = w / (float)h;
                cx += w; rowH = Mathf.Max(rowH, h);
                placedCount++;
            }
            for (int i = 0; i < atlas.Length; i++) if (atlas[i].a == 0) atlas[i] = new Color32(255, 255, 255, 0);

            PrototypeBuilder.EnsureFolder(genDir + "/Textures");
            string path = genDir + "/Textures/GraffitiAtlas.png";
            var tex = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(atlas); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.sRGBTexture = true;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();

            var shader = Shader.Find("ZS/Decal");
            if (!shader) { Debug.LogWarning("[Graffiti] ZS/Decal shader missing"); rects = null; return false; }
            material = new Material(shader) { name = "Graffiti", enableInstancing = true };
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            material.SetFloat("_Fade", 0.92f);
            PrototypeBuilder.EnsureFolder(genDir + "/Materials");
            AssetDatabase.CreateAsset(material, genDir + "/Materials/Graffiti.mat");
            Debug.Log($"[Graffiti] {placedCount} phrases baked into {path}");
            return true;
        }

        static Mesh Quad(int phrase, int paint)
        {
            if (meshes.TryGetValue((phrase, paint), out var m) && m) return m;
            var r = rects[phrase];
            float hw = aspect[phrase] * 0.5f;
            // faces +Z and reads left to right from that side (the viewer's right is -X)
            m = new Mesh { name = $"Graffiti_{phrase}_{paint}" };
            m.vertices = new[] { new Vector3(hw, -0.5f, 0), new Vector3(-hw, -0.5f, 0), new Vector3(-hw, 0.5f, 0), new Vector3(hw, 0.5f, 0) };
            m.uv = new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) };
            m.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            var c = Paints[paint].linear; c.a = 1f;
            m.colors = new[] { c, c, c, c };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            meshes[(phrase, paint)] = m;
            return m;
        }

        /// <summary>
        /// Paints one phrase on a wall. parent's +Z is the wall's outward direction; localPos is the centre of the writing.
        /// height is the size of the quad in metres (letters take roughly two thirds of it; the rest is room for drips).
        /// phrase &lt; 0 picks one at random.
        /// </summary>
        public static GameObject Tag(Transform parent, Vector3 localPos, float height, BuildCtx ctx, int phrase = -1, float maxWidth = 3.2f)
        {
            if (!Ready) return null;
            if (phrase < 0) phrase = ctx.Chance(0.3f) ? Cross : ctx.Ri(1, Phrases.Length);
            if (rects[phrase].width <= 0f) return null;
            int paint = phrase == Cross ? ctx.Ri(0, 3) : ctx.Ri(0, Paints.Length);
            float hgt = Mathf.Min(height, maxWidth / aspect[phrase]);
            var go = new GameObject("Spray_" + Phrases[phrase].text.Replace(' ', '_'));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, ctx.R(-7f, 7f));
            go.transform.localScale = new Vector3(hgt, hgt, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = Quad(phrase, paint);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.layer = Layers.IgnoreRaycast;
            return go;
        }
    }
}
