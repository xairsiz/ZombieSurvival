using System.Collections.Generic;
using UnityEngine;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// Rework 2 (UI006): status icons on the HUD and in the inventory, and the tooltip card both screens share.
    /// A status chip is a dark square plate with one ink glyph; its level shows three ways at once: the frame (ink-2,
    /// amber, red, red plus a red fill and a 1 Hz pulse), 1-4 pips along the bottom, and a short shake with the
    /// level's name when it rises. Positive conditions sit on a round plate with a blue frame.
    /// </summary>
    public partial class HUD
    {
        float statusFeedAt;

        void FeedStatus()
        {
            if (Time.unscaledTime < statusFeedAt) return;
            statusFeedAt = Time.unscaledTime + 0.25f;
            // the HUD's own feed keeps what the survival rules don't report (the torch); every id that Conditions
            // mirrors below becomes external, so the feed skips it
            StatusFeed.FromStats(gm.Stats);
            MirrorConditions();
        }

        bool healthHandedOver;

        /// <summary>Rework 2 bridge: the survival rules' Conditions (Scripts/Player/Conditions.cs) drive the status chips.
        /// Conditions reports health as "injured", so the feed's own "health" chip is cleared once to avoid two chips.</summary>
        void MirrorConditions()
        {
            if (!gm.Stats) return;
            if (!healthHandedOver) { StatusChips.Clear("health"); healthHandedOver = true; }
            StatusChips.BeginMirror();
            foreach (var c in Conditions.Active)
                StatusChips.Mirror(c.id, c.severity, c.label, c.tooltip, c.icon, c.positive, c.priority);
            StatusChips.EndMirror();
        }

        static void OnStatusChanged(StatusChips.Entry e)
        {
            // a rise in level gets a soft tick (research S2: sound as the second channel); dire levels a firmer one
            if (e.level <= 0 || e.positive || e.rise < 0) return;
            if (!GameManager.I || GameManager.I.InMenu) return;
            AudioFX.Play2D("ui_click", e.level >= 3 ? 0.5f : 0.25f, e.level >= 3 ? 0.8f : 1.1f);
        }

        public static Color StatusColor(StatusChips.Entry e)
        {
            if (e.positive) return UIStyles.Blue;
            return e.level >= 3 ? UIStyles.Red : e.level == 2 ? UIStyles.Accent : new Color(0.68f, 0.67f, 0.65f);
        }

        public static string StatusLevelWord(StatusChips.Entry e) => e.positive ? "" : e.level switch { 1 => "MILD", 2 => "MODERATE", 3 => "SEVERE", _ => "DIRE" };

        static readonly Texture2D[] chipFrames = new Texture2D[5];

        /// <summary>
        /// A chip's frame and pips for a level, white on clear (tinted when drawn), 80 px for a 40 px plate: a 2 px
        /// frame, and four pips of 14% x 7% of the plate along the bottom, the first `level` solid and the rest at
        /// 12% (they read as empty slots once tinted).
        /// </summary>
        static Texture2D ChipFrame(int level)
        {
            level = Mathf.Clamp(level, 1, 4);
            if (chipFrames[level]) return chipFrames[level];
            const int N = 80;
            const float s = N, t = 4f;
            float pw = Mathf.Round(s * 0.14f), ph = Mathf.Round(s * 0.07f), pg = Mathf.Round(s * 0.05f);
            float total = 4 * pw + 3 * pg, px0 = (s - total) * 0.5f, py0 = t + Mathf.Round(s * 0.07f);   // from the bottom
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    byte a = 0;
                    if (x < t || y < t || x >= N - t || y >= N - t) a = 255;
                    else if (y >= py0 && y < py0 + ph)
                    {
                        float lx = x - px0;
                        int pip = Mathf.FloorToInt(lx / (pw + pg));
                        if (lx >= 0 && pip < 4 && lx - pip * (pw + pg) < pw) a = (byte)(pip < level ? 255 : 31);
                    }
                    px[y * N + x] = new Color32(255, 255, 255, a);
                }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "ChipFrame" + level, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            chipFrames[level] = tex;
            return tex;
        }

        static Texture2D disc, discRing;
        static Texture2D Disc => disc ? disc : (disc = Circle(false));
        static Texture2D DiscRing => discRing ? discRing : (discRing = Circle(true));

        /// <summary>One status plate at r (square). shake: animate the change cue.</summary>
        public static void StatusChip(Rect r, StatusChips.Entry e, float alpha, bool shake = true)
        {
            if (e == null) return;
            float age = Time.unscaledTime - e.changedAt;
            if (shake && age < 0.6f && e.rise >= 0)
            {
                float k = 1f - age / 0.6f;
                r.x += Mathf.Sin(age * Mathf.PI * 2f * 5f) * 4f * k;
                float pop = age < 0.2f ? 1f + 0.15f * Mathf.Sin(age / 0.2f * Mathf.PI) : 1f;
                r = new Rect(r.center.x - r.width * pop * 0.5f, r.center.y - r.height * pop * 0.5f, r.width * pop, r.height * pop);
            }
            Color fc = StatusColor(e);
            float pulse = !e.positive && e.level >= 4 ? 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f)) : 1f;
            float s = r.width;
            if (e.positive)
            {
                UIStyles.Tex(r, Disc, new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.84f * alpha));
                UIStyles.Tex(new Rect(r.x - 1, r.y - 1, s + 2, s + 2), DiscRing, A(fc, alpha));
                UIStyles.Tex(new Rect(r.x, r.y, s, s), DiscRing, A(fc, alpha));
                float gs0 = s * 0.6f;
                UIStyles.Tex(new Rect(r.center.x - gs0 * 0.5f, r.center.y - gs0 * 0.5f, gs0, gs0), StatusChips.Icon(e.id), A(UIStyles.Text, alpha));
                return;
            }
            UIStyles.Rect(r, new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.84f * alpha));
            if (e.level >= 4) UIStyles.Rect(r, A(UIStyles.Red, 0.35f * alpha * pulse));
            // the frame and the 1-4 pips are one baked texture per level, tinted: one draw instead of eight (each
            // IMGUI draw costs; five chips used to take 1 ms of the HUD's frame)
            UIStyles.Tex(r, ChipFrame(e.level), A(fc, alpha * pulse));
            // glyph, a little above centre to leave room for the pips
            // 72% of the plate (70% beside trend chevrons): at least 21 px on a 1280 x 800 screen (plan UI3)
            float gs = e.trend != 0 ? s * 0.7f : s * 0.72f;
            float gx = e.trend != 0 ? r.x + s * 0.04f : r.center.x - gs * 0.5f;   // room for the trend chevrons
            UIStyles.Tex(new Rect(gx, r.y + s * 0.05f, gs, gs), StatusChips.Icon(e.id), A(UIStyles.Text, alpha));
            // trend: 1-3 small chevrons down the plate's right edge, pointing the way the stat moves (ink: direction
            // carries the meaning, research S7)
            int n = Mathf.Abs(e.trend);
            if (n > 0)
            {
                var chev = Glyphs.Get("chevron");
                float cw = Mathf.Round(s * 0.22f), ch = Mathf.Round(cw * 0.75f);
                for (int k = 0; k < n; k++)
                {
                    var cr = new Rect(r.xMax - cw - 2f, r.y + 3f + k * (ch * 0.62f), cw, ch);
                    UIStyles.TexUV(cr, chev, A(UIStyles.Text, alpha * 0.95f), e.trend < 0 ? new Rect(0.1f, 0.2f, 0.8f, 0.6f) : new Rect(0.1f, 0.8f, 0.8f, -0.6f));
                }
            }
        }

        /// <summary>The HUD strip: chips in a row from (x, y), newest change named beside it for 3 s.</summary>
        void DrawStatusStrip(float x, float y, float size, float alpha)
        {
            var list = StatusChips.Active;
            if (list.Count == 0 || alpha <= 0.01f) return;
            float gap = Mathf.Round(size * 0.15f);
            StatusChips.Entry fresh = null;
            // up to 8 a row; more rows stack upwards
            const int perRow = 8;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                StatusChip(new Rect(x + (i % perRow) * (size + gap), y - (i / perRow) * (size + gap), size, size), e, alpha);
                if (e.rise >= 0 && Time.unscaledTime - e.changedAt < 3f && (fresh == null || e.changedAt > fresh.changedAt)) fresh = e;
            }
            if (fresh == null || string.IsNullOrEmpty(fresh.label)) return;
            float age = Time.unscaledTime - fresh.changedAt;
            float a = alpha * Mathf.Clamp01(age / 0.15f) * Mathf.Clamp01((3f - age) / 0.5f);
            string name = fresh.label.ToUpperInvariant();
            float lx = x + Mathf.Min(list.Count, perRow) * (size + gap) + 6f;
            float tw = UIStyles.TrackedWidth(name, UIStyles.S, Wt.Bold, 1.6f);
            Color c = StatusColor(fresh);
            UIStyles.Rect(new Rect(lx, y + size * 0.5f - 13f, 3f, 26f), A(c, a));
            UIStyles.Tracked(new Rect(lx + 10f, y, tw + 6f, size), name, UIStyles.S, Wt.Bold, A(UIStyles.Text, a), 1.6f, TextAnchor.MiddleLeft);
        }

        // =====================================================================================
        // tooltip card: drawn last, over everything, near the mouse and clamped inside the screen
        string tipTitle, tipKind, tipRight, tipBody, tipFoot, tipWord;
        float tipCondition = -1f;
        readonly List<ItemInfo.Stat> tipStats = new List<ItemInfo.Stat>();
        Color tipKindColor;
        bool tipPending;
        object tipKey;
        float tipKeySince;

        void ClearTip() { tipPending = false; }

        /// <summary>Asks for a tooltip this frame (shown after the mouse rests on the same thing for 0.18 s).</summary>
        void Tip(object key, string title, string kind, string right, string body, string foot, Color kindColor, float condition = -1f, string word = null, List<ItemInfo.Stat> stats = null)
        {
            // value equality: a Rect key is boxed anew every frame
            if (!Equals(key, tipKey)) { tipKey = key; tipKeySince = Time.unscaledTime; }
            tipPending = true;
            tipTitle = title; tipKind = kind; tipRight = right; tipBody = body; tipFoot = foot; tipKindColor = kindColor;
            tipCondition = condition; tipWord = word;
            tipStats.Clear();
            if (stats != null) tipStats.AddRange(stats);
        }

        readonly List<ItemInfo.Stat> statScratch = new List<ItemInfo.Stat>();

        void ItemTip(ItemStack s, string foot, object key = null)
        {
            if (s == null || s.def == null) return;
            ItemInfo.Stats(s, statScratch);
            string right = ItemInfo.Kg(ItemInfo.Weight(s));
            bool wears = s.IsWeapon && s.Weapon.durabilityPerUse > 0f;
            Tip(key ?? s, s.DisplayName, ItemInfo.KindName(s.def), right, s.def.description, foot, UIStyles.Accent,
                wears ? s.durability : -1f, wears ? ItemInfo.ConditionWord(s.durability) : null, statScratch);
        }

        void DrawTip()
        {
            if (!tipPending) { tipKey = null; return; }
            if (Time.unscaledTime - tipKeySince < 0.18f) return;
            const float w = 380f, pad = 18f;
            float inner = w - 2 * pad;
            float h = pad + 34f;
            if (!string.IsNullOrEmpty(tipKind)) h += 24f;
            if (tipCondition >= 0f) h += 30f;
            float bodyH = UIStyles.BodyHeight(tipBody, 19, inner);
            if (bodyH > 0f) h += bodyH + 10f;
            int statRows = (tipStats.Count + 1) / 2;
            if (statRows > 0) h += 8f + statRows * 26f;
            if (!string.IsNullOrEmpty(tipFoot)) h += 34f;
            h += pad - 6f;

            var m = Event.current.mousePosition;
            float x = m.x + 24f, y = m.y + 24f;
            if (x + w > W - 12f) x = m.x - 24f - w;
            if (y + h > H - 12f) y = Mathf.Max(12f, H - 12f - h);
            var r = new Rect(x, y, w, h);
            UIStyles.Rect(new Rect(r.x + 3, r.y + 5, r.width, r.height), new Color(0, 0, 0, 0.45f));
            UIStyles.Rect(r, new Color(0.07f, 0.075f, 0.083f, 0.97f));
            UIStyles.Tiled(r, UIStyles.Grunge, new Color(0.5f, 0.46f, 0.4f, 0.06f), 0.9f);
            UIStyles.Outline(r, new Color(1, 1, 1, 0.16f));
            UIStyles.Rect(new Rect(r.x, r.y, r.width, 2), A(tipKindColor, 0.9f));

            float cy = r.y + pad - 4f;
            if (!string.IsNullOrEmpty(tipRight))
            {
                float rw = UIStyles.DigitsWidth(tipRight, UIStyles.S, Wt.SemiBold);
                UIStyles.Digits(new Rect(r.xMax - pad - rw, cy + 4f, rw, 26f), tipRight, UIStyles.S, Wt.SemiBold, UIStyles.Muted, TextAnchor.MiddleLeft, false);
                UIStyles.T(new Rect(r.x + pad, cy, inner - rw - 12f, 34f), tipTitle, UIStyles.L, Wt.Bold, UIStyles.Text, TextAnchor.MiddleLeft, false);
            }
            else UIStyles.T(new Rect(r.x + pad, cy, inner, 34f), tipTitle, UIStyles.L, Wt.Bold, UIStyles.Text, TextAnchor.MiddleLeft, false);
            cy += 34f;
            if (!string.IsNullOrEmpty(tipKind))
            {
                UIStyles.Tracked(new Rect(r.x + pad, cy, inner, 20f), tipKind, UIStyles.XS, Wt.Bold, tipKindColor, 1.6f, TextAnchor.MiddleLeft, false);
                cy += 24f;
            }
            if (tipCondition >= 0f)
            {
                Color cc = tipCondition < 0.1f ? UIStyles.Red : tipCondition < 0.5f ? UIStyles.Accent : UIStyles.Text;
                string pct = Mathf.CeilToInt(Mathf.Clamp01(tipCondition) * 100f) + "%";
                UIStyles.T(new Rect(r.x + pad, cy, 200f, 22f), (tipWord ?? "").ToUpperInvariant(), UIStyles.S, Wt.Bold, cc, TextAnchor.MiddleLeft, false);
                UIStyles.Digits(new Rect(r.x + pad, cy, inner, 22f), pct, UIStyles.S, Wt.SemiBold, UIStyles.Muted, TextAnchor.MiddleRight, false);
                UIStyles.SegBar(new Rect(r.x + pad, cy + 24f, inner, 3f), tipCondition, 20, 2f, cc, new Color(1, 1, 1, 0.1f));
                cy += 30f;
            }
            if (bodyH > 0f)
            {
                cy += 4f;
                UIStyles.Body(new Rect(r.x + pad, cy, inner, bodyH), tipBody, 19, A(UIStyles.Text, 0.78f));
                cy += bodyH + 6f;
            }
            if (statRows > 0)
            {
                cy += 6f;
                UIStyles.Rect(new Rect(r.x + pad, cy - 4f, inner, 1f), new Color(1, 1, 1, 0.08f));
                float colW = inner * 0.5f;
                for (int i = 0; i < tipStats.Count; i++)
                {
                    var st = tipStats[i];
                    float sx = r.x + pad + (i % 2) * colW, sy = cy + (i / 2) * 26f;
                    UIStyles.Semi(new Rect(sx, sy, colW * 0.46f, 24f), st.label, 18, Wt.Medium, UIStyles.Faint, TextAnchor.MiddleLeft, false);
                    Color vc = st.good ? UIStyles.Green : st.bad ? UIStyles.Red : UIStyles.Text;
                    UIStyles.T(new Rect(sx + colW * 0.48f, sy, colW * 0.52f - 6f, 24f), st.value, UIStyles.S, Wt.SemiBold, vc, TextAnchor.MiddleLeft, false);
                }
                cy += statRows * 26f;
            }
            if (!string.IsNullOrEmpty(tipFoot))
            {
                cy += 8f;
                UIStyles.Rect(new Rect(r.x + pad, cy, inner, 1f), new Color(1, 1, 1, 0.08f));
                UIStyles.Tracked(new Rect(r.x + pad, cy + 6f, inner, 20f), tipFoot, UIStyles.XS - 1, Wt.Bold, UIStyles.Faint, 1.2f, TextAnchor.MiddleLeft, false);
            }
        }
    }
}
