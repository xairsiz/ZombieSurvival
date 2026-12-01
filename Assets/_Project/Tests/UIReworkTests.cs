using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>Rework 2 UI (UI005, UI006): status icons, glyphs, item icons, inventory numbers.</summary>
    public class UIReworkTests
    {
        GameManager gm;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
            gm = GameManager.I;
            Assert.IsNotNull(gm, "GameManager missing");
            gm.Mastery.saveToDisk = false;
            gm.Skills.saveToDisk = false;
            gm.Stats.GodMode = true;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            foreach (var s in Object.FindObjectsByType<ZombieSpawner>(FindObjectsSortMode.None)) s.enabled = false;
            yield return null;
        }

        /// <summary>
        /// The status board: levels clamp to 1..4, the list sorts by level then priority with good conditions last,
        /// the built-in feed raises hunger through its four levels in order, once each, leaves an id alone once
        /// another system owns it, and a mirrored registry clears what it no longer reports.
        /// </summary>
        [UnityTest]
        public IEnumerator StatusChips_LevelsOrderAndOwnership()
        {
            StatusChips.ClearAll();
            StatusChips.Set("test_cold", 2, "Chilly", "x");
            StatusChips.Set("test_pain", 7, "Agony", "y");
            StatusChips.SetPositive("test_good", "Rested", "z");
            StatusChips.Set("bleeding", 2, "Bleeding", "w");
            var list = StatusChips.Active;
            Assert.AreEqual(4, list.Count);
            Assert.AreEqual("test_pain", list[0].id, "highest level first");
            Assert.AreEqual(4, list[0].level, "levels clamp to 4");
            Assert.AreEqual("bleeding", list[1].id, "bleeding outranks an unknown id of the same level");
            Assert.AreEqual("test_good", list[3].id, "good conditions come last");
            StatusChips.Clear("test_pain");
            Assert.AreEqual(0, StatusChips.Level("test_pain"));
            StatusChips.Set("test_cold", 0, null, null);
            Assert.AreEqual(0, StatusChips.Level("test_cold"), "level 0 clears");
            StatusChips.ClearAll();
            // in the integrated game the HUD mirrors the survival rules' Conditions (HUD.Status.cs), which owns these
            // ids; hand them back to the built-in feed for this check (the loop below runs inside one frame)
            foreach (var id in new[] { "bleeding", "hunger", "thirst", "stamina", "health", "injured" }) StatusChips.Release(id);

            // the feed: satiety from full to empty raises Peckish, Hungry, Famished, Starving in order, one rise each
            var s = gm.Stats;
            s.hunger = 100f; s.thirst = 100f; s.health = s.maxHealth; s.bleeding = false; s.stamina = s.maxStamina;
            var rises = new List<int>();
            void OnChanged(StatusChips.Entry e) { if (e.id == "hunger" && e.level > 0 && e.rise >= 0) rises.Add(e.level); }
            StatusChips.Changed += OnChanged;
            try
            {
                for (float v = 100f; v >= 0f; v -= 0.5f)
                {
                    s.hunger = v;
                    StatusFeed.FromStats(s);
                }
            }
            finally { StatusChips.Changed -= OnChanged; }
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, rises, "hunger levels must rise 1, 2, 3, 4 once each");
            Assert.AreEqual("Starving", StatusChips.Active[0].label);

            // another system takes "hunger" over: the feed no longer touches it
            StatusChips.Set("hunger", 1, "Snacky", "owned elsewhere");
            s.hunger = 0f;
            StatusFeed.FromStats(s);
            Assert.AreEqual(1, StatusChips.Level("hunger"), "an owned id is left alone by the feed");
            StatusChips.Release("hunger");
            StatusFeed.FromStats(s);
            Assert.AreEqual(4, StatusChips.Level("hunger"), "released ids return to the feed");
            s.hunger = 100f;

            // mirroring another registry (the survival stream's Conditions): its glyph names map onto this set, and
            // what it stops reporting is cleared
            StatusChips.ClearAll();
            StatusChips.BeginMirror();
            StatusChips.Mirror("fracture", 3, "Broken bone", "t", "fracture");
            StatusChips.Mirror("painkillers", 1, "Painkillers", "t", "pills", true);
            StatusChips.EndMirror();
            Assert.AreEqual(3, StatusChips.Level("fracture"));
            Assert.AreEqual(Glyphs.Get("injured"), StatusChips.Icon("fracture"), "fracture draws the cracked bone");
            Assert.AreEqual(Glyphs.Get("pills"), StatusChips.Icon("painkillers"));
            StatusChips.BeginMirror();
            StatusChips.Mirror("painkillers", 1, "Painkillers", "t", "pills", true);
            StatusChips.EndMirror();
            Assert.AreEqual(0, StatusChips.Level("fracture"), "an id the registry no longer reports is cleared");
            // the survival stream's "injured" asks for the heart: its alias must win over this set's own "injured"
            StatusChips.BeginMirror();
            StatusChips.Mirror("injured", 2, "Injured", "t", "health");
            StatusChips.EndMirror();
            Assert.AreEqual(Glyphs.Get("health"), StatusChips.Icon("injured"), "an explicit alias wins over a glyph of the same name");
            Assert.AreEqual(Glyphs.Get("injured"), StatusChips.Icon("fracture"), "a built-in alias ends at its glyph, whatever other aliases say");
            StatusChips.ClearAll();
            yield return null;
        }

        /// <summary>
        /// Every glyph is a single-ink pictogram (pure white, shape in alpha), not a flat square and not a blob or a
        /// hairline: between 12% and 60% of its live area is covered (research S1). The baked PNGs exist and match.
        /// </summary>
        [UnityTest]
        public IEnumerator Glyphs_AreCrispSingleInkPictograms()
        {
            foreach (var id in Glyphs.Ids)
            {
                var px = Glyphs.PaintPixels(id, 64);
                int lo = 255, hi = 0;
                foreach (var c in px)
                {
                    Assert.IsTrue(c.r == 255 && c.g == 255 && c.b == 255, $"{id}: one ink only (white, tinted when drawn)");
                    lo = Mathf.Min(lo, c.a); hi = Mathf.Max(hi, c.a);
                }
                Assert.AreEqual(0, lo, $"{id}: has clear pixels");
                Assert.AreEqual(255, hi, $"{id}: has solid pixels");
                float cov = Glyphs.Coverage(id);
                Assert.That(cov, Is.InRange(0.12f, 0.6f), $"{id}: coverage {cov:0.00} reads as a hairline or a blob");
                string png = Path.Combine(Application.dataPath, "_Project/Art/Rework2/ui/Resources/Glyphs", id + ".png");
                Assert.IsTrue(File.Exists(png), $"{id}: baked PNG missing (run ZS.EditorTools.IconBaker.Batch)");
                var tex = new Texture2D(2, 2);
                Assert.IsTrue(tex.LoadImage(File.ReadAllBytes(png)));
                Assert.AreEqual(Glyphs.BakeSize, tex.width);
                Object.Destroy(tex);
            }
            // the needs on the HUD use glyphs, never item pictures (those read as emoji)
            foreach (var id in new[] { "hunger", "thirst", "stamina", "health", "bleeding" })
                Assert.AreEqual(Glyphs.Get(id), StatusChips.Icon(id), $"{id}: status icon must be its glyph");
            yield return null;
        }

        /// <summary>The research's item footprints (S4, width x height in cells) for the long items; everything else
        /// is measured in its own picture's shape.</summary>
        static readonly Dictionary<string, float> footprintAspect = new Dictionary<string, float>
        {
            ["glock"] = 2f, ["revolver"] = 2f, ["deagle"] = 2f, ["uzi"] = 1f, ["ak47"] = 2.5f, ["pump_shotgun"] = 5f,
            ["wrench"] = 2f, ["machete"] = 3f, ["crowbar"] = 4f, ["baseball_bat"] = 4f, ["flashlight"] = 2f,
        };

        /// <summary>
        /// Every item has a rendered icon of its own model: present, not a flat colour, covering at least 12% of its
        /// footprint (research S5) and spanning at least 80% of its picture's long side (the old bake drew the
        /// machete as a hairline). The footprint is measured as the box of the footprint's shape around the drawn
        /// pixels: a crowbar is a 4 x 1 item, so its coverage is judged in a 4:1 box, not in the 2:1 picture every
        /// weapon is rendered into (the limit stays 12%; only its frame follows the source).
        /// </summary>
        [UnityTest]
        public IEnumerator ItemIcons_EveryItemHasARenderedPicture()
        {
            var seen = new HashSet<string>();
            var defs = new List<ItemDefinition>(gm.database.items);
            defs.AddRange(gm.database.Weapons);
            var problems = new List<string>();
            foreach (var d in defs)
            {
                if (!d || d.id == "fists" || !seen.Add(d.id)) continue;
                string png = Path.Combine(Application.dataPath, "_Project/Art/Rework2/ui/Resources/ItemIcons", d.id + ".png");
                if (!File.Exists(png)) { problems.Add(d.id + ": missing"); continue; }
                var tex = new Texture2D(2, 2);
                tex.LoadImage(File.ReadAllBytes(png));
                var px = tex.GetPixels32();
                int w = tex.width, h = tex.height;
                Object.Destroy(tex);
                Assert.AreEqual(d is WeaponDefinition ? 2 * h : h, w, d.id + ": weapons are 2:1, the rest square");
                double cov = 0; int minR = 255, maxR = 0, x0 = w, x1 = -1, y0 = h, y1 = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[y * w + x];
                        cov += c.a / 255.0;
                        if (c.a > 128) { minR = Mathf.Min(minR, c.r); maxR = Mathf.Max(maxR, c.r); }
                        if (c.a > 24) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
                    }
                float span = Mathf.Max((x1 - x0 + 1) / (float)w, (y1 - y0 + 1) / (float)h);
                // the footprint box: the drawn pixels' long side, the footprint's aspect, inside the picture
                float aspect = footprintAspect.TryGetValue(d.id, out float fa) ? fa : (float)w / h;
                float bw = x1 - x0 + 1, bh = y1 - y0 + 1;
                if (bw / Mathf.Max(1f, bh) >= aspect) bh = Mathf.Min(h, bw / aspect); else bw = Mathf.Min(w, bh * aspect);
                cov /= Mathf.Max(1f, bw * bh);
                if (cov < 0.12) problems.Add($"{d.id}: covers {cov:0.00} of its footprint");
                if (span < 0.8f) problems.Add($"{d.id}: spans {span:0.00} of its long side");
                if (maxR - minR < 12) problems.Add($"{d.id}: flat colour ({minR}-{maxR})");
                Assert.IsNotNull(UIIcons.Item(d), d.id + ": UIIcons finds nothing");
                // until the real item models land, every stand-in shows a pictogram of its own kind; weapons show renders
                if (d is WeaponDefinition) Assert.IsFalse(UIIcons.IsPlaceholder(d), d.id + ": weapons keep their renders");
                else
                {
                    string g = UIIcons.PlaceholderGlyph(d);
                    if (!UIIcons.IsPlaceholder(d) || !Glyphs.Has(g) || g == "generic" || g == "crate") problems.Add($"{d.id}: no placeholder pictogram ({g})");
                }
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
            yield return null;
        }

        /// <summary>Numbers the inventory prints use the invariant culture (the owner's Windows is Turkish), condition
        /// words follow five steps (research S3), and grids get even columns.</summary>
        [UnityTest]
        public IEnumerator Inventory_NumbersWordsAndGrids()
        {
            var old = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                Assert.AreEqual("12.4 KG", ItemInfo.Kg(12.4f));
                Assert.AreEqual("0.45 KG", ItemInfo.Kg(0.45f));
                var ak = gm.database.Get("ak47");
                var stats = ItemInfo.Stats(new ItemStack(ak) { durability = 1f });
                foreach (var st in stats) Assert.IsFalse(st.value.Contains(","), $"{st.label} printed {st.value} with a comma");
            }
            finally { CultureInfo.CurrentCulture = old; }
            Assert.AreEqual("Pristine", ItemInfo.ConditionWord(0.95f));
            Assert.AreEqual("Worn", ItemInfo.ConditionWord(0.7f));
            Assert.AreEqual("Damaged", ItemInfo.ConditionWord(0.4f));
            Assert.AreEqual("Badly damaged", ItemInfo.ConditionWord(0.15f));
            Assert.AreEqual("Ruined", ItemInfo.ConditionWord(0.05f));
            Assert.AreEqual("Broken", ItemInfo.ConditionWord(0f));
            Assert.AreEqual(5, HUD.GridColumns(10), "pockets: 5 x 2");
            Assert.AreEqual(6, HUD.GridColumns(12));
            Assert.AreEqual(6, HUD.GridColumns(18));
            Assert.AreEqual(6, HUD.GridColumns(6));
            // the carried weight counts the worn bag and every stack
            var inv = gm.Inventory;
            float before = ItemInfo.Carried(inv);
            var beans = gm.database.Get("canned_beans");
            Assert.AreEqual(0, inv.TryAdd(new ItemStack(beans, 2)));
            Assert.AreEqual(before + 2 * ItemInfo.Weight(beans), ItemInfo.Carried(inv), 0.001f);
            yield return null;
        }

        /// <summary>No emoji anywhere in the UI's code (the HUD and the inventory draw glyphs and renders only).</summary>
        [UnityTest]
        public IEnumerator UI_HasNoEmoji()
        {
            string dir = Path.Combine(Application.dataPath, "_Project/Scripts/UI");
            var found = new List<string>();
            foreach (var file in Directory.GetFiles(dir, "*.cs"))
            {
                string text = File.ReadAllText(file);
                for (int i = 0; i < text.Length; i++)
                {
                    int cp = text[i];
                    if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { cp = char.ConvertToUtf32(text[i], text[i + 1]); i++; }
                    bool emoji = (cp >= 0x1F000 && cp <= 0x1FAFF) || (cp >= 0x2600 && cp <= 0x27BF) || (cp >= 0x2B00 && cp <= 0x2BFF) || cp == 0xFE0F || cp == 0x200D;
                    if (emoji) found.Add($"{Path.GetFileName(file)}: U+{cp:X4}");
                }
                // Steam checklist: another game's term for status icons never appears in ours (split so this file
                // does not contain it either)
                if (text.IndexOf("mood" + "le", System.StringComparison.OrdinalIgnoreCase) >= 0) found.Add($"{Path.GetFileName(file)}: uses another game's term for status icons");
                // master plan R24: other games' names stay out of our code and comments
                foreach (var name in new[] { "Zom" + "boid", "Untur" + "ned", "Left 4 " + "Dead", "Day" + "Z ", "Tar" + "kov", "Dead " + "Island", "PU" + "BG" })
                    if (text.IndexOf(name, System.StringComparison.OrdinalIgnoreCase) >= 0) found.Add($"{Path.GetFileName(file)}: names another game ({name.Trim()})");
                // the old needs row drew item renders (beans, a bottle, a can) as status icons
                if (Path.GetFileName(file) == "HUD.cs")
                    foreach (var id in new[] { "\"canned_beans\"", "\"water_bottle\"", "\"energy_drink\"" })
                        if (text.Contains(id)) found.Add($"HUD.cs: item render {id} used as a status icon");
            }
            Assert.IsEmpty(found, string.Join("\n", found));
            yield return null;
        }
    }
}
