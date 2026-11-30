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
        void DrawInventory()
        {
            var cont = gm.OpenedContainer;
            hovered = null;
            if (gm.CraftingTab && tab != Tab.Crafting) tab = Tab.Crafting;
            // backdrop: the world stays faintly visible behind a dark, grimy screen
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.015f, 0.016f, 0.02f, 0.8f));
            UIStyles.Tiled(new Rect(0, 0, W, H), UIStyles.Grunge, new Color(0.45f, 0.42f, 0.38f, 0.06f), 1.2f);
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.7f));
            UIStyles.ShadeDown(new Rect(0, 0, W, 120), 0.5f);
            float top = 104f;
            if (!cont) DrawInventoryTabs(top - 74f);
            if (cont || tab == Tab.Item) { DrawLootView(cont, cont ? top - 50f : top); return; }
            var content = new Rect(Mathf.Max(80f, (W - 1240f) * 0.5f), top + 16f, Mathf.Min(1240f, W - 160f), H - top - 96f);
            UIStyles.Rect(new Rect(content.x, top - 12f, content.width, 1), UIStyles.Hairline);
            if (tab == Tab.Mastery) DrawMasteryList(content);
            else if (tab == Tab.Skills) DrawSkills(content);
            else DrawCrafting(content);
            DrawFooterKeys(content.x, H - 50, "TAB  CLOSE");
        }

        /// <summary>The key hints along the bottom of a screen: "TAB  CLOSE   ·   ..." with the keys as caps.</summary>
        void DrawFooterKeys(float x, float y, string hints)
        {
            foreach (var part in hints.Split(new[] { "   ·   " }, System.StringSplitOptions.None))
            {
                int sp = part.IndexOf("  ", System.StringComparison.Ordinal);
                string key = sp > 0 ? part.Substring(0, sp) : "";
                string what = sp > 0 ? part.Substring(sp + 2) : part;
                if (key.Length > 0)
                {
                    float kw = Mathf.Max(30f, UIStyles.Measure(key, UIStyles.S, Wt.Bold).x + 16f);
                    UIStyles.KeyCap(new Rect(x, y - 2, kw, 24), key);
                    x += kw + 8;
                }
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

        static string CategoryName(ItemCategory c) => c == ItemCategory.Medical ? "MEDICAL" : c == ItemCategory.Mod ? "WEAPON MOD" : c.ToString().ToUpperInvariant();

        // ---------------- item card
        /// <summary>Icon, name, kind, description and stats; returns the y under the lowest line drawn.</summary>
        float DrawItemInfo(Rect r, ItemStack s)
        {
            float x = r.x, y = r.y;
            if (s.def.icon)
            {
                var box = new Rect(x, y, 128, 128);
                UIStyles.Panel(box, new Color(1, 1, 1, 0.04f), true);
                UIStyles.Tex(new Rect(box.x - 10, box.y - 10, 148, 148), UIStyles.Radial, new Color(1f, 0.85f, 0.6f, 0.06f));
                UIStyles.Outline(box, UIStyles.Hairline);
                UIStyles.Tex(new Rect(x + 8, y + 8, 112, 112), s.def.icon, Color.white, ScaleMode.ScaleToFit);
                x += 148;
            }
            UIStyles.Tracked(new Rect(x, y - 2, r.xMax - x, 40), s.DisplayName.ToUpperInvariant(), UIStyles.XL - 4, Wt.Bold, UIStyles.Text, 1.6f, TextAnchor.UpperLeft);
            UIStyles.Tracked(new Rect(x, y + 36, r.xMax - x, 18), CategoryName(s.def.category) + (s.amount > 1 ? $"   ·   ×{s.amount}" : ""), UIStyles.XS, Wt.Bold, UIStyles.Accent, 2f, TextAnchor.UpperLeft);
            float ty = y + 60;
            var wrap = UIStyles.Style(UIStyles.M - 1, Wt.Medium, TextAnchor.UpperLeft, true);
            if (!string.IsNullOrEmpty(s.def.description))
            {
                float h = wrap.CalcHeight(new GUIContent(s.def.description), r.xMax - x);
                UIStyles.Text2(new Rect(x, ty, r.xMax - x, h), s.def.description, wrap, UIStyles.Muted, false);
                ty += h + 6;
            }
            // the stat lines are interpolated strings: on a Turkish (or any comma-decimal) Windows they printed
            // "Recoil 1,5"; this screen is English, so they are built with the invariant culture
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            string stats;
            try { stats = s.def.GetStatsText(); }
            finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
            if (!string.IsNullOrEmpty(stats))
            {
                var st = UIStyles.Style(UIStyles.S - 2, Wt.SemiBold, TextAnchor.UpperLeft, true);
                float h = st.CalcHeight(new GUIContent(stats), r.xMax - x);
                UIStyles.Text2(new Rect(x, ty, r.xMax - x, h), stats, st, UIStyles.Faint, false);
                ty += h;
            }
            return Mathf.Max(ty, r.y + (s.def.icon ? 128f : 0f));
        }

        void SectionTitle(float x, ref float y, float w, string text)
        {
            UIStyles.Header(new Rect(x, y, w, 18), text);
            y += 28;
        }

        void DrawItemDetails(Rect r)
        {
            var inv = gm.Inventory;
            var s = selected >= 0 ? inv.Get(selected) : null;
            if (s == null || s.def == null)
            {
                UIStyles.Text2(new Rect(r.x, r.y, Mathf.Min(560, r.width), 140),
                    "Select an item to inspect it.\n\nWeapons learn as you use them: hits, kills and headshots all count. Search cupboards, car boots and bodies for supplies, and craft at a workbench to make ammunition and mods.",
                    UIStyles.Style(UIStyles.M, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Muted, false);
                return;
            }
            float infoBottom = DrawItemInfo(new Rect(r.x, r.y, r.width, 150), s);
            float x = r.x, y = infoBottom + 18;
            // the actions sit in one row of four
            float bg = 8, bw = (r.width - 3 * bg) / 4f, bh = 40, bx = x;
            void NextBtn() { bx += bw + bg; if (bx + bw > r.xMax + 0.5f) { bx = x; y += bh + bg; } }

            if (s.IsWeapon)
            {
                var w = s.Weapon;
                var m = gm.Mastery;
                SectionTitle(x, ref y, r.width, "Condition");
                Color dc = s.durability > 0.5f ? UIStyles.Text : s.durability > 0.1f ? UIStyles.Accent : UIStyles.Red;
                UIStyles.T(new Rect(x, y - 6, 120, 38), $"{s.durability * 100f:0}%", UIStyles.L + 6, Wt.Bold, dc);
                if (s.IsFirearm) UIStyles.Tracked(new Rect(x + 130, y + 2, 300, 22), $"LOADED {s.ammo} / {s.MagSize}", UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.6f);
                UIStyles.SegBar(new Rect(x, y + 34, Mathf.Min(r.width, 460), 5), s.durability, 20, 2f, dc, new Color(1, 1, 1, 0.1f));
                y += 52;

                SectionTitle(x, ref y, r.width, "Weapon mastery");
                m.GetProgress(w, out int lvl, out int into, out int need);
                var badge = new Rect(x, y, 56, 56);
                UIStyles.Panel(badge, m.IsMaster(w) ? UIStyles.Gold : new Color(1, 1, 1, 0.06f), true);
                UIStyles.Outline(badge, A(UIStyles.Gold, 0.6f));
                UIStyles.T(badge, lvl.ToString(), UIStyles.XL, Wt.Bold, m.IsMaster(w) ? UIStyles.Ink : UIStyles.Gold, TextAnchor.MiddleCenter, false);
                UIStyles.Tracked(new Rect(x + 72, y, 400, 26), m.config.Title(w, lvl).ToUpperInvariant(), UIStyles.L - 2, Wt.Bold, UIStyles.Gold, 1.6f, TextAnchor.UpperLeft);
                UIStyles.T(new Rect(x + 72, y + 28, 300, 18), need > 0 ? $"{into} / {need} XP" : "MAXED", UIStyles.S, Wt.SemiBold, UIStyles.Muted);
                UIStyles.Bar(new Rect(x + 72, y + 50, Mathf.Min(r.width - 72, 388), 3), need > 0 ? into / (float)need : 1f, UIStyles.Gold, new Color(1, 1, 1, 0.1f));
                y += 66;
                UIStyles.T(new Rect(x, y, r.width, 22), m.BonusSummary(w), UIStyles.M - 1, Wt.Medium, UIStyles.Text);
                y += 24;
                string unlocks = $"<color={UIStyles.Hex(UIStyles.Muted)}>REPAIRS RESTORE {m.RepairAmount(w) * (gm.Skills ? gm.Skills.RepairMultiplier : 1f) * 100f:0}%</color>    " +
                                 $"<color={UIStyles.Hex(m.CanModify(w) ? UIStyles.Green : new Color(0.5f, 0.5f, 0.5f))}>LV {m.config.modUnlockLevel} MODS</color>    " +
                                 $"<color={UIStyles.Hex(m.IsMaster(w) ? UIStyles.Gold : new Color(0.5f, 0.5f, 0.5f))}>LV {m.config.masterLevel} MASTER</color>";
                UIStyles.Text2(new Rect(x, y, r.width, 20), unlocks, UIStyles.Style(UIStyles.XS, Wt.Bold), Color.white, false);
                y += 32;

                bool equipped = gm.Weapons.EquippedSlot == selected;
                if (UIStyles.Btn(new Rect(bx, y, bw, bh), equipped ? "Unequip" : "Equip"))
                {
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
                y += bh + 6;
                string repairInfo = canRepair ? $"Repair uses one {mat.displayName} (+{m.RepairAmount(w) * 100f:0}%). You have {have}." : $"Repair: {why}";
                UIStyles.T(new Rect(x, y, r.width, 22), repairInfo, UIStyles.M - 2, Wt.Medium, canRepair ? UIStyles.Green : UIStyles.Faint);
                y += 32;

                SectionTitle(x, ref y, r.width, "Attachments");
                bool canMod = m.CanModify(w);
                if (!canMod) { UIStyles.T(new Rect(x, y, r.width, 22), $"Reach mastery {m.config.modUnlockLevel} with the {w.displayName} to fit or remove mods.", UIStyles.M - 2, Wt.Medium, UIStyles.Faint); y += 28; }
                foreach (var mod in s.mods.ToArray())
                {
                    if (!mod) continue;
                    if (mod.icon) UIStyles.Tex(new Rect(x, y, 36, 36), mod.icon, Color.white, ScaleMode.ScaleToFit);
                    UIStyles.T(new Rect(x + 46, y + 7, 360, 24), mod.displayName, UIStyles.M, Wt.SemiBold, UIStyles.Green);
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
                    UIStyles.T(new Rect(x + 46, y + 7, 420, 24), $"{md.displayName}  <color={UIStyles.Hex(new Color(0.6f, 0.6f, 0.6f))}>{md.slot}{(current ? " · replaces " + current.displayName : "")}</color>", UIStyles.M, Wt.SemiBold, UIStyles.Text, TextAnchor.UpperLeft, false);
                    if (UIStyles.Btn(new Rect(r.xMax - 120, y, 120, 36), "Fit", canMod && current != md, 2, UIStyles.S)) ItemActions.InstallMod(selected, i);
                    y += 42;
                    if (y > r.yMax - 40) break;
                }
                if (!any && s.mods.Count == 0) UIStyles.T(new Rect(x, y, r.width, 22), "No compatible mods. Make them at a Gunsmith Workshop, or search military sites.", UIStyles.M - 2, Wt.Medium, UIStyles.Faint);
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
                if (s.amount > 1 && UIStyles.Btn(new Rect(bx, y, bw, bh), "Drop one")) ItemActions.Drop(selected, false);
            }
        }

        // ---------------- crafting tab
        static string TierShort(StationTier t) => t == StationTier.Hands ? "HANDS" : t == StationTier.Workbench ? "BENCH" : t == StationTier.Workshop ? "GUNSMITH" : "MACHINIST";

        void DrawCrafting(Rect r)
        {
            var cs = CraftingSystem.I;
            if (!cs) return;
            var tier = cs.AvailableTier(out var station);
            UIStyles.Tracked(new Rect(r.x, r.y - 4, r.width, 30), station ? $"AT THE {station.stationName.ToUpperInvariant()}" : "BY HAND", UIStyles.L + 2, Wt.Bold, UIStyles.Text, 2f, TextAnchor.UpperLeft);
            UIStyles.Tracked(new Rect(r.x, r.y + 28, r.width, 18),
                station ? $"TIER {(int)tier} STATION   ·   ANYTHING UP TO {RecipeDefinition.TierName(tier).ToUpperInvariant()} CAN BE MADE HERE"
                        : "BASIC RECIPES ONLY   ·   BUILD OR FIND A WORKBENCH FOR MORE", UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.4f, TextAnchor.UpperLeft);
            float listW = Mathf.Min(380f, r.width * 0.42f);
            var list = new Rect(r.x, r.y + 60, listW, r.height - 60);
            var detail = new Rect(list.xMax + 36, r.y + 60, r.width - listW - 36, r.height - 60);
            UIStyles.Sheet(new Rect(list.x - 12, list.y - 8, list.width + 16, list.height + 8), 0.75f, false);

            var recipes = cs.Recipes;
            int rows = 0;
            var cats = new List<RecipeCategory>();
            foreach (var rc in recipes) if (rc && !cats.Contains(rc.category)) cats.Add(rc.category);
            foreach (var c in cats) { rows++; foreach (var rc in recipes) if (rc && rc.category == c) rows++; }
            float craftContentH = rows * 46 + 10;
            craftScroll = GUI.BeginScrollView(list, craftScroll, new Rect(0, 0, listW - 16, craftContentH), false, false, GUIStyle.none, GUIStyle.none);
            float yy = 0;
            foreach (var c in cats)
            {
                UIStyles.Header(new Rect(0, yy + 12, listW - 20, 18), c.ToString());
                yy += 38;
                foreach (var rc in recipes)
                {
                    if (!rc || rc.category != c) continue;
                    var row = new Rect(0, yy, listW - 16, 42);
                    bool sel = selectedRecipe == rc;
                    bool hover = row.Contains(Event.current.mousePosition);
                    bool tierOk = tier >= rc.station, mats = cs.HasIngredients(rc), known = cs.Knows(rc);
                    if (sel || hover) UIStyles.Panel(row, sel ? A(UIStyles.Accent, 0.16f) : UIStyles.RowHover, true);
                    if (sel) UIStyles.Rect(new Rect(row.x, row.y + 6, 3, row.height - 12), UIStyles.Accent);
                    if (rc.output && rc.output.icon) UIStyles.Tex(new Rect(10, yy + 5, 32, 32), rc.output.icon, tierOk && known ? Color.white : new Color(1, 1, 1, 0.35f), ScaleMode.ScaleToFit);
                    UIStyles.T(new Rect(52, yy, listW - 160, 42), rc.DisplayName, UIStyles.M, Wt.SemiBold, tierOk && known ? (mats ? UIStyles.Text : UIStyles.Muted) : UIStyles.Faint, TextAnchor.MiddleLeft);
                    UIStyles.Tracked(new Rect(listW - 124, yy, 96, 42), TierShort(rc.station), UIStyles.XS, Wt.Bold, tierOk ? (mats ? UIStyles.Green : UIStyles.Faint) : UIStyles.Red, 1.2f, TextAnchor.MiddleRight);
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && hover) { selectedRecipe = rc; AudioFX.Play2D("ui_click", 0.4f); Event.current.Use(); }
                    yy += 46;
                }
            }
            GUI.EndScrollView();
            ThinScrollBar(list, craftScroll.y, craftContentH);

            if (!selectedRecipe && recipes.Count > 0) selectedRecipe = recipes[0];
            var sr = selectedRecipe;
            if (!sr || !sr.output) return;
            float x = detail.x, y = detail.y;
            var box = new Rect(x, y, 112, 112);
            UIStyles.Panel(box, new Color(1, 1, 1, 0.04f), true);
            UIStyles.Outline(box, UIStyles.Hairline);
            if (sr.output.icon) UIStyles.Tex(new Rect(x + 8, y + 8, 96, 96), sr.output.icon, Color.white, ScaleMode.ScaleToFit);
            UIStyles.Tracked(new Rect(x + 128, y - 2, detail.width - 128, 36), sr.DisplayName.ToUpperInvariant(), UIStyles.XL - 4, Wt.Bold, UIStyles.Text, 1.6f, TextAnchor.UpperLeft);
            UIStyles.Tracked(new Rect(x + 128, y + 36, detail.width - 128, 18), $"{sr.category.ToString().ToUpperInvariant()}   ·   {sr.craftSeconds:0.#} S   ·   {RecipeDefinition.TierName(sr.station).ToUpperInvariant()}",
                UIStyles.XS, Wt.Bold, tier >= sr.station ? UIStyles.Accent : UIStyles.Red, 1.6f, TextAnchor.UpperLeft);
            var wrap = UIStyles.Style(UIStyles.M - 1, Wt.Medium, TextAnchor.UpperLeft, true);
            string desc = !string.IsNullOrEmpty(sr.note) ? sr.note : sr.output.description;
            if (!string.IsNullOrEmpty(desc)) UIStyles.Text2(new Rect(x + 128, y + 60, detail.width - 128, 60), desc, wrap, UIStyles.Muted, false);
            y += 136;

            SectionTitle(x, ref y, detail.width, "Requires");
            foreach (var ing in sr.ingredients)
            {
                if (!ing.item) continue;
                int have = gm.Inventory.Count(ing.item);
                bool ok = have >= ing.amount;
                if (ing.item.icon) UIStyles.Tex(new Rect(x, y, 36, 36), ing.item.icon, Color.white, ScaleMode.ScaleToFit);
                UIStyles.T(new Rect(x + 46, y, 300, 36), ing.item.displayName, UIStyles.M, Wt.SemiBold, ok ? UIStyles.Text : UIStyles.Muted, TextAnchor.MiddleLeft);
                UIStyles.T(new Rect(x + 46, y, detail.width - 46, 36), $"{have} / {ing.amount}", UIStyles.M, Wt.Bold, ok ? UIStyles.Green : UIStyles.Red, TextAnchor.MiddleRight);
                UIStyles.Rect(new Rect(x, y + 40, detail.width, 1), new Color(1, 1, 1, 0.05f));
                y += 44;
            }
            y += 12;
            string blocker = cs.Blocker(sr);
            if (cs.Active)
            {
                UIStyles.Tracked(new Rect(x, y, detail.width, 20), $"CRAFTING {cs.Active.DisplayName.ToUpperInvariant()}", UIStyles.S, Wt.Bold, UIStyles.Accent, 1.6f, TextAnchor.UpperLeft);
                UIStyles.Bar(new Rect(x, y + 26, detail.width, 4), cs.Progress, UIStyles.Accent, new Color(1, 1, 1, 0.12f));
                if (UIStyles.Btn(new Rect(x, y + 44, 180, 44), "Cancel", true, 2)) cs.Cancel("Crafting cancelled");
            }
            else
            {
                if (UIStyles.Btn(new Rect(x, y, 220, 50), "Craft", blocker == null, 1, UIStyles.L - 2)) cs.Begin(sr);
                if (blocker != null) UIStyles.T(new Rect(x + 236, y, detail.width - 236, 50), blocker, UIStyles.M - 1, Wt.SemiBold, UIStyles.Red, TextAnchor.MiddleLeft);
            }
        }

        // ---------------- skills tab
        /// <summary>The skill tree: level and XP at the top, four branches of perks, a point per level.</summary>
        void DrawSkills(Rect r)
        {
            var s = gm.Skills;
            if (!s) return;
            UIStyles.Tracked(new Rect(r.x, r.y, 300, 32), $"LEVEL {s.Level}", UIStyles.L + 2, Wt.Bold, UIStyles.Text, 2f, TextAnchor.UpperLeft);
            UIStyles.Bar(new Rect(r.x + 140, r.y + 15, 220, 3), s.Xp / (float)Mathf.Max(1, s.XpToNext), UIStyles.Gold, new Color(1, 1, 1, 0.1f));
            UIStyles.T(new Rect(r.x + 372, r.y + 4, 200, 22), $"{s.Xp} / {s.XpToNext} XP", UIStyles.S, Wt.SemiBold, UIStyles.Faint);
            UIStyles.Tracked(new Rect(r.xMax - 420, r.y + 4, 420, 24), s.Points > 0 ? $"{s.Points} POINT{(s.Points > 1 ? "S" : "")} TO SPEND" : "EARN XP BY KILLING, SEARCHING, CRAFTING AND SURVIVING HORDES",
                UIStyles.XS, Wt.Bold, s.Points > 0 ? UIStyles.Gold : UIStyles.Faint, 1.4f, TextAnchor.UpperRight);
            float top = r.y + 48, colW = (r.width - 3 * 14f) / 4f;
            var branches = (SkillBranch[])System.Enum.GetValues(typeof(SkillBranch));
            for (int b = 0; b < branches.Length; b++)
            {
                float x = r.x + b * (colW + 14f), y = top;
                UIStyles.Header(new Rect(x, y, colW, 20), branches[b].ToString(), UIStyles.Accent);
                y += 30;
                foreach (var d in PlayerSkills.All)
                {
                    if (d.branch != branches[b]) continue;
                    int rank = s.Rank(d.id);
                    var card = new Rect(x, y, colW, 100);
                    UIStyles.Panel(card, new Color(1, 1, 1, rank > 0 ? 0.06f : 0.03f), true);
                    UIStyles.Outline(card, rank > 0 ? A(UIStyles.Gold, 0.35f) : UIStyles.Hairline);
                    UIStyles.Tracked(new Rect(x + 10, y + 6, colW - 60, 22), d.name.ToUpperInvariant(), UIStyles.S, Wt.Bold, rank > 0 ? UIStyles.Text : UIStyles.Muted, 1.2f, TextAnchor.UpperLeft);
                    for (int i = 0; i < d.maxRank; i++)
                        UIStyles.Rect(new Rect(x + 10 + i * 16, y + 31, 12, 4), i < rank ? UIStyles.Gold : new Color(1, 1, 1, 0.15f));
                    string now = rank > 0 ? d.effect(rank) : "Not learned";
                    string next = rank < d.maxRank ? "Next: " + d.effect(rank + 1) : "Maxed";
                    UIStyles.Text2(new Rect(x + 10, y + 42, colW - 20, 56), now + System.Environment.NewLine + next, UIStyles.Style(UIStyles.S, Wt.Medium, TextAnchor.UpperLeft, true), rank > 0 ? UIStyles.Muted : UIStyles.Faint, false);
                    if (s.CanBuy(d.id) && UIStyles.Btn(new Rect(card.xMax - 44, y + 6, 36, 26), "+")) { s.Buy(d.id); AudioFX.Play2D("ui_click", 0.5f); }
                    y += 108;
                }
            }
        }

        // ---------------- mastery tab
        void DrawMasteryList(Rect r)
        {
            var m = gm.Mastery;
            var db = gm.database;
            if (!db) return;
            UIStyles.Text2(new Rect(r.x, r.y, r.width, 44), $"Every weapon learns on its own. Hits and kills give XP; higher levels wear more slowly and repair better.   LV {m.config.modUnlockLevel} MODS   ·   LV {m.config.masterLevel} MASTER",
                UIStyles.Style(UIStyles.M - 1, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Muted, false);
            float y = r.y + 44;
            var list = new List<WeaponDefinition>();
            if (db.fists) list.Add(db.fists);
            foreach (var w in db.Weapons) if (w != db.fists) list.Add(w);
            var view = new Rect(r.x, y, r.width, r.yMax - y);
            masteryScroll = GUI.BeginScrollView(view, masteryScroll, new Rect(0, 0, r.width - 20, list.Count * 70), false, false, GUIStyle.none, GUIStyle.none);
            float yy = 0;
            foreach (var w in list)
            {
                m.GetProgress(w, out int lvl, out int into, out int need);
                var row = new Rect(0, yy, r.width - 20, 62);
                UIStyles.Panel(row, UIStyles.RowBg, true);
                UIStyles.Outline(row, m.IsMaster(w) ? A(UIStyles.Gold, 0.4f) : UIStyles.Hairline);
                float tx = 14;
                var sil = w.silhouette ? w.silhouette : w.icon;
                if (sil) { UIStyles.Tex(new Rect(10, yy + 8, 110, 46), sil, A(UIStyles.Text, 0.85f), ScaleMode.ScaleToFit); tx = 136; }
                UIStyles.Tracked(new Rect(tx, yy + 6, 260, 26), w.displayName.ToUpperInvariant(), UIStyles.M, Wt.Bold, UIStyles.Text, 1.4f, TextAnchor.UpperLeft);
                UIStyles.Tracked(new Rect(tx, yy + 34, 260, 20), $"LV {lvl}  ·  {m.config.Title(w, lvl).ToUpperInvariant()}", UIStyles.XS, Wt.Bold, m.IsMaster(w) ? UIStyles.Gold : UIStyles.Accent, 1.4f, TextAnchor.UpperLeft);
                UIStyles.Bar(new Rect(tx + 280, yy + 24, 220, 3), need > 0 ? into / (float)need : 1f, UIStyles.Gold, new Color(1, 1, 1, 0.1f));
                UIStyles.T(new Rect(tx + 280, yy + 32, 220, 20), need > 0 ? $"{into} / {need} XP" : "MAXED", UIStyles.S, Wt.SemiBold, UIStyles.Faint);
                yy += 70;
            }
            GUI.EndScrollView();
            ThinScrollBar(view, masteryScroll.y, list.Count * 70);
        }

        /// <summary>A 3 px bar at the right of a scroll view, only when the content is taller than the view (the
        /// default IMGUI scrollbar is a grey Unity widget that belongs to no screen of ours).</summary>
        static void ThinScrollBar(Rect view, float scroll, float contentH)
        {
            if (contentH <= view.height + 1f) return;
            var track = new Rect(view.xMax - 4, view.y, 3, view.height);
            UIStyles.Rect(track, new Color(1, 1, 1, 0.08f));
            float h = Mathf.Max(30f, track.height * view.height / contentH);
            float t = Mathf.Clamp01(scroll / (contentH - view.height));
            UIStyles.Rect(new Rect(track.x, track.y + (track.height - h) * t, 3, h), A(UIStyles.Text, 0.55f));
        }
    }
}
