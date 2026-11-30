using System.Collections.Generic;
using UnityEngine;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// The Tab screen's other pages, rework 2: crafting (recipe list and the selected recipe with what it needs, each
    /// ingredient with its rendered icon and a have/need count with a tick or a cross), weapon mastery and skills.
    /// Same system as the inventory page: one dark sheet, amber section ticks, Barlow for labels and numbers,
    /// Atkinson Hyperlegible for sentences.
    /// </summary>
    public partial class HUD
    {
        static string TierShort(StationTier t) => t == StationTier.Hands ? "HANDS" : t == StationTier.Workbench ? "BENCH" : t == StationTier.Workshop ? "GUNSMITH" : "MACHINIST";

        void SectionTitle(float x, ref float y, float w, string text)
        {
            UIStyles.Header(new Rect(x, y, w, 18), text);
            y += 30;
        }

        // ---------------- crafting
        void DrawCrafting(Rect r)
        {
            var cs = CraftingSystem.I;
            if (!cs) return;
            ClearTip();
            var tier = cs.AvailableTier(out var station);
            UIStyles.Tracked(new Rect(r.x, r.y - 4, r.width, 34), station ? $"AT THE {station.stationName.ToUpperInvariant()}" : "BY HAND", UIStyles.L + 4, Wt.Bold, UIStyles.Text, 2.4f, TextAnchor.UpperLeft);
            UIStyles.Tracked(new Rect(r.x, r.y + 32, r.width, 18),
                station ? $"TIER {(int)tier} STATION   ·   ANYTHING UP TO {RecipeDefinition.TierName(tier).ToUpperInvariant()} CAN BE MADE HERE"
                        : "BASIC RECIPES ONLY   ·   BUILD OR FIND A WORKBENCH FOR MORE", UIStyles.XS, Wt.Bold, UIStyles.Muted, 1.6f, TextAnchor.UpperLeft);
            UIStyles.Rect(new Rect(r.x, r.y + 62, r.width, 1), UIStyles.Hairline);

            float listW = 500f;
            var list = new Rect(r.x, r.y + 78, listW, r.height - 78);
            var detail = new Rect(list.xMax + 48, r.y + 78, r.width - listW - 48, r.height - 78);
            UIStyles.Rect(new Rect(list.xMax + 23, list.y, 1, list.height), UIStyles.Hairline);

            var recipes = cs.Recipes;
            var cats = new List<RecipeCategory>();
            foreach (var rc in recipes) if (rc && !cats.Contains(rc.category)) cats.Add(rc.category);
            const float rowH = 52f, headH = 40f;
            float contentH = 0f;
            foreach (var c in cats) { contentH += headH; foreach (var rc in recipes) if (rc && rc.category == c) contentH += rowH + 4; }
            craftScroll = GUI.BeginScrollView(list, craftScroll, new Rect(0, 0, listW - 16, contentH), false, false, GUIStyle.none, GUIStyle.none);
            float yy = 0;
            foreach (var c in cats)
            {
                UIStyles.Header(new Rect(0, yy + 12, listW - 24, 18), c.ToString());
                yy += headH;
                foreach (var rc in recipes)
                {
                    if (!rc || rc.category != c) continue;
                    var row = new Rect(0, yy, listW - 20, rowH);
                    bool sel = selectedRecipe == rc;
                    bool hover = row.Contains(Event.current.mousePosition);
                    bool tierOk = tier >= rc.station, mats = cs.HasIngredients(rc), known = cs.Knows(rc);
                    bool can = tierOk && mats && known;
                    UIStyles.Rect(row, sel ? A(UIStyles.Accent, 0.14f) : hover ? new Color(1f, 0.93f, 0.8f, 0.07f) : new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.45f));
                    if (sel) UIStyles.Rect(new Rect(row.x, row.y, 3, row.height), UIStyles.Accent);
                    var ic = rc.output ? UIIcons.Item(rc.output) : null;
                    if (ic) UIStyles.Tex(new Rect(row.x + 10, row.y + 4, 44, 44), ic, tierOk && known ? Color.white : new Color(1, 1, 1, 0.35f), ScaleMode.ScaleToFit);
                    UIStyles.Semi(new Rect(row.x + 66, row.y, listW - 200, rowH), rc.DisplayName, UIStyles.M - 1, Wt.SemiBold, can ? UIStyles.Text : tierOk && known ? UIStyles.Muted : UIStyles.Faint, TextAnchor.MiddleLeft, false);
                    UIStyles.Tracked(new Rect(row.xMax - 140, row.y, 96, rowH), TierShort(rc.station), UIStyles.XS - 2, Wt.Bold, tierOk ? UIStyles.Faint : UIStyles.Red, 1.2f, TextAnchor.MiddleRight, false);
                    UIStyles.Tex(new Rect(row.xMax - 34, row.y + rowH * 0.5f - 11, 22, 22), Glyphs.Get(can ? "check" : tierOk ? "cross" : "lock"), can ? UIStyles.Green : tierOk ? A(UIStyles.Text, 0.3f) : A(UIStyles.Red, 0.8f));
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && hover) { selectedRecipe = rc; AudioFX.Play2D("ui_click", 0.4f); Event.current.Use(); }
                    yy += rowH + 4;
                }
            }
            GUI.EndScrollView();
            ThinScrollBar(list, craftScroll.y, contentH);

            if (!selectedRecipe && recipes.Count > 0) selectedRecipe = recipes[0];
            var sr = selectedRecipe;
            if (!sr || !sr.output) return;
            float x = detail.x, y = detail.y;
            bool wide = sr.output is WeaponDefinition;
            var box = wide ? new Rect(x, y, 260, 130) : new Rect(x, y, 130, 130);
            UIStyles.Rect(box, new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.6f));
            UIStyles.Tex(new Rect(box.x - 24, box.y - 24, box.width + 48, box.height + 48), UIStyles.Radial, new Color(1f, 0.85f, 0.6f, 0.05f));
            UIStyles.Outline(box, UIStyles.Hairline);
            var oic = UIIcons.Item(sr.output);
            if (oic) UIStyles.Tex(new Rect(box.x + 8, box.y + 8, box.width - 16, box.height - 16), oic, Color.white, ScaleMode.ScaleToFit);
            if (sr.outputAmount > 1) UIStyles.Digits(new Rect(box.x, box.yMax - 30, box.width - 8, 26), "x" + sr.outputAmount, UIStyles.M, Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleRight);
            float tx = box.xMax + 24, tw = detail.xMax - tx;
            UIStyles.T(new Rect(tx, y - 4, tw, 44), sr.DisplayName, UIStyles.XL, Wt.Bold, UIStyles.Text, TextAnchor.UpperLeft, false);
            UIStyles.Tracked(new Rect(tx, y + 42, tw, 18), $"{sr.category.ToString().ToUpperInvariant()}   ·   {sr.craftSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} S   ·   {RecipeDefinition.TierName(sr.station).ToUpperInvariant()}",
                UIStyles.XS, Wt.Bold, tier >= sr.station ? UIStyles.Accent : UIStyles.Red, 1.6f, TextAnchor.UpperLeft, false);
            string desc = !string.IsNullOrEmpty(sr.note) ? sr.note : sr.output.description;
            if (!string.IsNullOrEmpty(desc)) UIStyles.Body(new Rect(tx, y + 70, Mathf.Min(tw, 640f), 70), desc, 20, A(UIStyles.Text, 0.75f));
            y = box.yMax + 32;

            SectionTitle(x, ref y, detail.width, "Requires");
            foreach (var ing in sr.ingredients)
            {
                if (!ing.item) continue;
                int have = gm.Inventory.Count(ing.item);
                bool ok = have >= ing.amount;
                var row = new Rect(x, y, detail.width, 54);
                UIStyles.Rect(row, new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.4f));
                var iic = UIIcons.Item(ing.item);
                if (iic) UIStyles.Tex(new Rect(x + 8, y + 5, 44, 44), iic, ok ? Color.white : new Color(1, 1, 1, 0.55f), ScaleMode.ScaleToFit);
                UIStyles.Semi(new Rect(x + 66, y, 360, 54), ing.item.displayName, UIStyles.M, Wt.SemiBold, ok ? UIStyles.Text : UIStyles.Muted, TextAnchor.MiddleLeft, false);
                string count = $"{have} / {ing.amount}";
                UIStyles.Digits(new Rect(x, y, detail.width - 52, 54), count, UIStyles.M, Wt.SemiBold, ok ? UIStyles.Text : UIStyles.Red, TextAnchor.MiddleRight, false);
                UIStyles.Tex(new Rect(row.xMax - 36, y + 16, 22, 22), Glyphs.Get(ok ? "check" : "cross"), ok ? UIStyles.Green : UIStyles.Red);
                if (row.Contains(Event.current.mousePosition)) ItemTip(new ItemStack(ing.item, Mathf.Max(1, have)), ok ? null : $"YOU NEED {ing.amount - have} MORE", ing.item);
                y += 60;
            }
            y += 16;
            string blocker = cs.Blocker(sr);
            if (cs.Active)
            {
                UIStyles.Tracked(new Rect(x, y, detail.width, 20), $"CRAFTING {cs.Active.DisplayName.ToUpperInvariant()}", UIStyles.S, Wt.Bold, UIStyles.Accent, 1.6f, TextAnchor.UpperLeft, false);
                UIStyles.SegBar(new Rect(x, y + 28, detail.width, 6), cs.Progress, 24, 2f, UIStyles.Accent, new Color(1, 1, 1, 0.1f));
                if (UIStyles.Btn(new Rect(x, y + 48, 180, 44), "Cancel", true, 2)) cs.Cancel("Crafting cancelled");
            }
            else
            {
                if (UIStyles.Btn(new Rect(x, y, 240, 54), "Craft", blocker == null, 3, UIStyles.L - 2)) cs.Begin(sr);
                if (blocker != null)
                {
                    UIStyles.Tex(new Rect(x + 258, y + 16, 22, 22), Glyphs.Get("cross"), UIStyles.Red);
                    UIStyles.Semi(new Rect(x + 290, y, detail.width - 290, 54), blocker, UIStyles.M - 1, Wt.SemiBold, UIStyles.Red, TextAnchor.MiddleLeft, false);
                }
            }
            DrawTip();
        }

        // ---------------- skills
        /// <summary>The skill tree: level and XP at the top, four branches of perks, a point per level.</summary>
        void DrawSkills(Rect r)
        {
            var s = gm.Skills;
            if (!s) return;
            UIStyles.Tracked(new Rect(r.x, r.y, 300, 34), $"LEVEL {s.Level}", UIStyles.L + 4, Wt.Bold, UIStyles.Text, 2.4f, TextAnchor.UpperLeft);
            UIStyles.Bar(new Rect(r.x + 160, r.y + 16, 240, 3), s.Xp / (float)Mathf.Max(1, s.XpToNext), UIStyles.Gold, new Color(1, 1, 1, 0.1f));
            UIStyles.Digits(new Rect(r.x + 414, r.y + 4, 200, 24), $"{s.Xp} / {s.XpToNext} XP", UIStyles.S, Wt.SemiBold, UIStyles.Faint, TextAnchor.MiddleLeft);
            UIStyles.Tracked(new Rect(r.xMax - 520, r.y + 6, 520, 24), s.Points > 0 ? $"{s.Points} POINT{(s.Points > 1 ? "S" : "")} TO SPEND" : "EARN XP BY KILLING, SEARCHING, CRAFTING AND SURVIVING HORDES",
                UIStyles.XS, Wt.Bold, s.Points > 0 ? UIStyles.Gold : UIStyles.Faint, 1.4f, TextAnchor.UpperRight);
            UIStyles.Rect(new Rect(r.x, r.y + 48, r.width, 1), UIStyles.Hairline);
            float top = r.y + 66, colW = (r.width - 3 * 20f) / 4f;
            var branches = (SkillBranch[])System.Enum.GetValues(typeof(SkillBranch));
            for (int b = 0; b < branches.Length; b++)
            {
                float x = r.x + b * (colW + 20f), y = top;
                UIStyles.Header(new Rect(x, y, colW, 20), branches[b].ToString(), UIStyles.Accent);
                y += 32;
                foreach (var d in PlayerSkills.All)
                {
                    if (d.branch != branches[b]) continue;
                    int rank = s.Rank(d.id);
                    var card = new Rect(x, y, colW, 112);
                    UIStyles.Rect(card, rank > 0 ? new Color(1, 1, 1, 0.05f) : new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.45f));
                    UIStyles.Outline(card, rank > 0 ? A(UIStyles.Gold, 0.35f) : UIStyles.Hairline);
                    UIStyles.Tracked(new Rect(x + 12, y + 8, colW - 64, 22), d.name.ToUpperInvariant(), UIStyles.S, Wt.Bold, rank > 0 ? UIStyles.Text : UIStyles.Muted, 1.2f, TextAnchor.UpperLeft);
                    for (int i = 0; i < d.maxRank; i++)
                        UIStyles.Rect(new Rect(x + 12 + i * 16, y + 34, 12, 4), i < rank ? UIStyles.Gold : new Color(1, 1, 1, 0.15f));
                    string now = rank > 0 ? d.effect(rank) : "Not learned";
                    string next = rank < d.maxRank ? "Next: " + d.effect(rank + 1) : "Maxed";
                    UIStyles.Body(new Rect(x + 12, y + 46, colW - 24, 64), now + System.Environment.NewLine + next, 17, rank > 0 ? UIStyles.Muted : UIStyles.Faint);
                    if (s.CanBuy(d.id) && UIStyles.Btn(new Rect(card.xMax - 46, y + 8, 36, 28), "+", true, 3, UIStyles.M)) { s.Buy(d.id); AudioFX.Play2D("ui_click", 0.5f); }
                    y += 120;
                }
            }
        }

        // ---------------- mastery
        void DrawMasteryList(Rect r)
        {
            var m = gm.Mastery;
            var db = gm.database;
            if (!db) return;
            UIStyles.Tracked(new Rect(r.x, r.y, 600, 34), "WEAPON MASTERY", UIStyles.L + 4, Wt.Bold, UIStyles.Text, 2.4f, TextAnchor.UpperLeft);
            UIStyles.Body(new Rect(r.x, r.y + 38, r.width * 0.7f, 30), $"Every weapon learns on its own: hits and kills give XP. Higher levels wear more slowly and repair better. Level {m.config.modUnlockLevel} unlocks mods; level {m.config.masterLevel} is mastery.", 18, UIStyles.Muted);
            UIStyles.Rect(new Rect(r.x, r.y + 76, r.width, 1), UIStyles.Hairline);
            float y = r.y + 92;
            var list = new List<WeaponDefinition>();
            if (db.fists) list.Add(db.fists);
            foreach (var w in db.Weapons) if (w != db.fists) list.Add(w);
            var view = new Rect(r.x, y, r.width, r.yMax - y);
            // two columns of rows
            float colW = (r.width - 40f) * 0.5f;
            int perCol = Mathf.CeilToInt(list.Count / 2f);
            float contentH = perCol * 76f;
            masteryScroll = GUI.BeginScrollView(view, masteryScroll, new Rect(0, 0, r.width - 20, contentH), false, false, GUIStyle.none, GUIStyle.none);
            for (int i = 0; i < list.Count; i++)
            {
                var w = list[i];
                m.GetProgress(w, out int lvl, out int into, out int need);
                float cx = (i / perCol) * (colW + 40f), cy = (i % perCol) * 76f;
                var row = new Rect(cx, cy, colW, 68);
                UIStyles.Rect(row, new Color(UIStyles.Ink.r, UIStyles.Ink.g, UIStyles.Ink.b, 0.45f));
                UIStyles.Outline(row, m.IsMaster(w) ? A(UIStyles.Gold, 0.4f) : UIStyles.Hairline);
                var sil = UIIcons.Silhouette(w);
                float tx = 16;
                if (w.weaponClass == WeaponClass.Unarmed) { UIStyles.Tex(new Rect(cx + 50, cy + 12, 44, 44), Glyphs.Get("hands"), A(UIStyles.Text, 0.85f)); tx = 148; }
                else if (sil) { UIStyles.Tex(new Rect(cx + 12, cy + 8, 120, 52), sil, A(UIStyles.Text, 0.85f), ScaleMode.ScaleToFit); tx = 148; }
                UIStyles.Tracked(new Rect(cx + tx, cy + 8, 300, 26), w.displayName.ToUpperInvariant(), UIStyles.M, Wt.Bold, UIStyles.Text, 1.4f, TextAnchor.UpperLeft);
                UIStyles.Tracked(new Rect(cx + tx, cy + 38, 300, 20), $"LV {lvl}  ·  {m.config.Title(w, lvl).ToUpperInvariant()}", UIStyles.XS, Wt.Bold, m.IsMaster(w) ? UIStyles.Gold : UIStyles.Accent, 1.4f, TextAnchor.UpperLeft);
                float bx = cx + colW - 230;
                UIStyles.Bar(new Rect(bx, cy + 26, 210, 3), need > 0 ? into / (float)need : 1f, UIStyles.Gold, new Color(1, 1, 1, 0.1f));
                UIStyles.Digits(new Rect(bx, cy + 34, 210, 22), need > 0 ? $"{into} / {need} XP" : "MAXED", UIStyles.S, Wt.SemiBold, UIStyles.Faint, TextAnchor.MiddleLeft);
            }
            GUI.EndScrollView();
            ThinScrollBar(view, masteryScroll.y, contentH);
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
