using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// All UI, drawn in immediate mode on a 1080p reference canvas:
    /// HUD (vitals, hotbar, weapon readout, compass + clock, prompts, toasts), inventory with item / crafting /
    /// mastery / storage tabs, title screen, settings, pause, death and help screens.
    /// Layout rules: 48 px side margins, 40 px bottom margin, 8 px grid, one accent colour (amber), red only for danger.
    /// </summary>
    public partial class HUD : MonoBehaviour
    {
        const float RefHeight = 1080f;
        const float Side = 48f, Bottom = 40f;
        const float Tile = 72f, Gap = 8f;

        GameManager gm;
        float W, H;
        int selected = -1;
        enum Tab { Item, Crafting, Mastery, Skills }
        Tab tab = Tab.Item;
        Vector2 masteryScroll, craftScroll;
        RecipeDefinition selectedRecipe;
        float fpsAccum; int fpsFrames; float fps;
        Texture2D portrait;
        int lastAmmo = -1; float ammoFlash, lastReloadEnd;
        bool wasReloading;

        ItemStack hovered;

        // title screen
        Camera menuCam;
        AudioSource menuMusic;
        float menuTime;
        bool showCredits;

        public int SelectedSlot { get => selected; set => selected = value; }
        public bool MasteryTab { get => tab == Tab.Mastery; set => tab = value ? Tab.Mastery : Tab.Item; }

        void Update()
        {
            fpsAccum += Time.unscaledDeltaTime;
            fpsFrames++;
            if (fpsAccum >= 0.5f) { fps = fpsFrames / fpsAccum; fpsAccum = 0; fpsFrames = 0; }
            gm = GameManager.I;
            if (gm) UpdateMenuCamera();
        }

        static string FormatTime(float s)
        {
            int t = Mathf.FloorToInt(s);
            return t >= 3600 ? $"{t / 3600}:{t / 60 % 60:00}:{t % 60:00}" : $"{t / 60:00}:{t % 60:00}";
        }

        static float Fade(float age, float duration, float fadeIn = 0.15f, float fadeOut = 0.6f)
        {
            if (age < 0 || age > duration) return 0f;
            return Mathf.Min(Mathf.Clamp01(age / fadeIn), Mathf.Clamp01((duration - age) / fadeOut));
        }

        static Color A(Color c, float a) => UIStyles.A(c, a);
        Texture2D Icon(string id) => gm.database ? gm.database.Get(id)?.icon : null;

        // =====================================================================================
        void OnGUI()
        {
            gm = GameManager.I;
            if (!gm || !gm.Player || !gm.Stats) return;
            if (!portrait) portrait = Resources.Load<Texture2D>("UI/Portrait");
            float scale = Screen.height / RefHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            W = Screen.width / scale;
            H = RefHeight;

            if (gm.InMenu) { DrawTitleScreen(); if (gm.ShowSettings) DrawSettings(); return; }

            DrawDamageOverlay();
            if (gm.Stats.IsDead) { DrawDeath(); return; }

            // the inventory covers the whole screen, so the in-game HUD stays out of it (it showed through before)
            if (!gm.InventoryOpen)
            {
                DrawCompass();
                DrawRegion();
                DrawCrosshair();
                DrawInteraction();
                DrawPlacement();
                DrawVitals();
                DrawHotbar();
                DrawWeaponPanel();
                DrawVehicle();
            }
            DrawEvent();
            DrawCraftingProgress();
            DrawNotes();
            if (gm.ShowFps) UIStyles.T(new Rect(W - Side - 300, 12, 300, 20), $"{fps:0} FPS   ·   {Zombie.All.Count} ZOMBIES", UIStyles.XS, Wt.SemiBold, UIStyles.Muted, TextAnchor.UpperRight);
            if (gm.Stats.GodMode) UIStyles.T(new Rect(Side, 12, 300, 20), "GOD MODE", UIStyles.XS, Wt.Bold, UIStyles.Accent);

            if (gm.InventoryOpen) DrawInventory();
            if (gm.ShowHelp) DrawHelp();
            if (gm.Paused) DrawPause();
            if (gm.ShowSettings) DrawSettings();
        }

        // =====================================================================================
        // overlays
        void DrawDamageOverlay()
        {
            var s = gm.Stats;
            float low = s.health < 35f && !s.IsDead ? (0.6f + 0.4f * Mathf.Sin(Time.time * 4f)) * (1f - s.health / 35f) : 0f;
            float a = Mathf.Clamp01(s.HurtFlash * 0.8f + low * 0.7f);
            if (a > 0.01f) UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0.6f, 0.02f, 0.02f, a));
            if (s.bleeding && !s.IsDead)
                UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0.45f, 0f, 0f, 0.18f + 0.08f * Mathf.Sin(Time.time * 3f)));
        }

        void DrawCompass()
        {
            float cw = 520f, cx = (W - cw) * 0.5f, cy = 18f;
            UIStyles.Tex(new Rect(cx - 60, cy - 10, cw + 120, 64), UIStyles.Radial, new Color(0, 0, 0, 0.35f));
            float yaw = gm.Player.transform.eulerAngles.y;
            for (int d = 0; d < 360; d += 15)
            {
                float delta = Mathf.DeltaAngle(yaw, d);
                if (Mathf.Abs(delta) > 80f) continue;
                float x = cx + cw * 0.5f + delta / 80f * cw * 0.5f;
                float alpha = 1f - Mathf.Abs(delta) / 80f;
                string label = d == 0 ? "N" : d == 90 ? "E" : d == 180 ? "S" : d == 270 ? "W" : d % 45 == 0 ? (d == 45 ? "NE" : d == 135 ? "SE" : d == 225 ? "SW" : "NW") : null;
                if (label != null) UIStyles.T(new Rect(x - 20, cy, 40, 22), label, label.Length == 1 ? UIStyles.M : UIStyles.S, Wt.SemiBold, A(label.Length == 1 ? UIStyles.Text : UIStyles.Muted, alpha), TextAnchor.MiddleCenter);
                else UIStyles.Rect(new Rect(x - 0.5f, cy + 7, 1, 8), A(UIStyles.Faint, alpha));
            }
            UIStyles.Rect(new Rect(cx + cw * 0.5f - 1, cy + 24, 2, 6), UIStyles.Accent);
            // clock under the compass: day number and time, blue tint at night
            var dn = DayNightCycle.I;
            if (dn)
            {
                bool night = dn.IsNight;
                string clock = dn.ClockText() + (night ? "   ·   NIGHT" : "");
                UIStyles.T(new Rect(0, cy + 32, W, 20), clock, UIStyles.S, Wt.SemiBold, night ? UIStyles.Blue : UIStyles.Muted, TextAnchor.UpperCenter);
                var dir = ZombieDirector.I;
                if (dir)
                {
                    // the next horde night: quiet a few days out, red on the day
                    string hs = dir.HordeStatus;
                    bool soon = dir.HordeNightActive || hs.EndsWith("TONIGHT");
                    UIStyles.T(new Rect(0, cy + 52, W, 18), hs, UIStyles.XS, Wt.Bold, soon ? A(UIStyles.Red, 0.75f + 0.25f * Mathf.Sin(Time.time * 4f)) : UIStyles.Faint, TextAnchor.UpperCenter);
                }
                DrawBossBar(cy + 76);
            }
        }

        /// <summary>The horde-night boss's health, while it is alive and near.</summary>
        void DrawBossBar(float y)
        {
            var b = Zombie.Boss;
            if (!b || b.IsDead || !gm.Player || Vector3.Distance(b.transform.position, gm.Player.transform.position) > 140f) return;
            float w = 560f, x = (W - w) * 0.5f;
            UIStyles.T(new Rect(0, y, W, 22), b.bossName, UIStyles.M, Wt.Bold, UIStyles.Red, TextAnchor.UpperCenter);
            UIStyles.Rect(new Rect(x - 2, y + 26, w + 4, 12), new Color(0, 0, 0, 0.55f));
            UIStyles.Bar(new Rect(x, y + 28, w, 8), Mathf.Clamp01(b.health / Mathf.Max(1f, b.maxHealth)), new Color(0.85f, 0.1f, 0.08f), new Color(1, 1, 1, 0.08f));
        }

        void DrawRegion()
        {
            float age = Time.time - gm.RegionChangedTime;
            float a = Fade(age, 4.5f, 0.5f, 1.2f);
            if (a <= 0f || string.IsNullOrEmpty(gm.CurrentRegion)) return;
            UIStyles.T(new Rect(0, 120, W, 40), gm.CurrentRegion.ToUpperInvariant(), UIStyles.XL, Wt.Bold, A(UIStyles.Text, a), TextAnchor.MiddleCenter);
            UIStyles.Rect(new Rect(W * 0.5f - 60, 164, 120, 2), A(UIStyles.Accent, a));
            UIStyles.T(new Rect(0, 170, W, 20), GameInfo.Subtitle, UIStyles.XS, Wt.SemiBold, A(UIStyles.Muted, a), TextAnchor.UpperCenter);
        }

        /// <summary>Director announcements: night falls, dawn, a horde is coming.</summary>
        void DrawEvent()
        {
            var d = ZombieDirector.I;
            if (!d || string.IsNullOrEmpty(d.LastEvent)) return;
            float a = Fade(Time.time - d.LastEventTime, 4f, 0.3f, 1f);
            if (a <= 0f) return;
            bool danger = d.LastEvent.Contains("HORDE") || d.LastEvent.Contains("NIGHT");
            UIStyles.Tex(new Rect(W * 0.5f - 420, 210, 840, 70), UIStyles.Radial, new Color(0, 0, 0, 0.45f * a));
            UIStyles.T(new Rect(0, 222, W, 44), d.LastEvent, UIStyles.L + 4, Wt.Bold, A(danger ? UIStyles.Red : UIStyles.Accent, a), TextAnchor.MiddleCenter);
        }

        void DrawCrosshair()
        {
            var wh = gm.Weapons;
            var w = wh.Current;
            float cx = W * 0.5f, cy = H * 0.5f;
            if (w.IsFirearm)
            {
                float a = 1f - Mathf.Clamp01((wh.AimT - 0.4f) / 0.4f);
                if (a > 0.01f)
                {
                    float fov = gm.Player.cam ? gm.Player.cam.fieldOfView : 60f;
                    float r = Mathf.Tan(wh.CurrentSpread * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * (H * 0.5f);
                    r = Mathf.Clamp(r, 4f, 160f);
                    Color c = A(Color.white, a * 0.92f), sh = A(Color.black, a * 0.55f);
                    float len = 9f, th = 2f;
                    void Line(Rect rr) { UIStyles.Rect(new Rect(rr.x + 1, rr.y + 1, rr.width, rr.height), sh); UIStyles.Rect(rr, c); }
                    Line(new Rect(cx - th / 2, cy - r - len, th, len));
                    Line(new Rect(cx - th / 2, cy + r, th, len));
                    Line(new Rect(cx - r - len, cy - th / 2, len, th));
                    Line(new Rect(cx + r, cy - th / 2, len, th));
                }
                // empty magazine: tell the player what to do
                var s = wh.EquippedStack;
                if (s != null && s.IsFirearm && s.ammo == 0 && !wh.IsReloading)
                    UIStyles.T(new Rect(0, cy + 34, W, 20), "RELOAD  [R]", UIStyles.S, Wt.Bold, A(UIStyles.Red, 0.75f + 0.25f * Mathf.Sin(Time.time * 6f)), TextAnchor.UpperCenter);
                if (wh.IsJammed)
                    UIStyles.T(new Rect(0, cy + 34, W, 20), "JAMMED  ·  PRESS [R] TO CLEAR", UIStyles.S, Wt.Bold, UIStyles.Red, TextAnchor.UpperCenter);
            }
            else UIStyles.Tex(new Rect(cx - 3, cy - 3, 6, 6), UIStyles.Radial, new Color(1, 1, 1, 0.9f));

            // hit marker, Call of Duty style: four short diagonal ticks tight around the centre that punch out on
            // every hit; bigger and red on a kill, a little bigger on a headshot (fourth playtest: closer, cleaner)
            float hitAge = Time.time - wh.LastHitTime;
            bool kill = wh.LastHitKill, head = wh.LastHitHead;
            float life = kill ? 0.45f : 0.24f;
            if (hitAge < life)
            {
                if (!hitCore) BuildHitMarker();
                float t = hitAge / life;
                float a = 1f - t * t * t;                                   // holds, then fades quickly
                float pop = 1f + (kill ? 0.4f : 0.25f) * Mathf.Exp(-hitAge * 30f);
                float size = HitTexUnits * pop * (kill ? 1.3f : head ? 1.12f : 1f);
                var r = new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size);
                Color c = kill ? new Color(0.95f, 0.12f, 0.1f, a) : head ? new Color(1f, 0.86f, 0.35f, a) : new Color(1f, 1f, 1f, a);
                UIStyles.Tex(r, hitEdge, new Color(0f, 0f, 0f, a * 0.6f));
                UIStyles.Tex(r, hitCore, c);
            }
        }

        static Texture2D hitCore, hitEdge;
        const float HitTexUnits = 36f;   // the hit marker texture spans this many HUD units at normal size

        /// <summary>
        /// Anti-aliased hit marker: four diagonal ticks around a small gap, drawn once into a texture (plus a wider
        /// copy for the dark outline). The rotated rectangles used before came out jagged.
        /// </summary>
        static void BuildHitMarker()
        {
            const int N = 128;
            float px = N / HitTexUnits;                       // texture pixels per HUD unit
            const float gap = 4.5f, len = 8f, half = 1.05f, edge = 1.1f;
            var core = new Color32[N * N];
            var outline = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                var p = new Vector2(x + 0.5f - N * 0.5f, y + 0.5f - N * 0.5f) / px;
                float d = float.MaxValue;
                for (int i = 0; i < 4; i++)
                {
                    var dir = new Vector2(i % 2 == 0 ? 1f : -1f, i < 2 ? 1f : -1f).normalized;
                    Vector2 a = dir * gap, b = dir * (gap + len), ab = b - a;
                    float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                    d = Mathf.Min(d, (p - (a + ab * k)).magnitude);
                }
                byte ac = (byte)(255f * Mathf.Clamp01((half - d) * px + 0.5f));
                byte ae = (byte)(255f * Mathf.Clamp01((half + edge - d) * px + 0.5f));
                core[y * N + x] = new Color32(255, 255, 255, ac);
                outline[y * N + x] = new Color32(255, 255, 255, ae);
            }
            Texture2D Make(Color32[] px32)
            {
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
                tex.SetPixels32(px32);
                tex.Apply(true, true);
                return tex;
            }
            hitCore = Make(core);
            hitEdge = Make(outline);
        }

        void DrawInteraction()
        {
            var it = gm.Interactor;
            if (it == null || string.IsNullOrEmpty(it.Prompt)) return;
            // prompts look like "[E] Open Fridge" / "Hold [E] Search Car Trunk": draw the key as a key cap
            string p = it.Prompt;
            bool hold = p.StartsWith("Hold ");
            string action = p.Replace("Hold ", "").Replace("[E] ", "").Replace("[E]", "");
            bool can = it.Target != null && it.Target.CanInteract;
            var size = UIStyles.Measure(action.ToUpperInvariant(), UIStyles.M, Wt.SemiBold);
            float w = 30 + 10 + size.x, x = (W - w) * 0.5f, y = H * 0.5f + 56f;
            UIStyles.Tex(new Rect(x - 40, y - 10, w + 80, 46), UIStyles.Radial, new Color(0, 0, 0, 0.45f));
            UIStyles.KeyCap(new Rect(x, y, 26, 26), "E");
            UIStyles.T(new Rect(x + 36, y, size.x + 10, 26), action.ToUpperInvariant(), UIStyles.M, Wt.SemiBold, can ? UIStyles.Text : UIStyles.Faint, TextAnchor.MiddleLeft);
            if (hold)
            {
                UIStyles.T(new Rect(x - 70, y, 64, 26), "HOLD", UIStyles.XS, Wt.Bold, UIStyles.Muted, TextAnchor.MiddleRight);
                UIStyles.Bar(new Rect(x, y + 32, w, 3), it.HoldProgress, UIStyles.Accent, new Color(1, 1, 1, 0.15f));
            }
        }

        void DrawPlacement()
        {
            var pc = PlacementController.I;
            if (!PlacementController.Active || pc == null) return;
            float y = H - Bottom - Tile - 64;
            UIStyles.T(new Rect(0, y, W, 24), $"PLACING {pc.ItemName.ToUpperInvariant()}", UIStyles.M, Wt.Bold, pc.Valid ? UIStyles.Text : UIStyles.Red, TextAnchor.UpperCenter);
            UIStyles.T(new Rect(0, y + 24, W, 20), pc.Valid ? "LEFT CLICK  PLACE    ·    WHEEL  ROTATE    ·    RIGHT CLICK  CANCEL" : "NO ROOM HERE  ·  FIND FLAT, OPEN GROUND", UIStyles.XS, Wt.SemiBold, UIStyles.Muted, TextAnchor.UpperCenter);
        }

        // =====================================================================================
        // vitals (bottom-left): portrait, health, food / water / stamina
        void DrawVitals()
        {
            var s = gm.Stats;
            float x = Side, y = H - Bottom - 84;
            UIStyles.Shade(new Rect(0, y - 40, 470, 84 + Bottom + 40), 0.5f, false);

            var pr = new Rect(x, y, 84, 84);
            UIStyles.Panel(pr, new Color(0.1f, 0.1f, 0.11f, 0.85f));
            if (portrait) UIStyles.Tex(new Rect(pr.x + 2, pr.y + 2, pr.width - 4, pr.height - 4), portrait, Color.white, ScaleMode.ScaleAndCrop);
            if (s.HurtFlash > 0.01f) UIStyles.Panel(pr, new Color(0.8f, 0f, 0f, s.HurtFlash * 0.5f));
            UIStyles.Outline(pr, UIStyles.Hairline);

            float hp01 = s.health / s.maxHealth;
            Color hc = hp01 > 0.6f ? UIStyles.Text : hp01 > 0.3f ? UIStyles.Accent : UIStyles.Red;
            float bx = pr.xMax + 16;
            UIStyles.T(new Rect(bx, y - 6, 90, 50), $"{s.health:0}", UIStyles.XXL - 4, Wt.Bold, hc);
            float numW = UIStyles.Measure($"{s.health:0}", UIStyles.XXL - 4, Wt.Bold).x;
            string status = s.bleeding ? "BLEEDING" : "HEALTH";
            UIStyles.T(new Rect(bx + numW + 8, y + 22, 120, 16), status, UIStyles.XS, Wt.Bold, s.bleeding ? A(UIStyles.Red, 0.6f + 0.4f * Mathf.Sin(Time.time * 6f)) : UIStyles.Faint);
            if (Flashlight.I && Flashlight.I.On) UIStyles.T(new Rect(bx + 190, y + 22, 100, 16), "TORCH", UIStyles.XS, Wt.Bold, UIStyles.Accent);
            UIStyles.Bar(new Rect(bx, y + 44, 264, 6), hp01, hc, new Color(1, 1, 1, 0.12f));

            void Mini(int i, string iconId, float v, Color c, bool warn)
            {
                float mx = bx + i * 92, my = y + 62;
                var ic = Icon(iconId);
                if (ic) UIStyles.Tex(new Rect(mx, my - 3, 20, 20), ic, Color.white, ScaleMode.ScaleToFit);
                Color col = warn ? A(UIStyles.Red, 0.6f + 0.4f * Mathf.Sin(Time.time * 5f)) : c;
                UIStyles.Bar(new Rect(mx + 24, my + 5, 60, 4), v / 100f, col, new Color(1, 1, 1, 0.12f));
            }
            Mini(0, "canned_beans", s.hunger, new Color(0.9f, 0.62f, 0.3f), s.hunger < 15f);
            Mini(1, "water_bottle", s.thirst, UIStyles.Blue, s.thirst < 15f);
            Mini(2, "energy_drink", s.stamina / s.maxStamina * 100f, new Color(0.85f, 0.82f, 0.45f), false);
        }

        // =====================================================================================
        // hotbar + item tiles
        void DrawTile(Rect r, ItemStack s, int hotkey, bool equipped, bool selectedTile, bool dim = false)
        {
            bool hover = r.Contains(Event.current.mousePosition) && gm.InventoryOpen;
            UIStyles.Panel(r, hover ? new Color(1f, 1f, 1f, 0.12f) : new Color(0.05f, 0.055f, 0.06f, 0.62f), true);
            UIStyles.Outline(r, equipped ? A(UIStyles.Accent, 0.8f) : selectedTile ? A(UIStyles.Text, 0.6f) : UIStyles.Hairline);
            if (equipped) UIStyles.Rect(new Rect(r.x, r.yMax - 3, r.width, 3), UIStyles.Accent);
            if (hotkey > 0) UIStyles.T(new Rect(r.x + 6, r.y + 3, 20, 16), hotkey.ToString(), UIStyles.XS, Wt.Bold, equipped ? UIStyles.Accent : UIStyles.Faint, TextAnchor.UpperLeft, false);
            if (s == null || s.def == null) return;
            if (hover) hovered = s;
            var inner = new Rect(r.x + 7, r.y + 9, r.width - 14, r.height - 20);
            if (s.def.icon) UIStyles.Tex(inner, s.def.icon, dim ? new Color(1, 1, 1, 0.45f) : Color.white, ScaleMode.ScaleToFit);
            else UIStyles.T(new Rect(r.x + 4, r.y + 12, r.width - 8, r.height - 30), s.DisplayName, UIStyles.XS, Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleCenter);
            if (s.IsWeapon)
            {
                if (s.IsFirearm) UIStyles.T(new Rect(r.x + 4, r.yMax - 19, r.width - 8, 16), $"{s.ammo}", UIStyles.XS + 1, Wt.Bold, s.ammo == 0 ? UIStyles.Red : UIStyles.Text, TextAnchor.UpperRight);
                if (s.durability < 0.5f)
                    UIStyles.Rect(new Rect(r.x + 4, r.yMax - 6, (r.width - 8) * s.durability, 2), s.durability < 0.1f ? UIStyles.Red : UIStyles.Accent);
                int lvl = gm.Mastery.GetLevel(s.Weapon);
                if (lvl > 1) UIStyles.T(new Rect(r.xMax - 34, r.y + 3, 30, 16), $"M{lvl}", UIStyles.XS, Wt.Bold, gm.Mastery.CanModify(s.Weapon) ? UIStyles.Accent : UIStyles.Faint, TextAnchor.UpperRight, false);
            }
            else if (s.amount > 1)
                UIStyles.T(new Rect(r.x + 4, r.yMax - 19, r.width - 8, 16), "x" + s.amount, UIStyles.XS + 1, Wt.Bold, UIStyles.Text, TextAnchor.UpperRight);
        }

        void DrawHotbar()
        {
            var inv = gm.Inventory;
            const float t = 64f;
            float total = Inventory.HotbarSize * t + (Inventory.HotbarSize - 1) * Gap;
            float x0 = (W - total) * 0.5f, y = H - Bottom - t;
            for (int i = 0; i < Inventory.HotbarSize; i++)
                DrawTile(new Rect(x0 + i * (t + Gap), y, t, t), inv.Get(i), i + 1, gm.Weapons.EquippedSlot == i, false);
        }

        // =====================================================================================
        // weapon readout (bottom-right): name, silhouette, big ammo count, reserve, state colours
        void DrawWeaponPanel()
        {
            var wh = gm.Weapons;
            var w = wh.Current;
            var s = wh.EquippedStack;
            float right = W - Side, bottom = H - Bottom;
            UIStyles.Shade(new Rect(W - 520, bottom - 120, 520, 120 + Bottom), 0.55f, true);

            // reload finished / ammo changed: little flash
            if (wasReloading && !wh.IsReloading) ammoFlash = Time.time;
            wasReloading = wh.IsReloading;

            string name = (s != null ? s.DisplayName : w.displayName).ToUpperInvariant();
            string sub = w.IsFirearm ? (w.ammo ? w.ammo.caliber : "") : "MELEE";
            string mode = w.IsMelee ? "" : w.pellets > 1 ? "PUMP" : w.automatic ? "AUTO" : "SEMI";

            // line 1: name · calibre · mode
            float lineY = bottom - 104;
            var nameSize = UIStyles.Measure(name, UIStyles.M, Wt.SemiBold);
            var subSize = UIStyles.Measure(sub, UIStyles.S, Wt.Medium);
            float modeW = mode.Length > 0 ? UIStyles.Measure(mode, UIStyles.XS, Wt.Bold).x + 14 : 0;
            float lx = right - nameSize.x - 12 - subSize.x - (modeW > 0 ? modeW + 10 : 0);
            UIStyles.T(new Rect(lx, lineY, nameSize.x + 4, 24), name, UIStyles.M, Wt.SemiBold, A(UIStyles.Text, 0.85f));
            UIStyles.T(new Rect(lx + nameSize.x + 12, lineY + 3, subSize.x + 4, 20), sub, UIStyles.S, Wt.Medium, UIStyles.Faint);
            if (modeW > 0)
            {
                var mr = new Rect(right - modeW, lineY + 3, modeW, 18);
                UIStyles.Outline(mr, A(UIStyles.Text, 0.35f));
                UIStyles.T(mr, mode, UIStyles.XS, Wt.Bold, UIStyles.Muted, TextAnchor.MiddleCenter, false);
            }

            // line 2: silhouette + numbers
            float numY = bottom - 76;
            var sil = s != null && s.def.silhouette ? s.def.silhouette : w.silhouette;
            if (w.IsFirearm && s != null)
            {
                int reserve = w.ammo ? gm.Inventory.Count(w.ammo) : 0;
                float lowFrac = s.ammo / (float)Mathf.Max(1, s.MagSize);
                Color ac = s.ammo == 0 ? UIStyles.Red : lowFrac <= 0.25f ? A(UIStyles.Accent, 0.75f + 0.25f * Mathf.Sin(Time.time * 6.28f)) : UIStyles.Text;
                if (wh.IsReloading) ac = A(UIStyles.Text, 0.4f);
                float flash = Mathf.Clamp01(1f - (Time.time - ammoFlash) / 0.15f);
                int big = Mathf.RoundToInt(UIStyles.XXL * (1f + flash * 0.15f));
                string reserveText = $"/ {reserve}";
                var resSize = UIStyles.Measure(reserveText, 22, Wt.Medium);
                var resRect = new Rect(right - resSize.x - 2, numY + 22, resSize.x + 4, 28);
                UIStyles.T(resRect, reserveText, 22, Wt.Medium, reserve == 0 ? A(UIStyles.Red, 0.8f) : UIStyles.Faint);
                var numRect = new Rect(resRect.x - 8 - 96, numY - 4, 96, 56);
                UIStyles.T(numRect, s.ammo.ToString(), big, Wt.Bold, ac, TextAnchor.MiddleRight);
                if (sil) UIStyles.Tex(new Rect(numRect.x - 16 - 120, numY + 4, 120, 40), sil, A(UIStyles.Text, 0.85f), ScaleMode.ScaleToFit);
                // reload progress, or the weapon's condition, under the numbers
                if (wh.IsReloading) UIStyles.Bar(new Rect(numRect.x - 136, numY + 54, right - numRect.x + 136, 2), wh.ReloadProgress, UIStyles.Accent, new Color(1, 1, 1, 0.12f));
                else DrawCondition(new Rect(numRect.x - 136, numY + 52, 200, 16), s, false);
            }
            else
            {
                if (sil) UIStyles.Tex(new Rect(right - 160, numY, 160, 48), sil, A(UIStyles.Text, 0.85f), ScaleMode.ScaleToFit);
                if (s != null && w.durabilityPerUse > 0f) DrawCondition(new Rect(right - 200, numY + 52, 200, 16), s, true);
            }
            // tiny mastery tag: the full breakdown lives in the inventory
            int lvl = gm.Mastery.GetLevel(w);
            gm.Mastery.GetProgress(w, out _, out int into, out int need);
            UIStyles.T(new Rect(right - 200, bottom - 132, 200, 18), $"MASTERY {lvl}", UIStyles.XS, Wt.Bold, gm.Mastery.IsMaster(w) ? UIStyles.Gold : UIStyles.Faint, TextAnchor.UpperRight);
            UIStyles.Bar(new Rect(right - 90, bottom - 114, 90, 2), need > 0 ? into / (float)need : 1f, A(UIStyles.Gold, 0.8f), new Color(1, 1, 1, 0.1f));
        }

        /// <summary>The held weapon's condition: a bar and a percentage, green to red, "BROKEN" at zero.</summary>
        void DrawCondition(Rect r, ItemStack s, bool alignRight)
        {
            float d = Mathf.Clamp01(s.durability);
            Color c = s.IsBroken ? UIStyles.Red : d < 0.25f ? A(UIStyles.Red, 0.7f + 0.3f * Mathf.Sin(Time.time * 6f)) : d < 0.6f ? UIStyles.Accent : UIStyles.Green;
            string label = s.IsBroken ? "BROKEN  ·  REPAIR IT" : $"CONDITION {Mathf.CeilToInt(d * 100f)}%";
            float bw = 70f;
            var bar = alignRight ? new Rect(r.xMax - bw, r.y + 6, bw, 4) : new Rect(r.x, r.y + 6, bw, 4);
            UIStyles.Bar(bar, d, c, new Color(1, 1, 1, 0.12f));
            var tr = alignRight ? new Rect(r.x, r.y, r.width - bw - 8, r.height) : new Rect(r.x + bw + 8, r.y, r.width - bw - 8, r.height);
            UIStyles.T(tr, label, UIStyles.XS, Wt.Bold, c, alignRight ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
        }

        void DrawCraftingProgress()
        {
            var cs = CraftingSystem.I;
            if (!cs || !cs.Active) return;
            float w = 280, x = (W - w) * 0.5f, y = H - Bottom - 64 - 40;
            UIStyles.T(new Rect(x, y, w, 18), $"CRAFTING  {cs.Active.DisplayName.ToUpperInvariant()}", UIStyles.XS, Wt.Bold, UIStyles.Muted, TextAnchor.UpperCenter);
            UIStyles.Bar(new Rect(x, y + 20, w, 3), cs.Progress, UIStyles.Accent, new Color(1, 1, 1, 0.15f));
        }

        // ------------------------------------------------------------------ the car's gauges (UI003)
        // Fifth playtest: "the car UI looks like shit, make a proper speedometer". An instrument cluster in place of the
        // bars: a speedometer (mph: this is Wales) and a rev counter with its redline, needles with a little weight, the
        // gear between them, fuel and engine condition, warning lights. In the cockpit view (VEH005) the car's own dials
        // carry all of it, and only the key hints and the alarms stay on screen.
        float gSpeed, gSpeedVel, gRpm, gRpmVel;
        static Texture2D gaugeDisc, gaugeRing;
        public const float GaugeSweep = 130f;                     // degrees either side of twelve o'clock

        static Texture2D Circle(bool ring)
        {
            const int N = 256;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N * 0.5f, N * 0.5f)) / (N * 0.5f);
                    float a = Mathf.Clamp01((1f - d) * N * 0.5f);                 // a smooth outer edge
                    if (ring) a *= Mathf.Clamp01((d - 0.955f) * N * 0.5f);         // a thin band at the rim
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        void DrawVehicle()
        {
            var v = Vehicle.Driven;
            if (!v) return;
            if (Event.current.type == EventType.Repaint)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                gSpeed = Mathf.SmoothDamp(gSpeed, v.Velocity.magnitude * 2.237f, ref gSpeedVel, 0.12f, Mathf.Infinity, dt);
                gRpm = Mathf.SmoothDamp(gRpm, v.Rpm, ref gRpmVel, 0.06f, Mathf.Infinity, dt);
            }
            string keys = v.automatic ? "W GAS  ·  S BRAKE  ·  SPACE HANDBRAKE  ·  E OUT"
                : "W GAS  ·  S BRAKE  ·  C CLUTCH  ·  SHIFT UP  ·  CTRL DOWN  ·  SPACE HANDBRAKE  ·  R START  ·  E OUT";
            if (v.Cockpit) keys += "  ·  V VIEW";
            float cx = W * 0.5f, baseY = H - Bottom;
            if (v.Stalled) UIStyles.T(new Rect(cx - 220, baseY - 270, 440, 30), "STALLED  ·  CLUTCH (C) + R", UIStyles.L, Wt.Bold, UIStyles.Red, TextAnchor.UpperCenter);
            if (v.Drifting) UIStyles.T(new Rect(cx - 220, baseY - 238, 440, 26), $"DRIFT  {Mathf.Abs(v.SlipAngle):0}°", UIStyles.M, Wt.Bold, A(UIStyles.Accent, 0.75f + 0.25f * Mathf.Sin(Time.time * 10f)), TextAnchor.UpperCenter);
            UIStyles.T(new Rect(cx - 420, baseY - 14, 840, 16), keys, UIStyles.XS, Wt.SemiBold, UIStyles.Faint, TextAnchor.UpperCenter);
            if (v.InCockpit) return;

            if (!gaugeDisc) { gaugeDisc = Circle(false); gaugeRing = Circle(true); }
            const float R = 88f;
            float cy = baseY - 30f - R;
            var speedC = new Vector2(cx - R - 78f, cy);
            var revC = new Vector2(cx + R + 78f, cy);
            Dial(speedC, R, gSpeed / 160f, 8, 2, new[] { "0", "20", "40", "60", "80", "100", "120", "140", "160" }, 2f, "MPH", $"{gSpeed:0}");
            Dial(revC, R, gRpm / 8000f, 8, 2, new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8" }, v.redline / 8000f, "x1000 RPM", null);

            // between the dials: the gear, then fuel and condition, then the warning lights
            Color gearCol = v.Stalled ? UIStyles.Red : v.Gear == 0 ? UIStyles.Muted : UIStyles.Accent;
            UIStyles.T(new Rect(cx - 50, cy - 62, 100, 60), v.GearLabel, UIStyles.XXL, Wt.Bold, gearCol, TextAnchor.MiddleCenter);
            UIStyles.T(new Rect(cx - 50, cy - 4, 100, 16), "GEAR", UIStyles.XS, Wt.Bold, UIStyles.Faint, TextAnchor.MiddleCenter);
            float bw = 96f, bx = cx - bw * 0.5f;
            UIStyles.T(new Rect(bx, cy + 18, bw, 14), "FUEL", UIStyles.XS, Wt.Bold, UIStyles.Faint);
            UIStyles.Bar(new Rect(bx, cy + 34, bw, 5), v.fuel, v.fuel < 0.15f ? UIStyles.Red : UIStyles.Accent, new Color(1, 1, 1, 0.15f));
            UIStyles.T(new Rect(bx, cy + 44, bw, 14), "ENGINE", UIStyles.XS, Wt.Bold, UIStyles.Faint);
            UIStyles.Bar(new Rect(bx, cy + 60, bw, 5), v.condition, v.condition < 0.25f ? UIStyles.Red : UIStyles.Text, new Color(1, 1, 1, 0.15f));
            float ly = cy + 74f;
            void Lamp(ref float x, string label, bool on, Color c)
            {
                var size = UIStyles.Measure(label, UIStyles.XS, Wt.Bold);
                UIStyles.T(new Rect(x, ly, size.x + 2, 16), label, UIStyles.XS, Wt.Bold, on ? c : A(UIStyles.Text, 0.14f), TextAnchor.MiddleLeft, false);
                x += size.x + 10f;
            }
            float lx = cx - 70f;
            Lamp(ref lx, "(P)", v.HandbrakeOn, UIStyles.Red);
            Lamp(ref lx, "OIL", v.EngineDead || v.condition < 0.3f, UIStyles.Yellow);
            Lamp(ref lx, "FUEL", v.fuel < 0.15f, UIStyles.Yellow);
            Lamp(ref lx, "CL", v.ClutchPedal > 0.5f, UIStyles.Green);
        }

        /// <summary>One round gauge: dark face, ticks (red past redFrom01), numbers, the unit and a digital readout under
        /// the hub, and the needle at value01 of its sweep.</summary>
        void Dial(Vector2 c, float R, float value01, int majors, int minorsPer, string[] labels, float redFrom01, string unit, string readout)
        {
            UIStyles.Tex(new Rect(c.x - R - 8, c.y - R - 8, 2 * R + 16, 2 * R + 16), gaugeDisc, new Color(0.02f, 0.022f, 0.026f, 0.78f));
            UIStyles.Tex(new Rect(c.x - R, c.y - R, 2 * R, 2 * R), gaugeRing, new Color(1f, 1f, 1f, 0.16f));
            var m = GUI.matrix;
            int n = majors * minorsPer;
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n, ang = Mathf.Lerp(-GaugeSweep, GaugeSweep, t);
                bool major = i % minorsPer == 0, red = t >= redFrom01 - 0.001f;
                GUIUtility.RotateAroundPivot(ang, c);
                float len = major ? 13f : 7f, w = major ? 3f : 1.5f;
                UIStyles.Rect(new Rect(c.x - w * 0.5f, c.y - R + 7f, w, len), red ? A(UIStyles.Red, 0.95f) : A(UIStyles.Text, major ? 0.9f : 0.45f));
                GUI.matrix = m;
                if (major && labels != null && i / minorsPer < labels.Length)
                {
                    float a = ang * Mathf.Deg2Rad;
                    Vector2 p = c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * (R - 32f);
                    UIStyles.T(new Rect(p.x - 22, p.y - 9, 44, 18), labels[i / minorsPer], UIStyles.XS, Wt.Bold, red ? UIStyles.Red : UIStyles.Muted, TextAnchor.MiddleCenter, false);
                }
            }
            UIStyles.T(new Rect(c.x - 50, c.y + R * 0.3f, 100, 16), unit, UIStyles.XS, Wt.Bold, UIStyles.Faint, TextAnchor.MiddleCenter, false);
            if (readout != null) UIStyles.T(new Rect(c.x - 50, c.y + R * 0.44f, 100, 28), readout, UIStyles.L, Wt.Bold, UIStyles.Text, TextAnchor.MiddleCenter, false);
            GUIUtility.RotateAroundPivot(Mathf.Lerp(-GaugeSweep, GaugeSweep, Mathf.Clamp01(value01)), c);
            UIStyles.Rect(new Rect(c.x - 2f, c.y - R + 12f, 4f, R - 4f), UIStyles.Accent);
            GUI.matrix = m;
            UIStyles.Tex(new Rect(c.x - 9, c.y - 9, 18, 18), gaugeDisc, new Color(0.12f, 0.12f, 0.13f, 1f));
        }

        void DrawNotes()
        {
            float y = 92;
            for (int i = gm.notes.Count - 1; i >= 0; i--)
            {
                var n = gm.notes[i];
                float a = Fade(Time.time - n.time, 5f, 0.1f, 1f);
                if (a <= 0) continue;
                var size = UIStyles.Measure(n.text, UIStyles.M, Wt.Medium);
                float w = Mathf.Min(620, size.x + 40);
                UIStyles.Shade(new Rect(0, y - 2, w + Side + 40, 30), 0.5f * a, false);
                UIStyles.Rect(new Rect(Side, y + 3, 3, 20), A(n.color, a));
                UIStyles.T(new Rect(Side + 14, y, w, 26), n.text, UIStyles.M, Wt.Medium, A(UIStyles.Text, a), TextAnchor.MiddleLeft);
                y += 34;
            }
        }

        // =====================================================================================
        // inventory screen: tabs on top; the Inventory tab (and any open container) is the PUBG-style loot view (HUD.Loot.cs)
        void DrawInventory()
        {
            var cont = gm.OpenedContainer;
            hovered = null;
            if (gm.CraftingTab && tab != Tab.Crafting) tab = Tab.Crafting;
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.02f, 0.02f, 0.025f, 0.78f));
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.6f));
            float top = 96f;
            if (!cont) DrawInventoryTabs(top - 64f);
            if (cont || tab == Tab.Item) { DrawLootView(cont, cont ? top - 40f : top); return; }
            var content = new Rect(Mathf.Max(80f, (W - 1240f) * 0.5f), top + 16f, Mathf.Min(1240f, W - 160f), H - top - 96f);
            UIStyles.Rect(new Rect(content.x, top - 10f, content.width, 1), UIStyles.Hairline);
            if (tab == Tab.Mastery) DrawMasteryList(content);
            else if (tab == Tab.Skills) DrawSkills(content);
            else DrawCrafting(content);
            UIStyles.T(new Rect(content.x, H - 48, content.width, 20), "TAB TO CLOSE", UIStyles.XS, Wt.SemiBold, UIStyles.Faint);
        }

        void Store(LootContainer cont, int invIndex)
        {
            var s = gm.Inventory.Get(invIndex);
            if (s == null) return;
            if (gm.Weapons.EquippedSlot == invIndex) gm.Weapons.Equip(-1);
            var taken = gm.Inventory.TakeAt(invIndex);
            int left = cont.Add(taken);
            if (left > 0) { taken.amount = left; gm.Inventory.TryAdd(taken); GameManager.NotifyThrottled($"{cont.containerName} is full", UIStyles.Muted); }
            AudioFX.Play2D("pickup", 0.4f);
        }

        void Take(LootContainer cont, int contIndex, int targetSlot)
        {
            if (contIndex < 0 || contIndex >= cont.items.Count) return;
            var s = cont.items[contIndex];
            var inv = gm.Inventory;
            if (targetSlot >= 0 && targetSlot < inv.Capacity && inv.Get(targetSlot) == null)
            {
                cont.TakeAt(contIndex);
                inv.slots[targetSlot] = s;
                inv.NotifyChanged();
            }
            else
            {
                int left = inv.TryAdd(s);
                if (left == s.amount) { GameManager.NotifyThrottled("Inventory full", UIStyles.Red); return; }
                if (left <= 0) cont.TakeAt(contIndex);
                else { s.amount = left; cont.NotifyChanged(); }
            }
            AudioFX.Play2D("pickup", 0.5f);
        }

        void TakeAll(LootContainer cont)
        {
            for (int i = cont.items.Count - 1; i >= 0; i--)
            {
                var s = cont.items[i];
                int left = gm.Inventory.TryAdd(s);
                if (left <= 0) cont.TakeAt(i);
                else s.amount = left;
            }
            cont.NotifyChanged();
            AudioFX.Play2D("pickup", 0.6f);
        }

        // ---------------- item card
        void DrawItemInfo(Rect r, ItemStack s)
        {
            float x = r.x, y = r.y;
            if (s.def.icon)
            {
                UIStyles.Panel(new Rect(x, y, 128, 128), new Color(1, 1, 1, 0.04f), true);
                UIStyles.Tex(new Rect(x + 8, y + 8, 112, 112), s.def.icon, Color.white, ScaleMode.ScaleToFit);
                x += 148;
            }
            UIStyles.T(new Rect(x, y - 4, r.xMax - x, 40), s.DisplayName.ToUpperInvariant(), UIStyles.XL, Wt.Bold, UIStyles.Text);
            UIStyles.T(new Rect(x, y + 36, r.xMax - x, 18), s.def.category.ToString().ToUpperInvariant() + (s.amount > 1 ? $"   ·   x{s.amount}" : ""), UIStyles.XS, Wt.Bold, UIStyles.Accent);
            float ty = y + 60;
            var wrap = UIStyles.Style(UIStyles.S + 2, Wt.Medium, TextAnchor.UpperLeft, true);
            if (!string.IsNullOrEmpty(s.def.description))
            {
                float h = wrap.CalcHeight(new GUIContent(s.def.description), r.xMax - x);
                UIStyles.Text2(new Rect(x, ty, r.xMax - x, h), s.def.description, wrap, UIStyles.Muted, false);
                ty += h + 6;
            }
            string stats = s.def.GetStatsText();
            if (!string.IsNullOrEmpty(stats))
                UIStyles.Text2(new Rect(x, ty, r.xMax - x, 60), stats, UIStyles.Style(UIStyles.S, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Faint, false);
        }

        void SectionTitle(float x, ref float y, float w, string text)
        {
            UIStyles.T(new Rect(x, y, w, 18), text, UIStyles.XS, Wt.Bold, UIStyles.Faint);
            UIStyles.Rect(new Rect(x, y + 20, w, 1), UIStyles.Hairline);
            y += 28;
        }

        void DrawItemDetails(Rect r)
        {
            var inv = gm.Inventory;
            var s = selected >= 0 ? inv.Get(selected) : null;
            if (s == null || s.def == null)
            {
                UIStyles.Text2(new Rect(r.x, r.y, Mathf.Min(560, r.width), 140),
                    "Select an item to inspect it.\n\nWeapons level up as you use them: hits, kills and headshots give XP. Search cabinets, car boots and bodies for loot. Craft at a workbench to make ammo and mods.",
                    UIStyles.Style(UIStyles.M, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Muted, false);
                return;
            }
            DrawItemInfo(new Rect(r.x, r.y, r.width, 150), s);
            float x = r.x, y = r.y + 168;
            float bw = 150, bh = 40, bg = 8, bx = x;
            void NextBtn() { bx += bw + bg; if (bx + bw > r.xMax) { bx = x; y += bh + bg; } }

            if (s.IsWeapon)
            {
                var w = s.Weapon;
                var m = gm.Mastery;
                // condition
                SectionTitle(x, ref y, r.width, "CONDITION");
                Color dc = s.durability > 0.5f ? UIStyles.Text : s.durability > 0.1f ? UIStyles.Accent : UIStyles.Red;
                UIStyles.T(new Rect(x, y - 4, 120, 36), $"{s.durability * 100f:0}%", UIStyles.L + 4, Wt.Bold, dc);
                if (s.IsFirearm) UIStyles.T(new Rect(x + 130, y + 4, 300, 20), $"LOADED {s.ammo} / {s.MagSize}", UIStyles.S, Wt.SemiBold, UIStyles.Muted);
                UIStyles.Bar(new Rect(x, y + 34, Mathf.Min(r.width, 520), 4), s.durability, dc, new Color(1, 1, 1, 0.1f));
                y += 52;

                // mastery block (moved here from the HUD)
                SectionTitle(x, ref y, r.width, "WEAPON MASTERY");
                m.GetProgress(w, out int lvl, out int into, out int need);
                var badge = new Rect(x, y, 56, 56);
                UIStyles.Panel(badge, m.IsMaster(w) ? UIStyles.Gold : new Color(1, 1, 1, 0.06f), true);
                UIStyles.Outline(badge, A(UIStyles.Gold, 0.6f));
                UIStyles.T(badge, lvl.ToString(), UIStyles.XL, Wt.Bold, m.IsMaster(w) ? UIStyles.Ink : UIStyles.Gold, TextAnchor.MiddleCenter, false);
                UIStyles.T(new Rect(x + 72, y, 400, 26), m.config.Title(w, lvl).ToUpperInvariant(), UIStyles.L, Wt.Bold, UIStyles.Gold);
                UIStyles.T(new Rect(x + 72, y + 26, 300, 18), need > 0 ? $"{into} / {need} XP" : "MAXED", UIStyles.XS, Wt.SemiBold, UIStyles.Muted);
                UIStyles.Bar(new Rect(x + 72, y + 46, Mathf.Min(r.width - 72, 448), 4), need > 0 ? into / (float)need : 1f, UIStyles.Gold, new Color(1, 1, 1, 0.1f));
                y += 66;
                UIStyles.T(new Rect(x, y, r.width, 20), m.BonusSummary(w), UIStyles.S + 1, Wt.Medium, UIStyles.Text);
                y += 22;
                string unlocks = $"<color={UIStyles.Hex(UIStyles.Muted)}>REPAIRS RESTORE {m.RepairAmount(w) * (gm.Skills ? gm.Skills.RepairMultiplier : 1f) * 100f:0}%</color>    " +
                                 $"<color={UIStyles.Hex(m.CanModify(w) ? UIStyles.Green : new Color(0.5f, 0.5f, 0.5f))}>LV {m.config.modUnlockLevel} MODS</color>    " +
                                 $"<color={UIStyles.Hex(m.IsMaster(w) ? UIStyles.Gold : new Color(0.5f, 0.5f, 0.5f))}>LV {m.config.masterLevel} MASTER</color>";
                UIStyles.Text2(new Rect(x, y, r.width, 20), unlocks, UIStyles.Style(UIStyles.XS, Wt.Bold), Color.white, false);
                y += 34;

                // actions
                bool equipped = gm.Weapons.EquippedSlot == selected;
                if (UIStyles.Btn(new Rect(bx, y, bw, bh), equipped ? "Unequip" : "Equip"))
                {
                    // equipping from the backpack moves the weapon to a quick slot; keep it selected there
                    gm.Weapons.ToggleSlot(selected);
                    int moved = gm.Inventory.IndexOf(s);
                    if (moved >= 0) selected = moved;
                }
                NextBtn();
                bool canRepair = ItemActions.CanRepair(s, out string why);
                var mat = ItemActions.RepairMaterialFor(s, out int have);
                if (UIStyles.Btn(new Rect(bx, y, bw, bh), "Repair", canRepair)) ItemActions.Repair(selected);
                NextBtn();
                if (s.IsFirearm && UIStyles.Btn(new Rect(bx, y, bw, bh), "Unload", s.ammo > 0)) ItemActions.Unload(selected);
                if (s.IsFirearm) NextBtn();
                if (UIStyles.Btn(new Rect(bx, y, bw, bh), "Drop")) { ItemActions.Drop(selected); selected = -1; return; }
                y += bh + 8;
                string repairInfo = canRepair ? $"Repair uses 1 {mat.displayName} (+{m.RepairAmount(w) * 100f:0}%). You have {have}." : $"Repair: {why}";
                UIStyles.T(new Rect(x, y, r.width, 20), repairInfo, UIStyles.S, Wt.Medium, canRepair ? UIStyles.Green : UIStyles.Faint);
                y += 32;

                SectionTitle(x, ref y, r.width, "ATTACHMENTS");
                bool canMod = m.CanModify(w);
                if (!canMod) { UIStyles.T(new Rect(x, y, r.width, 20), $"Reach mastery {m.config.modUnlockLevel} with the {w.displayName} to install or remove mods.", UIStyles.S, Wt.Medium, UIStyles.Faint); y += 26; }
                foreach (var mod in s.mods.ToArray())
                {
                    if (!mod) continue;
                    if (mod.icon) UIStyles.Tex(new Rect(x, y, 36, 36), mod.icon, Color.white, ScaleMode.ScaleToFit);
                    UIStyles.T(new Rect(x + 46, y + 8, 360, 22), mod.displayName, UIStyles.M, Wt.SemiBold, UIStyles.Green);
                    if (UIStyles.Btn(new Rect(r.xMax - 120, y, 120, 36), "Remove", canMod, 2, UIStyles.S)) ItemActions.RemoveMod(selected, mod);
                    y += 42;
                }
                bool any = false;
                for (int i = 0; i < inv.Capacity; i++)
                {
                    var ms = inv.Get(i);
                    if (ms == null || !(ms.def is ModDefinition md) || !md.IsCompatible(w)) continue;
                    any = true;
                    var current = s.GetMod(md.slot);
                    if (md.icon) UIStyles.Tex(new Rect(x, y, 36, 36), md.icon, Color.white, ScaleMode.ScaleToFit);
                    UIStyles.T(new Rect(x + 46, y + 8, 420, 22), $"{md.displayName}  <color={UIStyles.Hex(new Color(0.6f, 0.6f, 0.6f))}>{md.slot}{(current ? " · replaces " + current.displayName : "")}</color>", UIStyles.M, Wt.SemiBold, UIStyles.Text, TextAnchor.UpperLeft, false);
                    if (UIStyles.Btn(new Rect(r.xMax - 120, y, 120, 36), "Install", canMod && current != md, 2, UIStyles.S)) ItemActions.InstallMod(selected, i);
                    y += 42;
                    if (y > r.yMax - 40) break;
                }
                if (!any && s.mods.Count == 0) UIStyles.T(new Rect(x, y, r.width, 20), "No compatible mods. Craft them at a Gunsmith Workshop, or search military areas.", UIStyles.S, Wt.Medium, UIStyles.Faint);
            }
            else
            {
                if (s.def is ConsumableDefinition || s.def is BackpackDefinition || s.def is PlaceableDefinition)
                {
                    string verb = s.def is BackpackDefinition ? "Wear" : s.def is PlaceableDefinition ? "Place" : "Use";
                    if (UIStyles.Btn(new Rect(bx, y, bw, bh), verb)) ItemActions.Use(selected);
                    NextBtn();
                }
                if (UIStyles.Btn(new Rect(bx, y, bw, bh), s.amount > 1 ? "Drop all" : "Drop")) { ItemActions.Drop(selected); selected = -1; return; }
                NextBtn();
                if (s.amount > 1 && UIStyles.Btn(new Rect(bx, y, bw, bh), "Drop 1")) ItemActions.Drop(selected, false);
            }
        }

        // ---------------- crafting tab
        static string TierShort(StationTier t) => t == StationTier.Hands ? "HANDS" : t == StationTier.Workbench ? "BENCH" : t == StationTier.Workshop ? "GUNSMITH" : "MACHINIST";

        void DrawCrafting(Rect r)
        {
            var cs = CraftingSystem.I;
            if (!cs) return;
            var tier = cs.AvailableTier(out var station);
            UIStyles.T(new Rect(r.x, r.y - 4, r.width, 26), station ? $"AT THE {station.stationName.ToUpperInvariant()}" : "BY HAND", UIStyles.L, Wt.Bold, UIStyles.Text);
            UIStyles.T(new Rect(r.x, r.y + 24, r.width, 18),
                station ? $"TIER {(int)tier} STATION   ·   EVERYTHING UP TO {RecipeDefinition.TierName(tier).ToUpperInvariant()} CAN BE MADE HERE"
                        : "BASIC RECIPES ONLY   ·   BUILD OR FIND A WORKBENCH FOR MORE", UIStyles.XS, Wt.SemiBold, UIStyles.Muted);
            float listW = Mathf.Min(360f, r.width * 0.42f);
            var list = new Rect(r.x, r.y + 56, listW, r.height - 56);
            var detail = new Rect(list.xMax + 32, r.y + 56, r.width - listW - 32, r.height - 56);

            // recipe list grouped by category
            var recipes = cs.Recipes;
            int rows = 0;
            var cats = new List<RecipeCategory>();
            foreach (var rc in recipes) if (rc && !cats.Contains(rc.category)) cats.Add(rc.category);
            foreach (var c in cats) { rows++; foreach (var rc in recipes) if (rc && rc.category == c) rows++; }
            craftScroll = GUI.BeginScrollView(list, craftScroll, new Rect(0, 0, listW - 16, rows * 44 + 10), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            float yy = 0;
            foreach (var c in cats)
            {
                UIStyles.T(new Rect(0, yy + 14, listW, 18), c.ToString().ToUpperInvariant(), UIStyles.XS, Wt.Bold, UIStyles.Faint);
                yy += 36;
                foreach (var rc in recipes)
                {
                    if (!rc || rc.category != c) continue;
                    var row = new Rect(0, yy, listW - 16, 40);
                    bool sel = selectedRecipe == rc;
                    bool hover = row.Contains(Event.current.mousePosition);
                    bool tierOk = tier >= rc.station, mats = cs.HasIngredients(rc), known = cs.Knows(rc);
                    if (sel || hover) UIStyles.Panel(row, sel ? A(UIStyles.Accent, 0.18f) : new Color(1, 1, 1, 0.05f), true);
                    if (sel) UIStyles.Rect(new Rect(row.x, row.y + 6, 3, row.height - 12), UIStyles.Accent);
                    if (rc.output && rc.output.icon) UIStyles.Tex(new Rect(10, yy + 4, 32, 32), rc.output.icon, tierOk && known ? Color.white : new Color(1, 1, 1, 0.35f), ScaleMode.ScaleToFit);
                    UIStyles.T(new Rect(50, yy, listW - 150, 40), rc.DisplayName, UIStyles.M, Wt.SemiBold, tierOk && known ? (mats ? UIStyles.Text : UIStyles.Muted) : UIStyles.Faint, TextAnchor.MiddleLeft);
                    UIStyles.T(new Rect(listW - 120, yy, 96, 40), TierShort(rc.station), UIStyles.XS, Wt.Bold, tierOk ? (mats ? UIStyles.Green : UIStyles.Faint) : UIStyles.Red, TextAnchor.MiddleRight);
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && hover) { selectedRecipe = rc; AudioFX.Play2D("ui_click", 0.4f); Event.current.Use(); }
                    yy += 44;
                }
            }
            GUI.EndScrollView();

            // details of the selected recipe
            if (!selectedRecipe && recipes.Count > 0) selectedRecipe = recipes[0];
            var sr = selectedRecipe;
            if (!sr || !sr.output) return;
            float x = detail.x, y = detail.y;
            UIStyles.Panel(new Rect(x, y, 112, 112), new Color(1, 1, 1, 0.04f), true);
            if (sr.output.icon) UIStyles.Tex(new Rect(x + 8, y + 8, 96, 96), sr.output.icon, Color.white, ScaleMode.ScaleToFit);
            UIStyles.T(new Rect(x + 128, y - 2, detail.width - 128, 36), sr.DisplayName.ToUpperInvariant(), UIStyles.XL, Wt.Bold, UIStyles.Text);
            UIStyles.T(new Rect(x + 128, y + 36, detail.width - 128, 18), $"{sr.category.ToString().ToUpperInvariant()}   ·   {sr.craftSeconds:0.#} S   ·   {RecipeDefinition.TierName(sr.station).ToUpperInvariant()}",
                UIStyles.XS, Wt.Bold, tier >= sr.station ? UIStyles.Accent : UIStyles.Red);
            var wrap = UIStyles.Style(UIStyles.S + 1, Wt.Medium, TextAnchor.UpperLeft, true);
            string desc = !string.IsNullOrEmpty(sr.note) ? sr.note : sr.output.description;
            if (!string.IsNullOrEmpty(desc)) UIStyles.Text2(new Rect(x + 128, y + 58, detail.width - 128, 56), desc, wrap, UIStyles.Muted, false);
            y += 132;

            SectionTitle(x, ref y, detail.width, "REQUIRES");
            foreach (var ing in sr.ingredients)
            {
                if (!ing.item) continue;
                int have = gm.Inventory.Count(ing.item);
                bool ok = have >= ing.amount;
                if (ing.item.icon) UIStyles.Tex(new Rect(x, y, 36, 36), ing.item.icon, Color.white, ScaleMode.ScaleToFit);
                UIStyles.T(new Rect(x + 46, y, 300, 36), ing.item.displayName, UIStyles.M, Wt.SemiBold, ok ? UIStyles.Text : UIStyles.Muted, TextAnchor.MiddleLeft);
                UIStyles.T(new Rect(x + 46, y, detail.width - 46, 36), $"{have} / {ing.amount}", UIStyles.M, Wt.Bold, ok ? UIStyles.Green : UIStyles.Red, TextAnchor.MiddleRight);
                y += 42;
            }
            y += 10;
            string blocker = cs.Blocker(sr);
            if (cs.Active)
            {
                UIStyles.T(new Rect(x, y, detail.width, 20), $"CRAFTING {cs.Active.DisplayName.ToUpperInvariant()}", UIStyles.S, Wt.Bold, UIStyles.Accent);
                UIStyles.Bar(new Rect(x, y + 26, detail.width, 4), cs.Progress, UIStyles.Accent, new Color(1, 1, 1, 0.12f));
                if (UIStyles.Btn(new Rect(x, y + 44, 180, 44), "Cancel", true, 2)) cs.Cancel("Crafting cancelled");
            }
            else
            {
                if (UIStyles.Btn(new Rect(x, y, 220, 48), "Craft", blocker == null, 1, UIStyles.L - 2)) cs.Begin(sr);
                if (blocker != null) UIStyles.T(new Rect(x + 236, y, detail.width - 236, 48), blocker.ToUpperInvariant(), UIStyles.S, Wt.Bold, UIStyles.Red, TextAnchor.MiddleLeft);
            }
        }

        // ---------------- mastery tab
        /// <summary>The skill tree: level and XP at the top, four branches of perks, a point per level.</summary>
        void DrawSkills(Rect r)
        {
            var s = gm.Skills;
            if (!s) return;
            UIStyles.T(new Rect(r.x, r.y, 300, 30), $"LEVEL {s.Level}", UIStyles.L, Wt.Bold, UIStyles.Text);
            UIStyles.Bar(new Rect(r.x + 130, r.y + 14, 200, 4), s.Xp / (float)Mathf.Max(1, s.XpToNext), UIStyles.Gold, new Color(1, 1, 1, 0.1f));
            UIStyles.T(new Rect(r.x + 340, r.y + 6, 200, 20), $"{s.Xp} / {s.XpToNext} XP", UIStyles.XS, Wt.SemiBold, UIStyles.Faint);
            UIStyles.T(new Rect(r.xMax - 260, r.y + 4, 260, 24), s.Points > 0 ? $"{s.Points} POINT{(s.Points > 1 ? "S" : "")} TO SPEND" : "EARN XP: KILL, SEARCH, CRAFT, SURVIVE HORDES",
                UIStyles.XS, Wt.Bold, s.Points > 0 ? UIStyles.Gold : UIStyles.Faint, TextAnchor.UpperRight);
            float top = r.y + 44, colW = (r.width - 3 * 12f) / 4f;
            var branches = (SkillBranch[])System.Enum.GetValues(typeof(SkillBranch));
            for (int b = 0; b < branches.Length; b++)
            {
                float x = r.x + b * (colW + 12f), y = top;
                UIStyles.T(new Rect(x, y, colW, 22), branches[b].ToString().ToUpperInvariant(), UIStyles.S, Wt.Bold, UIStyles.Accent);
                y += 28;
                foreach (var d in PlayerSkills.All)
                {
                    if (d.branch != branches[b]) continue;
                    int rank = s.Rank(d.id);
                    var card = new Rect(x, y, colW, 92);
                    UIStyles.Panel(card, new Color(1, 1, 1, rank > 0 ? 0.06f : 0.03f), true);
                    UIStyles.T(new Rect(x + 10, y + 6, colW - 60, 22), d.name.ToUpperInvariant(), UIStyles.S, Wt.Bold, rank > 0 ? UIStyles.Text : UIStyles.Muted);
                    for (int i = 0; i < d.maxRank; i++)
                        UIStyles.Rect(new Rect(x + 10 + i * 16, y + 30, 12, 5), i < rank ? UIStyles.Gold : new Color(1, 1, 1, 0.15f));
                    string now = rank > 0 ? d.effect(rank) : "Not learned";
                    string next = rank < d.maxRank ? "Next: " + d.effect(rank + 1) : "Maxed";
                    UIStyles.Text2(new Rect(x + 10, y + 40, colW - 20, 48), now + System.Environment.NewLine + next, UIStyles.Style(UIStyles.XS, Wt.Medium, TextAnchor.UpperLeft, true), rank > 0 ? UIStyles.Muted : UIStyles.Faint, false);
                    if (s.CanBuy(d.id) && UIStyles.Btn(new Rect(card.xMax - 44, y + 6, 36, 26), "+")) { s.Buy(d.id); AudioFX.Play2D("ui_click", 0.5f); }
                    y += 100;
                }
            }
        }

        void DrawMasteryList(Rect r)
        {
            var m = gm.Mastery;
            var db = gm.database;
            if (!db) return;
            UIStyles.Text2(new Rect(r.x, r.y, r.width, 40), $"Every weapon levels up on its own. Hits and kills give XP. Higher levels wear slower and repair more.   LV {m.config.modUnlockLevel} MODS   ·   LV {m.config.masterLevel} MASTER",
                UIStyles.Style(UIStyles.S, Wt.SemiBold, TextAnchor.UpperLeft, true), UIStyles.Muted, false);
            float y = r.y + 40;
            var list = new List<WeaponDefinition>();
            if (db.fists) list.Add(db.fists);
            foreach (var w in db.Weapons) if (w != db.fists) list.Add(w);
            masteryScroll = GUI.BeginScrollView(new Rect(r.x, y, r.width, r.yMax - y), masteryScroll, new Rect(0, 0, r.width - 20, list.Count * 68), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            float yy = 0;
            foreach (var w in list)
            {
                m.GetProgress(w, out int lvl, out int into, out int need);
                var row = new Rect(0, yy, r.width - 20, 60);
                UIStyles.Panel(row, new Color(1, 1, 1, 0.035f), true);
                float tx = 14;
                var sil = w.silhouette ? w.silhouette : w.icon;
                if (sil) { UIStyles.Tex(new Rect(10, yy + 8, 110, 44), sil, A(UIStyles.Text, 0.85f), ScaleMode.ScaleToFit); tx = 136; }
                UIStyles.T(new Rect(tx, yy + 6, 220, 26), w.displayName.ToUpperInvariant(), UIStyles.M, Wt.Bold, UIStyles.Text);
                UIStyles.T(new Rect(tx, yy + 32, 220, 20), $"LV {lvl}  ·  {m.config.Title(w, lvl).ToUpperInvariant()}", UIStyles.XS, Wt.Bold, m.IsMaster(w) ? UIStyles.Gold : UIStyles.Accent);
                UIStyles.Bar(new Rect(tx + 230, yy + 22, 180, 4), need > 0 ? into / (float)need : 1f, UIStyles.Gold, new Color(1, 1, 1, 0.1f));
                UIStyles.T(new Rect(tx + 230, yy + 32, 180, 18), need > 0 ? $"{into} / {need} XP" : "MAXED", UIStyles.XS, Wt.SemiBold, UIStyles.Faint);
                yy += 68;
            }
            GUI.EndScrollView();
        }

        // =====================================================================================
        // title screen, settings, pause, death, help
        void UpdateMenuCamera()
        {
            if (gm.InMenu)
            {
                menuTime += Time.unscaledDeltaTime;
                if (!menuCam)
                {
                    var go = new GameObject("MenuCamera") { tag = "MainCamera" };
                    menuCam = go.AddComponent<Camera>();
                    var main = gm.Player.cam;
                    if (main) { menuCam.CopyFrom(main); main.enabled = false; }
                    menuCam.farClipPlane = 240f;
                    var data = go.AddComponent<UniversalAdditionalCameraData>();
                    data.renderPostProcessing = true;
                    menuMusic = go.AddComponent<AudioSource>();
                    var clip = AudioFX.Ensure() ? AudioFX.I.Resolve("music_menu", out float v) : null;
                    if (clip) { menuMusic.clip = clip; menuMusic.loop = true; menuMusic.volume = 0.5f * GameSettings.MusicVolume; menuMusic.ignoreListenerPause = true; menuMusic.Play(); }
                }
                // slow drift down the street outside the safehouse (the first spawn is indoors now, so it can't be the anchor)
                var anchor = gm.StreetSpawn ? gm.StreetSpawn : gm.firstSpawn ? gm.firstSpawn : gm.Player.transform;
                float t = menuTime * 0.04f;
                var fwd = anchor.forward;
                var pos = anchor.position + fwd * (-6f + Mathf.Sin(t) * 6f) + anchor.right * 2.5f + Vector3.up * (5f + Mathf.Sin(t * 0.7f) * 1.2f);
                menuCam.transform.position = pos;
                menuCam.transform.rotation = Quaternion.LookRotation(anchor.position + fwd * 40f + Vector3.up * 2f - pos);
            }
            else if (menuCam)
            {
                if (gm.Player.cam) gm.Player.cam.enabled = true;
                Destroy(menuCam.gameObject);
                menuCam = null;
            }
        }

        void DrawTitleScreen()
        {
            UIStyles.Shade(new Rect(0, 0, W * 0.62f, H), 0.88f, false);
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.7f));
            float x = 120, y = H * 0.24f;
            UIStyles.T(new Rect(x, y, 1000, 110), GameInfo.Title, UIStyles.Display + 16, Wt.Bold, UIStyles.Text);
            UIStyles.Rect(new Rect(x + 4, y + 118, 96, 3), UIStyles.Accent);
            UIStyles.T(new Rect(x + 4, y + 128, 600, 26), GameInfo.Subtitle, UIStyles.M, Wt.SemiBold, UIStyles.Accent);
            y += 220;
            if (showCredits) { DrawCredits(x, y); return; }
            if (UIStyles.Btn(new Rect(x - 18, y, 380, 54), "Play", true, 0, UIStyles.XL)) { gm.InMenu = false; gm.ShowSettings = false; if (menuMusic) menuMusic.Stop(); }
            y += 60;
            if (UIStyles.Btn(new Rect(x - 18, y, 380, 48), "Settings", true, 0, UIStyles.L)) gm.ShowSettings = !gm.ShowSettings;
            y += 52;
            if (UIStyles.Btn(new Rect(x - 18, y, 380, 48), "Controls", true, 0, UIStyles.L)) gm.ShowHelp = !gm.ShowHelp;
            y += 52;
            if (UIStyles.Btn(new Rect(x - 18, y, 380, 48), "Credits", true, 0, UIStyles.L)) showCredits = true;
            y += 52;
            if (UIStyles.Btn(new Rect(x - 18, y, 380, 48), "Quit", true, 0, UIStyles.L)) Quit();
            UIStyles.T(new Rect(x, H - 64, 600, 20), GameInfo.Version + "   ·   SINGLE PLAYER TEST BUILD", UIStyles.XS, Wt.SemiBold, UIStyles.Faint);
            if (gm.ShowHelp) DrawHelp();
        }

        void DrawCredits(float x, float y)
        {
            string text =
                "MAP DATA   © OpenStreetMap contributors (ODbL), EU-DEM elevation\n" +
                "ZOMBIES   Quaternius, Zombie Apocalypse Kit (CC0)\n" +
                "WEAPONS   CreativeTrio, Pichuliru, Rafael (CC0)\n" +
                "TEXTURES   Poly Haven (CC0)\n" +
                "SOUNDS   Kenney, rubberduck, artisticdude, ArcadeParty, qubodup, Zane Little, bart, Ogrebane,\n" +
                "             EmoPreben, StarNinjas, Nocturnal_Vanguard, Tito, zer0_sol, SpringySpringo (CC0)\n" +
                "             Fleshy Fight Sounds by will_leamon (OGA-BY 3.0)\n" +
                "MUSIC   Juhani Junkala, Centurion_of_war (CC0)\n" +
                "FONT   Barlow Condensed, The Barlow Project Authors (SIL OFL 1.1)";
            UIStyles.Text2(new Rect(x, y, 980, 260), text, UIStyles.Style(UIStyles.M, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Muted, false);
            if (UIStyles.Btn(new Rect(x - 18, y + 280, 380, 48), "Back", true, 0, UIStyles.L)) showCredits = false;
        }

        void DrawSettings()
        {
            var r = new Rect(W - 120 - 620, H * 0.1f, 620, 740);
            UIStyles.Panel(r, new Color(0.04f, 0.045f, 0.05f, 0.94f));
            UIStyles.Rect(new Rect(r.x, r.y, r.width, 3), UIStyles.Accent);
            UIStyles.T(new Rect(r.x + 32, r.y + 22, 400, 40), "SETTINGS", UIStyles.XL, Wt.Bold, UIStyles.Text);
            float x = r.x + 32, w = r.width - 64, y = r.y + 84, h = 40;
            GUI.changed = false;
            UIStyles.T(new Rect(x, y, w, 18), "AUDIO", UIStyles.XS, Wt.Bold, UIStyles.Faint); y += 24;
            GameSettings.MasterVolume = UIStyles.Slider(new Rect(x, y, w, h), "Master volume", GameSettings.MasterVolume * 100f, 0f, 100f) / 100f; y += h;
            GameSettings.MusicVolume = UIStyles.Slider(new Rect(x, y, w, h), "Menu music", GameSettings.MusicVolume * 100f, 0f, 100f) / 100f; y += h;
            GameSettings.AmbienceVolume = UIStyles.Slider(new Rect(x, y, w, h), "Ambience", GameSettings.AmbienceVolume * 100f, 0f, 100f) / 100f; y += h + 12;
            UIStyles.T(new Rect(x, y, w, 18), "CONTROLS", UIStyles.XS, Wt.Bold, UIStyles.Faint); y += 24;
            GameSettings.Sensitivity = UIStyles.Slider(new Rect(x, y, w, h), "Mouse sensitivity", GameSettings.Sensitivity, 0.2f, 3f, "0.00"); y += h;
            GameSettings.Fov = UIStyles.Slider(new Rect(x, y, w, h), "Field of view", GameSettings.Fov, 55f, 95f); y += h + 12;
            UIStyles.T(new Rect(x, y, w, 18), "GRAPHICS", UIStyles.XS, Wt.Bold, UIStyles.Faint); y += 24;
            GameSettings.Grass = UIStyles.Choice(new Rect(x, y, w, h), "Grass", GameSettings.Grass, GameSettings.GrassNames); y += h;
            GameSettings.ViewDistance = UIStyles.Choice(new Rect(x, y, w, h), "View distance", GameSettings.ViewDistance, GameSettings.ViewNames); y += h;
            GameSettings.Shadows = UIStyles.Choice(new Rect(x, y, w, h), "Shadows", GameSettings.Shadows ? 1 : 0, new[] { "Off", "On" }) == 1; y += h;
            GameSettings.VSync = UIStyles.Choice(new Rect(x, y, w, h), "V-Sync", GameSettings.VSync ? 1 : 0, new[] { "Off", "On" }) == 1; y += h;
            GameSettings.FrameLimit = UIStyles.Choice(new Rect(x, y, w, h), "Frame limit", GameSettings.FrameLimit, GameSettings.FrameLimitNames); y += h;
            GameSettings.Fullscreen = UIStyles.Choice(new Rect(x, y, w, h), "Display", GameSettings.Fullscreen ? 1 : 0, new[] { "Windowed", "Fullscreen" }) == 1; y += h;
            if (GUI.changed) { GameSettings.Apply(); GameSettings.Save(); }
            if (UIStyles.Btn(new Rect(r.xMax - 32 - 160, r.yMax - 64, 160, 44), "Done")) gm.ShowSettings = false;
        }

        void DrawDeath()
        {
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.06f, 0.0f, 0.0f, 0.78f));
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.8f));
            float y = H * 0.3f;
            UIStyles.T(new Rect(0, y, W, 100), "YOU DIED", UIStyles.Display, Wt.Bold, UIStyles.Red, TextAnchor.MiddleCenter);
            UIStyles.T(new Rect(0, y + 110, W, 30), $"SURVIVED {FormatTime(gm.LastLifeTime)}   ·   {gm.LastLifeKills} KILLS", UIStyles.L, Wt.SemiBold, UIStyles.Text, TextAnchor.UpperCenter);
            UIStyles.T(new Rect(0, y + 146, W, 24), $"Your gear was dropped where you fell. Weapon mastery lost {gm.Mastery.config.xpLossOnDeath * 100f:0}% XP.", UIStyles.M, Wt.Medium, UIStyles.Muted, TextAnchor.UpperCenter);
            if (UIStyles.Btn(new Rect((W - 260) * 0.5f, y + 210, 260, 56), "Respawn", true, 1, UIStyles.L)) gm.Respawn();
        }

        void DrawPause()
        {
            if (gm.ShowSettings) return;
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.55f));
            UIStyles.Shade(new Rect(0, 0, W * 0.5f, H), 0.75f, false);
            float x = 120, y = H * 0.3f;
            UIStyles.T(new Rect(x, y, 600, 80), "PAUSED", UIStyles.Display - 24, Wt.Bold, UIStyles.Text);
            UIStyles.Rect(new Rect(x + 4, y + 84, 72, 3), UIStyles.Accent);
            y += 120;
            if (UIStyles.Btn(new Rect(x - 18, y, 360, 50), "Resume", true, 0, UIStyles.L + 4)) gm.Paused = false;
            y += 54;
            if (UIStyles.Btn(new Rect(x - 18, y, 360, 46), "Settings", true, 0, UIStyles.L)) gm.ShowSettings = true;
            y += 50;
            if (UIStyles.Btn(new Rect(x - 18, y, 360, 46), "Controls", true, 0, UIStyles.L)) gm.ShowHelp = !gm.ShowHelp;
            y += 50;
            if (UIStyles.Btn(new Rect(x - 18, y, 360, 46), "Quit to desktop", true, 0, UIStyles.L)) Quit();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void DrawHelp()
        {
            var r = new Rect(W - 120 - 600, 96, 600, 860);
            UIStyles.Panel(r, new Color(0.04f, 0.045f, 0.05f, 0.94f));
            UIStyles.Rect(new Rect(r.x, r.y, r.width, 3), UIStyles.Accent);
            string text =
                "<size=30><b>CONTROLS</b></size>\n\n" +
                "WASD  move      SHIFT  sprint      SPACE  jump\n" +
                "CTRL / C  crouch (quieter, harder to spot)\n" +
                "MOUSE  look      LMB  shoot / swing      RMB  aim\n" +
                "R  reload / clear a jam      1-5  hotbar      Q  holster      G  drop\n" +
                "SCROLL  switch weapon      E  pick up / open / use\n" +
                "HOLD E  search cabinets, car boots, bodies\n" +
                "F  flashlight      TAB / I  inventory      ESC  pause\n\n" +
                "<size=22><b>SURVIVAL</b></size>\n" +
                "Food and water drain over time. Bleeding drains health: bandage it.\n" +
                "Gunshots are loud and pull zombies in; melee is quiet.\n" +
                "Night is dark and busy: more zombies, more runners, hordes.\n" +
                "Your torch helps you see, and helps them see you.\n\n" +
                "<size=22><b>CRAFTING</b></size>\n" +
                "Inventory → Crafting. Hands make bandages and a Workbench Kit.\n" +
                "Workbench: medkits, nails, machetes, weapon parts.\n" +
                "Gunsmith Workshop: ammo and gun mods.\n\n" +
                "<size=22><b>WEAPON MASTERY</b></size>\n" +
                "Each weapon levels up as you hit and kill with it.\n" +
                "Higher levels wear slower and repair more · LV 7 mods · LV 10 master perks.\n" +
                "Weapons wear out: repair them in the inventory (Weapon Parts for guns, Duct Tape or Scrap for melee).\n\n" +
                "<size=18><b>DEBUG</b></size>  F2 +1 level · F3 zombies · F4 test kit · F5 god mode\n" +
                "F6 refill · F7 FPS · F8 +2 hours · F9 reset mastery · F10 rush · Shift+F10 horde night · F12 next day · V or F11 noclip";
            UIStyles.Text2(new Rect(r.x + 32, r.y + 28, r.width - 64, r.height - 56), text, UIStyles.Style(UIStyles.M - 1, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Text, false);
        }
    }
}
