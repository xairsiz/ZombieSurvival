using System.Collections.Generic;
using UnityEngine;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// The inventory and looting screen, PUBG style (third playtest): what is around you on the left (the open
    /// container, or items on the ground within reach), you in the middle (backpack slot, the five quick slots, then
    /// the selected item with its actions), your backpack's contents as a list on the right. Drag between columns,
    /// drag out of the backpack to drop on the ground, right-click or double-click to move quickly.
    /// </summary>
    public partial class HUD
    {
        enum LootArea { None, Vicinity, Slot }
        LootArea lootDrag = LootArea.None;
        int lootDragIndex = -1;
        Vector2 lootDragStart;
        float lastClickAt;
        int lastClickIndex = -1;
        LootArea lastClickArea;
        readonly List<WorldItem> nearby = new List<WorldItem>(16);
        static readonly Collider[] nearbyHits = new Collider[64];
        const float RowH = 44f;
        int vicScroll, packScroll;   // first visible row of each list (mouse wheel)

        /// <summary>A thin scroll bar beside a list that has more rows than fit.</summary>
        static void DrawScrollBar(Rect list, int scroll, int rows, int count)
        {
            if (count <= rows) return;
            var track = new Rect(list.xMax + 6, list.y, 3, list.height);
            UIStyles.Rect(track, new Color(1, 1, 1, 0.08f));
            float h = Mathf.Max(24f, track.height * rows / count);
            float y = track.y + (track.height - h) * scroll / Mathf.Max(1, count - rows);
            UIStyles.Rect(new Rect(track.x, y, track.width, h), A(UIStyles.Text, 0.55f));
        }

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
            float tx = (W - (4 * 140f - 8f)) * 0.5f;
            if (UIStyles.Tab(new Rect(tx, y, 132, 40), "Inventory", tab == Tab.Item)) { tab = Tab.Item; gm.CraftingTab = false; }
            tx += 140;
            if (UIStyles.Tab(new Rect(tx, y, 132, 40), st ? st.stationName : "Crafting", tab == Tab.Crafting)) { tab = Tab.Crafting; gm.CraftingTab = true; }
            tx += 140;
            if (UIStyles.Tab(new Rect(tx, y, 132, 40), "Mastery", tab == Tab.Mastery)) { tab = Tab.Mastery; gm.CraftingTab = false; }
            tx += 140;
            if (UIStyles.Tab(new Rect(tx, y, 132, 40), pts > 0 ? $"Skills  +{pts}" : "Skills", tab == Tab.Skills)) { tab = Tab.Skills; gm.CraftingTab = false; }
        }

        void DrawLootView(LootContainer cont, float top)
        {
            var inv = gm.Inventory;
            var e = Event.current;
            if (!cont) GatherNearby();
            const float vicW = 400f, youW = 460f, packW = 420f, gap = 36f;
            float x0 = Mathf.Max(40f, (W - (vicW + youW + packW + 2 * gap)) * 0.5f);
            var vicCol = new Rect(x0, top, vicW, H - top - 70);
            var youCol = new Rect(vicCol.xMax + gap, top, youW, H - top - 70);
            var packCol = new Rect(youCol.xMax + gap, top, packW, H - top - 70);

            // ---------------- vicinity: the open container, or what lies on the ground
            int vicCount = cont ? cont.items.Count : nearby.Count;
            ColumnTitle(new Rect(vicCol.x, top, vicW - 130, 30), cont ? cont.containerName.ToUpperInvariant() : "VICINITY", cont ? UIStyles.Accent : UIStyles.Text,
                cont ? $"{cont.items.Count} / {cont.capacity} ITEMS" : vicCount > 0 ? $"{vicCount} ON THE GROUND" : "NOTHING ON THE GROUND NEARBY", UIStyles.Muted);
            if (cont && UIStyles.Btn(new Rect(vicCol.xMax - 120, top + 2, 120, 34), "Take all", cont.items.Count > 0)) TakeAll(cont);
            float vy = top + 58;
            int maxRows = Mathf.Max(1, Mathf.FloorToInt((vicCol.yMax - vy) / (RowH + 4)));
            vicScroll = Mathf.Clamp(vicScroll, 0, Mathf.Max(0, vicCount - maxRows));
            var vicRects = new List<Rect>();
            var vicIndex = new List<int>();
            for (int k = 0; k < maxRows && vicScroll + k < vicCount; k++)
            {
                int i = vicScroll + k;
                var s = cont ? cont.items[i] : nearby[i].stack;
                var rr = new Rect(vicCol.x, vy + k * (RowH + 4), vicW, RowH);
                DrawRow(rr, s, false);
                vicRects.Add(rr);
                vicIndex.Add(i);
            }
            DrawScrollBar(new Rect(vicCol.x, vy, vicW, maxRows * (RowH + 4) - 4), vicScroll, maxRows, vicCount);
            var vicArea = new Rect(vicCol.x - 8, top + 50, vicW + 16, vicCol.yMax - top - 50);

            // ---------------- you: backpack slot, quick slots, the selected item
            ColumnTitle(new Rect(youCol.x, top, youW, 30), "SURVIVOR", UIStyles.Text, gm.Skills ? $"LEVEL {gm.Skills.Level}   ·   DAY {(DayNightCycle.I ? DayNightCycle.I.Day : 1)}" : "", UIStyles.Muted);
            float yy = top + 58;
            var packSlot = new Rect(youCol.x, yy, Tile, Tile);
            bool packHover = packSlot.Contains(e.mousePosition);
            UIStyles.Panel(packSlot, packHover ? UIStyles.RowHover : UIStyles.RowBg, true);
            UIStyles.Outline(packSlot, inv.backpack ? A(UIStyles.Accent, 0.6f) : UIStyles.Hairline);
            if (inv.backpack && inv.backpack.icon) UIStyles.Tex(new Rect(packSlot.x + 8, packSlot.y + 8, Tile - 16, Tile - 16), inv.backpack.icon, Color.white, ScaleMode.ScaleToFit);
            UIStyles.Tracked(new Rect(packSlot.xMax + 14, yy + 6, youW - Tile - 14, 26), inv.backpack ? inv.backpack.displayName.ToUpperInvariant() : "NO BACKPACK", UIStyles.M, Wt.Bold, inv.backpack ? UIStyles.Text : UIStyles.Faint, 1.4f, TextAnchor.UpperLeft);
            UIStyles.Tracked(new Rect(packSlot.xMax + 14, yy + 36, youW - Tile - 14, 18), inv.backpack ? $"+{inv.backpack.extraSlots} SLOTS" : "DRAG A BACKPACK HERE TO WEAR IT", UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.4f, TextAnchor.UpperLeft);
            yy += Tile + 22;
            UIStyles.Header(new Rect(youCol.x, yy - 1, youW, 18), "Quick slots", UIStyles.Accent);
            yy += 24;
            var quickRects = new Rect[Inventory.HotbarSize];
            float qGap = (youW - Inventory.HotbarSize * Tile) / (Inventory.HotbarSize - 1);
            for (int q = 0; q < Inventory.HotbarSize; q++)
            {
                quickRects[q] = new Rect(youCol.x + q * (Tile + qGap), yy, Tile, Tile);
                DrawTile(quickRects[q], inv.Get(q), q + 1, gm.Weapons.EquippedSlot == q, selected == q);
            }
            float youBottom = yy + Tile;
            yy += Tile + 28;
            UIStyles.Rect(new Rect(youCol.x, yy - 12, youW, 1), UIStyles.Hairline);
            var detail = new Rect(youCol.x, yy, youW, youCol.yMax - yy);
            var youArea = new Rect(youCol.x - 8, top + 50, youW + 16, youBottom - top - 42);

            // ---------------- backpack contents as a list
            int packSlots = inv.Capacity - Inventory.HotbarSize, packUsed = 0;
            for (int i = Inventory.HotbarSize; i < inv.Capacity; i++) if (inv.Get(i) != null) packUsed++;
            bool full = packUsed >= packSlots;
            ColumnTitle(new Rect(packCol.x, top, packW, 30), "BACKPACK", UIStyles.Text, $"{packUsed} / {packSlots} SLOTS", full ? UIStyles.Red : UIStyles.Muted);
            UIStyles.SegBar(new Rect(packCol.x + 140, top + 38, packW - 140, 4), packSlots > 0 ? packUsed / (float)packSlots : 1f, Mathf.Clamp(packSlots, 1, 24), 2f, full ? UIStyles.Red : UIStyles.Accent, new Color(1, 1, 1, 0.1f));
            float py = top + 58;
            int pRows = Mathf.Max(1, Mathf.FloorToInt((packCol.yMax - py) / (RowH + 4)));
            packScroll = Mathf.Clamp(packScroll, 0, Mathf.Max(0, packUsed - pRows));
            var packRects = new List<Rect>();
            var packIndex = new List<int>();
            for (int i = Inventory.HotbarSize, n = 0; i < inv.Capacity && packRects.Count < pRows; i++)
            {
                var s = inv.Get(i);
                if (s == null) continue;
                if (n++ < packScroll) continue;
                var rr = new Rect(packCol.x, py + packRects.Count * (RowH + 4), packW, RowH);
                DrawRow(rr, s, selected == i);
                packRects.Add(rr);
                packIndex.Add(i);
            }
            DrawScrollBar(new Rect(packCol.x, py, packW, pRows * (RowH + 4) - 4), packScroll, pRows, packUsed);
            if (packRects.Count == 0) UIStyles.Tracked(new Rect(packCol.x, py, packW, 24), "EMPTY", UIStyles.S, Wt.Bold, UIStyles.Faint, 2f, TextAnchor.UpperLeft);
            var packArea = new Rect(packCol.x - 8, top + 50, packW + 16, packCol.yMax - top - 50);

            // the selected item with its actions, or the one under the mouse, or a hint
            if (selected >= 0 && inv.Get(selected) != null) DrawItemDetails(detail);
            else if (hovered != null) DrawItemInfo(new Rect(detail.x, detail.y, detail.width, 150), hovered);
            else UIStyles.Text2(new Rect(detail.x, detail.y, detail.width, 120),
                "Click an item to inspect, repair or modify it.\nDrag between the columns. Drag out of your backpack to drop it on the ground. Right-click or double-click to move it quickly.",
                UIStyles.Style(UIStyles.S, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Faint, false);

            // ---------------- mouse
            int hv = -1, hs = -1;
            for (int i = 0; i < vicRects.Count; i++) if (vicRects[i].Contains(e.mousePosition)) hv = vicIndex[i];
            for (int q = 0; q < quickRects.Length; q++) if (quickRects[q].Contains(e.mousePosition)) hs = q;
            for (int i = 0; i < packRects.Count; i++) if (packRects[i].Contains(e.mousePosition)) hs = packIndex[i];

            if (e.type == EventType.ScrollWheel && Mathf.Abs(e.delta.y) > 0.01f)
            {
                int step = e.delta.y > 0 ? 1 : -1;
                if (packArea.Contains(e.mousePosition)) { packScroll += step; e.Use(); }
                else if (vicArea.Contains(e.mousePosition)) { vicScroll += step; e.Use(); }
            }
            else if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (hv >= 0) { lootDrag = LootArea.Vicinity; lootDragIndex = hv; lootDragStart = e.mousePosition; e.Use(); }
                else if (hs >= 0 && inv.Get(hs) != null) { lootDrag = LootArea.Slot; lootDragIndex = hs; lootDragStart = e.mousePosition; e.Use(); }
            }
            else if (e.type == EventType.MouseDown && e.button == 1)
            {
                if (hv >= 0) { TakeVicinity(cont, hv, -1); e.Use(); }
                else if (hs >= 0 && inv.Get(hs) != null) { QuickMove(cont, hs); e.Use(); }
            }
            else if (e.type == EventType.MouseUp && e.button == 0 && lootDrag != LootArea.None)
            {
                bool click = (e.mousePosition - lootDragStart).sqrMagnitude < 36f;
                bool dbl = click && Time.unscaledTime - lastClickAt < 0.32f && lastClickIndex == lootDragIndex && lastClickArea == lootDrag;
                if (click) { lastClickAt = Time.unscaledTime; lastClickIndex = lootDragIndex; lastClickArea = lootDrag; }
                Vector2 m = e.mousePosition;
                if (lootDrag == LootArea.Vicinity)
                {
                    if (dbl || (!click && (packArea.Contains(m) || youArea.Contains(m))))
                        TakeVicinity(cont, lootDragIndex, !click && hs >= 0 && hs < Inventory.HotbarSize ? hs : -1);
                }
                else
                {
                    int from = lootDragIndex;
                    var s = inv.Get(from);
                    if (click)
                    {
                        if (dbl) QuickMove(cont, from);
                        else { selected = from; AudioFX.Play2D("ui_click", 0.4f); }
                    }
                    else if (packSlot.Contains(m) && s != null && s.def is BackpackDefinition)
                    {
                        if (inv.WearBackpack(from)) AudioFX.Play2D("pickup", 0.5f);
                    }
                    else if (hs >= 0 && hs != from) { inv.Swap(from, hs); selected = hs; AudioFX.Play2D("ui_click", 0.4f); }
                    else if (packArea.Contains(m)) { if (from < Inventory.HotbarSize) MoveToBackpack(from); }
                    else if (vicArea.Contains(m) || !youArea.Contains(m)) DropOrStore(cont, from);
                }
                lootDrag = LootArea.None;
                lootDragIndex = -1;
                e.Use();
            }

            // the item being dragged follows the mouse
            ItemStack dragged = null;
            if (lootDrag == LootArea.Vicinity)
                dragged = cont ? (lootDragIndex < cont.items.Count ? cont.items[lootDragIndex] : null) : (lootDragIndex < nearby.Count && nearby[lootDragIndex] ? nearby[lootDragIndex].stack : null);
            else if (lootDrag == LootArea.Slot) dragged = inv.Get(lootDragIndex);
            if (dragged != null && (e.mousePosition - lootDragStart).sqrMagnitude >= 36f)
            {
                var dr = new Rect(e.mousePosition.x - Tile * 0.5f, e.mousePosition.y - Tile * 0.5f, Tile, Tile);
                UIStyles.Panel(dr, new Color(0.12f, 0.12f, 0.13f, 0.9f), true);
                UIStyles.Outline(dr, A(UIStyles.Accent, 0.8f));
                if (dragged.def.icon) UIStyles.Tex(new Rect(dr.x + 7, dr.y + 7, dr.width - 14, dr.height - 14), dragged.def.icon, Color.white, ScaleMode.ScaleToFit);
            }
            DrawFooterKeys(x0, H - 50,
                cont ? "LMB  DRAG BETWEEN COLUMNS   ·   RMB  MOVE QUICKLY   ·   TAB  CLOSE"
                     : "LMB  DRAG OR INSPECT   ·   RMB  USE OR EQUIP   ·   DRAG OUT  DROP ON THE GROUND   ·   TAB  CLOSE");
        }

        /// <summary>A column heading: letter-spaced title with a sub line under it.</summary>
        static void ColumnTitle(Rect r, string title, Color c, string sub, Color subColor)
        {
            UIStyles.Tracked(new Rect(r.x, r.y, r.width, 30), title, UIStyles.L, Wt.Bold, c, 2.4f, TextAnchor.UpperLeft);
            if (!string.IsNullOrEmpty(sub)) UIStyles.Tracked(new Rect(r.x, r.y + 32, r.width, 18), sub, UIStyles.XS, Wt.Bold, subColor, 1.6f, TextAnchor.UpperLeft);
        }

        /// <summary>One item as a list row: icon, name, kind, and amount or condition.</summary>
        void DrawRow(Rect r, ItemStack s, bool sel)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            UIStyles.Panel(r, hover ? UIStyles.RowHover : UIStyles.RowBg, true);
            UIStyles.Outline(r, sel ? A(UIStyles.Accent, 0.7f) : UIStyles.Hairline);
            if (sel) UIStyles.Rect(new Rect(r.x, r.y + 6, 3, r.height - 12), UIStyles.Accent);
            if (s == null || s.def == null) return;
            if (hover) hovered = s;
            var ic = new Rect(r.x + 6, r.y + 4, r.height - 8, r.height - 8);
            if (s.def.icon) UIStyles.Tex(ic, s.def.icon, Color.white, ScaleMode.ScaleToFit);
            float tx = ic.xMax + 10, textW = r.xMax - tx - 80;
            UIStyles.T(new Rect(tx, r.y + 2, textW, 22), s.DisplayName, UIStyles.M - 2, Wt.SemiBold, UIStyles.Text, TextAnchor.UpperLeft);
            string sub = CategoryName(s.def.category);
            if (s.IsFirearm) sub += $"  ·  {s.ammo} RNDS";
            UIStyles.Tracked(new Rect(tx, r.y + 24, textW, 16), sub, UIStyles.XS - 1, Wt.Bold, UIStyles.Faint, 1.2f, TextAnchor.UpperLeft);
            if (s.IsWeapon)
            {
                float d = Mathf.Clamp01(s.durability);
                Color c = s.IsBroken ? UIStyles.Red : d < 0.25f ? UIStyles.Red : d < 0.6f ? UIStyles.Accent : UIStyles.Green;
                UIStyles.Bar(new Rect(r.xMax - 70, r.y + r.height * 0.5f - 2, 56, 4), d, c, new Color(1, 1, 1, 0.1f));
            }
            else if (s.amount > 1)
                UIStyles.T(new Rect(r.xMax - 76, r.y + 10, 64, 24), "×" + s.amount, UIStyles.M, Wt.Bold, UIStyles.Text, TextAnchor.MiddleRight);
        }

        void TakeVicinity(LootContainer cont, int i, int slot)
        {
            if (cont) { Take(cont, i, slot); return; }
            if (i < 0 || i >= nearby.Count || !nearby[i]) return;
            nearby[i].Interact(gm.Interactor);
        }

        /// <summary>Right-click / double-click on one of your items: store it in the open container, or use it.</summary>
        void QuickMove(LootContainer cont, int slot)
        {
            if (cont) { Store(cont, slot); return; }
            var s = gm.Inventory.Get(slot);
            ItemActions.Use(slot);
            // a weapon equipped from the backpack moves to a quick slot; keep it selected there
            int moved = gm.Inventory.IndexOf(s);
            if (moved >= 0 && selected == slot) selected = moved;
        }

        void DropOrStore(LootContainer cont, int slot)
        {
            if (cont) { Store(cont, slot); return; }
            if (gm.Weapons.EquippedSlot == slot) gm.Weapons.Equip(-1);
            ItemActions.Drop(slot);
            if (selected == slot) selected = -1;
        }

        void MoveToBackpack(int from)
        {
            var inv = gm.Inventory;
            for (int i = Inventory.HotbarSize; i < inv.Capacity; i++)
                if (inv.Get(i) == null) { inv.Swap(from, i); selected = i; AudioFX.Play2D("ui_click", 0.4f); return; }
            GameManager.NotifyThrottled("Backpack full", UIStyles.Red);
        }
    }
}
