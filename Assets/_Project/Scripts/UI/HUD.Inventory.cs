using System.Collections.Generic;
using UnityEngine;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// The inventory screen's frame and its non-loot tabs: crafting, weapon mastery and skills, plus the item card and
    /// the selected item's actions. The loot view itself (vicinity / you / backpack) is in HUD.Loot.cs.
    /// Same system as the HUD: dark grimy sheets, amber section ticks, letter-spaced capitals for labels.
    /// </summary>
    public partial class HUD
    {
        LootContainer invLastCont;

        void DrawInventory()
        {
            var cont = gm.OpenedContainer;
            hovered = null;
            if (gm.CraftingTab && tab != Tab.Crafting) tab = Tab.Crafting;
            // opening a container always lands on the inventory page, beside your own things
            if (cont != invLastCont) { invLastCont = cont; if (cont) tab = Tab.Item; }
            if (!gm.InventoryOpen) menuOpen = false;
            // backdrop: the game does not pause behind the Tab screen (master plan X58), so the world stays visible,
            // dimmed, and any zombie within 5 m pulses red on the edge of the screen it is on
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.015f, 0.016f, 0.02f, 0.6f));
            UIStyles.Tiled(new Rect(0, 0, W, H), UIStyles.Grunge, new Color(0.45f, 0.42f, 0.38f, 0.06f), 1.2f);
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.7f));
            UIStyles.ShadeDown(new Rect(0, 0, W, 120), 0.5f);
            DrawThreatEdges();
            DrawInventoryTabs(34f);
            float top = 104f;
            if (tab == Tab.Item) { DrawLootView(cont, top); return; }
            menuOpen = false;
            float x0 = Mathf.Max(56f, (W - (PaneW * 2 + MidW + PaneGap * 2)) * 0.5f);
            var frame = new Rect(x0, top, PaneW * 2 + MidW + PaneGap * 2, H - 84f - top);
            UIStyles.Sheet(frame, 0.8f, true);
            var content = new Rect(frame.x + 32f, frame.y + 28f, frame.width - 64f, frame.height - 48f);
            if (tab == Tab.Mastery) DrawMasteryList(content);
            else if (tab == Tab.Skills) DrawSkills(content);
            else DrawCrafting(content);
            DrawFooterKeys(x0, H - 50, "TAB  CLOSE");
        }

        /// <summary>A red glow on the screen edge towards every living zombie within 5 m (left, right, ahead = top,
        /// behind = bottom), pulsing at 1.5 Hz and stronger the closer it is.</summary>
        void DrawThreatEdges()
        {
            if (!gm.Player) return;
            var t = gm.Player.transform;
            float l = 0f, rgt = 0f, top = 0f, bot = 0f;
            foreach (var z in Zombie.All)
            {
                if (!z || z.IsDead) continue;
                Vector3 d = z.transform.position - t.position;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > 5f || dist < 0.01f) continue;
                float k = Mathf.Clamp01(1.15f - dist / 5f);
                float ang = Vector3.SignedAngle(t.forward, d, Vector3.up);
                if (ang < -45f && ang > -135f) l = Mathf.Max(l, k);
                else if (ang > 45f && ang < 135f) rgt = Mathf.Max(rgt, k);
                else if (Mathf.Abs(ang) <= 45f) top = Mathf.Max(top, k);
                else bot = Mathf.Max(bot, k);
            }
            if (l + rgt + top + bot <= 0f) return;
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 3f);
            var red = new Color(0.75f, 0.06f, 0.04f, 1f);
            if (l > 0f) UIStyles.FadeRight(new Rect(0, 0, 220, H), A(red, 0.55f * l * pulse));
            if (rgt > 0f) UIStyles.Tex(new Rect(W - 220, 0, 220, H), UIStyles.GradientH, A(red, 0.55f * rgt * pulse));
            if (top > 0f) { var m = GUI.matrix; GUIUtility.ScaleAroundPivot(new Vector2(1, -1), new Vector2(W * 0.5f, 90f)); UIStyles.Tex(new Rect(0, 0, W, 180), UIStyles.GradientV, A(red, 0.55f * top * pulse)); GUI.matrix = m; }
            if (bot > 0f) UIStyles.Tex(new Rect(0, H - 180, W, 180), UIStyles.GradientV, A(red, 0.55f * bot * pulse));
        }

        // ---------------- the selected item's card (inventory page, centre pane, fixed height)
        readonly List<ItemInfo.Stat> cardStats = new List<ItemInfo.Stat>();

        void DrawItemCard(Rect r)
        {
            var inv = gm.Inventory;
            UIStyles.Rect(r, new Color(1, 1, 1, 0.025f));
            UIStyles.Outline(r, UIStyles.Hairline);
            ItemStack s = null;
            bool own = false;
            var cont = gm.OpenedContainer;
            if (cardSrc != Src.None) s = StackAt(cont, cardSrc, cardIndex);
            if (s == null && selected >= 0) { s = inv.Get(selected); own = s != null; }
            if (s == null || s.def == null)
            {
                cardSrc = Src.None;
                UIStyles.Tex(new Rect(r.center.x - 24, r.y + r.height * 0.5f - 64, 48, 48), Glyphs.Get("crate"), A(UIStyles.Text, 0.14f));
                UIStyles.Body(new Rect(r.x + 60, r.y + r.height * 0.5f, r.width - 120, 90),
                    "Click an item to see it here with what you can do with it. Hover over anything for its numbers.", 19, UIStyles.Faint);
                return;
            }
            const float pad = 20f;
            float x = r.x + pad, y = r.y + pad, w = r.width - 2 * pad;
            bool wide = s.IsWeapon;   // weapons are rendered side-on into wide pictures
            var box = wide ? new Rect(x, y, 196, 98) : new Rect(x, y, 98, 98);
            UIStyles.Rect(box, new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.6f));
            UIStyles.Tex(new Rect(box.x - 20, box.y - 20, box.width + 40, box.height + 40), UIStyles.Radial, new Color(1f, 0.85f, 0.6f, 0.05f));
            UIStyles.Outline(box, UIStyles.Hairline);
            var ic = UIIcons.Item(s.def);
            if (ic) UIStyles.Tex(new Rect(box.x + 6, box.y + 6, box.width - 12, box.height - 12), ic, Color.white, ScaleMode.ScaleToFit);

            float tx = box.xMax + 18, tw = r.xMax - pad - tx;
            string kg = ItemInfo.Kg(ItemInfo.Weight(s));
            float kw = UIStyles.DigitsWidth(kg, UIStyles.S, Wt.SemiBold);
            UIStyles.T(new Rect(tx, y - 4, tw - kw - 10, 36), s.DisplayName, UIStyles.XL - 6, Wt.Bold, UIStyles.Text, TextAnchor.UpperLeft, false);
            UIStyles.Digits(new Rect(r.xMax - pad - kw, y, kw, 24), kg, UIStyles.S, Wt.SemiBold, UIStyles.Muted, TextAnchor.MiddleLeft, false);
            string kind = ItemInfo.KindName(s.def) + (own ? "" : "   ·   " + (cardSrc == Src.Ground ? "ON THE GROUND" : "IN THE " + (cont ? cont.containerName.ToUpperInvariant() : "CONTAINER")));
            UIStyles.Tracked(new Rect(tx, y + 34, tw, 18), kind, UIStyles.XS, Wt.Bold, UIStyles.Accent, 1.6f, TextAnchor.UpperLeft, false);
            float ty = y + 58;
            if (s.IsWeapon && s.Weapon.durabilityPerUse > 0f)
            {
                float d = Mathf.Clamp01(s.durability);
                Color dc = d < 0.1f ? UIStyles.Red : d < 0.5f ? UIStyles.Accent : UIStyles.Text;
                UIStyles.T(new Rect(tx, ty, 180, 22), ItemInfo.ConditionWord(d).ToUpperInvariant(), UIStyles.S, Wt.Bold, dc, TextAnchor.UpperLeft, false);
                string pct = Mathf.CeilToInt(d * 100f) + "%";
                UIStyles.Digits(new Rect(tx, ty, tw, 22), pct, UIStyles.S, Wt.SemiBold, UIStyles.Muted, TextAnchor.UpperRight, false);
                UIStyles.SegBar(new Rect(tx, ty + 26, tw, 4), d, 20, 2f, dc, new Color(1, 1, 1, 0.1f));
            }
            y = Mathf.Max(box.yMax, ty + 32) + 14;

            // the buttons live at the bottom of the card, so nothing ever pushes them off the screen
            float bh = 42f, by = r.yMax - pad - bh;
            float infoY = by - 30f;
            float descMax = Mathf.Max(0f, infoY - y - 8f);
            float dh = Mathf.Min(UIStyles.BodyHeight(s.def.description, 19, w), Mathf.Min(descMax, 76f));
            if (dh > 0f)
            {
                GUI.BeginClip(new Rect(x, y, w, dh));
                UIStyles.Body(new Rect(0, 0, w, 200), s.def.description, 19, A(UIStyles.Text, 0.75f));
                GUI.EndClip();
                y += dh + 12;
            }
            // stats in three columns: label over value
            ItemInfo.Stats(s, cardStats);
            float colW = w / 3f;
            int statRows = Mathf.Min((cardStats.Count + 2) / 3, Mathf.Max(0, Mathf.FloorToInt((infoY - y - 4f) / 46f)));
            for (int i = 0; i < cardStats.Count && i / 3 < statRows; i++)
            {
                var st = cardStats[i];
                float sx = x + (i % 3) * colW, sy = y + (i / 3) * 46f;
                UIStyles.Tracked(new Rect(sx, sy, colW - 10, 16), st.label.ToUpperInvariant(), UIStyles.XS - 3, Wt.Bold, UIStyles.Faint, 1.2f, TextAnchor.UpperLeft, false);
                UIStyles.T(new Rect(sx, sy + 16, colW - 10, 26), st.value, UIStyles.M, Wt.SemiBold, st.good ? UIStyles.Green : st.bad ? UIStyles.Red : UIStyles.Text, TextAnchor.UpperLeft, false);
            }
            y += statRows * 46f;

            if (!own)
            {
                if (UIStyles.Btn(new Rect(x, by, 200, bh), cardSrc == Src.Ground ? "Pick up" : "Take", true, 3, UIStyles.M))
                    TakeInto(cont, cardSrc, cardIndex, -1);
                return;
            }

            // weapons: mastery and attachments in one line above the buttons
            if (s.IsWeapon)
            {
                var wpn = s.Weapon;
                var m = gm.Mastery;
                m.GetProgress(wpn, out int lvl, out int into, out int need);
                var badge = new Rect(x, infoY - 4, 26, 26);
                UIStyles.Rect(badge, m.IsMaster(wpn) ? UIStyles.Gold : new Color(1, 1, 1, 0.06f));
                UIStyles.Outline(badge, A(UIStyles.Gold, 0.6f));
                UIStyles.T(badge, lvl.ToString(System.Globalization.CultureInfo.InvariantCulture), UIStyles.S, Wt.Bold, m.IsMaster(wpn) ? UIStyles.Ink : UIStyles.Gold, TextAnchor.MiddleCenter, false);
                string mt = m.config.Title(wpn, lvl).ToUpperInvariant();
                float mtw = UIStyles.TrackedWidth(mt, UIStyles.XS, Wt.Bold, 1.4f);
                UIStyles.Tracked(new Rect(badge.xMax + 8, infoY - 4, mtw + 4, 14), mt, UIStyles.XS, Wt.Bold, UIStyles.Gold, 1.4f, TextAnchor.UpperLeft, false);
                UIStyles.Bar(new Rect(badge.xMax + 8, infoY + 16, Mathf.Max(80f, mtw), 3), need > 0 ? into / (float)need : 1f, UIStyles.Gold, new Color(1, 1, 1, 0.1f));
                // fitted mods and the compatible ones you carry, as small tiles: click to take off or fit
                bool canMod = m.CanModify(wpn);
                float ax = x + Mathf.Max(220f, mtw + 50f);
                UIStyles.Tracked(new Rect(ax, infoY - 1, 120, 20), "MODS", UIStyles.XS - 2, Wt.Bold, UIStyles.Faint, 1.4f, TextAnchor.UpperLeft, false);
                ax += 46f;
                int shown = 0;
                foreach (var mod in s.mods.ToArray())
                {
                    if (!mod || shown >= 6) continue;
                    if (ModTile(new Rect(ax, infoY - 6, 30, 30), mod, true, canMod)) ItemActions.RemoveMod(selected, mod);
                    ax += 36; shown++;
                }
                for (int i = 0; i < inv.Capacity && shown < 6; i++)
                {
                    var ms = inv.Get(i);
                    if (ms == null || !(ms.def is ModDefinition md) || !md.IsCompatible(wpn) || s.GetMod(md.slot) == md) continue;
                    if (ModTile(new Rect(ax, infoY - 6, 30, 30), md, false, canMod)) ItemActions.InstallMod(selected, i);
                    ax += 36; shown++;
                }
                if (shown == 0) UIStyles.Semi(new Rect(ax, infoY - 3, r.xMax - pad - ax, 24), canMod ? "None fitted or carried" : $"Mastery {m.config.modUnlockLevel} unlocks mods", 18, Wt.Medium, UIStyles.Faint, TextAnchor.UpperLeft, false);
            }

            // actions, left to right; the main one solid amber
            float bx = x, gap = 10f;
            bool equipped = gm.Weapons.EquippedSlot == selected;
            string verb = ItemInfo.UseVerb(s, equipped);
            float BtnW(string label) => Mathf.Max(112f, UIStyles.TrackedWidth(label.ToUpperInvariant(), UIStyles.S, Wt.Bold, 1.4f) + 40f);
            if (verb != null)
            {
                float bw = BtnW(verb);
                if (UIStyles.Btn(new Rect(bx, by, bw, bh), verb, true, 3, UIStyles.S))
                {
                    var keep = s;
                    ItemActions.Use(selected);
                    int moved = inv.IndexOf(keep);
                    if (moved >= 0) selected = moved;
                }
                bx += bw + gap;
            }
            if (s.IsWeapon)
            {
                bool canRepair = ItemActions.CanRepair(s, out string why);
                var mat = ItemActions.RepairMaterialFor(s, out int have);
                float bw = BtnW("Repair");
                if (UIStyles.Btn(new Rect(bx, by, bw, bh), "Repair", canRepair, 1, UIStyles.S)) ItemActions.Repair(selected);
                var rr = new Rect(bx, by, bw, bh);
                if (rr.Contains(Event.current.mousePosition))
                    Tip(rr, "Repair", null, null, canRepair ? $"Uses one {mat.displayName} and restores {gm.Mastery.RepairAmount(s.Weapon) * (gm.Skills ? gm.Skills.RepairMultiplier : 1f) * 100f:0}% condition. You have {have}." : why, null, UIStyles.Accent);
                bx += bw + gap;
                if (s.IsFirearm)
                {
                    bw = BtnW("Unload");
                    if (UIStyles.Btn(new Rect(bx, by, bw, bh), "Unload", s.ammo > 0, 1, UIStyles.S)) ItemActions.Unload(selected);
                    bx += bw + gap;
                }
            }
            float dw = BtnW(s.amount > 1 ? "Drop all" : "Drop");
            if (UIStyles.Btn(new Rect(r.xMax - pad - dw, by, dw, bh), s.amount > 1 ? "Drop all" : "Drop", true, 2, UIStyles.S)) { DropToGround(selected); return; }
            if (s.amount > 1 && bx + BtnW("Drop one") < r.xMax - pad - dw - gap)
                if (UIStyles.Btn(new Rect(bx, by, BtnW("Drop one"), bh), "Drop one", true, 2, UIStyles.S)) ItemActions.Drop(selected, false);
        }

        /// <summary>A small mod tile in the card: fitted (amber frame, click to take off) or carried (dim, click to fit).</summary>
        bool ModTile(Rect r, ModDefinition mod, bool fitted, bool canMod)
        {
            var e = Event.current;
            bool hover = r.Contains(e.mousePosition);
            UIStyles.Rect(r, hover && canMod ? new Color(1f, 0.93f, 0.8f, 0.12f) : new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.6f));
            UIStyles.Outline(r, fitted ? A(UIStyles.Accent, 0.8f) : A(UIStyles.Text, 0.25f));
            var ic = UIIcons.Item(mod);
            if (ic) UIStyles.Tex(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), ic, fitted ? Color.white : new Color(1, 1, 1, 0.6f), ScaleMode.ScaleToFit);
            if (hover) Tip(mod, mod.displayName, fitted ? "FITTED" : "IN YOUR PACK", null, mod.description, canMod ? (fitted ? "CLICK  TAKE IT OFF" : "CLICK  FIT IT") : "NEEDS MORE MASTERY WITH THIS WEAPON", UIStyles.Accent);
            if (hover && canMod && e.type == EventType.MouseDown && e.button == 0) { e.Use(); AudioFX.Play2D("ui_click", 0.5f); return true; }
            return false;
        }

        /// <summary>The key hints along the bottom of a screen: "TAB  CLOSE   ·   ..." with the keys as caps.</summary>
        void DrawFooterKeys(float x, float y, string hints)
        {
            foreach (var part in hints.Split(new[] { "   ·   " }, System.StringSplitOptions.None))
            {
                int sp = part.IndexOf("  ", System.StringComparison.Ordinal);
                string key = sp > 0 ? part.Substring(0, sp) : "";
                string what = sp > 0 ? part.Substring(sp + 2) : part;
                // "CTRL LMB": one cap per key
                foreach (var k in key.Split(' '))
                {
                    if (k.Length == 0) continue;
                    float kw = Mathf.Max(30f, UIStyles.Measure(k, UIStyles.S, Wt.Bold).x + 16f);
                    UIStyles.KeyCap(new Rect(x, y - 2, kw, 24), k);
                    x += kw + 4;
                }
                if (key.Length > 0) x += 4;
                float tw = UIStyles.TrackedWidth(what, UIStyles.XS, Wt.Bold, 1.4f);
                UIStyles.Tracked(new Rect(x, y - 2, tw + 4, 24), what, UIStyles.XS, Wt.Bold, UIStyles.Faint, 1.4f);
                x += tw + 28;
            }
        }

        void Store(LootContainer cont, int invIndex)
        {
            var s = gm.Inventory.Get(invIndex);
            if (s == null) return;
            if (gm.Weapons.EquippedSlot == invIndex) gm.Weapons.Equip(-1);
            var taken = gm.Inventory.TakeAt(invIndex);
            int left = cont.Add(taken);
            if (left > 0) { taken.amount = left; gm.Inventory.TryAdd(taken); GameManager.NotifyThrottled($"The {cont.containerName.ToLowerInvariant()} is full.", UIStyles.Muted); }
            AudioFX.Play2D("pickup", 0.4f);
        }

        void Take(LootContainer cont, int contIndex, int targetSlot)
        {
            if (contIndex < 0 || contIndex >= cont.items.Count) return;
            var s = cont.items[contIndex];
            var inv = gm.Inventory;
            int before = s.amount;
            if (targetSlot >= 0 && targetSlot < inv.Capacity && inv.Get(targetSlot) == null)
            {
                cont.TakeAt(contIndex);
                inv.slots[targetSlot] = s;
                inv.NotifyChanged();
                Toast(s.def, before);
            }
            else
            {
                int left = inv.TryAdd(s);
                if (left == s.amount) { GameManager.NotifyThrottled("No room in your pack.", UIStyles.Red); return; }
                if (left <= 0) cont.TakeAt(contIndex);
                else { s.amount = left; cont.NotifyChanged(); }
                Toast(s.def, before - Mathf.Max(0, left));
            }
            AudioFX.Play2D("pickup", 0.5f);
        }

        void TakeAll(LootContainer cont)
        {
            for (int i = cont.items.Count - 1; i >= 0; i--)
            {
                var s = cont.items[i];
                int before = s.amount;
                int left = gm.Inventory.TryAdd(s);
                if (left < before) Toast(s.def, before - Mathf.Max(0, left));
                if (left <= 0) cont.TakeAt(i);
                else s.amount = left;
            }
            cont.NotifyChanged();
            AudioFX.Play2D("pickup", 0.6f);
        }
    }
}
