using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Look of the immediate-mode UI: one condensed font family (Barlow Condensed, SIL OFL) in a fixed type scale,
    /// white at three opacities for hierarchy, amber as the only accent, red only for danger. Panels are soft
    /// gradients and hairlines instead of heavy boxes. Everything here is cached; nothing is built per frame.
    /// </summary>
    public static class UIStyles
    {
        // palette
        public static readonly Color Text = new Color(0.96f, 0.95f, 0.92f);
        public static readonly Color Muted = new Color(0.96f, 0.95f, 0.92f, 0.62f);
        public static readonly Color Faint = new Color(0.96f, 0.95f, 0.92f, 0.4f);
        public static readonly Color Accent = new Color(0.91f, 0.64f, 0.24f);
        public static readonly Color Red = new Color(0.9f, 0.3f, 0.3f);
        public static readonly Color Green = new Color(0.45f, 0.8f, 0.48f);
        public static readonly Color Blue = new Color(0.48f, 0.68f, 0.95f);
        public static readonly Color Orange = Accent;
        public static readonly Color Yellow = new Color(0.98f, 0.82f, 0.38f);
        public static readonly Color Gold = new Color(0.95f, 0.75f, 0.32f);
        public static readonly Color Ink = new Color(0.04f, 0.045f, 0.05f);
        public static readonly Color Hairline = new Color(1f, 1f, 1f, 0.12f);

        // type scale
        public const int XS = 12, S = 14, M = 18, L = 24, XL = 32, XXL = 48, Display = 96;
        public enum Weight { Regular, Medium, SemiBold, Bold }

        static readonly Font[] fonts = new Font[4];
        static readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
        static Texture2D white, gradH, gradV, vignette, radial;

        public static Font FontFor(Weight w)
        {
            int i = (int)w;
            if (fonts[i]) return fonts[i];
            string file = w == Weight.Bold ? "BarlowCondensed-Bold" : w == Weight.SemiBold ? "BarlowCondensed-SemiBold" : w == Weight.Medium ? "BarlowCondensed-Medium" : "BarlowCondensed-Regular";
            fonts[i] = Resources.Load<Font>("Fonts/" + file);
            if (!fonts[i]) fonts[i] = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return fonts[i];
        }

        /// <summary>Cached label style for a size / weight / alignment.</summary>
        public static GUIStyle Style(int size, Weight w = Weight.Medium, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false)
        {
            int key = size * 1000 + (int)w * 100 + (int)anchor * 2 + (wrap ? 1 : 0);
            if (styles.TryGetValue(key, out var s) && s != null) return s;
            s = new GUIStyle(GUI.skin.label)
            {
                font = FontFor(w), fontSize = size, fontStyle = FontStyle.Normal, alignment = anchor, richText = true,
                wordWrap = wrap, clipping = wrap ? TextClipping.Clip : TextClipping.Overflow,
                padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0)
            };
            s.normal.textColor = Text;
            styles[key] = s;
            return s;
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

        /// <summary>Dark corners, clear centre.</summary>
        public static Texture2D Vignette
        {
            get
            {
                if (vignette) return vignette;
                const int N = 128;
                vignette = new Texture2D(N, N, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
                    vignette.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(0f, 1f, (d - 0.55f) / 0.6f)));
                }
                vignette.Apply();
                return vignette;
            }
        }

        /// <summary>Soft round blob (glows, shadows behind text).</summary>
        public static Texture2D Radial
        {
            get
            {
                if (radial) return radial;
                const int N = 64;
                radial = new Texture2D(N, N, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N * 0.5f, N * 0.5f)) / (N * 0.5f);
                    radial.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
                }
                radial.Apply();
                return radial;
            }
        }

        // ------------------------------------------------------------------ drawing
        public static Color A(Color c, float a) { c.a *= a; return c; }

        public static void Rect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public static void Tex(Rect r, Texture t, Color c, ScaleMode mode = ScaleMode.StretchToFill)
        {
            if (!t) return;
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, t, mode);
            GUI.color = old;
        }

        public static void Panel(Rect r, Color c, bool small = false)
        {
            float radius = Mathf.Min(small ? 2f : 4f, Mathf.Min(r.width, r.height) * 0.5f);
            GUI.DrawTexture(r, White, ScaleMode.StretchToFill, true, 0f, c, 0f, radius);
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
            if (!fromRight)
            {
                GUIUtility.ScaleAroundPivot(new Vector2(-1, 1), r.center);
            }
            Tex(r, GradientH, new Color(0, 0, 0, alpha));
            GUI.matrix = m;
        }

        /// <summary>Dark backdrop that fades upwards (for bottom-anchored clusters).</summary>
        public static void ShadeUp(Rect r, float alpha) => Tex(r, GradientV, new Color(0, 0, 0, alpha));

        public static void Bar(Rect r, float fill, Color c, Color bg)
        {
            Rect(r, bg);
            fill = Mathf.Clamp01(fill);
            if (fill > 0.001f) Rect(new Rect(r.x, r.y, r.width * fill, r.height), c);
        }

        /// <summary>Text with a soft 1 px drop shadow (readable on any background).</summary>
        public static void Text2(Rect r, string text, GUIStyle style, Color color, bool shadow = true)
        {
            var old = style.normal.textColor;
            if (shadow && text != null && text.IndexOf("<color", System.StringComparison.Ordinal) < 0)
            {
                style.normal.textColor = new Color(0, 0, 0, color.a * 0.6f);
                GUI.Label(new Rect(r.x + 1f, r.y + 1.5f, r.width, r.height), text, style);
            }
            style.normal.textColor = color;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        public static void T(Rect r, string text, int size, Weight w, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool shadow = true)
            => Text2(r, text, Style(size, w, anchor), color, shadow);

        public static Vector2 Measure(string text, int size, Weight w) => Style(size, w).CalcSize(new GUIContent(text));

        // ------------------------------------------------------------------ controls
        static int hoverId = -1;

        /// <summary>
        /// Flat menu button: caps text, amber bar + tint on hover, hover/click sounds. kind 0 = list button (left aligned),
        /// 1 = solid button (centred), 2 = subtle small button.
        /// </summary>
        public static bool Btn(Rect r, string label, bool enabled = true, int kind = 1, int fontSize = M)
        {
            var e = Event.current;
            bool hover = enabled && r.Contains(e.mousePosition);
            int id = GUIUtility.GetControlID(FocusType.Passive) ^ label.GetHashCode();
            if (hover && hoverId != id && e.type == EventType.Repaint) { hoverId = id; AudioFX.Play2D("ui_hover", 0.5f, 1f, 0.02f); }
            else if (!hover && hoverId == id && e.type == EventType.Repaint) hoverId = -1;

            if (kind == 0)
            {
                if (hover) { Tex(r, GradientH, A(Accent, 0.18f)); Rect(new Rect(r.x, r.y + 4, 3, r.height - 8), Accent); }
                T(new Rect(r.x + 18, r.y, r.width - 18, r.height), label.ToUpperInvariant(), fontSize, Weight.SemiBold,
                    !enabled ? Faint : hover ? Color.white : Muted, TextAnchor.MiddleLeft);
            }
            else
            {
                Color bg = !enabled ? new Color(1, 1, 1, 0.04f) : hover ? A(Accent, kind == 2 ? 0.25f : 0.9f) : new Color(1, 1, 1, kind == 2 ? 0.06f : 0.1f);
                Panel(r, bg, true);
                if (!hover && enabled && kind == 1) Outline(r, new Color(1, 1, 1, 0.14f));
                T(r, label.ToUpperInvariant(), fontSize, Weight.SemiBold,
                    !enabled ? Faint : hover && kind == 1 ? Ink : Text, TextAnchor.MiddleCenter, kind != 1 || !hover);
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
            T(r, label.ToUpperInvariant(), M, Weight.SemiBold, active ? Text : hover ? Muted : Faint, TextAnchor.MiddleCenter);
            if (active) Rect(new Rect(r.x + 6, r.yMax - 3, r.width - 12, 3), Accent);
            if (e.type == EventType.MouseDown && e.button == 0 && hover) { e.Use(); AudioFX.Play2D("ui_click", 0.5f); return true; }
            return false;
        }

        static int dragSlider = -1;

        /// <summary>Thin slider with a value readout.</summary>
        public static float Slider(Rect r, string label, float value, float min, float max, string format = "0")
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            T(new Rect(r.x, r.y, r.width * 0.45f, r.height), label.ToUpperInvariant(), S, Weight.SemiBold, Muted, TextAnchor.MiddleLeft);
            var track = new Rect(r.x + r.width * 0.45f, r.center.y - 2, r.width * 0.42f, 4);
            float t = Mathf.InverseLerp(min, max, value);
            Rect(track, new Color(1, 1, 1, 0.12f));
            Rect(new Rect(track.x, track.y, track.width * t, track.height), Accent);
            var knob = new Rect(track.x + track.width * t - 6, track.center.y - 8, 12, 16);
            Panel(knob, Text, true);
            T(new Rect(track.xMax + 10, r.y, r.xMax - track.xMax - 10, r.height), value.ToString(format, System.Globalization.CultureInfo.InvariantCulture), S, Weight.SemiBold, Text, TextAnchor.MiddleRight);
            var hit = new Rect(track.x - 8, r.y, track.width + 16, r.height);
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

        /// <summary>Row with a label and a choice that cycles on click (e.g. LOW / MEDIUM / HIGH).</summary>
        public static int Choice(Rect r, string label, int index, string[] options)
        {
            var e = Event.current;
            T(new Rect(r.x, r.y, r.width * 0.45f, r.height), label.ToUpperInvariant(), S, Weight.SemiBold, Muted, TextAnchor.MiddleLeft);
            var box = new Rect(r.x + r.width * 0.45f, r.y + 3, r.width * 0.55f, r.height - 6);
            bool hover = box.Contains(e.mousePosition);
            Panel(box, hover ? A(Accent, 0.22f) : new Color(1, 1, 1, 0.07f), true);
            T(new Rect(box.x + 10, box.y, 24, box.height), "‹", M, Weight.Bold, Faint, TextAnchor.MiddleLeft);
            T(new Rect(box.xMax - 34, box.y, 24, box.height), "›", M, Weight.Bold, Faint, TextAnchor.MiddleRight);
            T(box, options[Mathf.Clamp(index, 0, options.Length - 1)].ToUpperInvariant(), S, Weight.SemiBold, Text, TextAnchor.MiddleCenter);
            if (e.type == EventType.MouseDown && hover)
            {
                index = e.button == 1 || e.mousePosition.x < box.center.x - box.width * 0.25f ? index - 1 : index + 1;
                index = (index + options.Length) % options.Length;
                GUI.changed = true;
                e.Use();
                AudioFX.Play2D("ui_click", 0.5f);
            }
            return index;
        }

        /// <summary>Small key-cap, e.g. [E].</summary>
        public static void KeyCap(Rect r, string key)
        {
            Panel(r, new Color(1, 1, 1, 0.9f), true);
            T(r, key, S, Weight.Bold, Ink, TextAnchor.MiddleCenter, false);
        }

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    }
}
