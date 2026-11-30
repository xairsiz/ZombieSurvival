using System.Collections.Generic;
using UnityEngine;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// The Tab screen's inventory page, rework 2 (UI005). Three panes side by side, as the survival games we studied
    /// lay them out (research A7, S3):
    ///   NEARBY (left): the open container or the ground within reach, switched by tabs with their glyphs, as a grid.
    ///   SURVIVOR (centre): condition (health, stamina, needs, every status icon with its name), equipment (hands,
    ///     back, light), the five quick slots, and the selected item's card with its actions.
    ///   CARRIED (right): one titled grid per container you carry (pockets, the bag, the Pack Mule slots), with slots
    ///     used and the load in kilograms.
    /// Every item is a cell with its rendered icon. Drag between cells and panes (a drag starts after 4 px), double-
    /// click to use, take or store, Ctrl+click to move to the other side, right-click for every action, drop outside
    /// to put it on the ground. Hover for a tooltip with the item's stats. Rules are unchanged: one item or stack per
    /// slot, slots 0-4 are the quick slots, the rest are pockets, then the bag, then the Pack Mule slots.
    /// </summary>
    public partial class HUD
    {
        enum Src { None, Inv, Cont, Ground }

        struct CellHit { public Rect r; public Src src; public int index; }

        const float Cell = 60f, Pitch = 66f;
        const float PaneW = 544f, MidW = 640f, PaneGap = 40f;

        readonly List<CellHit> cells = new List<CellHit>(96);
        readonly List<WorldItem> nearby = new List<WorldItem>(16);
        static readonly Collider[] nearbyHits = new Collider[64];

        Src dragSrc = Src.None;
        int dragIndex = -1;
        Vector2 dragStart;
        bool dragging;
        float lastClickAt;
        int lastClickIndex = -1;
        Src lastClickSrc;
        bool devHold;               // the screenshot tour holds a drag open whatever the mouse does
        LootContainer lastCont;
        int nearScroll;
        Src cardSrc = Src.None;     // a selected item outside your inventory (preview card with TAKE)
        int cardIndex = -1;

        Rect paneNear, paneYou, paneCarried, handsRect, backRect, lightRect, cardRect;

        // context menu (right-click)
        bool menuOpen;
        Rect menuRect;
        Src menuSrc;
        int menuIndex;
        readonly List<string> menuItems = new List<string>(8);

        /// <summary>Items lying within reach, nearest first.</summary>
        void GatherNearby()
        {
            nearby.Clear();
            if (!gm.Player) return;
            var p = gm.Player.transform.position + Vector3.up * 0.8f;
            int n = Physics.OverlapSphereNonAlloc(p, 2.8f, nearbyHits, 1 << Layers.Interactable, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var wi = nearbyHits[i] ? nearbyHits[i].GetComponentInParent<WorldItem>() : null;
                if (wi && wi.stack != null && wi.stack.def != null && !nearby.Contains(wi)) nearby.Add(wi);
            }
            nearby.Sort((a, b) => (a.transform.position - p).sqrMagnitude.CompareTo((b.transform.position - p).sqrMagnitude));
        }

        void DrawInventoryTabs(float y)
        {
            var st = gm.OpenedStation;
            int pts = gm.Skills ? gm.Skills.Points : 0;
            float x0 = Mathf.Max(56f, (W - (PaneW * 2 + MidW + PaneGap * 2)) * 0.5f);
            float tx = x0;
            float TabW(string s) => UIStyles.TrackedWidth(s.ToUpperInvariant(), UIStyles.M, Wt.SemiBold, 1.4f) + 36f;
            string craft = st ? st.stationName : "Crafting";
            string skills = pts > 0 ? $"Skills  +{pts}" : "Skills";
            float w;
            if (UIStyles.Tab(new Rect(tx, y, w = TabW("Inventory"), 44), "Inventory", tab == Tab.Item)) { tab = Tab.Item; gm.CraftingTab = false; }
            tx += w + 8;
            if (UIStyles.Tab(new Rect(tx, y, w = TabW(craft), 44), craft, tab == Tab.Crafting)) { tab = Tab.Crafting; gm.CraftingTab = true; }
            tx += w + 8;
            if (UIStyles.Tab(new Rect(tx, y, w = TabW("Mastery"), 44), "Mastery", tab == Tab.Mastery)) { tab = Tab.Mastery; gm.CraftingTab = false; }
            tx += w + 8;
            if (UIStyles.Tab(new Rect(tx, y, w = TabW(skills), 44), skills, tab == Tab.Skills)) { tab = Tab.Skills; gm.CraftingTab = false; }
            // the survivor's line, right-aligned on the tab row
            string line = $"DAY {(DayNightCycle.I ? DayNightCycle.I.Day : 1)}   ·   LEVEL {(gm.Skills ? gm.Skills.Level : 1)}   ·   ALIVE {FormatTime(gm.AliveTime)}";
            float lw = UIStyles.TrackedWidth(line, UIStyles.XS, Wt.Bold, 1.6f);
            UIStyles.Tracked(new Rect(x0 + PaneW * 2 + MidW + PaneGap * 2 - lw, y + 13, lw + 4, 20), line, UIStyles.XS, Wt.Bold, UIStyles.Faint, 1.6f);
        }

        // =====================================================================================
        void DrawLootView(LootContainer cont, float top)
        {
            var inv = gm.Inventory;
            var e = Event.current;
            if (cont != lastCont) { lastCont = cont; nearScroll = 0; cardSrc = Src.None; }
            GatherNearby();
            bool groundView = !cont;
            cells.Clear();
            ClearTip();

            float x0 = Mathf.Max(56f, (W - (PaneW * 2 + MidW + PaneGap * 2)) * 0.5f);
            float bottom = H - 84f;
            paneNear = new Rect(x0, top, PaneW, bottom - top);
            paneYou = new Rect(paneNear.xMax + PaneGap, top, MidW, bottom - top);
            paneCarried = new Rect(paneYou.xMax + PaneGap, top, PaneW, bottom - top);

            // a right-click menu sits on top of everything: it takes the click first
            if (menuOpen) HandleMenuInput(cont);

            DrawNearPane(cont, groundView);
            DrawSurvivorPane();
            DrawCarriedPane();

            HandleInventoryMouse(cont, groundView);

            // the dragged item follows the mouse; the cell under it says whether it can go there
            ItemStack dragged = dragging ? StackAt(cont, dragSrc, dragIndex) : null;
            if (dragged != null)
            {
                var m = e.mousePosition;
                var dr = new Rect(m.x - Cell * 0.5f, m.y - Cell * 0.5f, Cell, Cell);
                UIStyles.Rect(new Rect(dr.x + 3, dr.y + 4, dr.width, dr.height), new Color(0, 0, 0, 0.4f));
                UIStyles.Rect(dr, new Color(0.11f, 0.115f, 0.125f, 0.92f));
                UIStyles.Outline(dr, A(UIStyles.Accent, 0.9f));
                var ic = UIIcons.Item(dragged.def);
                if (ic) UIStyles.Tex(new Rect(dr.x + 5, dr.y + 5, dr.width - 10, dr.height - 10), ic, Color.white, ScaleMode.ScaleToFit);
                if (dragged.amount > 1) UIStyles.Digits(new Rect(dr.x, dr.yMax - 20, dr.width - 5, 18), dragged.amount.ToString(System.Globalization.CultureInfo.InvariantCulture), UIStyles.XS, Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleRight);
                ClearTip();
            }

            if (menuOpen) DrawMenu();
            else DrawTip();

            DrawFooterKeys(x0, H - 50,
                cont ? "LMB  DRAG TO MOVE   ·   LMB LMB  USE OR TAKE   ·   CTRL LMB  TO THE OTHER SIDE   ·   RMB  ACTIONS   ·   TAB  CLOSE"
                     : "LMB  DRAG TO MOVE   ·   LMB LMB  USE OR PICK UP   ·   CTRL LMB  DROP   ·   RMB  ACTIONS   ·   TAB  CLOSE");
        }

        // ------------------------------------------------------------------ panes
        /// <summary>Pane frame: a dark grimy sheet with an amber cap, title and sub line, and a hairline under the header.</summary>
        void PaneFrame(Rect r, string title, string sub, Color titleColor)
        {
            UIStyles.Sheet(r, 0.8f, true);
            UIStyles.Tracked(new Rect(r.x + 22, r.y + 16, r.width - 44, 30), title, UIStyles.L, Wt.Bold, titleColor, 2.4f, TextAnchor.MiddleLeft);
            if (!string.IsNullOrEmpty(sub)) UIStyles.Tracked(new Rect(r.x + 22, r.y + 46, r.width - 44, 18), sub, UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.6f, TextAnchor.MiddleLeft);
            UIStyles.Rect(new Rect(r.x + 22, r.y + 74, r.width - 44, 1), UIStyles.Hairline);
        }

        /// <summary>Columns for a grid of n cells: one row up to 8, else the largest of 8..5 that divides it evenly.</summary>
        public static int GridColumns(int n, int max = 8)
        {
            if (n <= max) return Mathf.Max(1, n);
            for (int c = max; c >= 5; c--) if (n % c == 0) return c;
            return max;
        }

        void DrawNearPane(LootContainer cont, bool groundView)
        {
            var r = paneNear;
            float groundKg = 0f;
            foreach (var wi in nearby) if (wi) groundKg += ItemInfo.Weight(wi.stack);
            string title = groundView ? "NEARBY" : cont.containerName.ToUpperInvariant();
            string sub = groundView
                ? (nearby.Count == 0 ? "NOTHING WITHIN REACH" : $"{nearby.Count} WITHIN REACH   ·   {ItemInfo.Kg(groundKg)}")
                : $"{cont.items.Count} / {cont.capacity} SLOTS   ·   {ItemInfo.Kg(ItemInfo.Total(cont.items))}";
            PaneFrame(r, title, sub, groundView ? UIStyles.Text : UIStyles.Accent);
            if (cont && UIStyles.Btn(new Rect(r.xMax - 22 - 128, r.y + 22, 128, 36), "Take all", cont.items.Count > 0, 1, UIStyles.S)) TakeAll(cont);

            // the open container first, then everything on the ground within reach, each a titled block with its
            // glyph (the container and the floor side by side with your own things, research A7)
            float x = r.x + 22, w = r.width - 44, y = r.y + 92;
            contBlock = groundBlock = default;
            if (cont)
            {
                float top = y;
                GlyphHeader(x, y, w, UIIcons.ContainerGlyph(cont), cont.containerName, $"{cont.items.Count} / {cont.capacity}", cont.items.Count >= cont.capacity);
                y += 32;
                int cols = GridColumns(cont.capacity, 7);
                for (int k = 0; k < cont.capacity; k++)
                    ItemCell(new Rect(x + (k % cols) * Pitch, y + (k / cols) * Pitch, Cell, Cell), k < cont.items.Count ? cont.items[k] : null, Src.Cont, k, false, 0);
                y += Mathf.CeilToInt(cont.capacity / (float)cols) * Pitch;
                if (cont.items.Count == 0)
                {
                    UIStyles.Body(new Rect(x, y, w, 30), "Empty. Drag things here to leave them for later.", 18, UIStyles.Faint);
                    y += 30;
                }
                contBlock = new Rect(r.x, top - 8, r.width, y - top + 8);
                y += 18;
            }

            // the ground: as many rows as fit, scrolled with the wheel
            float gtop = y;
            GlyphHeader(x, y, w - 92, "ground", "On the ground", nearby.Count > 0 ? nearby.Count + "   ·   " + ItemInfo.Kg(groundKg) : "", false);
            if (nearby.Count > 0 && UIStyles.Btn(new Rect(x + w - 84, y - 6, 84, 28), "Take all", true, 2, UIStyles.XS)) TakeAllGround();
            y += 32;
            const int gcols = 7;
            int fitRows = Mathf.Max(1, Mathf.FloorToInt((r.yMax - 20 - y + (Pitch - Cell)) / Pitch));
            int cellsN = Mathf.Max(gcols * Mathf.Min(fitRows, cont ? 2 : 3), Mathf.CeilToInt((nearby.Count + 1) / (float)gcols) * gcols);
            int rows = Mathf.CeilToInt(cellsN / (float)gcols);
            nearScroll = Mathf.Clamp(nearScroll, 0, Mathf.Max(0, rows - fitRows));
            for (int row = 0; row < Mathf.Min(rows, fitRows); row++)
                for (int c = 0; c < gcols; c++)
                {
                    int k = (row + nearScroll) * gcols + c;
                    if (k >= cellsN) break;
                    ItemCell(new Rect(x + c * Pitch, y + row * Pitch, Cell, Cell), k < nearby.Count && nearby[k] ? nearby[k].stack : null, Src.Ground, k, false, 0);
                }
            if (rows > fitRows)
            {
                var track = new Rect(r.xMax - 12, y, 3, fitRows * Pitch - (Pitch - Cell));
                UIStyles.Rect(track, new Color(1, 1, 1, 0.08f));
                float h = Mathf.Max(24f, track.height * fitRows / rows);
                UIStyles.Rect(new Rect(track.x, track.y + (track.height - h) * nearScroll / Mathf.Max(1, rows - fitRows), 3, h), A(UIStyles.Text, 0.55f));
            }
            float gy = y + Mathf.Min(rows, fitRows) * Pitch;
            if (nearby.Count == 0 && gy + 50 < r.yMax)
                UIStyles.Body(new Rect(x, gy + 4, w, 60), "Drag things out of your pack to drop them here. Search cupboards, car boots and the dead with E.", 18, UIStyles.Faint);
            groundBlock = new Rect(r.x, gtop - 8, r.width, r.yMax - gtop + 8);
        }

        Rect contBlock, groundBlock;

        /// <summary>A block header with a container glyph: glyph, caps name, a hairline, and a count at the right.</summary>
        void GlyphHeader(float x, float y, float w, string glyph, string name, string right, bool full)
        {
            UIStyles.Tex(new Rect(x, y - 4, 24, 24), Glyphs.Get(glyph), A(UIStyles.Text, 0.85f));
            string up = name.ToUpperInvariant();
            float tw = UIStyles.TrackedWidth(up, UIStyles.XS, Wt.Bold, 1.6f);
            UIStyles.Tracked(new Rect(x + 32, y - 2, tw + 4, 20), up, UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.6f);
            float rw = string.IsNullOrEmpty(right) ? 0f : UIStyles.DigitsWidth(right, UIStyles.XS, Wt.SemiBold);
            if (rw > 0f) UIStyles.Digits(new Rect(x + w - rw, y - 2, rw, 20), right, UIStyles.XS, Wt.SemiBold, full ? UIStyles.Red : UIStyles.Muted, TextAnchor.MiddleLeft);
            float lx = x + 44 + tw, lw = w - rw - (rw > 0f ? 12f : 0f) - (lx - x);
            if (lw > 0f) UIStyles.Rect(new Rect(lx, y + 8, lw, 1), UIStyles.Hairline);
        }

        void DrawSurvivorPane()
        {
            var r = paneYou;
            var s = gm.Stats;
            var inv = gm.Inventory;
            PaneFrame(r, "SURVIVOR", null, UIStyles.Text);
            float x = r.x + 22, w = r.width - 44;

            // ---------------- condition: health, stamina, needs on the left; every status icon with its name on the right
            float y = r.y + 92;
            float hp01 = Mathf.Clamp01(s.health / s.maxHealth);
            Color hc = hp01 > 0.4f ? UIStyles.Text : hp01 > 0.2f ? UIStyles.Accent : UIStyles.Red;
            UIStyles.Tracked(new Rect(x, y, 200, 18), "HEALTH", UIStyles.XS, Wt.Bold, UIStyles.Faint, 2f);
            float nw = UIStyles.Digits(new Rect(x - 1, y + 16, 110, 52), Mathf.CeilToInt(s.health).ToString(System.Globalization.CultureInfo.InvariantCulture), UIStyles.XL + 10, Wt.SemiBold, hc, TextAnchor.MiddleLeft);
            float bx = x + Mathf.Max(70f, nw + 12f), bw = 200f;
            UIStyles.SegBar(new Rect(bx, y + 34, bw, 8), hp01, 10, 2f, hc, new Color(1, 1, 1, 0.1f));
            float st01 = Mathf.Clamp01(s.stamina / s.maxStamina);
            UIStyles.Bar(new Rect(bx, y + 48, bw, 3), st01, s.CanSprint ? A(UIStyles.Text, 0.7f) : UIStyles.Red, new Color(1, 1, 1, 0.1f));
            float ny = y + 78;
            void Need(float mx, string glyph, string label, float v, bool dire)
            {
                bool low = v <= 35f;
                Color c = dire ? UIStyles.Red : low ? UIStyles.Accent : A(UIStyles.Text, 0.85f);
                var nr = new Rect(mx, ny, 92, 26);
                UIStyles.Tex(new Rect(mx, ny + 2, 22, 22), Glyphs.Get(glyph), c);
                UIStyles.Bar(new Rect(mx + 28, ny + 11, 34, 4), v / 100f, c, new Color(1, 1, 1, 0.12f));
                UIStyles.Digits(new Rect(mx + 66, ny + 2, 30, 22), Mathf.CeilToInt(v).ToString(System.Globalization.CultureInfo.InvariantCulture), UIStyles.XS, Wt.SemiBold, low ? c : UIStyles.Muted, TextAnchor.MiddleLeft);
                if (nr.Contains(Event.current.mousePosition)) Tip(nr, label, null, null, glyph == "hunger" ? "How fed you are. Food runs down over about fifty minutes." : glyph == "thirst" ? "How much water you have had. It runs down faster than food." : "Breath for sprinting and swinging. It comes back when you stop.", null, UIStyles.Accent);
            }
            Need(x, "hunger", "Food", s.hunger, s.hunger <= StatusFeed.NeedSteps[2]);
            Need(x + 98, "thirst", "Water", s.thirst, s.thirst <= StatusFeed.NeedSteps[2]);
            Need(x + 196, "stamina", "Breath", st01 * 100f, !s.CanSprint);

            // the status list: chip, name, level word (two columns, up to six rows)
            float lx = x + 316, lw = r.xMax - 22 - lx;
            UIStyles.Rect(new Rect(lx - 18, y, 1, 104), UIStyles.Hairline);
            var list = StatusChips.Active;
            if (list.Count == 0)
                UIStyles.Body(new Rect(lx, y + 2, lw, 80), "Nothing ails you. Status icons appear here and above your health when something does.", 18, UIStyles.Faint);
            float colW = lw * 0.5f;
            for (int i = 0; i < list.Count && i < 6; i++)
            {
                var mo = list[i];
                var cr = new Rect(lx + (i % 2) * colW, y + (i / 2) * 36, 32, 32);
                StatusChip(cr, mo, 1f, false);
                UIStyles.T(new Rect(cr.xMax + 8, cr.y - 1, colW - 48, 20), mo.label, UIStyles.S, Wt.SemiBold, UIStyles.Text, TextAnchor.UpperLeft, false);
                string word = StatusLevelWord(mo);
                if (word.Length > 0) UIStyles.Tracked(new Rect(cr.xMax + 8, cr.y + 18, colW - 48, 14), word, UIStyles.XS - 4, Wt.Bold, StatusColor(mo), 1.2f, TextAnchor.UpperLeft, false);
                var hit = new Rect(cr.x, cr.y, colW - 6, 32);
                if (hit.Contains(Event.current.mousePosition))
                    Tip(mo, mo.label, mo.positive ? "GOOD" : $"LEVEL {mo.level} OF 4   ·   {word}", null, mo.tooltip, null, StatusColor(mo));
            }

            // ---------------- equipment: hands, back, light
            y = r.y + 214;
            UIStyles.Header(new Rect(x, y, w, 18), "Equipment");
            y += 30;
            var held = gm.Weapons.EquippedStack;
            handsRect = new Rect(x, y, Cell * 2 + 6, Cell);
            EquipSlot(handsRect, "HANDS", held, held == null ? "hands" : null, gm.Weapons.EquippedSlot);
            backRect = new Rect(handsRect.xMax + 20, y, Cell, Cell);
            EquipSlot(backRect, "BACK", null, inv.backpack ? null : "backpack", -1, inv.backpack);
            lightRect = new Rect(backRect.xMax + 20, y, Cell, Cell);
            var fl = Flashlight.I;
            ItemDefinition torchDef = null;
            for (int i = 0; i < inv.Capacity && !torchDef; i++) { var ts = inv.Get(i); if (ts != null && ts.def && ts.def.id == "flashlight") torchDef = ts.def; }
            EquipSlot(lightRect, fl && fl.On ? "LIGHT  ON" : "LIGHT", null, torchDef ? null : "torch", -1, torchDef);
            // a short line on what is held
            float infoX = lightRect.xMax + 24, infoW = r.xMax - 22 - infoX;
            var wpn = gm.Weapons.Current;
            UIStyles.T(new Rect(infoX, y + 2, infoW, 24), held != null ? held.DisplayName : "Bare hands", UIStyles.M, Wt.SemiBold, UIStyles.Text, TextAnchor.UpperLeft, false);
            string heldSub = held != null && held.IsFirearm ? $"{held.ammo} / {held.MagSize}  ·  {gm.Inventory.Count(wpn.ammo)} SPARE" : held != null ? ItemInfo.ConditionWord(held.durability).ToUpperInvariant() + $"  ·  {Mathf.CeilToInt(held.durability * 100f)}%" : "PICK UP SOMETHING HEAVY";
            UIStyles.Tracked(new Rect(infoX, y + 30, infoW, 18), heldSub, UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.4f, TextAnchor.UpperLeft, false);

            // ---------------- quick slots 1-5
            y += Cell + 34;
            UIStyles.Header(new Rect(x, y, w, 18), "Quick slots  1-5");
            y += 30;
            for (int q = 0; q < Inventory.HotbarSize; q++)
                ItemCell(new Rect(x + q * (Cell + 14), y, Cell, Cell), inv.Get(q), Src.Inv, q, gm.Weapons.EquippedSlot == q, q + 1);

            // ---------------- the selected item
            cardRect = new Rect(x, y + Cell + 26, w, r.yMax - 22 - (y + Cell + 26));
            DrawItemCard(cardRect);
        }

        /// <summary>An equipment slot: caption under it, the item's icon, or a faint glyph when empty.</summary>
        void EquipSlot(Rect r, string caption, ItemStack stack, string emptyGlyph, int invIndex, ItemDefinition def = null)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            bool target = dragging && hover;
            UIStyles.Rect(r, hover ? new Color(1f, 0.93f, 0.8f, 0.08f) : new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.55f));
            UIStyles.Outline(r, target ? A(UIStyles.Text, 0.8f) : stack != null || def ? A(UIStyles.Accent, 0.55f) : UIStyles.Hairline);
            var d = stack != null ? stack.def : def;
            if (d)
            {
                var ic = UIIcons.Item(d);
                if (ic) UIStyles.Tex(new Rect(r.x + 5, r.y + 5, r.width - 10, r.height - 10), ic, Color.white, ScaleMode.ScaleToFit);
            }
            else if (emptyGlyph != null) UIStyles.Tex(new Rect(r.center.x - 15, r.center.y - 15, 30, 30), Glyphs.Get(emptyGlyph), A(UIStyles.Text, 0.22f));
            UIStyles.Tracked(new Rect(r.x, r.yMax + 4, r.width + 40, 16), caption, UIStyles.XS - 3, Wt.Bold, UIStyles.Faint, 1.4f, TextAnchor.UpperLeft, false);
            if (stack != null && invIndex >= 0)
            {
                cells.Add(new CellHit { r = r, src = Src.Inv, index = invIndex });
                if (hover && !dragging) ItemTip(stack, "DRAG  MOVE   ·   DOUBLE-CLICK  HOLSTER");
            }
            else if (hover && d && !dragging) ItemTip(new ItemStack(d), null, d);
        }

        void DrawCarriedPane()
        {
            var r = paneCarried;
            var inv = gm.Inventory;
            int used = 0;
            for (int i = 0; i < inv.Capacity; i++) if (inv.Get(i) != null) used++;
            PaneFrame(r, "CARRIED", $"{used} / {inv.Capacity} SLOTS", UIStyles.Text);
            // load, right-aligned in the header: "12.4 / 20.0 KG" once the rules weigh things, with a bar
            float carried = ItemInfo.Load(inv, gm.Stats, out float limit);
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            string load = limit > 0f ? carried.ToString("0.0", ci) + " / " + limit.ToString("0.0", ci) + " KG" : ItemInfo.Kg(carried);
            float ratio = limit > 0f ? carried / limit : 0f;
            Color lc = ratio > 1.5f ? UIStyles.Red : ratio > 1f ? UIStyles.Accent : UIStyles.Text;
            float lw = UIStyles.DigitsWidth(load, UIStyles.L, Wt.SemiBold);
            UIStyles.Digits(new Rect(r.xMax - 22 - lw, r.y + 16, lw, 30), load, UIStyles.L, Wt.SemiBold, lc, TextAnchor.MiddleLeft);
            UIStyles.Tracked(new Rect(r.xMax - 22 - 200, r.y + 46, 200, 18), limit > 0f && ratio > 1f ? "OVER YOUR LIMIT" : "LOAD", UIStyles.XS, Wt.Bold, limit > 0f && ratio > 1f ? lc : UIStyles.Muted, 1.6f, TextAnchor.MiddleRight);
            if (limit > 0f) UIStyles.Bar(new Rect(r.xMax - 22 - 120, r.y + 68, 120, 3), Mathf.Clamp01(ratio / 1.75f), lc, new Color(1, 1, 1, 0.1f));

            // slot order as the rules have it: quick slots 0-4, pockets, the Pack Mule slots, then the worn bag
            float x = r.x + 22, w = r.width - 44, y = r.y + 92;
            int pocketsFrom = Inventory.HotbarSize, pocketsTo = Mathf.Min(inv.baseSlots, inv.Capacity);
            int bagFrom = Mathf.Min(inv.Capacity, inv.baseSlots + inv.bonusSlots);
            y = Block(x, y, w, "Pockets", pocketsFrom, pocketsTo);
            if (bagFrom > pocketsTo) y = Block(x, y + 14, w, "Pack Mule", pocketsTo, bagFrom);
            if (inv.backpack) y = Block(x, y + 14, w, inv.backpack.displayName, bagFrom, inv.Capacity);
            else
            {
                y += 14;
                UIStyles.Header(new Rect(x, y, w, 18), "No backpack");
                UIStyles.Tex(new Rect(x, y + 30, 40, 40), Glyphs.Get("backpack"), A(UIStyles.Text, 0.22f));
                UIStyles.Body(new Rect(x + 54, y + 30, w - 54, 60), "Wear one to carry more: drag it onto BACK, or double-click it.", 18, UIStyles.Faint);
                y += 96;
            }

            // the bar of slots used along the bottom of the pane
            float fill = inv.Capacity > 0 ? used / (float)inv.Capacity : 1f;
            UIStyles.SegBar(new Rect(x, r.yMax - 30, w, 4), fill, Mathf.Clamp(inv.Capacity, 1, 40), 2f, fill >= 1f ? UIStyles.Red : A(UIStyles.Text, 0.6f), new Color(1, 1, 1, 0.08f));
        }

        /// <summary>One carried container: header with slots used, then its grid. Returns the y under it.</summary>
        float Block(float x, float y, float w, string name, int from, int to)
        {
            var inv = gm.Inventory;
            int n = Mathf.Max(0, to - from), used = 0;
            for (int i = from; i < to; i++) if (inv.Get(i) != null) used++;
            UIStyles.Header(new Rect(x, y, w - 70, 18), name);
            UIStyles.Digits(new Rect(x, y - 2, w, 22), $"{used} / {n}", UIStyles.XS, Wt.SemiBold, used >= n ? UIStyles.Red : UIStyles.Muted, TextAnchor.MiddleRight);
            y += 30;
            int cols = GridColumns(n);
            for (int k = 0; k < n; k++)
            {
                int c = k % cols, row = k / cols;
                ItemCell(new Rect(x + c * Pitch, y + row * Pitch, Cell, Cell), inv.Get(from + k), Src.Inv, from + k, gm.Weapons.EquippedSlot == from + k, 0);
            }
            return y + Mathf.CeilToInt(n / (float)cols) * Pitch;
        }

        /// <summary>One cell: its plate, the rendered item, count or rounds, wear, the equipped edge; registers the hit.</summary>
        void ItemCell(Rect r, ItemStack s, Src src, int index, bool equipped, int hotkey)
        {
            var e = Event.current;
            bool hover = r.Contains(e.mousePosition) && !menuOpen;
            bool isDragSource = dragging && dragSrc == src && dragIndex == index;
            bool selectedCell = (src == Src.Inv && selected == index) || (src != Src.Inv && cardSrc == src && cardIndex == index);
            Color bg = hover ? new Color(1f, 0.93f, 0.8f, 0.1f) : new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.55f);
            UIStyles.Rect(r, bg);
            Color edge = selectedCell ? A(UIStyles.Accent, 0.9f) : hover && dragging ? A(CanDropOn(src, index) ? UIStyles.Text : UIStyles.Red, 0.9f) : hover ? A(UIStyles.Text, 0.35f) : new Color(1, 1, 1, 0.09f);
            UIStyles.Outline(r, edge, selectedCell || (hover && dragging) ? 2f : 1f);
            if (hotkey > 0) UIStyles.T(new Rect(r.x + 5, r.y + 2, 20, 16), hotkey.ToString(System.Globalization.CultureInfo.InvariantCulture), UIStyles.XS - 1, Wt.Bold, equipped ? UIStyles.Accent : UIStyles.Faint, TextAnchor.UpperLeft, false);
            cells.Add(new CellHit { r = r, src = src, index = index });
            if (s == null || s.def == null) return;
            var ic = UIIcons.Item(s.def);
            if (ic) UIStyles.Tex(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), ic, isDragSource ? new Color(1, 1, 1, 0.25f) : Color.white, ScaleMode.ScaleToFit);
            else UIStyles.T(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), s.DisplayName, UIStyles.XS - 2, Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleCenter, false);
            if (s.IsFirearm)
                UIStyles.Digits(new Rect(r.x, r.yMax - 21, r.width - 5, 18), s.ammo.ToString(System.Globalization.CultureInfo.InvariantCulture), UIStyles.XS, Wt.SemiBold, s.ammo == 0 ? UIStyles.Red : UIStyles.Text, TextAnchor.MiddleRight);
            else if (s.amount > 1)
                UIStyles.Digits(new Rect(r.x, r.yMax - 21, r.width - 5, 18), s.amount.ToString(System.Globalization.CultureInfo.InvariantCulture), UIStyles.XS, Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleRight);
            if (s.IsWeapon && s.Weapon.durabilityPerUse > 0f)
            {
                float d = Mathf.Clamp01(s.durability);
                Color c = d < 0.1f ? UIStyles.Red : d < 0.5f ? UIStyles.Accent : A(UIStyles.Text, 0.55f);
                UIStyles.Rect(new Rect(r.x + 4, r.yMax - 5, (r.width - 8) * d, 2), c);
                if (s.IsBroken) UIStyles.Tracked(new Rect(r.x, r.y + 2, r.width - 4, 16), "BROKEN", UIStyles.XS - 4, Wt.Bold, UIStyles.Red, 0.8f, TextAnchor.UpperRight, false);
            }
            if (equipped) UIStyles.Rect(new Rect(r.x, r.yMax - 3, r.width, 3), UIStyles.Accent);
            if (hover && !dragging)
            {
                hovered = s;
                string foot = src == Src.Inv
                    ? (ItemInfo.UseVerb(s, equipped) is string v ? "DOUBLE-CLICK  " + v.ToUpperInvariant() + "   ·   " : "") + (gm.OpenedContainer ? "CTRL+CLICK  STORE" : "CTRL+CLICK  DROP") + "   ·   RMB  MORE"
                    : "DOUBLE-CLICK  TAKE   ·   DRAG  TO YOUR PACK";
                ItemTip(s, foot);
            }
        }

        // ------------------------------------------------------------------ mouse
        ItemStack StackAt(LootContainer cont, Src src, int index)
        {
            switch (src)
            {
                case Src.Inv: return gm.Inventory.Get(index);
                case Src.Cont: return cont && index >= 0 && index < cont.items.Count ? cont.items[index] : null;
                case Src.Ground: return index >= 0 && index < nearby.Count && nearby[index] ? nearby[index].stack : null;
            }
            return null;
        }

        bool CanDropOn(Src to, int index)
        {
            if (to == Src.Inv) return index >= 0 && index < gm.Inventory.Capacity;
            if (to == Src.Cont) return dragSrc == Src.Inv && gm.OpenedContainer;
            if (to == Src.Ground) return dragSrc != Src.Ground;
            return false;
        }

        bool HitCell(Vector2 m, out CellHit hit)
        {
            for (int i = cells.Count - 1; i >= 0; i--) if (cells[i].r.Contains(m)) { hit = cells[i]; return true; }
            hit = default;
            return false;
        }

        void HandleInventoryMouse(LootContainer cont, bool groundView)
        {
            var e = Event.current;
            if (menuOpen || devHold) return;
            var m = e.mousePosition;
            if (e.type == EventType.ScrollWheel && paneNear.Contains(m) && Mathf.Abs(e.delta.y) > 0.01f) { nearScroll += e.delta.y > 0 ? 1 : -1; e.Use(); return; }
            if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1))
            {
                if (!HitCell(m, out var hit) || StackAt(cont, hit.src, hit.index) == null) return;
                if (e.button == 1) { OpenMenu(cont, hit.src, hit.index, m); e.Use(); return; }
                dragSrc = hit.src; dragIndex = hit.index; dragStart = m; dragging = false;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseDrag && dragSrc != Src.None)
            {
                if (!dragging && (m - dragStart).sqrMagnitude >= 16f) dragging = true;   // a 4 px threshold (research A2)
                e.Use();
                return;
            }
            if (e.type != EventType.MouseUp || e.button != 0 || dragSrc == Src.None) return;

            var src = dragSrc; int from = dragIndex;
            bool wasDrag = dragging;
            dragSrc = Src.None; dragIndex = -1; dragging = false;
            e.Use();
            if (StackAt(cont, src, from) == null) return;

            if (!wasDrag)
            {
                bool dbl = Time.unscaledTime - lastClickAt < 0.32f && lastClickIndex == from && lastClickSrc == src;
                lastClickAt = dbl ? -1f : Time.unscaledTime; lastClickIndex = from; lastClickSrc = src;
                if (e.control || e.command) { QuickTransfer(cont, src, from); return; }
                if (dbl) { DoubleClick(cont, src, from); return; }
                // a click selects: your items get the full card, others a preview with TAKE
                if (src == Src.Inv) { selected = from; cardSrc = Src.None; }
                else { cardSrc = src; cardIndex = from; selected = -1; }
                AudioFX.Play2D("ui_click", 0.35f);
                return;
            }

            // a drop: onto a cell, an equipment slot, a pane, or nowhere (the ground)
            bool onCell = HitCell(m, out var to);
            if (src == Src.Inv)
            {
                var s = gm.Inventory.Get(from);
                if (handsRect.Contains(m)) { if (s.IsWeapon) gm.Weapons.Equip(from); return; }
                if (backRect.Contains(m)) { if (s.def is BackpackDefinition) { if (gm.Inventory.WearBackpack(from)) AudioFX.Play2D("pickup", 0.5f); } return; }
                if (onCell && to.src == Src.Inv) { MoveInInventory(from, to.index); return; }
                if (paneNear.Contains(m)) { if (cont && !groundBlock.Contains(m)) Store(cont, from); else DropToGround(from); return; }
                if (paneYou.Contains(m) || paneCarried.Contains(m)) return;   // let go over your own panes: nothing moves
                DropToGround(from);
                return;
            }
            // from the container or the ground into your pack (onto a cell, or anywhere over your panes)
            if (onCell && to.src == Src.Inv) { TakeInto(cont, src, from, to.index); return; }
            if (paneYou.Contains(m) || paneCarried.Contains(m)) { TakeInto(cont, src, from, -1); return; }
            if (src == Src.Cont && (groundBlock.Contains(m) || !paneNear.Contains(m))) ContainerToGround(cont, from);
        }

        /// <summary>Double-click: your item is used, equipped or worn; a container's or the ground's is taken.</summary>
        void DoubleClick(LootContainer cont, Src src, int from)
        {
            if (src != Src.Inv) { TakeInto(cont, src, from, -1); return; }
            var s = gm.Inventory.Get(from);
            ItemActions.Use(from);
            int moved = gm.Inventory.IndexOf(s);   // a weapon equipped from the bag moves to a quick slot
            if (moved >= 0 && selected == from) selected = moved;
        }

        /// <summary>Ctrl+click: to the other side (pack to the open container or the ground, and back).</summary>
        void QuickTransfer(LootContainer cont, Src src, int from)
        {
            if (src != Src.Inv) { TakeInto(cont, src, from, -1); return; }
            if (cont) Store(cont, from); else DropToGround(from);
        }

        void MoveInInventory(int from, int to)
        {
            if (from == to) return;
            var inv = gm.Inventory;
            inv.Swap(from, to);
            if (selected == from) selected = to;
            else if (selected == to) selected = from;
            AudioFX.Play2D("ui_click", 0.4f);
        }

        void TakeInto(LootContainer cont, Src src, int from, int slot)
        {
            if (src == Src.Cont && cont) { Take(cont, from, slot); if (cardSrc == Src.Cont) cardSrc = Src.None; return; }
            if (src != Src.Ground || from < 0 || from >= nearby.Count || !nearby[from]) return;
            var wi = nearby[from];
            var def = wi.stack.def;
            int before = wi.stack.amount;
            wi.Interact(gm.Interactor);
            // into the cell it was dropped on, when that cell is free
            if (slot >= 0 && gm.Inventory.Get(slot) == null)
                for (int i = gm.Inventory.Capacity - 1; i >= 0; i--)
                {
                    var s = gm.Inventory.Get(i);
                    if (s != null && s.def == def && i != slot) { gm.Inventory.Swap(i, slot); break; }
                }
            if (cardSrc == Src.Ground) cardSrc = Src.None;
            if (before > 0) GatherNearby();
        }

        void TakeAllGround()
        {
            for (int i = nearby.Count - 1; i >= 0; i--) if (nearby[i]) nearby[i].Interact(gm.Interactor);
            GatherNearby();
        }

        void DropToGround(int slot)
        {
            if (gm.Weapons.EquippedSlot == slot) gm.Weapons.Equip(-1);
            ItemActions.Drop(slot);
            if (selected == slot) selected = -1;
        }

        void ContainerToGround(LootContainer cont, int index)
        {
            var s = cont ? cont.TakeAt(index) : null;
            if (s == null) return;
            var p = gm.Player.transform;
            WorldItem.Spawn(s, p.position + p.forward * 1.1f + Vector3.up * 0.8f, Quaternion.Euler(0, p.eulerAngles.y, 0), true);
            AudioFX.Play2D("ui", 0.5f);
            cardSrc = Src.None;
        }

        // ------------------------------------------------------------------ dev hooks (the -uishots tour)
        /// <summary>Screen position (pixels, bottom-left origin, as the mouse wants it) of a cell drawn last frame.
        /// kind: 0 your inventory slot, 1 the open container, 2 the ground.</summary>
        public bool DevCellScreen(int kind, int index, out Vector2 screen)
        {
            var src = kind == 0 ? Src.Inv : kind == 1 ? Src.Cont : Src.Ground;
            foreach (var c in cells)
                if (c.src == src && c.index == index)
                {
                    screen = new Vector2(c.r.center.x * baseScale, Screen.height - c.r.center.y * baseScale);
                    return true;
                }
            screen = default;
            return false;
        }

        public void DevOpenMenu(int invSlot)
        {
            foreach (var c in cells)
                if (c.src == Src.Inv && c.index == invSlot) { OpenMenu(gm.OpenedContainer, Src.Inv, invSlot, c.r.center); return; }
        }

        public void DevCloseMenu() => menuOpen = false;
        public void DevDrag(int invSlot) { dragSrc = Src.Inv; dragIndex = invSlot; dragging = true; devHold = true; }
        public void DevDragEnd() { dragSrc = Src.None; dragIndex = -1; dragging = false; devHold = false; }

        // ------------------------------------------------------------------ right-click menu
        void OpenMenu(LootContainer cont, Src src, int index, Vector2 at)
        {
            menuItems.Clear();
            var s = StackAt(cont, src, index);
            if (s == null) return;
            if (src == Src.Inv)
            {
                bool equipped = gm.Weapons.EquippedSlot == index;
                if (ItemInfo.UseVerb(s, equipped) is string verb) menuItems.Add(verb);
                if (s.IsFirearm && s.ammo > 0) menuItems.Add("Unload");
                if (s.IsWeapon && ItemActions.CanRepair(s, out _)) menuItems.Add("Repair");
                if (cont) menuItems.Add("Store in " + cont.containerName);
                menuItems.Add(s.amount > 1 ? "Drop all" : "Drop");
                if (s.amount > 1) menuItems.Add("Drop one");
                selected = index; cardSrc = Src.None;
            }
            else
            {
                menuItems.Add(src == Src.Ground ? "Pick up" : "Take");
                if (src == Src.Cont) menuItems.Add("Drop on the ground");
                cardSrc = src; cardIndex = index; selected = -1;
            }
            menuItems.Add("Inspect");
            menuSrc = src; menuIndex = index; menuOpen = true;
            float w = 0f;
            foreach (var it in menuItems) w = Mathf.Max(w, UIStyles.TrackedWidth(it.ToUpperInvariant(), UIStyles.S, Wt.Bold, 1.2f));
            w += 44f;
            float h = menuItems.Count * 36f + 8f;
            float x = Mathf.Min(at.x + 4, W - w - 8), y = Mathf.Min(at.y + 4, H - h - 8);
            menuRect = new Rect(x, y, Mathf.Max(200f, w), h);
            AudioFX.Play2D("ui_click", 0.35f);
        }

        bool HandleMenuInput(LootContainer cont)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown) return false;
            if (!menuRect.Contains(e.mousePosition)) { menuOpen = false; e.Use(); return true; }
            int row = Mathf.FloorToInt((e.mousePosition.y - menuRect.y - 4f) / 36f);
            menuOpen = false;
            e.Use();
            if (row < 0 || row >= menuItems.Count) return true;
            string it = menuItems[row];
            if (StackAt(cont, menuSrc, menuIndex) == null) return true;
            if (menuSrc == Src.Inv)
            {
                if (it == "Unload") ItemActions.Unload(menuIndex);
                else if (it == "Repair") ItemActions.Repair(menuIndex);
                else if (it.StartsWith("Store in ")) Store(cont, menuIndex);
                else if (it == "Drop" || it == "Drop all") DropToGround(menuIndex);
                else if (it == "Drop one") ItemActions.Drop(menuIndex, false);
                else if (it == "Inspect") { selected = menuIndex; }
                else
                {
                    var s = gm.Inventory.Get(menuIndex);
                    ItemActions.Use(menuIndex);
                    int moved = gm.Inventory.IndexOf(s);
                    if (moved >= 0) selected = moved;
                }
            }
            else
            {
                if (it == "Take" || it == "Pick up") TakeInto(cont, menuSrc, menuIndex, -1);
                else if (it == "Drop on the ground") ContainerToGround(cont, menuIndex);
            }
            AudioFX.Play2D("ui_click", 0.4f);
            return true;
        }

        void DrawMenu()
        {
            var r = menuRect;
            UIStyles.Rect(new Rect(r.x + 3, r.y + 5, r.width, r.height), new Color(0, 0, 0, 0.45f));
            UIStyles.Rect(r, new Color(0.075f, 0.08f, 0.088f, 0.98f));
            UIStyles.Outline(r, new Color(1, 1, 1, 0.16f));
            UIStyles.Rect(new Rect(r.x, r.y, r.width, 2), UIStyles.Accent);
            var m = Event.current.mousePosition;
            for (int i = 0; i < menuItems.Count; i++)
            {
                var row = new Rect(r.x + 4, r.y + 4 + i * 36f, r.width - 8, 36f);
                bool hover = row.Contains(m);
                if (hover) { UIStyles.Rect(row, A(UIStyles.Accent, 0.16f)); UIStyles.Rect(new Rect(row.x, row.y + 6, 3, row.height - 12), UIStyles.Accent); }
                bool danger = menuItems[i].StartsWith("Drop");
                UIStyles.Tracked(new Rect(row.x + 16, row.y, row.width - 20, row.height), menuItems[i].ToUpperInvariant(), UIStyles.S, Wt.Bold,
                    hover ? Color.white : danger ? A(UIStyles.Red, 0.9f) : UIStyles.Muted, 1.2f, TextAnchor.MiddleLeft, false);
            }
        }
    }
}
