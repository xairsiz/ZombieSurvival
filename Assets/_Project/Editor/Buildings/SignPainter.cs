using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Painted signs for the building kit (shop fascias, pub names, chapel plaques, "TO LET" boards): the text is drawn
    /// with Barlow Condensed (OFL, Resources/Fonts) into a texture with a painted board, a border line, weathering and
    /// a grime gradient, saved under Generated/Kit/Signs and put on a ZS/Toon material. Replaces the block-letter
    /// signs made of hundreds of little boxes. All names are invented (no real businesses or chapels).
    /// </summary>
    public static class SignPainter
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Font font;
        static Texture2D atlas;
        public static void Reset() { cache.Clear(); atlas = null; font = null; }

        public enum Style { Painted, Box, Plaque, Board }

        /// <summary>A sign material; aspect = width / height of the board it goes on.</summary>
        public static Material Get(string text, Color board, Color letters, float aspect, Style style = Style.Painted, string sub = null)
        {
            string key = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4:0.0}|{5}", text, sub, MaterialLibrary.Hex(board), MaterialLibrary.Hex(letters), aspect, style);
            if (cache.TryGetValue(key, out var m) && m && m.GetTexture("_BaseMap")) return m;    // (a rebuild deletes Generated)
            if (!font)
            {
                font = Resources.Load<Font>(style == Style.Box ? "Fonts/BarlowCondensed-Bold" : "Fonts/BarlowCondensed-SemiBold")
                       ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            const int size = 110;
            font.RequestCharactersInTexture(text + (sub ?? "") + "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'&.,-/", size, FontStyle.Normal);
            atlas = Readable(font.material.mainTexture);
            int H = 192, W = Mathf.Clamp(Mathf.RoundToInt(H * aspect), 96, 2048);
            var px = new Color[W * H];
            var rng = new System.Random(key.GetHashCode());
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.025f + 7f, y * 0.025f) * 0.14f + Mathf.PerlinNoise(x * 0.3f, y * 0.3f) * 0.05f;
                var c = board * (0.9f + n);
                if (style == Style.Box) c *= 1f - 0.25f * Mathf.Abs(y / (float)H - 0.5f);        // a lit box panel's falloff
                c *= Mathf.Lerp(0.74f, 1f, Mathf.Clamp01(y / (H * 0.4f)));                           // rain grime at the bottom
                c.a = 1f;
                px[y * W + x] = c;
            }
            if (style != Style.Box)
            {
                int b0 = style == Style.Plaque ? 6 : 10, b1 = b0 + 4;
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int e = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y));
                    if (e >= b0 && e < b1) px[y * W + x] = Color.Lerp(px[y * W + x], letters, 0.8f);
                }
            }
            Draw(px, W, H, text, letters, sub == null ? 0.5f : 0.6f, sub == null ? 0.6f : 0.44f, style == Style.Plaque ? 0.86f : 0.92f);
            if (sub != null) Draw(px, W, H, sub, letters, 0.2f, 0.2f, 0.92f);
            // flaking paint and dirt specks
            int flecks = W * H / (style == Style.Box ? 1600 : 700);
            for (int i = 0; i < flecks; i++)
            {
                int cx = rng.Next(W), cy = rng.Next(H), r = rng.Next(1, 4);
                float k = (float)rng.NextDouble() * 0.35f + 0.55f;
                for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(H - 1, cy + r); y++)
                for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(W - 1, cx + r); x++)
                    px[y * W + x] = Color.Lerp(px[y * W + x], new Color(0.3f, 0.28f, 0.25f), (1f - k) * 0.8f);
            }
            var tex = new Texture2D(W, H, TextureFormat.RGB24, true);
            tex.SetPixels(px);
            tex.Apply();
            string dir = PrototypeBuilder.GenDir + "/Kit/Signs";
            PrototypeBuilder.EnsureFolder(PrototypeBuilder.GenDir + "/Kit");
            PrototypeBuilder.EnsureFolder(dir);
            string file = new string(System.Array.FindAll(key.ToCharArray(), char.IsLetterOrDigit));
            if (file.Length > 60) file = file.Substring(0, 60) + Mathf.Abs(key.GetHashCode());
            string path = $"{dir}/{file}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti)
            {
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            m = new Material(MaterialLibrary.Toon(Color.white, 1f, style == Style.Box ? 0.6f : 0.15f)) { name = "Sign_" + file };
            m.SetTexture("_BaseMap", t);
            m.SetColor("_BaseColor", Color.white);
            if (style == Style.Box && m.HasProperty("_Emission")) m.SetFloat("_Emission", 0f);
            cache[key] = m;
            return m;
        }

        /// <summary>A flat sign face (a quad with 0-1 UVs) w x h on the parent, facing +Z, centre c.</summary>
        public static GameObject Face(Transform parent, string name, Vector3 c, Quaternion rot, float w, float h, Material mat)
        {
            var mesh = new Mesh { name = name };
            float x = w * 0.5f, y = h * 0.5f;
            mesh.vertices = new[] { new Vector3(-x, -y, 0), new Vector3(-x, y, 0), new Vector3(x, y, 0), new Vector3(x, -y, 0) };
            // Unity looks at the face from +Z: wind it so +Z is its front, and mirror u so the text reads from the front
            mesh.uv = new[] { new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = ModelBuilder.Part(parent, name, mesh, mat, c, rot.eulerAngles, Vector3.one);
            return go;
        }

        static Texture2D Readable(Texture src)
        {
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return t;
        }

        /// <summary>Blits the string's glyphs from the font atlas, scaled to heightFrac of the board and fitted to maxW of its width.</summary>
        static void Draw(Color[] px, int W, int H, string text, Color col, float centreY, float heightFrac, float maxW)
        {
            int width = 0, top = 0, bottom = 0;
            var infos = new List<CharacterInfo>();
            foreach (char ch in text)
            {
                if (!font.GetCharacterInfo(ch, out var ci, 110, FontStyle.Normal)) { font.GetCharacterInfo(' ', out ci, 110, FontStyle.Normal); }
                infos.Add(ci);
                width += ci.advance;
                top = Mathf.Max(top, ci.maxY);
                bottom = Mathf.Min(bottom, ci.minY);
            }
            if (width <= 0) return;
            float glyphH = Mathf.Max(1, top - bottom);
            float scale = Mathf.Min(H * heightFrac / glyphH, W * maxW / width);
            float x0 = (W - width * scale) * 0.5f;
            float baseY = H * centreY - (top + bottom) * 0.5f * scale;
            float pen = x0;
            var aw = atlas.width; var ah = atlas.height;
            var apx = atlas.GetPixels();
            foreach (var ci in infos)
            {
                int gw = ci.maxX - ci.minX, gh = ci.maxY - ci.minY;
                for (int gy = 0; gy < Mathf.CeilToInt(gh * scale); gy++)
                for (int gx = 0; gx < Mathf.CeilToInt(gw * scale); gx++)
                {
                    float u = gx / scale / Mathf.Max(1, gw), v = gy / scale / Mathf.Max(1, gh);
                    // the atlas glyph's UV corners (they can be flipped)
                    Vector2 uv = Vector2.Lerp(Vector2.Lerp(ci.uvBottomLeft, ci.uvBottomRight, u), Vector2.Lerp(ci.uvTopLeft, ci.uvTopRight, u), v);
                    int ax = Mathf.Clamp(Mathf.RoundToInt(uv.x * aw), 0, aw - 1), ay = Mathf.Clamp(Mathf.RoundToInt(uv.y * ah), 0, ah - 1);
                    float a = apx[ay * aw + ax].a;
                    if (a <= 0.01f) continue;
                    int x = Mathf.RoundToInt(pen + ci.minX * scale + gx), y = Mathf.RoundToInt(baseY + ci.minY * scale + gy);
                    if (x < 0 || x >= W || y < 0 || y >= H) continue;
                    px[y * W + x] = Color.Lerp(px[y * W + x], col, a);
                }
                pen += ci.advance * scale;
            }
        }
    }
}
