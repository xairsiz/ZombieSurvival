using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// All UI, drawn in immediate mode on a 1080p reference canvas (scaled to the screen height, so 1440p and 4K
    /// get the same layout, sharper). Remaster 2026-11-30:
    /// HUD.cs: the in-game HUD (health bottom-left, ammo bottom-right, quick slots, dynamic crosshair, damage
    /// direction, pickup toasts, prompts, objective and crescendo banners, compass with place names, section cards).
    /// HUD.Menu.cs: splash, title screen with its cinematic camera, loading screen, settings, pause, credits, death,
    /// controls card, confirm dialogs and fades. HUD.Inventory.cs / HUD.Loot.cs: inventory, crafting, mastery, skills.
    /// Layout rules: 48 px side margins, 40 px bottom margin, 8 px grid, one accent colour (amber), red only for danger.
    /// </summary>
    public partial class HUD : MonoBehaviour
    {
        const float RefHeight = 1080f;
        const float Side = 48f, Bottom = 40f;
        const float Tile = 72f, Gap = 8f;

        public static HUD I { get; private set; }

        GameManager gm;
        float W, H, baseScale = 1f;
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

        public int SelectedSlot { get => selected; set => selected = value; }
        public bool MasteryTab { get => tab == Tab.Mastery; set => tab = value ? Tab.Mastery : Tab.Item; }

        void Awake()
        {
            I = this;
            // nothing here uses GUILayout: skip the layout pass (it doubled the cost of every label)
            useGUILayout = false;
        }
        void OnDestroy() { if (I == this) I = null; }

        void Update()
        {
            fpsAccum += Time.unscaledDeltaTime;
            fpsFrames++;
            if (fpsAccum >= 0.5f) { fps = fpsFrames / fpsAccum; fpsAccum = 0; fpsFrames = 0; }
            gm = GameManager.I;
            if (!gm) return;
            UpdateMenuState();
            UpdateMenuCamera();
            UpdateFade();
            if (gm.Player && gm.Stats) TrackPlayer();
        }

        void LateUpdate()
        {
            if (!gm) return;
            // the game manager frees the cursor whenever the menu is up; splash and loading screens have nothing to click
            if (gm.InMenu && (menu == MenuScreen.Splash || (menu == MenuScreen.Loading && !gm.ShowSettings))) Cursor.visible = false;
            ApplyBrightness();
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

        static float Ease(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }

        static Color A(Color c, float a) => UIStyles.A(c, a);
        Texture2D Icon(string id) => gm.database ? gm.database.Get(id)?.icon : null;

        static void WithAlpha(float a, System.Action draw)
        {
            if (a <= 0.01f) return;
            var old = GUI.color;
            GUI.color = new Color(old.r, old.g, old.b, old.a * a);
            draw();
            GUI.color = old;
        }

        void SetScale(float s)
        {
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            W = Screen.width / s;
            H = Screen.height / s;
        }

        // =====================================================================================
        // API for other systems (crescendo events, scripted moments): all optional
        string objTitle, objDetail;
        float objSince = -100f, objUntil = -1f;

        /// <summary>Shows an objective in the top-left block (seconds &lt;= 0: until replaced or cleared).</summary>
        public static void ShowObjective(string title, string detail = null, float seconds = 0f)
        {
            if (!I) return;
            I.objTitle = title; I.objDetail = detail;
            I.objSince = Time.time;
            I.objUntil = seconds > 0f ? Time.time + seconds : -1f;
        }

        public static void ClearObjective() { if (I) I.objTitle = null; }

        struct ToastItem { public ItemDefinition def; public string name; public int amount; public float time; }
        readonly List<ToastItem> toasts = new List<ToastItem>();

        /// <summary>A pickup toast at the right of the screen ("+ Tin of Beans  x2").</summary>
        public static void Toast(ItemDefinition def, int amount)
        {
            if (!I || !def) return;
            I.AddToast(def, def.displayName, amount);
        }

        void AddToast(ItemDefinition def, string name, int amount)
        {
            // the same item picked up again within a moment adds to the existing toast
            for (int i = toasts.Count - 1; i >= 0; i--)
                if (toasts[i].name == name && Time.time - toasts[i].time < 2f)
                {
                    var t = toasts[i]; t.amount += amount; t.time = Time.time; toasts[i] = t;
                    return;
                }
            toasts.Add(new ToastItem { def = def, name = name, amount = amount, time = Time.time });
            if (toasts.Count > 5) toasts.RemoveAt(0);
        }

        // =====================================================================================
        // per-frame tracking: damage direction, health trail, section changes, pickup notes
        struct Hit { public Vector3 from; public float time; public float strength; }
        readonly List<Hit> hits = new List<Hit>();
        float prevHurt, prevHealth = -1f, healthGhost = 100f, ghostHoldUntil;
        int sectionIndex = -2;
        float sectionCardTime = -100f;
        int sectionCardIndex = -1;
        readonly HashSet<GameManager.Note> seenNotes = new HashSet<GameManager.Note>();
        float hotbarActive;
        int lastEquipped = -2;
        readonly Dictionary<string, ItemDefinition> byName = new Dictionary<string, ItemDefinition>();

        void TrackPlayer()
        {
            var s = gm.Stats;
            // a fresh hit raises HurtFlash; remember where it came from
            if (s.HurtFlash > prevHurt + 0.05f && !s.IsDead)
            {
                var from = s.LastDamageFrom;
                var p = gm.Player.transform.position;
                if (from != Vector3.zero && (from - p).sqrMagnitude > 0.04f)
                    hits.Add(new Hit { from = from, time = Time.time, strength = Mathf.Clamp01(s.HurtFlash) });
                if (hits.Count > 6) hits.RemoveAt(0);
            }
            prevHurt = s.HurtFlash;

            // health trail: the lost chunk lingers for a moment, then drains
            if (prevHealth < 0f) { prevHealth = s.health; healthGhost = s.health; }
            if (s.health < prevHealth - 0.01f) ghostHoldUntil = Time.time + 0.45f;
            prevHealth = s.health;
            if (healthGhost < s.health) healthGhost = s.health;
            else if (Time.time > ghostHoldUntil) healthGhost = Mathf.MoveTowards(healthGhost, s.health, Time.deltaTime * 45f);

            // sections: a title card when you cross into a new one
            if (!gm.InMenu)
            {
                int sec = UIContent.SectionAt(gm.Player.transform.position);
                if (sec != sectionIndex)
                {
                    if (sec >= 0 && sectionIndex != -2) { sectionCardIndex = sec; sectionCardTime = Time.time; }
                    sectionIndex = sec;
                }
            }

            // pickups arrive as "+ Name xN" notes (WorldItem); show them as toasts with the item's icon.
            // The note list is capped (old ones drop off the front), so remember the notes themselves, not a count.
            seenNotes.RemoveWhere(n => !gm.notes.Contains(n));
            for (int i = 0; i < gm.notes.Count; i++)
            {
                var n = gm.notes[i];
                if (!seenNotes.Add(n)) continue;
                if (n.text == null || !n.text.StartsWith("+ ")) continue;
                string body = n.text.Substring(2);
                int amount = 1;
                int x = body.LastIndexOf(" x", System.StringComparison.Ordinal);
                if (x > 0 && int.TryParse(body.Substring(x + 2), out int parsed)) { amount = parsed; body = body.Substring(0, x); }
                AddToast(FindItem(body), body, amount);
            }

            // the quick slots wake up when the weapon changes
            int eq = gm.Weapons ? gm.Weapons.EquippedSlot : -1;
            if (eq != lastEquipped) { lastEquipped = eq; hotbarActive = Time.time; weaponActive = Time.time; }

            // Immersed HUD: clusters show when something about them changes
            if (s.health < prevHealthSeen - 0.01f || s.health > prevHealthSeen + 0.5f || s.bleeding || s.stamina < s.maxStamina - 0.5f || s.hunger < 25f || s.thirst < 25f)
                vitalsActive = Time.time;
            prevHealthSeen = s.health;
            var stack = gm.Weapons ? gm.Weapons.EquippedStack : null;
            int ammoNow = stack != null && stack.IsFirearm ? stack.ammo : -1;
            if (ammoNow != lastAmmo) { if (lastAmmo >= 0 && ammoNow < lastAmmo) firedAt = Time.time; lastAmmo = ammoNow; weaponActive = Time.time; }
            if (gm.Weapons && (gm.Weapons.IsReloading || Time.time - gm.Weapons.LastHitTime < 0.5f)) weaponActive = Time.time;
            if (stack != null && stack.IsFirearm && stack.ammo <= Mathf.CeilToInt(stack.MagSize * 0.3f)) weaponActive = Time.time;

            if (s.IsDead && !wasDead) deathAt = Time.unscaledTime;
            wasDead = s.IsDead;
        }

        float vitalsActive, weaponActive, firedAt = -10f, prevHealthSeen;
        bool wasDead;

        /// <summary>How visible a cluster is: always 1 in the Survivor layout; in Immersed it fades 4 s after its last change.</summary>
        static float Contextual(float lastActive) => GameSettings.HudPreset == 0 ? 1f : Mathf.Clamp01(1f - (Time.time - lastActive - 4f) / 0.6f);

        ItemDefinition FindItem(string displayName)
        {
            if (!gm.database) return null;
            if (byName.Count == 0)
            {
                foreach (var d in gm.database.items) if (d && !byName.ContainsKey(d.displayName)) byName[d.displayName] = d;
                foreach (var w in gm.database.Weapons) if (w && !byName.ContainsKey(w.displayName)) byName[w.displayName] = w;
            }
            byName.TryGetValue(displayName, out var def);
            if (!def)
                foreach (var kv in byName) if (displayName.EndsWith(kv.Key)) { def = kv.Value; break; }   // "Spiked Baseball Bat"
            return def;
        }

        // =====================================================================================
        // what the UI costs on the main thread: every OnGUI pass of a frame added up, smoothed (shown with F7)
        static readonly System.Diagnostics.Stopwatch guiWatch = new System.Diagnostics.Stopwatch();
        public static float GuiMsPerFrame { get; private set; }
        double guiAccum;
        int guiFrame = -1;

        void OnGUI()
        {
            if (Time.frameCount != guiFrame)
            {
                if (guiFrame >= 0) GuiMsPerFrame = Mathf.Lerp(GuiMsPerFrame, (float)guiAccum, 0.1f);
                guiAccum = 0;
                guiFrame = Time.frameCount;
            }
            guiWatch.Restart();
            try { DrawGUI(); }
            finally { guiWatch.Stop(); guiAccum += guiWatch.Elapsed.TotalMilliseconds; }
        }

        void DrawGUI()
        {
            gm = GameManager.I;
            if (!gm || !gm.Player || !gm.Stats) return;
            if (!portrait) portrait = Resources.Load<Texture2D>("UI/Portrait");
            baseScale = Screen.height / RefHeight;
            UIStyles.HoverHint = null;

            if (gm.InMenu)
            {
                SetScale(baseScale);
                DrawMenuLayer();
                DrawFadeOverlay();
                return;
            }

            // the in-game HUD honours the HUD scale option; menus and the inventory keep the base scale
            SetScale(baseScale * GameSettings.HudScale);
            DrawDamageOverlay();
            if (gm.Stats.IsDead)
            {
                SetScale(baseScale);
                DrawDeath();
                DrawFadeOverlay();
                return;
            }

            // the inventory covers the whole screen, so the in-game HUD stays out of it
            UIStyles.WorldText = true;
            bool immersed = GameSettings.HudPreset == 1;
            if (!gm.InventoryOpen && !gm.Paused)
            {
                if (!immersed) DrawCompass();
                DrawSectionCard();
                DrawRegion();
                DrawCrosshair();
                DrawDamageDirections();
                DrawInteraction();
                DrawPlacement();
                WithAlpha(Contextual(vitalsActive), DrawVitals);
                // quick slots: full strength for a few seconds after a weapon switch, quiet otherwise
                WithAlpha(immersed ? Contextual(hotbarActive) : Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(1f - (Time.time - hotbarActive - 3f) / 0.8f)), DrawHotbar);
                WithAlpha(Contextual(weaponActive), DrawWeaponPanel);
                DrawVehicle();
                DrawObjective();
                DrawToasts();
            }
            if (!gm.Paused)
            {
                DrawEvent();
                DrawCraftingProgress();
                DrawNotes();
            }
            if (gm.ShowFps) UIStyles.T(new Rect(W - Side - 300, 12, 300, 20), $"{fps:0} FPS   ·   UI {GuiMsPerFrame.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} MS   ·   {Zombie.All.Count} ZOMBIES", UIStyles.XS, Wt.SemiBold, UIStyles.Muted, TextAnchor.UpperRight);
            if (gm.Stats.GodMode) UIStyles.T(new Rect(Side, 12, 300, 20), "GOD MODE", UIStyles.XS, Wt.Bold, UIStyles.Accent);
            UIStyles.WorldText = false;

            SetScale(baseScale);
            if (gm.InventoryOpen) DrawInventory();
            if (gm.Paused) DrawPause();
            else if (gm.ShowSettings) DrawSettings();
            if (gm.ShowHelp) DrawHelp();
            DrawConfirm();
            DrawFadeOverlay();
        }

        // =====================================================================================
        // overlays
        void DrawDamageOverlay()
        {
            var s = gm.Stats;
            float low = s.health < 35f && !s.IsDead ? (0.6f + 0.4f * Mathf.Sin(Time.time * 4f)) * (1f - s.health / 35f) : 0f;
            float a = Mathf.Clamp01(s.HurtFlash * 0.7f + low * 0.7f);
            if (a > 0.01f) UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0.55f, 0.02f, 0.02f, a));
            if (s.bleeding && !s.IsDead)
                UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0.4f, 0f, 0f, 0.16f + 0.08f * Mathf.Sin(Time.time * 3f)));
        }

        /// <summary>Red crescents around the crosshair pointing at whatever hit you, fading over a second and a half.</summary>
        void DrawDamageDirections()
        {
            if (hits.Count == 0) return;
            var t = gm.Player.transform;
            Vector3 fwd = t.forward; fwd.y = 0f;
            var c = new Vector2(W * 0.5f, H * 0.5f);
            var m = GUI.matrix;
            for (int i = hits.Count - 1; i >= 0; i--)
            {
                float age = Time.time - hits[i].time;
                if (age > 1.6f) { hits.RemoveAt(i); continue; }
                Vector3 d = hits[i].from - t.position; d.y = 0f;
                if (d.sqrMagnitude < 0.0001f || fwd.sqrMagnitude < 0.0001f) continue;
                float ang = Vector3.SignedAngle(fwd, d, Vector3.up);
                float a = (1f - Mathf.Clamp01((age - 0.35f) / 1.25f)) * (0.55f + 0.45f * hits[i].strength);
                float pop = 1f + 0.18f * Mathf.Exp(-age * 12f);
                GUIUtility.RotateAroundPivot(ang, c);
                // on a ring at 0.36 of the screen height: it points without covering the middle third
                float w = 340f * pop, h = 70f * pop, r = 0.36f * H;
                UIStyles.Tex(new Rect(c.x - w * 0.5f, c.y - r - h * 0.5f, w, h), UIStyles.Arc, new Color(0f, 0f, 0f, a * 0.45f));
                UIStyles.Tex(new Rect(c.x - w * 0.5f, c.y - r - h * 0.5f - 2f, w, h), UIStyles.Arc, new Color(0.85f, 0.08f, 0.05f, a));
                GUI.matrix = m;
            }
        }

        // =====================================================================================
        // top centre: compass, clock, horde countdown, place names
        void DrawCompass()
        {
            float cw = 480f, cx = (W - cw) * 0.5f, cy = 20f;
            UIStyles.Tex(new Rect(cx - 220, -90, cw + 440, 260), UIStyles.Radial, new Color(0, 0, 0, 0.5f));
            float yaw = gm.Player.transform.eulerAngles.y;
            float span = 75f;
            for (int d = 0; d < 360; d += 15)
            {
                float delta = Mathf.DeltaAngle(yaw, d);
                if (Mathf.Abs(delta) > span) continue;
                float x = cx + cw * 0.5f + delta / span * cw * 0.5f;
                float alpha = Mathf.Clamp01(1.2f - Mathf.Abs(delta) / span);
                string label = d == 0 ? "N" : d == 90 ? "E" : d == 180 ? "S" : d == 270 ? "W" : d % 45 == 0 ? (d == 45 ? "NE" : d == 135 ? "SE" : d == 225 ? "SW" : "NW") : null;
                if (label != null)
                    UIStyles.T(new Rect(x - 20, cy, 40, 22), label, label.Length == 1 ? UIStyles.M : UIStyles.S, Wt.Bold, A(label == "N" ? UIStyles.Accent : label.Length == 1 ? UIStyles.Text : UIStyles.Muted, alpha), TextAnchor.MiddleCenter);
                else UIStyles.Rect(new Rect(x - 0.5f, cy + 8, 1, 7), A(UIStyles.Faint, alpha));
            }
            UIStyles.Rect(new Rect(cx, cy + 27, cw, 1), A(UIStyles.Hairline, 0.8f));
            UIStyles.Rect(new Rect(cx + cw * 0.5f - 1, cy + 23, 2, 9), UIStyles.Accent);

            // place and clock on one quiet line: "WOODFIELD STREET  ·  DAY 2  ·  21:40"
            var dn = DayNightCycle.I;
            string place = string.IsNullOrEmpty(gm.CurrentRegion) ? "" : gm.CurrentRegion.ToUpperInvariant();
            string clock = dn ? dn.ClockText() : "";
            bool night = dn && dn.IsNight;
            string line = place.Length > 0 && clock.Length > 0 ? place + "   ·   " + clock : place + clock;
            // one label, not one per letter: this line is on screen all the time
            UIStyles.T(new Rect(0, cy + 36, W, 22), line, UIStyles.XS, Wt.Bold, night ? UIStyles.Blue : UIStyles.Muted, TextAnchor.UpperCenter);
            var dir = ZombieDirector.I;
            if (dir)
            {
                string hs = dir.HordeStatus;
                bool soon = dir.HordeNightActive || hs.EndsWith("TONIGHT");
                if (!string.IsNullOrEmpty(hs))
                {
                    // the horde indicator: a pulsing red pill on the night (or while it runs), a quiet line before
                    if (soon) Pill(W * 0.5f, cy + 60, hs, UIStyles.Red, 0.8f + 0.2f * Mathf.Sin(Time.time * 6.28f));
                    else UIStyles.T(new Rect(0, cy + 60, W, 22), hs, UIStyles.XS, Wt.Bold, UIStyles.Muted, TextAnchor.UpperCenter);
                }
            }
            DrawBossBar(cy + 84);
        }

        /// <summary>The horde-night boss's health, while it is alive and near.</summary>
        void DrawBossBar(float y)
        {
            var b = Zombie.Boss;
            if (!b || b.IsDead || !gm.Player || Vector3.Distance(b.transform.position, gm.Player.transform.position) > 140f) return;
            float w = 560f, x = (W - w) * 0.5f;
            UIStyles.Tracked(new Rect(0, y, W, 22), b.bossName.ToUpperInvariant(), UIStyles.M, Wt.Bold, UIStyles.Text, 2f, TextAnchor.UpperCenter);
            UIStyles.Rect(new Rect(x - 2, y + 28, w + 4, 12), new Color(0, 0, 0, 0.6f));
            UIStyles.SegBar(new Rect(x, y + 30, w, 8), Mathf.Clamp01(b.health / Mathf.Max(1f, b.maxHealth)), 20, 2f, new Color(0.82f, 0.1f, 0.07f), new Color(1, 1, 1, 0.08f));
        }

        /// <summary>Small place name and its flavour line under the compass when you walk into a named area.</summary>
        void DrawRegion()
        {
            if (Time.time - sectionCardTime < 6f) return;   // the section card is talking
            float age = Time.time - gm.RegionChangedTime;
            float a = Fade(age, 5f, 0.5f, 1.2f);
            if (a <= 0f || string.IsNullOrEmpty(gm.CurrentRegion) || gm.CurrentRegion == gm.wildernessName) return;
            string flavour = RegionFlavour(gm.CurrentRegion);
            float y = 132f + (1f - Ease(age / 0.5f)) * 6f;
            UIStyles.Tex(new Rect(W * 0.5f - 380, y - 16, 760, 96), UIStyles.Radial, new Color(0, 0, 0, 0.4f * a));
            UIStyles.Tracked(new Rect(0, y, W, 32), gm.CurrentRegion.ToUpperInvariant(), UIStyles.L, Wt.Bold, A(UIStyles.Text, a), 3f, TextAnchor.MiddleCenter);
            // bilingual: the section in English and Welsh under the place name
            int sec = UIContent.SectionAt(gm.Player.transform.position);
            if (sec >= 0) UIStyles.Tracked(new Rect(0, y + 34, W, 22), (UIContent.Sections[sec].name + "  ·  " + UIContent.Sections[sec].welsh).ToUpperInvariant(), UIStyles.XS, Wt.Bold, A(UIStyles.Text, a * 0.8f), 2.4f, TextAnchor.MiddleCenter);
            float lw = 46f * Ease(age / 0.8f);
            UIStyles.Rect(new Rect(W * 0.5f - lw, y + 60, lw * 2f, 2), A(UIStyles.Accent, a * 0.7f));
            if (!string.IsNullOrEmpty(flavour))
                UIStyles.T(new Rect(0, y + 68, W, 28), flavour, UIStyles.M, Wt.Medium, A(UIStyles.Text, a * 0.85f), TextAnchor.UpperCenter);
        }

        readonly Dictionary<string, string> flavourCache = new Dictionary<string, string>();
        string RegionFlavour(string name)
        {
            if (flavourCache.TryGetValue(name, out var f)) return f;
            f = null;
            if (gm.regions != null)
                foreach (var r in gm.regions) if (r && r.regionName == name) { f = r.flavor; break; }
            flavourCache[name] = f;
            return f;
        }

        /// <summary>The big card when you cross into one of the five sections: "MORRISTON / Treforys / one line".</summary>
        void DrawSectionCard()
        {
            if (sectionCardIndex < 0) return;
            float age = Time.time - sectionCardTime;
            float a = Fade(age, 6f, 0.9f, 1.4f);
            if (a <= 0f) return;
            var sec = UIContent.Sections[sectionCardIndex];
            float y = H * 0.2f;
            float rise = (1f - Ease(age / 1.2f)) * 10f;
            UIStyles.Tex(new Rect(W * 0.5f - 620, y - 70, 1240, 300), UIStyles.Radial, new Color(0, 0, 0, 0.72f * a));
            UIStyles.Tracked(new Rect(0, y + rise, W, 20), "ENTERING", UIStyles.XS, Wt.Bold, A(UIStyles.Text, a * 0.8f), 5f, TextAnchor.MiddleCenter);
            UIStyles.Tracked(new Rect(0, y + 22 + rise, W, 76), sec.name.ToUpperInvariant(), 68, Wt.Bold, A(UIStyles.Text, a), 6f, TextAnchor.MiddleCenter);
            float lw = 160f * Ease((age - 0.3f) / 1.1f);
            UIStyles.Rect(new Rect(W * 0.5f - lw, y + 104 + rise, lw * 2f, 2), A(UIStyles.Accent, a));
            UIStyles.Tracked(new Rect(0, y + 112 + rise, W, 30), sec.welsh.ToUpperInvariant(), UIStyles.M, Wt.SemiBold, A(UIStyles.Accent, a), 4f, TextAnchor.MiddleCenter);
            UIStyles.T(new Rect(0, y + 146 + rise, W, 34), sec.line, UIStyles.L, Wt.SemiBold, A(UIStyles.Text, 0.85f * a * Mathf.Clamp01((age - 0.6f) / 0.6f)), TextAnchor.UpperCenter);
        }

        /// <summary>Starts the card for a section by index (loading-screen exit, screenshots).</summary>
        public void ShowSectionCard(int index)
        {
            if (index < 0 || index >= UIContent.Sections.Length) return;
            sectionCardIndex = index;
            sectionCardTime = Time.time;
        }

        /// <summary>Director announcements (night falls, dawn, a horde, a rush): the crescendo banner.</summary>
        void DrawEvent()
        {
            var d = ZombieDirector.I;
            if (!d || string.IsNullOrEmpty(d.LastEvent)) return;
            float age = Time.time - d.LastEventTime;
            float a = Fade(age, 4.5f, 0.25f, 1f);
            if (a <= 0f) return;
            bool danger = d.LastEvent.Contains("HORDE") || d.LastEvent.Contains("NIGHT") || d.LastEvent.Contains("RUSH");
            Color c = danger ? UIStyles.Red : UIStyles.Accent;
            float y = H * 0.3f;
            float w = 900f * (0.9f + 0.1f * Ease(age / 0.4f));
            UIStyles.Tex(new Rect(W * 0.5f - w * 0.6f, y - 50, w * 1.2f, 160), UIStyles.Radial, new Color(danger ? 0.18f : 0f, 0f, 0f, 0.8f * a));
            UIStyles.Rect(new Rect(W * 0.5f - w * 0.32f, y, w * 0.64f, 1), A(c, a * 0.8f));
            UIStyles.Rect(new Rect(W * 0.5f - w * 0.32f, y + 58, w * 0.64f, 1), A(c, a * 0.8f));
            UIStyles.Tracked(new Rect(0, y + 6, W, 48), d.LastEvent, UIStyles.L + 6, Wt.Bold, A(UIStyles.Text, a), 3f, TextAnchor.MiddleCenter);
            if (danger) UIStyles.Rect(new Rect(W * 0.5f - 30, y + 62, 60, 3), A(UIStyles.Red, a));
        }

        /// <summary>Objective block, top left: set by <see cref="ShowObjective"/>; horde nights put up their own.</summary>
        void DrawObjective()
        {
            string title = objTitle, detail = objDetail;
            float since = objSince;
            var dir = ZombieDirector.I;
            if (dir && dir.HordeNightActive)
            {
                title = "Survive the horde";
                detail = dir.HordeStatus.Contains("WAVE") ? dir.HordeStatus.Substring(dir.HordeStatus.IndexOf("WAVE", System.StringComparison.Ordinal)).ToLowerInvariant() : "Hold out until dawn";
                detail = detail.Length > 0 ? char.ToUpperInvariant(detail[0]) + detail.Substring(1) : detail;
                since = -100f;
            }
            else if (string.IsNullOrEmpty(title) || (objUntil > 0f && Time.time > objUntil + 1f)) return;
            float a = objUntil > 0f && !(dir && dir.HordeNightActive) ? Mathf.Clamp01((objUntil + 1f - Time.time) / 1f) : 1f;
            a *= Mathf.Clamp01((Time.time - since) / 0.5f + (since < 0 ? 1f : 0f));
            float x = Side, y = 40f;
            float slide = (1f - Ease((Time.time - since) / 0.6f)) * -20f;
            UIStyles.SoftShade(new Rect(0, y - 24, 640, 112), 0.55f * a, true);
            UIStyles.Rect(new Rect(x + slide, y + 2, 3, 14), A(UIStyles.Accent, a));
            UIStyles.Tracked(new Rect(x + 12 + slide, y, 400, 18), "OBJECTIVE", UIStyles.XS, Wt.Bold, A(UIStyles.Accent, a), 2.4f);
            UIStyles.T(new Rect(x + slide, y + 22, 520, 28), title, UIStyles.L - 2, Wt.SemiBold, A(UIStyles.Text, a));
            if (!string.IsNullOrEmpty(detail)) UIStyles.T(new Rect(x + slide, y + 50, 520, 24), detail, UIStyles.M - 2, Wt.Medium, A(UIStyles.Muted, a));
        }

        // =====================================================================================
        // crosshair, hit markers, prompts
        void DrawCrosshair()
        {
            var wh = gm.Weapons;
            var w = wh.Current;
            float cx = W * 0.5f, cy = H * 0.5f;
            if (w.IsFirearm)
            {
                float a = 1f - Mathf.Clamp01((wh.AimT - 0.3f) / 0.35f);
                // Immersed: the lines only while firing or raising the sights; a faint dot otherwise
                if (GameSettings.HudPreset == 1) a *= Mathf.Max(Mathf.Clamp01(1f - (Time.time - firedAt - 0.6f) / 0.4f), Mathf.Clamp01(wh.AimT * 3f), 0.25f);
                if (a > 0.01f)
                {
                    float fov = gm.Player.cam ? gm.Player.cam.fieldOfView : 60f;
                    float r = Mathf.Tan(wh.CurrentSpread * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * (H * 0.5f);
                    r = Mathf.Clamp(r, 5f, 150f);
                    Color c = A(Color.white, a * 0.9f), sh = A(Color.black, a * 0.6f);
                    float len = 8f, th = 2f;
                    void Line(Rect rr) { UIStyles.Rect(new Rect(rr.x - 1, rr.y - 1, rr.width + 2, rr.height + 2), sh); UIStyles.Rect(rr, c); }
                    Line(new Rect(cx - th / 2, cy - r - len, th, len));
                    Line(new Rect(cx - th / 2, cy + r, th, len));
                    Line(new Rect(cx - r - len, cy - th / 2, len, th));
                    Line(new Rect(cx + r, cy - th / 2, len, th));
                    UIStyles.Rect(new Rect(cx - 1.5f, cy - 1.5f, 3, 3), sh);
                    UIStyles.Rect(new Rect(cx - 1f, cy - 1f, 2, 2), c);
                }
                var s = wh.EquippedStack;
                if (wh.IsJammed) Pill(cx, cy + 44, "JAMMED  ·  R TO CLEAR", UIStyles.Red, 1f);
                else if (s != null && s.IsFirearm && s.ammo == 0 && !wh.IsReloading)
                {
                    bool any = w.ammo && gm.Inventory.Count(w.ammo) > 0;
                    Pill(cx, cy + 44, any ? "RELOAD  ·  R" : "NO AMMO", UIStyles.Red, 0.75f + 0.25f * Mathf.Sin(Time.time * 6f));
                }
            }
            else
            {
                UIStyles.Tex(new Rect(cx - 4, cy - 4, 8, 8), UIStyles.Radial, new Color(0, 0, 0, 0.5f));
                UIStyles.Tex(new Rect(cx - 2.5f, cy - 2.5f, 5, 5), UIStyles.Radial, new Color(1, 1, 1, 0.95f));
            }

            // hit marker: four short diagonal ticks that punch out on every hit; red and bigger on a kill,
            // yellow on a headshot
            float hitAge = Time.time - wh.LastHitTime;
            bool kill = wh.LastHitKill, head = wh.LastHitHead;
            float life = kill ? 0.45f : 0.24f;
            if (hitAge < life)
            {
                if (!hitCore) BuildHitMarker();
                float t = hitAge / life;
                float a = 1f - t * t * t;
                float pop = 1f + (kill ? 0.4f : 0.25f) * Mathf.Exp(-hitAge * 30f);
                float size = HitTexUnits * pop * (kill ? 1.3f : head ? 1.12f : 1f);
                var r = new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size);
                Color c = kill ? new Color(0.95f, 0.12f, 0.1f, a) : head ? new Color(1f, 0.86f, 0.35f, a) : new Color(1f, 1f, 1f, a);
                UIStyles.Tex(r, hitEdge, new Color(0f, 0f, 0f, a * 0.6f));
                UIStyles.Tex(r, hitCore, c);
            }
        }

        /// <summary>A small solid label centred on x: danger and warnings are coloured shapes with dark text, never
        /// small coloured text over the world (it fails contrast over bright sky and fog).</summary>
        static void Pill(float cx, float y, string text, Color c, float alpha)
        {
            float tw = UIStyles.TrackedWidth(text, UIStyles.XS, Wt.Bold, 1.6f);
            var r = new Rect(cx - tw * 0.5f - 12, y, tw + 24, 26);
            UIStyles.Panel(new Rect(r.x + 1, r.y + 2, r.width, r.height), new Color(0, 0, 0, 0.4f * alpha), true);
            UIStyles.Panel(r, A(c, 0.95f * alpha), true);
            bool was = UIStyles.WorldText;
            UIStyles.WorldText = false;
            UIStyles.Tracked(r, text, UIStyles.XS, Wt.Bold, A(UIStyles.Ink, alpha), 1.6f, TextAnchor.MiddleCenter, false);
            UIStyles.WorldText = was;
        }

        static Texture2D hitCore, hitEdge;
        const float HitTexUnits = 36f;   // the hit marker texture spans this many HUD units at normal size

        /// <summary>
        /// Anti-aliased hit marker: four diagonal ticks around a small gap, drawn once into a texture (plus a wider
        /// copy for the dark outline).
        /// </summary>
        static void BuildHitMarker()
        {
            const int N = 128;
            float px = N / HitTexUnits;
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
            // prompts look like "[E] Open Fridge" / "Hold [E] Search Car Trunk": the key becomes a key cap
            string p = it.Prompt;
            bool hold = p.StartsWith("Hold ");
            string action = p.Replace("Hold ", "").Replace("[E] ", "").Replace("[E]", "").Trim();
            bool can = it.Target != null && it.Target.CanInteract;
            string up = action.ToUpperInvariant();
            float tw = UIStyles.TrackedWidth(up, UIStyles.M, Wt.SemiBold, 1.4f);
            float w = 30 + 12 + tw, x = (W - w) * 0.5f, y = H * 0.5f + 64f;
            UIStyles.Tex(new Rect(x - 60, y - 16, w + 120, 60), UIStyles.Radial, new Color(0, 0, 0, 0.5f));
            UIStyles.KeyCap(new Rect(x, y, 30, 28), "E");
            UIStyles.Tracked(new Rect(x + 42, y, tw + 10, 28), up, UIStyles.M, Wt.SemiBold, can ? UIStyles.Text : UIStyles.Faint, 1.4f);
            if (hold)
            {
                UIStyles.Tracked(new Rect(x - 90, y, 80, 28), "HOLD", UIStyles.XS, Wt.Bold, UIStyles.Muted, 2f, TextAnchor.MiddleRight);
                UIStyles.Bar(new Rect(x, y + 36, w, 3), it.HoldProgress, UIStyles.Accent, new Color(1, 1, 1, 0.15f));
            }
        }

        void DrawPlacement()
        {
            var pc = PlacementController.I;
            if (!PlacementController.Active || pc == null) return;
            float y = H - Bottom - Tile - 72;
            UIStyles.Tracked(new Rect(0, y, W, 24), $"PLACING {pc.ItemName.ToUpperInvariant()}", UIStyles.M, Wt.Bold, pc.Valid ? UIStyles.Text : UIStyles.Red, 2f, TextAnchor.UpperCenter);
            UIStyles.Tracked(new Rect(0, y + 26, W, 20), pc.Valid ? "LMB PLACE   ·   WHEEL ROTATE   ·   RMB CANCEL" : "NO ROOM HERE  ·  FIND FLAT, OPEN GROUND", UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.6f, TextAnchor.UpperCenter);
        }

        // =====================================================================================
        // health (bottom-left): big number, segmented bar with a trail, status, then stamina, food and water
        void DrawVitals()
        {
            var s = gm.Stats;
            float x = Side, bottom = H - Bottom;
            UIStyles.SoftShade(new Rect(0, bottom - 190, 640, 190 + Bottom + 80), 0.62f, true);

            float hp01 = Mathf.Clamp01(s.health / s.maxHealth);
            // white, amber under 40%, red under 20% (plus length, the pulse and the heartbeat: never colour alone)
            bool critical = hp01 <= 0.2f;
            Color hc = hp01 > 0.4f ? UIStyles.Text : hp01 > 0.2f ? UIStyles.Accent : A(UIStyles.Red, 0.75f + 0.25f * Mathf.Sin(Time.time * 7f));

            // line 1: label and status chips
            float y = bottom - 132;
            UIStyles.Tracked(new Rect(x, y, 200, 18), "HEALTH", UIStyles.XS, Wt.Bold, UIStyles.Faint, 2.4f);
            float chipX = x + 82;
            // status chips: solid colour, dark letters (readable over any sky)
            void Chip(string text, Color c, Texture2D icon, float alpha = 1f)
            {
                float tw = UIStyles.TrackedWidth(text, UIStyles.XS, Wt.Bold, 1.6f);
                float w = tw + (icon ? 34 : 18);
                var r = new Rect(chipX, y - 3, w, 24);
                UIStyles.Panel(r, A(c, 0.95f * alpha), true);
                if (icon) UIStyles.Tex(new Rect(r.x + 7, r.y + 4, 16, 16), icon, A(UIStyles.Ink, alpha));
                bool was = UIStyles.WorldText; UIStyles.WorldText = false;
                UIStyles.Tracked(new Rect(r.x + (icon ? 26 : 9), r.y, tw + 4, 24), text, UIStyles.XS, Wt.Bold, A(UIStyles.Ink, alpha), 1.6f, TextAnchor.MiddleLeft, false);
                UIStyles.WorldText = was;
                chipX += w + 8;
            }
            if (critical) Chip("CRITICAL", UIStyles.Red, null, 0.75f + 0.25f * Mathf.Sin(Time.time * 7f));
            if (s.bleeding) Chip("BLEEDING", UIStyles.Red, UIStyles.Drop, 0.8f + 0.2f * Mathf.Sin(Time.time * 6f));
            if (s.hunger <= 15f) Chip("STARVING", UIStyles.Red, null);
            if (s.thirst <= 15f) Chip("PARCHED", UIStyles.Red, null);
            if (!s.CanSprint) Chip("WINDED", UIStyles.Accent, null);
            if (Flashlight.I && Flashlight.I.On) Chip("TORCH", UIStyles.Text, null, 0.85f);

            // line 2: the number and the bar
            string num = Mathf.CeilToInt(s.health).ToString();
            float numW = UIStyles.Measure(num, UIStyles.XXL + 8, Wt.Bold).x;
            UIStyles.T(new Rect(x - 2, y + 14, 140, 66), num, UIStyles.XXL + 8, Wt.Bold, hc);
            float bx = x + Mathf.Max(80f, numW + 14f);
            var bar = new Rect(bx, y + 50, 300, 12);
            UIStyles.Rect(new Rect(bar.x - 2, bar.y - 2, bar.width + 4, bar.height + 4), new Color(0, 0, 0, 0.45f));
            UIStyles.SegBar(bar, hp01, 10, 3f, hc, new Color(1, 1, 1, 0.1f), Mathf.Clamp01(healthGhost / s.maxHealth), new Color(0.85f, 0.85f, 0.85f, 0.55f));

            // line 3: stamina, food, water (each with its icon; dim when comfortable, red when it hurts)
            float my = bottom - 26;
            void Need(float mx, string iconId, string label, float v, Color c, bool warn)
            {
                var ic = Icon(iconId);
                bool low = v < 35f;
                float a = warn ? 1f : low ? 0.95f : 0.6f;
                if (ic) UIStyles.Tex(new Rect(mx, my - 6, 22, 22), ic, A(Color.white, a), ScaleMode.ScaleToFit);
                else UIStyles.Tracked(new Rect(mx, my - 6, 22, 22), label, UIStyles.XS, Wt.Bold, A(UIStyles.Text, a), 0f);
                Color col = warn ? A(UIStyles.Red, 0.6f + 0.4f * Mathf.Sin(Time.time * 5f)) : low ? UIStyles.Accent : A(c, 0.85f);
                UIStyles.Bar(new Rect(mx + 28, my + 3, 76, 4), v / 100f, col, new Color(1, 1, 1, 0.1f));
            }
            Need(x, "canned_beans", "F", s.hunger, new Color(0.9f, 0.66f, 0.35f), s.hunger < 15f);
            Need(x + 120, "water_bottle", "W", s.thirst, UIStyles.Blue, s.thirst < 15f);
            Need(x + 240, "energy_drink", "S", s.stamina / s.maxStamina * 100f, new Color(0.88f, 0.86f, 0.55f), !s.CanSprint);
        }

        // =====================================================================================
        // quick slots + item tiles
        void DrawTile(Rect r, ItemStack s, int hotkey, bool equipped, bool selectedTile, bool dim = false)
        {
            bool hover = r.Contains(Event.current.mousePosition) && gm.InventoryOpen;
            UIStyles.Panel(r, hover ? UIStyles.RowHover : UIStyles.RowBg, true);
            UIStyles.Outline(r, equipped ? A(UIStyles.Accent, 0.85f) : selectedTile ? A(UIStyles.Text, 0.6f) : UIStyles.Hairline);
            if (equipped) UIStyles.Rect(new Rect(r.x, r.yMax - 3, r.width, 3), UIStyles.Accent);
            if (hotkey > 0) UIStyles.T(new Rect(r.x + 6, r.y + 3, 20, 16), hotkey.ToString(), UIStyles.XS, Wt.Bold, equipped ? UIStyles.Accent : UIStyles.Faint, TextAnchor.UpperLeft, false);
            if (s == null || s.def == null) return;
            if (hover) hovered = s;
            var inner = new Rect(r.x + 7, r.y + 9, r.width - 14, r.height - 20);
            if (s.def.icon) UIStyles.Tex(inner, s.def.icon, dim ? new Color(1, 1, 1, 0.45f) : Color.white, ScaleMode.ScaleToFit);
            else UIStyles.T(new Rect(r.x + 4, r.y + 12, r.width - 8, r.height - 30), s.DisplayName, UIStyles.XS, Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleCenter);
            if (s.IsWeapon)
            {
                if (s.IsFirearm) UIStyles.T(new Rect(r.x + 4, r.yMax - 20, r.width - 8, 17), $"{s.ammo}", UIStyles.XS + 1, Wt.Bold, s.ammo == 0 ? UIStyles.Red : UIStyles.Text, TextAnchor.UpperRight);
                if (s.durability < 0.5f)
                    UIStyles.Rect(new Rect(r.x + 4, r.yMax - 6, (r.width - 8) * s.durability, 2), s.durability < 0.1f ? UIStyles.Red : UIStyles.Accent);
                int lvl = gm.Mastery.GetLevel(s.Weapon);
                if (lvl > 1) UIStyles.T(new Rect(r.xMax - 34, r.y + 3, 30, 16), $"M{lvl}", UIStyles.XS, Wt.Bold, gm.Mastery.CanModify(s.Weapon) ? UIStyles.Accent : UIStyles.Faint, TextAnchor.UpperRight, false);
            }
            else if (s.amount > 1)
                UIStyles.T(new Rect(r.x + 4, r.yMax - 20, r.width - 8, 17), "×" + s.amount, UIStyles.XS + 1, Wt.Bold, UIStyles.Text, TextAnchor.UpperRight);
        }

        void DrawHotbar()
        {
            var inv = gm.Inventory;
            const float t = 60f;
            float total = Inventory.HotbarSize * t + (Inventory.HotbarSize - 1) * Gap;
            float x0 = (W - total) * 0.5f, y = H - Bottom - t;
            for (int i = 0; i < Inventory.HotbarSize; i++)
                DrawTile(new Rect(x0 + i * (t + Gap), y, t, t), inv.Get(i), i + 1, gm.Weapons.EquippedSlot == i, false);
        }

        // =====================================================================================
        // weapon readout (bottom-right): name, calibre and mode; rounds as ticks; big loaded count, reserve
        void DrawWeaponPanel()
        {
            var wh = gm.Weapons;
            var w = wh.Current;
            var s = wh.EquippedStack;
            float right = W - Side, bottom = H - Bottom;
            UIStyles.SoftShade(new Rect(W - 680, bottom - 200, 680, 200 + Bottom + 80), 0.62f, false);

            if (wasReloading && !wh.IsReloading) ammoFlash = Time.time;
            wasReloading = wh.IsReloading;

            string name = (s != null ? s.DisplayName : w.displayName).ToUpperInvariant();
            string sub = w.IsFirearm ? (w.ammo ? w.ammo.caliber : "") : "MELEE";
            string mode = w.IsMelee ? "" : w.pellets > 1 ? "PUMP" : w.automatic ? "AUTO" : "SEMI";

            // line 1: name · calibre · mode, right-aligned
            float lineY = bottom - 134;
            float nameW = UIStyles.TrackedWidth(name, UIStyles.M, Wt.Bold, 1.6f);
            float subW = UIStyles.Measure(sub, UIStyles.S, Wt.SemiBold).x;
            float modeW = mode.Length > 0 ? UIStyles.TrackedWidth(mode, UIStyles.XS, Wt.Bold, 1.4f) + 16 : 0;
            float lx = right - nameW - 12 - subW - (modeW > 0 ? modeW + 10 : 0);
            UIStyles.Tracked(new Rect(lx, lineY, nameW + 4, 24), name, UIStyles.M, Wt.Bold, A(UIStyles.Text, 0.92f), 1.6f);
            UIStyles.T(new Rect(lx + nameW + 12, lineY + 2, subW + 4, 22), sub, UIStyles.S, Wt.SemiBold, UIStyles.Faint, TextAnchor.MiddleLeft);
            if (modeW > 0)
            {
                var mr = new Rect(right - modeW, lineY + 2, modeW, 20);
                UIStyles.Outline(mr, A(UIStyles.Text, 0.35f));
                UIStyles.Tracked(mr, mode, UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.4f, TextAnchor.MiddleCenter, false);
            }

            float numY = bottom - 96;
            var sil = s != null && s.def.silhouette ? s.def.silhouette : w.silhouette;
            if (w.IsFirearm && s != null)
            {
                int reserve = w.ammo ? gm.Inventory.Count(w.ammo) : 0;
                float lowFrac = s.ammo / (float)Mathf.Max(1, s.MagSize);
                Color ac = s.ammo == 0 ? UIStyles.Red : lowFrac <= 0.25f ? A(UIStyles.Accent, 0.75f + 0.25f * Mathf.Sin(Time.time * 6.28f)) : UIStyles.Text;
                if (wh.IsReloading) ac = A(UIStyles.Text, 0.35f);
                float flash = Mathf.Clamp01(1f - (Time.time - ammoFlash) / 0.15f);
                int big = Mathf.RoundToInt(64 * (1f + flash * 0.12f));
                string reserveText = $"/ {reserve}";
                var resSize = UIStyles.Measure(reserveText, UIStyles.L + 1, Wt.SemiBold);
                var resRect = new Rect(right - resSize.x - 2, numY + 30, resSize.x + 4, 32);
                UIStyles.T(resRect, reserveText, UIStyles.L + 1, Wt.SemiBold, reserve == 0 ? A(UIStyles.Text, 0.35f) : UIStyles.Muted);
                var numRect = new Rect(resRect.x - 8 - 120, numY - 4, 120, 70);
                UIStyles.T(numRect, s.ammo.ToString(), big, Wt.Bold, ac, TextAnchor.MiddleRight);
                // the baked silhouette is a square with the gun across its middle: show that middle band, large
                if (sil) UIStyles.TexUV(new Rect(numRect.x - 12 - 168, numY + 6, 168, 56), sil, A(UIStyles.Text, 0.9f), new Rect(0.02f, 0.33f, 0.96f, 0.34f));

                // the magazine as ticks: spent rounds dim (up to 40; bigger magazines in fives)
                int mag = Mathf.Max(1, s.MagSize);
                int per = mag > 40 ? 5 : 1;
                int ticks = Mathf.CeilToInt(mag / (float)per), live = Mathf.CeilToInt(s.ammo / (float)per);
                float tw = 4f, tg = 3f, total = ticks * tw + (ticks - 1) * tg;
                float tx = right - total;
                for (int i = 0; i < ticks; i++)
                {
                    bool on = i >= ticks - live;   // rounds leave from the left
                    UIStyles.Rect(new Rect(tx + i * (tw + tg), lineY + 30, tw, 12), on ? A(ac, 0.9f) : new Color(1, 1, 1, 0.12f));
                }

                if (wh.IsReloading)
                {
                    UIStyles.Tracked(new Rect(numRect.x - 148, numY + 70, 200, 18), "RELOADING", UIStyles.XS, Wt.Bold, UIStyles.Accent, 2f);
                    UIStyles.Bar(new Rect(numRect.x - 148, numY + 92, right - numRect.x + 148, 2), wh.ReloadProgress, UIStyles.Accent, new Color(1, 1, 1, 0.12f));
                }
                else DrawCondition(new Rect(right - 260, numY + 74, 260, 18), s, true);
            }
            else
            {
                if (sil && w.weaponClass != WeaponClass.Unarmed) UIStyles.Tex(new Rect(right - 190, numY - 4, 190, 64), sil, A(UIStyles.Text, 0.88f), ScaleMode.ScaleToFit);
                if (s != null && w.durabilityPerUse > 0f) DrawCondition(new Rect(right - 260, numY + 74, 260, 18), s, true);
            }
            // small mastery tag: the full breakdown lives in the inventory
            int lvl = gm.Mastery.GetLevel(w);
            gm.Mastery.GetProgress(w, out _, out int into, out int need);
            string tag = $"MASTERY {lvl}";
            float tagW = UIStyles.TrackedWidth(tag, UIStyles.XS, Wt.Bold, 1.6f);
            UIStyles.Tracked(new Rect(right - tagW, lineY - 26, tagW + 4, 18), tag, UIStyles.XS, Wt.Bold, gm.Mastery.IsMaster(w) ? UIStyles.Gold : UIStyles.Faint, 1.6f);
            UIStyles.Bar(new Rect(right - tagW - 70, lineY - 18, 60, 2), need > 0 ? into / (float)need : 1f, A(UIStyles.Gold, 0.8f), new Color(1, 1, 1, 0.1f));
        }

        /// <summary>The held weapon's condition: a bar and a percentage, amber then red as it wears, "BROKEN" at zero.</summary>
        void DrawCondition(Rect r, ItemStack s, bool alignRight)
        {
            float d = Mathf.Clamp01(s.durability);
            Color c = s.IsBroken ? UIStyles.Red : d < 0.25f ? A(UIStyles.Red, 0.7f + 0.3f * Mathf.Sin(Time.time * 6f)) : d < 0.6f ? UIStyles.Accent : A(UIStyles.Text, 0.55f);
            string label = s.IsBroken ? "BROKEN  ·  REPAIR IT" : $"CONDITION {Mathf.CeilToInt(d * 100f)}%";
            float bw = 70f;
            var bar = alignRight ? new Rect(r.xMax - bw, r.y + 7, bw, 4) : new Rect(r.x, r.y + 7, bw, 4);
            UIStyles.Bar(bar, d, c, new Color(1, 1, 1, 0.12f));
            var tr = alignRight ? new Rect(r.x, r.y, r.width - bw - 10, r.height) : new Rect(r.x + bw + 10, r.y, r.width - bw - 10, r.height);
            // the bar carries the colour; the words stay ink (amber when worn)
            Color tc = d < 0.6f || s.IsBroken ? UIStyles.Accent : A(UIStyles.Text, 0.7f);
            UIStyles.Tracked(tr, label, UIStyles.XS, Wt.Bold, tc, 1.4f, alignRight ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
        }

        void DrawCraftingProgress()
        {
            var cs = CraftingSystem.I;
            if (!cs || !cs.Active) return;
            float w = 300, x = (W - w) * 0.5f, y = H - Bottom - 64 - 48;
            UIStyles.Tracked(new Rect(x, y, w, 18), $"CRAFTING  {cs.Active.DisplayName.ToUpperInvariant()}", UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.6f, TextAnchor.UpperCenter);
            UIStyles.Bar(new Rect(x, y + 22, w, 3), cs.Progress, UIStyles.Accent, new Color(1, 1, 1, 0.15f));
        }

        /// <summary>Pickup toasts stacked above the weapon panel: icon, name, amount; slide in, fade out.</summary>
        void DrawToasts()
        {
            float right = W - Side, y = H - Bottom - 220;
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                var t = toasts[i];
                float age = Time.time - t.time;
                float a = Fade(age, 3.4f, 0.12f, 0.6f);
                if (age > 3.4f) { toasts.RemoveAt(i); continue; }
                float slide = (1f - Ease(age / 0.25f)) * 40f;
                string nm = t.name.ToUpperInvariant();
                float nw = UIStyles.TrackedWidth(nm, UIStyles.S, Wt.Bold, 1.2f);
                string amt = t.amount > 1 ? "×" + t.amount : "";
                float aw = amt.Length > 0 ? UIStyles.Measure(amt, UIStyles.M, Wt.Bold).x + 10 : 0;
                float w = 44 + nw + aw + 26;
                var r = new Rect(right - w + slide, y, w, 38);
                UIStyles.SoftShade(new Rect(r.x - 60, r.y - 6, r.width + 60 + Side, r.height + 12), 0.6f * a, false);
                UIStyles.Rect(new Rect(r.xMax - 3, r.y + 6, 3, r.height - 12), A(UIStyles.Accent, a));
                if (t.def && t.def.icon) UIStyles.Tex(new Rect(r.x + 4, r.y + 3, 32, 32), t.def.icon, A(Color.white, a), ScaleMode.ScaleToFit);
                UIStyles.Tracked(new Rect(r.x + 44, r.y, nw + 4, r.height), nm, UIStyles.S, Wt.Bold, A(UIStyles.Text, a), 1.2f);
                if (aw > 0) UIStyles.T(new Rect(r.x + 44 + nw + 10, r.y, aw, r.height), amt, UIStyles.M, Wt.Bold, A(UIStyles.Accent, a), TextAnchor.MiddleLeft);
                y -= 44;
            }
        }

        // ------------------------------------------------------------------ the car's gauges (UI003)
        // An instrument cluster: speedometer (mph: this is Wales) and a rev counter with its redline, needles with a
        // little weight, the gear between them, fuel and engine condition, warning lights. In the cockpit view the
        // car's own dials carry all of it, and only the key hints and the alarms stay on screen.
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
                    float a = Mathf.Clamp01((1f - d) * N * 0.5f);
                    if (ring) a *= Mathf.Clamp01((d - 0.955f) * N * 0.5f);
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
            if (v.Stalled) UIStyles.Tracked(new Rect(cx - 260, baseY - 270, 520, 30), "STALLED  ·  CLUTCH (C) + R", UIStyles.L, Wt.Bold, UIStyles.Red, 2f, TextAnchor.UpperCenter);
            if (v.Drifting) UIStyles.T(new Rect(cx - 220, baseY - 238, 440, 26), $"DRIFT  {Mathf.Abs(v.SlipAngle):0}°", UIStyles.M, Wt.Bold, A(UIStyles.Accent, 0.75f + 0.25f * Mathf.Sin(Time.time * 10f)), TextAnchor.UpperCenter);
            UIStyles.Tracked(new Rect(cx - 520, baseY - 14, 1040, 16), keys, UIStyles.XS, Wt.Bold, UIStyles.Faint, 1f, TextAnchor.UpperCenter);
            if (v.InCockpit) return;

            if (!gaugeDisc) { gaugeDisc = Circle(false); gaugeRing = Circle(true); }
            const float R = 88f;
            float cy = baseY - 30f - R;
            var speedC = new Vector2(cx - R - 78f, cy);
            var revC = new Vector2(cx + R + 78f, cy);
            Dial(speedC, R, gSpeed / 160f, 8, 2, new[] { "0", "20", "40", "60", "80", "100", "120", "140", "160" }, 2f, "MPH", $"{gSpeed:0}");
            Dial(revC, R, gRpm / 8000f, 8, 2, new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8" }, v.redline / 8000f, "x1000 RPM", null);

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

        /// <summary>Messages, top left under the objective: newest first, coloured edge by kind. Pickups go to the toasts.</summary>
        void DrawNotes()
        {
            bool obj = !string.IsNullOrEmpty(objTitle) && (objUntil <= 0f || Time.time < objUntil + 1f) || (ZombieDirector.I && ZombieDirector.I.HordeNightActive);
            float y = obj ? 136f : 44f;
            int shown = 0;
            for (int i = gm.notes.Count - 1; i >= 0 && shown < 5; i--)
            {
                var n = gm.notes[i];
                if (n.text != null && n.text.StartsWith("+ ")) continue;
                float age = Time.time - n.time;
                float a = Fade(age, 6f, 0.12f, 1f);
                if (a <= 0) continue;
                float slide = (1f - Ease(age / 0.25f)) * -24f;
                var st = UIStyles.Style(UIStyles.M, Wt.Medium, TextAnchor.MiddleLeft, true);
                float w = Mathf.Min(640f, UIStyles.Measure(n.text, UIStyles.M, Wt.Medium).x + 8f);
                float h = Mathf.Max(30f, st.CalcHeight(new GUIContent(n.text), w) + 6f);
                UIStyles.SoftShade(new Rect(0, y - 10, w + Side + 140, h + 20), 0.55f * a, true);
                UIStyles.Rect(new Rect(Side + slide, y + 4, 3, h - 8), A(n.color, a));
                UIStyles.Text2(new Rect(Side + 14 + slide, y, w, h), n.text, st, A(UIStyles.Text, a));
                y += h + 6;
                shown++;
            }
        }
    }
}
