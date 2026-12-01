using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Look of the immediate-mode UI (remaster, 2026-11-30). One condensed family (Barlow Condensed, SIL OFL) in a
    /// fixed type scale; warm bone white at three opacities for hierarchy; amber as the one accent; red only for
    /// danger, dark blood red for damage. Panels are dark, slightly grimy (a CC0 grunge map from ambientCG) with
    /// hairlines instead of boxes. Body text is never under 19 px at 1080p (Xbox accessibility guideline 101);
    /// the 13 and 15 px sizes are for one- or two-word capital labels only. Everything here is cached.
    /// </summary>
    public static class UIStyles
    {
        // colour tokens (remaster research R2): ink, ink-2, ink-3, amber, danger, ally, scrim.
        // ink-2 is for solid panels; ink-3 for hairlines and disabled things; danger colours shapes, not small text.
        public static readonly Color Text = new Color(0.949f, 0.933f, 0.902f);       // ink #F2EEE6
        public static readonly Color Muted = new Color(0.949f, 0.933f, 0.902f, 0.7f); // ink-2 (#AEABA6 on the scrim)
        public static readonly Color Faint = new Color(0.949f, 0.933f, 0.902f, 0.45f);// ink-3
        public static readonly Color Accent = new Color(0.941f, 0.647f, 0.192f);     // amber #F0A531: the one accent
        public static readonly Color Red = new Color(1f, 0.42f, 0.353f);             // danger #FF6B5A
        public static readonly Color Blood = new Color(0.5f, 0.04f, 0.03f);          // damage arcs, title smear
        public static readonly Color Green = new Color(0.5f, 0.8f, 0.46f);
        public static readonly Color Blue = new Color(0.353f, 0.706f, 0.91f);        // ally #5AB4E8
        public static readonly Color Orange = Accent;
        public static readonly Color Yellow = new Color(0.98f, 0.82f, 0.4f);
        public static readonly Color Gold = new Color(0.95f, 0.76f, 0.34f);
        public static readonly Color Ink = new Color(0.055f, 0.063f, 0.071f);        // scrim #0E1012 (dark text on light chips)
        public static readonly Color PanelBg = new Color(0.055f, 0.063f, 0.071f, 0.92f);
        public static readonly Color Hairline = new Color(1f, 1f, 1f, 0.12f);
        public static readonly Color RowBg = new Color(0.07f, 0.075f, 0.082f, 0.8f);
        public static readonly Color RowHover = new Color(1f, 0.93f, 0.8f, 0.1f);

        // type scale (1080p reference, font size in px; Barlow Condensed's body height is about 0.9 of it).
        // XS (labels, legends) keeps a body height of at least 18 px; body text uses M and up.
        public const int XS = 18, S = 20, M = 23, L = 28, XL = 38, XXL = 58, Display = 120;
        public enum Weight { Regular, Medium, SemiBold, Bold }

        /// <summary>
        /// The three faces of the UI (rework 2, research S9). Condensed (Barlow Condensed): labels, titles, numbers.
        /// Semi (Barlow Semi Condensed): short sentences that need a little more width, stat labels. Body (Atkinson
        /// Hyperlegible, made by the Braille Institute for low-vision readers): descriptions, tooltips, help text.
        /// All three are SIL OFL fonts from the google/fonts repository (Credits/ui.md).
        /// </summary>
        public enum Face { Condensed, Semi, Body }

        /// <summary>The faces as swappable assets: family names under Resources/Fonts with -Regular/-Medium/-SemiBold/
        /// -Bold files (Atkinson Hyperlegible has Regular and Bold only; the in-between weights fall back to those).</summary>
        public static string Family = "BarlowCondensed";
        public static string SemiFamily = "BarlowSemiCondensed";
        public static string BodyFamily = "AtkinsonHyperlegible";

        static readonly Font[] fonts = new Font[12];
        static readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
        static Texture2D white, gradH, gradV, vignette, radial, arc, drop, title, grunge, ring;

        public static Font FontFor(Weight w) => FontFor(w, Face.Condensed);

        public static Font FontFor(Weight w, Face face)
        {
            int i = (int)face * 4 + (int)w;
            if (fonts[i]) return fonts[i];
            string family = face == Face.Body ? BodyFamily : face == Face.Semi ? SemiFamily : Family;
            if (face == Face.Body) w = w >= Weight.SemiBold ? Weight.Bold : Weight.Regular;
            string file = family + (w == Weight.Bold ? "-Bold" : w == Weight.SemiBold ? "-SemiBold" : w == Weight.Medium ? "-Medium" : "-Regular");
            fonts[i] = Resources.Load<Font>("Fonts/" + file);
            // a missing face falls back to the condensed family (scripts-only player builds carry no new fonts)
            if (!fonts[i] && face != Face.Condensed) fonts[i] = FontFor(w, Face.Condensed);
            if (!fonts[i]) fonts[i] = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return fonts[i];
        }

        /// <summary>Cached label style for a size / weight / alignment (Barlow Condensed).</summary>
        public static GUIStyle Style(int size, Weight w = Weight.Medium, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false)
            => Style(size, w, anchor, wrap, Face.Condensed);

        /// <summary>Cached label style for a face / size / weight / alignment.</summary>
        public static GUIStyle Style(int size, Weight w, TextAnchor anchor, bool wrap, Face face)
        {
            int key = (int)face * 1000000 + size * 1000 + (int)w * 100 + (int)anchor * 2 + (wrap ? 1 : 0);
            if (styles.TryGetValue(key, out var s) && s != null) return s;
            s = new GUIStyle(GUI.skin.label)
            {
                font = FontFor(w, face), fontSize = size, fontStyle = FontStyle.Normal, alignment = anchor, richText = true,
                wordWrap = wrap, clipping = wrap ? TextClipping.Clip : TextClipping.Overflow,
                padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0)
            };
            s.normal.textColor = Text;
            styles[key] = s;
            return s;
        }

        /// <summary>Body text (Atkinson Hyperlegible) wrapped in a rect; returns the height it took.</summary>
        public static float Body(Rect r, string text, int size, Color color, Weight w = Weight.Regular, bool shadow = false)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            var st = Style(size, w, TextAnchor.UpperLeft, true, Face.Body);
            float h = st.CalcHeight(new GUIContent(text), r.width);
            Text2(new Rect(r.x, r.y, r.width, h), text, st, color, shadow);
            return h;
        }

        /// <summary>Height of wrapped body text at a width.</summary>
        public static float BodyHeight(string text, int size, float width, Weight w = Weight.Regular)
            => string.IsNullOrEmpty(text) ? 0f : Style(size, w, TextAnchor.UpperLeft, true, Face.Body).CalcHeight(new GUIContent(text), width);

        /// <summary>A label in Barlow Semi Condensed.</summary>
        public static void Semi(Rect r, string text, int size, Weight w, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool shadow = true)
            => Text2(r, text, Style(size, w, anchor, false, Face.Semi), color, shadow);

        /// <summary>
        /// Numbers that change (ammo, counts, weight) in fixed-width cells so they do not jitter as digits change
        /// (Barlow's figures are proportional). Every character takes the width of a "0"; '.', ',', ' ', '/' take
        /// less. Returns the width drawn.
        /// </summary>
        public static float Digits(Rect r, string text, int size, Weight w, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool shadow = true)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float width = DigitsWidth(text, size, w);
            if (Event.current.type != EventType.Repaint) return width;
            float x = anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight || anchor == TextAnchor.LowerRight ? r.xMax - width
                    : anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.LowerCenter ? r.center.x - width * 0.5f : r.x;
            var vAnchor = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.UpperRight ? TextAnchor.UpperCenter
                        : anchor == TextAnchor.LowerLeft || anchor == TextAnchor.LowerCenter || anchor == TextAnchor.LowerRight ? TextAnchor.LowerCenter : TextAnchor.MiddleCenter;
            var st = Style(size, w, vAnchor);
            foreach (char c in text)
            {
                float cw = DigitCell(c, size, w);
                if (c != ' ') Text2(new Rect(x - 4, r.y, cw + 8, r.height), c.ToString(), st, color, shadow);
                x += cw;
            }
            return width;
        }

        public static float DigitsWidth(string text, int size, Weight w)
        {
            float x = 0f;
            foreach (char c in text) x += DigitCell(c, size, w);
            return x;
        }

        static float DigitCell(char c, int size, Weight w)
        {
            if (c >= '0' && c <= '9') return CharWidth('0', size, w);
            return CharWidth(c, size, w);
        }

        // legacy names used around the code base
        public static GUIStyle Label => Style(M, Weight.Medium);
        public static GUIStyle LabelBold => Style(M, Weight.SemiBold);
        public static GUIStyle Small => Style(S, Weight.Medium);
        public static GUIStyle Big => Style(XL, Weight.Bold);
        public static GUIStyle Huge => Style(64, Weight.Bold, TextAnchor.MiddleCenter);
        public static GUIStyle Centered => Style(M, Weight.SemiBold, TextAnchor.MiddleCenter);
        public static GUIStyle Button => Style(M, Weight.SemiBold, TextAnchor.MiddleCenter);

        // ------------------------------------------------------------------ textures
        public static Texture2D White
        {
            get
            {
                if (white) return white;
                white = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave };
                white.SetPixel(0, 0, Color.white);
                white.Apply();
                return white;
            }
        }

        /// <summary>The distressed DEAD VALLEY wordmark (Barlow Condensed Bold worn with CC0 rust and scratch maps).</summary>
        public static Texture2D Title => title ? title : (title = Resources.Load<Texture2D>("UIRemaster/Title_DeadValley"));
        /// <summary>Grime for panels and screens: white with the dirt in alpha, drawn tinted and tiled.</summary>
        public static Texture2D Grunge => grunge ? grunge : (grunge = Resources.Load<Texture2D>("UIRemaster/Grunge_Panel"));

        /// <summary>Left-to-right alpha ramp (0 → 1), for soft panels behind HUD clusters.</summary>
        public static Texture2D GradientH => gradH ? gradH : (gradH = Ramp(true));
        /// <summary>Bottom-to-top alpha ramp (1 at the bottom).</summary>
        public static Texture2D GradientV => gradV ? gradV : (gradV = Ramp(false));

        static Texture2D Ramp(bool horizontal)
        {
            var t = new Texture2D(horizontal ? 256 : 1, horizontal ? 1 : 256, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 256; i++)
            {
                float a = i / 255f;
                a = a * a * (3f - 2f * a);
                t.SetPixel(horizontal ? i : 0, horizontal ? 0 : i, new Color(1, 1, 1, horizontal ? a : 1f - a));
            }
            t.Apply();
            return t;
        }

        static Texture2D Make(int w, int h, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha((x + 0.5f) / w, (y + 0.5f) / h)) * 255f));
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Dark corners, clear centre.</summary>
        public static Texture2D Vignette => vignette ? vignette : (vignette = Make(128, 128, (u, v) =>
        {
            float dx = u * 2f - 1f, dy = v * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
            return Mathf.SmoothStep(0f, 1f, (d - 0.55f) / 0.6f);
        }));

        /// <summary>Soft round blob (glows, shadows behind text).</summary>
        public static Texture2D Radial => radial ? radial : (radial = Make(64, 64, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
            return Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d);
        }));

        /// <summary>A soft crescent for the damage-direction indicator: bright in the middle, fading at the tips.
        /// Drawn above the centre of the screen and rotated towards the hit.</summary>
        public static Texture2D Arc => arc ? arc : (arc = Make(256, 64, (u, v) =>
        {
            // a circle segment: u across, v outwards; the band bows upwards in the middle
            float x = u * 2f - 1f;
            float bow = 0.55f - 0.35f * x * x;                     // centre line of the band (texture v)
            float band = 1f - Mathf.Abs(v - bow) / 0.22f;
            float tips = 1f - x * x;
            return Mathf.SmoothStep(0f, 1f, band) * tips * tips;
        }));

        /// <summary>A blood-drop glyph (bleeding status).</summary>
        public static Texture2D Drop => drop ? drop : (drop = Make(64, 64, (u, v) =>
        {
            // teardrop: a circle at the bottom and a cone to the tip at the top
            Vector2 p = new Vector2(u - 0.5f, v - 0.36f);
            float circle = 0.25f - p.magnitude;
            float cone = v > 0.36f ? (0.25f * (1f - (v - 0.36f) / 0.56f)) - Mathf.Abs(u - 0.5f) : -1f;
            float d = Mathf.Max(circle, cone);
            return Mathf.Clamp01(d * 64f + 0.5f);
        }));

        static Texture2D softBox;
        /// <summary>Dark backdrop for HUD clusters: solid at one end, fading out along x, with soft top and bottom
        /// edges (the plain gradients left hard horizontal edges over bright skies).</summary>
        public static Texture2D SoftBox => softBox ? softBox : (softBox = Make(256, 64, (u, v) =>
        {
            float across = 1f - Mathf.SmoothStep(0f, 1f, u);                     // solid at u = 0
            float ends = Mathf.SmoothStep(0f, 1f, Mathf.Min(v, 1f - v) / 0.35f);
            return across * ends;
        }));

        /// <summary>A soft dark cluster backdrop; solidLeft = which side is darkest.</summary>
        public static void SoftShade(Rect r, float alpha, bool solidLeft)
        {
            if (solidLeft) { Tex(r, SoftBox, new Color(0, 0, 0, alpha)); return; }
            var m = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(-1, 1), r.center);
            Tex(r, SoftBox, new Color(0, 0, 0, alpha));
            GUI.matrix = m;
        }

        /// <summary>A thin ring (hold-to-interact progress, menu spinner).</summary>
        public static Texture2D Ring => ring ? ring : (ring = Make(128, 128, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
            return Mathf.Clamp01((0.06f - Mathf.Abs(d - 0.88f)) * 128f * 0.5f + 0.5f);
        }));

        // ------------------------------------------------------------------ drawing
        public static Color A(Color c, float a) { c.a *= a; return c; }

        public static void Rect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c * old;   // multiplied, so a cluster can be faded as a whole
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public static void Tex(Rect r, Texture t, Color c, ScaleMode mode = ScaleMode.StretchToFill)
        {
            if (!t) return;
            var old = GUI.color;
            GUI.color = c * old;   // multiplied, so a cluster can be faded as a whole
            GUI.DrawTexture(r, t, mode);
            GUI.color = old;
        }

        /// <summary>Part of a texture (uv in 0..1, origin bottom-left) stretched over a rect.</summary>
        public static void TexUV(Rect r, Texture t, Color c, Rect uv)
        {
            if (!t) return;
            var old = GUI.color;
            GUI.color = c * old;
            GUI.DrawTextureWithTexCoords(r, t, uv);
            GUI.color = old;
        }

        /// <summary>A texture repeated at its own pixel size (scale = screen units per texture pixel).</summary>
        public static void Tiled(Rect r, Texture t, Color c, float scale = 1f, Vector2 offset = default)
        {
            if (!t) return;
            var old = GUI.color;
            GUI.color = c * old;   // multiplied, so a cluster can be faded as a whole
            float tw = t.width * scale, th = t.height * scale;
            GUI.DrawTextureWithTexCoords(r, t, new Rect(offset.x + r.x / tw, offset.y - r.yMax / th, r.width / tw, r.height / th));
            GUI.color = old;
        }

        public static void Panel(Rect r, Color c, bool small = false)
        {
            float radius = Mathf.Min(small ? 2f : 3f, Mathf.Min(r.width, r.height) * 0.5f);
            GUI.DrawTexture(r, White, ScaleMode.StretchToFill, true, 0f, c * GUI.color, 0f, radius);
        }

        /// <summary>The standard dark panel: near-black, a little grime, a hairline frame and an amber cap.</summary>
        public static void Sheet(Rect r, float alpha = 1f, bool cap = true)
        {
            // a plain quad: the rounded-rect path of DrawTexture came out far more transparent than its alpha
            Rect(r, A(PanelBg, alpha));
            Tiled(r, Grunge, new Color(0.5f, 0.46f, 0.4f, 0.07f * alpha), 0.9f);
            Outline(r, A(Hairline, alpha));
            if (cap) Rect(new Rect(r.x, r.y, r.width, 2), A(Accent, alpha));
        }

        /// <summary>1 px outline.</summary>
        public static void Outline(Rect r, Color c, float t = 1f)
        {
            Rect(new Rect(r.x, r.y, r.width, t), c);
            Rect(new Rect(r.x, r.yMax - t, r.width, t), c);
            Rect(new Rect(r.x, r.y + t, t, r.height - 2 * t), c);
            Rect(new Rect(r.xMax - t, r.y + t, t, r.height - 2 * t), c);
        }

        /// <summary>Soft dark backdrop that fades out towards one side (fromRight = solid on the right).</summary>
        public static void Shade(Rect r, float alpha, bool fromRight)
        {
            var m = GUI.matrix;
            if (!fromRight) GUIUtility.ScaleAroundPivot(new Vector2(-1, 1), r.center);
            Tex(r, GradientH, new Color(0, 0, 0, alpha));
            GUI.matrix = m;
        }

        /// <summary>A colour that is solid at the left edge and fades out to the right.</summary>
        public static void FadeRight(Rect r, Color c)
        {
            var m = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(-1, 1), r.center);
            Tex(r, GradientH, c);
            GUI.matrix = m;
        }

        /// <summary>Dark backdrop that fades upwards (for bottom-anchored clusters).</summary>
        public static void ShadeUp(Rect r, float alpha) => Tex(r, GradientV, new Color(0, 0, 0, alpha));

        /// <summary>Dark backdrop that fades downwards (for top-anchored clusters).</summary>
        public static void ShadeDown(Rect r, float alpha)
        {
            var m = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(1, -1), r.center);
            Tex(r, GradientV, new Color(0, 0, 0, alpha));
            GUI.matrix = m;
        }

        public static void Bar(Rect r, float fill, Color c, Color bg)
        {
            Rect(r, bg);
            fill = Mathf.Clamp01(fill);
            if (fill > 0.001f) Rect(new Rect(r.x, r.y, r.width * fill, r.height), c);
        }

        /// <summary>A bar cut into equal cells; the last partial cell is drawn partly. ghost (≥ fill) shows recent loss.</summary>
        public static void SegBar(Rect r, float fill, int cells, float gap, Color c, Color bg, float ghost = -1f, Color ghostColor = default)
        {
            float cw = (r.width - gap * (cells - 1)) / cells;
            fill = Mathf.Clamp01(fill);
            for (int i = 0; i < cells; i++)
            {
                var cell = new Rect(r.x + i * (cw + gap), r.y, cw, r.height);
                Rect(cell, bg);
                float a = i / (float)cells, b = (i + 1) / (float)cells;
                if (ghost > fill)
                {
                    float g = Mathf.Clamp01((Mathf.Min(ghost, b) - a) / (b - a));
                    if (g > 0f) Rect(new Rect(cell.x, cell.y, cell.width * g, cell.height), ghostColor);
                }
                float f = Mathf.Clamp01((fill - a) / (b - a));
                if (f > 0f) Rect(new Rect(cell.x, cell.y, cell.width * f, cell.height), c);
            }
        }

        /// <summary>True while the HUD draws text straight over the 3D world: text then gets a thin dark outline and
        /// an underlay (research R2: gradients alone fail contrast over the bright seafront sky and the bog fog).</summary>
        public static bool WorldText;

        /// <summary>Text with a soft drop shadow (readable on any background); outlined while <see cref="WorldText"/>.</summary>
        public static void Text2(Rect r, string text, GUIStyle style, Color color, bool shadow = true)
        {
            var old = style.normal.textColor;
            if (shadow && text != null && text.IndexOf("<color", System.StringComparison.Ordinal) < 0)
            {
                if (WorldText && Event.current.type == EventType.Repaint)
                {
                    // a faint rim up-left and a firmer underlay down-right: reads over sky and fog, and costs two
                    // labels, not five (the four-way outline made the HUD cost 4.7 ms a frame). Big numbers (40 px
                    // and up) have strokes thick enough to need only the underlay.
                    style.normal.textColor = new Color(0, 0, 0, color.a * 0.4f);
                    if (style.fontSize < 40) GUI.Label(new Rect(r.x - 1f, r.y - 1f, r.width, r.height), text, style);
                    style.normal.textColor = new Color(0, 0, 0, color.a * 0.7f);
                    GUI.Label(new Rect(r.x + 1f, r.y + 1.5f, r.width, r.height), text, style);
                }
                else
                {
                    style.normal.textColor = new Color(0, 0, 0, color.a * 0.65f);
                    GUI.Label(new Rect(r.x + 1f, r.y + 1.5f, r.width, r.height), text, style);
                }
            }
            style.normal.textColor = color;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        public static void T(Rect r, string text, int size, Weight w, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool shadow = true)
            => Text2(r, text, Style(size, w, anchor), color, shadow);

        public static Vector2 Measure(string text, int size, Weight w) => Style(size, w).CalcSize(new GUIContent(text));

        static readonly Dictionary<long, float> charW = new Dictionary<long, float>();
        static float CharWidth(char c, int size, Weight w)
        {
            long key = ((long)c << 20) | ((long)size << 4) | (long)w;
            if (charW.TryGetValue(key, out float v)) return v;
            v = c == ' ' ? Style(size, w).CalcSize(new GUIContent("a a")).x - Style(size, w).CalcSize(new GUIContent("aa")).x
                         : Style(size, w).CalcSize(new GUIContent(c.ToString())).x;
            charW[key] = v;
            return v;
        }

        // ---- letter spacing as one label (rework 2): IMGUI has no tracking, so a tracked line used to be drawn glyph
        // by glyph, three labels a glyph over the world (outline and underlay). Instead, a space set in a small
        // rich-text size goes between the letters: a space is a fixed fraction of the em (0.2 in Barlow), so
        // "<size=12> </size>" is a 2.4 px gap in one label. (Barlow has no hair or thin space, which was tried
        // first.) Falls back to glyph by glyph if the space measures nothing.
        static readonly Dictionary<int, float> spaceEm = new Dictionary<int, float>();
        static readonly Dictionary<string, string> spaced = new Dictionary<string, string>();
        static readonly Dictionary<string, float> spacedWidth = new Dictionary<string, float>();

        /// <summary>The advance of a space as a fraction of the font size, for a weight (measured once at 100 px).</summary>
        static float SpaceEm(Weight w)
        {
            if (spaceEm.TryGetValue((int)w, out float v)) return v;
            var st = Style(100, w);
            v = (st.CalcSize(new GUIContent("H H")).x - st.CalcSize(new GUIContent("HH")).x) / 100f;
            spaceEm[(int)w] = v;
            return v;
        }

        /// <summary>The text with small spaces between its letters for this tracking, or null when that can't work.</summary>
        static string Spaced(string text, int size, Weight w, float tracking)
        {
            float em = SpaceEm(w);
            if (em < 0.05f || text.IndexOf('<') >= 0 || text.IndexOf('>') >= 0) return null;
            string key = text + "\u0001" + size + "\u0001" + (int)w + "\u0001" + tracking.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (spaced.TryGetValue(key, out var s)) return s;
            int gapSize = Mathf.Max(1, Mathf.RoundToInt(tracking / em));
            string gap = "<size=" + gapSize.ToString(System.Globalization.CultureInfo.InvariantCulture) + "> </size>";
            var sb = new System.Text.StringBuilder(text.Length * (gap.Length + 1));
            for (int i = 0; i < text.Length; i++)
            {
                sb.Append(text[i]);
                if (i < text.Length - 1) sb.Append(gap);
            }
            s = sb.ToString();
            if (spaced.Count > 4000) { spaced.Clear(); spacedWidth.Clear(); }
            spaced[key] = s;
            spacedWidth[key] = Style(size, w).CalcSize(new GUIContent(s)).x;
            return s;
        }

        /// <summary>Width of a letter-spaced line (see <see cref="Tracked"/>).</summary>
        public static float TrackedWidth(string text, int size, Weight w, float tracking)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            if (tracking >= 0.05f && Spaced(text, size, w, tracking) != null)
                return spacedWidth[text + "\u0001" + size + "\u0001" + (int)w + "\u0001" + tracking.ToString(System.Globalization.CultureInfo.InvariantCulture)];
            float x = 0f;
            foreach (char c in text) x += CharWidth(c, size, w) + tracking;
            return Mathf.Max(0f, x - tracking);
        }

        /// <summary>Letter-spaced capitals for headers and labels: one label with hair spaces when the font allows,
        /// glyph by glyph otherwise.</summary>
        public static void Tracked(Rect r, string text, int size, Weight w, Color color, float tracking, TextAnchor anchor = TextAnchor.MiddleLeft, bool shadow = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (tracking < 0.05f) { T(r, text, size, w, color, anchor, shadow); return; }
            if (Event.current.type != EventType.Repaint) return;   // tracked text has nothing to lay out
            string one = Spaced(text, size, w, tracking);
            if (one != null)
            {
                Text2(r, one, Style(size, w, anchor), color, shadow);
                return;
            }
            float width = TrackedWidth(text, size, w, tracking);
            float x = anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.LowerCenter ? r.center.x - width * 0.5f
                    : anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight || anchor == TextAnchor.LowerRight ? r.xMax - width : r.x;
            var vAnchor = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.UpperRight ? TextAnchor.UpperLeft
                        : anchor == TextAnchor.LowerLeft || anchor == TextAnchor.LowerCenter || anchor == TextAnchor.LowerRight ? TextAnchor.LowerLeft : TextAnchor.MiddleLeft;
            var st = Style(size, w, vAnchor);
            foreach (char c in text)
            {
                float cw = CharWidth(c, size, w);
                if (c != ' ') Text2(new Rect(x, r.y, cw + 4, r.height), c.ToString(), st, color, shadow);
                x += cw + tracking;
            }
        }

        /// <summary>Small section header: amber tick, letter-spaced caps, a hairline to the right.</summary>
        public static void Header(Rect r, string text, Color? color = null, bool line = true)
        {
            Rect(new Rect(r.x, r.center.y - 6, 3, 12), Accent);
            string up = text.ToUpperInvariant();
            Tracked(new Rect(r.x + 12, r.y, r.width - 12, r.height), up, XS, Weight.Bold, color ?? Muted, 1.6f);
            if (line)
            {
                float w = TrackedWidth(up, XS, Weight.Bold, 1.6f);
                Rect(new Rect(r.x + 24 + w, r.center.y, Mathf.Max(0, r.width - 24 - w), 1), Hairline);
            }
        }

        // ------------------------------------------------------------------ controls
        static int hoverId = -1;
        static readonly Dictionary<int, float> hoverAnim = new Dictionary<int, float>();
        static float lastAnimFrame = -1f;
        /// <summary>Set by settings rows under the mouse; the settings screen prints it as the help line.</summary>
        public static string HoverHint;

        /// <summary>Eased 0..1 hover amount for a control, advanced on repaint in unscaled time (menus run paused).</summary>
        static float HoverAmount(int key, bool hover)
        {
            hoverAnim.TryGetValue(key, out float v);
            if (Event.current.type == EventType.Repaint)
            {
                float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
                v = Mathf.MoveTowards(v, hover ? 1f : 0f, dt * (hover ? 9f : 5f));
                hoverAnim[key] = v;
            }
            return v * v * (3f - 2f * v);
        }

        static int KeyOf(string label, Rect r) => label.GetHashCode() ^ ((int)r.y * 7919) ^ ((int)r.x * 104729);

        static void HoverSound(int id, bool hover)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (hover && hoverId != id) { hoverId = id; AudioFX.Play2D("ui_hover", 0.5f, 1f, 0.02f); }
            else if (!hover && hoverId == id) hoverId = -1;
        }

        /// <summary>
        /// Buttons. kind 0 = menu list item (big caps, slides right on hover with an amber bar),
        /// 1 = solid button (centred), 2 = subtle small button.
        /// </summary>
        public static bool Btn(Rect r, string label, bool enabled = true, int kind = 1, int fontSize = M)
        {
            var e = Event.current;
            bool hover = enabled && r.Contains(e.mousePosition);
            int id = KeyOf(label, r);
            HoverSound(id, hover);
            float h = HoverAmount(id, hover);
            string up = label.ToUpperInvariant();

            if (kind == 0)
            {
                if (h > 0.01f)
                {
                    FadeRight(new Rect(r.x, r.y, r.width * (0.4f + 0.6f * h), r.height), A(Accent, 0.16f * h));
                    Rect(new Rect(r.x, r.y + r.height * 0.18f, 3, r.height * 0.64f), A(Accent, h));
                }
                Color c = !enabled ? A(Text, 0.28f) : Color.Lerp(Muted, Color.white, h);
                Tracked(new Rect(r.x + 22 + 10 * h, r.y, r.width - 32, r.height), up, fontSize, Weight.SemiBold, c, fontSize >= L ? 2.2f : 1.4f);
            }
            else
            {
                // kind 3 = the primary action: solid amber, dark letters, brightening on hover
                Color bg = !enabled ? new Color(1, 1, 1, 0.04f)
                         : kind == 3 ? Color.Lerp(Accent, new Color(1f, 0.8f, 0.45f), h)
                         : kind == 2 ? Color.Lerp(new Color(1, 1, 1, 0.06f), A(Accent, 0.28f), h)
                         : Color.Lerp(new Color(1, 1, 1, 0.08f), A(Accent, 0.92f), h);
                Rect(r, bg);
                if (enabled && kind == 1) Outline(r, A(Color.Lerp(new Color(1, 1, 1, 0.18f), Accent, h), 1f));
                Color tc = !enabled ? Faint : kind == 3 ? Ink : kind == 1 ? Color.Lerp(Text, Ink, h) : Text;
                Tracked(r, up, fontSize, Weight.Bold, tc, 1.4f, TextAnchor.MiddleCenter, kind == 2 || (kind == 1 && h < 0.5f));
            }
            if (enabled && e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                e.Use();
                AudioFX.Play2D("ui_click", 0.6f, 1f, 0.03f);
                return true;
            }
            return false;
        }

        /// <summary>Text tab with an amber underline when active.</summary>
        public static bool Tab(Rect r, string label, bool active)
        {
            var e = Event.current;
            bool hover = r.Contains(e.mousePosition);
            int id = KeyOf(label, r);
            HoverSound(id, hover && !active);
            float h = HoverAmount(id, hover || active);
            Tracked(r, label.ToUpperInvariant(), M, Weight.SemiBold, active ? Text : Color.Lerp(Faint, Muted, h), 1.4f, TextAnchor.MiddleCenter);
            float uw = (r.width - 12) * (active ? 1f : h * 0.4f);
            if (uw > 1f) Rect(new Rect(r.center.x - uw * 0.5f, r.yMax - 3, uw, active ? 3 : 1), active ? Accent : Muted);
            if (e.type == EventType.MouseDown && e.button == 0 && hover) { e.Use(); AudioFX.Play2D("ui_click", 0.5f); return true; }
            return false;
        }

        static int dragSlider = -1;

        /// <summary>One settings row's frame: hover highlight, label, and the help line when hovered.</summary>
        static void Row(Rect r, string label, string hint, out bool hover)
        {
            hover = r.Contains(Event.current.mousePosition);
            if (hover)
            {
                Tex(r, GradientH, new Color(1f, 0.92f, 0.8f, 0.05f));
                Rect(new Rect(r.x, r.y + 6, 2, r.height - 12), Accent);
                if (hint != null) HoverHint = hint;
            }
            T(new Rect(r.x + 16, r.y, r.width * 0.45f, r.height), label, M, Weight.Medium, hover ? Text : Muted, TextAnchor.MiddleLeft);
        }

        /// <summary>Thin slider with a value readout.</summary>
        public static float Slider(Rect r, string label, float value, float min, float max, string format = "0", string hint = null)
        {
            var e = Event.current;
            int id = KeyOf(label, r);
            Row(r, label, hint, out bool hover);
            var track = new Rect(r.x + r.width * 0.5f, r.center.y - 2, r.width * 0.38f, 4);
            float t = Mathf.InverseLerp(min, max, value);
            Rect(track, new Color(1, 1, 1, 0.12f));
            Rect(new Rect(track.x, track.y, track.width * t, track.height), Accent);
            var knob = new Rect(track.x + track.width * t - 5, track.center.y - 9, 10, 18);
            Panel(knob, hover || dragSlider == id ? Color.white : Text, true);
            T(new Rect(track.xMax + 10, r.y, r.xMax - track.xMax - 18, r.height), value.ToString(format, System.Globalization.CultureInfo.InvariantCulture), M, Weight.SemiBold, Text, TextAnchor.MiddleRight);
            var hit = new Rect(track.x - 10, r.y, track.width + 20, r.height);
            if (e.type == EventType.MouseDown && e.button == 0 && hit.Contains(e.mousePosition)) { dragSlider = id; e.Use(); }
            if (dragSlider == id)
            {
                if (e.type == EventType.MouseDrag || e.type == EventType.MouseDown)
                {
                    value = Mathf.Lerp(min, max, Mathf.Clamp01((e.mousePosition.x - track.x) / track.width));
                    GUI.changed = true;
                    e.Use();
                }
                if (e.type == EventType.MouseUp || e.rawType == EventType.MouseUp) { dragSlider = -1; AudioFX.Play2D("ui_click", 0.4f); }
            }
            return value;
        }

        /// <summary>Row with a label and a choice: click the arrows (or left / right half) to step through the options.</summary>
        public static int Choice(Rect r, string label, int index, string[] options, string hint = null)
        {
            var e = Event.current;
            Row(r, label, hint, out _);
            var box = new Rect(r.x + r.width * 0.5f, r.y + 5, r.width * 0.5f - 8, r.height - 10);
            bool hover = box.Contains(e.mousePosition);
            bool left = hover && e.mousePosition.x < box.center.x;
            Panel(box, hover ? new Color(1f, 0.9f, 0.75f, 0.1f) : new Color(1, 1, 1, 0.05f), true);
            T(new Rect(box.x + 12, box.y, 24, box.height), "‹", L, Weight.Bold, hover && left ? Accent : Faint, TextAnchor.MiddleLeft);
            T(new Rect(box.xMax - 36, box.y, 24, box.height), "›", L, Weight.Bold, hover && !left ? Accent : Faint, TextAnchor.MiddleRight);
            int i = Mathf.Clamp(index, 0, options.Length - 1);
            Tracked(box, options[i].ToUpperInvariant(), S, Weight.Bold, Text, 1.2f, TextAnchor.MiddleCenter);
            // position pips under the value (short lists only)
            if (options.Length <= 6)
            {
                float pw = 10f, pg = 4f, total = options.Length * pw + (options.Length - 1) * pg;
                for (int k = 0; k < options.Length; k++)
                    Rect(new Rect(box.center.x - total * 0.5f + k * (pw + pg), box.yMax - 4, pw, 2), k == i ? Accent : new Color(1, 1, 1, 0.14f));
            }
            if (e.type == EventType.MouseDown && hover && (e.button == 0 || e.button == 1))
            {
                index = e.button == 1 || left ? index - 1 : index + 1;
                index = (index + options.Length) % options.Length;
                GUI.changed = true;
                e.Use();
                AudioFX.Play2D("ui_click", 0.5f);
            }
            return index;
        }

        public static bool Toggle(Rect r, string label, bool value, string hint = null) => Choice(r, label, value ? 1 : 0, OffOn, hint) == 1;
        static readonly string[] OffOn = { "Off", "On" };

        /// <summary>A read-only row: label on the left, value text on the right (key bindings).</summary>
        public static void InfoRow(Rect r, string label, string value)
        {
            Row(r, label, null, out _);
            KeyCaps(new Rect(r.x + r.width * 0.5f, r.y, r.width * 0.5f - 8, r.height), value);
        }

        /// <summary>Draws "SHIFT + W" style text as key caps, left to right ("/" separates alternatives).</summary>
        public static void KeyCaps(Rect r, string keys)
        {
            float x = r.x;
            foreach (var raw in keys.Split(' '))
            {
                if (raw.Length == 0) continue;
                if (raw == "/" || raw == "+" || raw == "or")
                {
                    T(new Rect(x, r.y, 24, r.height), raw, S, Weight.SemiBold, Faint, TextAnchor.MiddleCenter);
                    x += 24;
                    continue;
                }
                float w = Mathf.Max(30f, Measure(raw, S, Weight.Bold).x + 18f);
                KeyCap(new Rect(x, r.center.y - 14, w, 28), raw);
                x += w + 6;
            }
        }

        /// <summary>Small key-cap, e.g. [E].</summary>
        public static void KeyCap(Rect r, string key)
        {
            Panel(new Rect(r.x, r.y + 2, r.width, r.height), new Color(0, 0, 0, 0.45f), true);
            Panel(r, new Color(0.93f, 0.91f, 0.86f, 0.95f), true);
            Rect(new Rect(r.x + 2, r.yMax - 3, r.width - 4, 2), new Color(0, 0, 0, 0.18f));
            T(new Rect(r.x, r.y - 1, r.width, r.height), key, S, Weight.Bold, Ink, TextAnchor.MiddleCenter, false);
        }

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    }
}
