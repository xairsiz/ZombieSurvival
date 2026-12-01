using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// What the inventory says about an item (rework 2): its weight, its condition in words, its stats as label and
    /// value pairs, and its icon. Read-only: nothing here changes a game rule.
    ///
    /// Weight is shown, not yet enforced. The kilograms are the research's starting values (Research - Rework2 -
    /// In-game survival UI, S6) and real-world estimates for the rest; a carry limit and its effects are the survival
    /// stream's call. If ItemDefinition later gets its own weight field, <see cref="Weight"/> is the one place to read it.
    /// </summary>
    public static class ItemInfo
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Kilograms per item (per round for ammunition).</summary>
        static readonly Dictionary<string, float> kg = new Dictionary<string, float>
        {
            ["glock"] = 0.9f, ["revolver"] = 1.2f, ["deagle"] = 2.0f, ["uzi"] = 2.0f, ["ak47"] = 3.9f, ["pump_shotgun"] = 3.6f,
            ["wrench"] = 1.5f, ["crowbar"] = 2.6f, ["machete"] = 0.6f, ["baseball_bat"] = 1.0f, ["flashlight"] = 1.0f, ["fists"] = 0f,
            ["ammo_762"] = 0.016f, ["ammo_12g"] = 0.04f, ["ammo_357"] = 0.016f, ["ammo_50ae"] = 0.03f, ["ammo_9mm"] = 0.012f,
            ["canned_beans"] = 0.45f, ["canned_soup"] = 0.45f, ["chips"] = 0.1f, ["chocolate"] = 0.1f, ["apple"] = 0.2f, ["mre"] = 0.7f,
            ["water_bottle"] = 0.55f, ["soda"] = 0.35f, ["energy_drink"] = 0.3f,
            ["bandage"] = 0.03f, ["medkit"] = 0.8f, ["painkillers"] = 0.05f,
            ["weapon_parts"] = 0.3f, ["duct_tape"] = 0.15f, ["scrap_metal"] = 0.5f, ["cloth"] = 0.1f, ["wood_planks"] = 1.2f, ["nails"] = 0.01f,
            ["fuel_can"] = 4.5f, ["engine_parts"] = 1.2f, ["gunpowder"] = 0.1f,
            ["kit_workbench"] = 12f, ["kit_workshop"] = 16f,
            ["mod_reddot"] = 0.15f, ["mod_compensator"] = 0.2f, ["mod_suppressor"] = 0.4f, ["mod_extmag"] = 0.25f, ["mod_light"] = 0.2f, ["mod_nails"] = 0.3f, ["mod_grip"] = 0.05f,
            ["backpack_daypack"] = 0.6f, ["backpack_hiking"] = 1.4f, ["rucksack_military"] = 2.2f,
        };

        // The survival stream gives ItemDefinition its own Weight and PlayerStats a felt CarriedWeight and a CarryLimit
        // (rework 2 encumbrance). Read them when they exist, so the inventory shows the rules' own numbers after the
        // merge with no edit here; until then, the table above. (Reflection once per type, results cached per item.)
        static readonly System.Reflection.PropertyInfo defWeight = typeof(ItemDefinition).GetProperty("Weight", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        static readonly System.Reflection.PropertyInfo statsCarried = typeof(PlayerStats).GetProperty("CarriedWeight", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        static readonly System.Reflection.PropertyInfo statsLimit = typeof(PlayerStats).GetProperty("CarryLimit", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        static readonly Dictionary<ItemDefinition, float> cached = new Dictionary<ItemDefinition, float>();

        /// <summary>True when the game's own rules weigh items (then the load has a limit and effects).</summary>
        public static bool RulesWeigh => statsLimit != null;

        /// <summary>What you feel you carry, and the limit before it slows you (0 when the rules have none yet).</summary>
        public static float Load(Inventory inv, PlayerStats stats, out float limit)
        {
            limit = 0f;
            if (stats && statsCarried != null && statsLimit != null)
            {
                try
                {
                    limit = (float)statsLimit.GetValue(stats);
                    return (float)statsCarried.GetValue(stats);
                }
                catch { limit = 0f; }
            }
            return Carried(inv);
        }

        public static float Weight(ItemDefinition def)
        {
            if (!def) return 0f;
            if (defWeight != null && defWeight.PropertyType == typeof(float))
            {
                if (cached.TryGetValue(def, out float cw)) return cw;
                try { cw = (float)defWeight.GetValue(def); cached[def] = cw; return cw; } catch { }
            }
            if (kg.TryGetValue(def.id ?? "", out float w)) return w;
            switch (def.category)
            {
                case ItemCategory.Ammo: return 0.02f;
                case ItemCategory.Weapon: return 1.5f;
                case ItemCategory.Food: case ItemCategory.Drink: return 0.4f;
                case ItemCategory.Medical: return 0.1f;
                case ItemCategory.Backpack: return 1f;
                default: return 0.3f;
            }
        }

        public static float Weight(ItemStack s) => s == null || s.def == null ? 0f : Weight(s.def) * Mathf.Max(1, s.amount) + ModsWeight(s);

        static float ModsWeight(ItemStack s)
        {
            float w = 0f;
            if (s.mods != null) foreach (var m in s.mods) if (m) w += Weight(m);
            return w;
        }

        /// <summary>Everything carried: every slot plus the worn bag itself.</summary>
        public static float Carried(Inventory inv)
        {
            if (!inv) return 0f;
            float w = inv.backpack ? Weight(inv.backpack) : 0f;
            for (int i = 0; i < inv.Capacity; i++) w += Weight(inv.Get(i));
            return w;
        }

        public static float Total(IList<ItemStack> list)
        {
            float w = 0f;
            if (list != null) foreach (var s in list) w += Weight(s);
            return w;
        }

        /// <summary>"0.45 kg", "12.4 kg", invariant culture (a Turkish Windows must not print "12,4").</summary>
        public static string Kg(float w) => (w < 1f && w > 0f ? w.ToString("0.##", Inv) : w.ToString("0.0", Inv)) + " KG";

        /// <summary>Condition in words (five steps, research S3), for weapons and anything else that wears.</summary>
        public static string ConditionWord(float d)
        {
            if (d <= 0.0001f) return "Broken";
            if (d >= 0.9f) return "Pristine";
            if (d >= 0.6f) return "Worn";
            if (d >= 0.3f) return "Damaged";
            if (d >= 0.1f) return "Badly damaged";
            return "Ruined";
        }

        public static string KindName(ItemDefinition def)
        {
            if (!def) return "";
            if (def is WeaponDefinition w)
                return w.weaponClass switch
                {
                    WeaponClass.Pistol => "PISTOL", WeaponClass.SMG => "MACHINE PISTOL", WeaponClass.Rifle => "RIFLE",
                    WeaponClass.Shotgun => "SHOTGUN", WeaponClass.Unarmed => "BARE HANDS", _ => "MELEE WEAPON"
                };
            if (def is ModDefinition m) return m.slot switch
            {
                ModSlot.Sight => "SIGHT", ModSlot.Muzzle => "MUZZLE ATTACHMENT", ModSlot.Magazine => "MAGAZINE",
                ModSlot.MeleeHead => "MELEE UPGRADE", ModSlot.MeleeGrip => "MELEE GRIP", _ => "UNDER-BARREL"
            };
            if (def is PlaceableDefinition) return "CRAFTING STATION";
            return def.category switch
            {
                ItemCategory.Ammo => "AMMUNITION", ItemCategory.Food => "FOOD", ItemCategory.Drink => "DRINK", ItemCategory.Medical => "MEDICAL",
                ItemCategory.Material => "MATERIAL", ItemCategory.Backpack => "BACKPACK", _ => def.category.ToString().ToUpperInvariant()
            };
        }

        /// <summary>The main action word for an item you carry (double-click does it).</summary>
        public static string UseVerb(ItemStack s, bool equipped)
        {
            if (s == null || s.def == null) return null;
            switch (s.def)
            {
                case WeaponDefinition _: return equipped ? "Holster" : "Equip";
                case ConsumableDefinition c: return c.useSound == UseSound.Drink ? "Drink" : c.useSound == UseSound.Bandage ? "Apply" : c.useSound == UseSound.Pills ? "Take" : "Eat";
                case BackpackDefinition _: return "Wear";
                case PlaceableDefinition _: return "Place";
                default: return null;
            }
        }

        public struct Stat { public string label, value; public bool good, bad; }

        /// <summary>An item's numbers as short label/value pairs (never wraps a number onto its own line).</summary>
        public static List<Stat> Stats(ItemStack s, List<Stat> into = null)
        {
            into ??= new List<Stat>();
            into.Clear();
            if (s == null || s.def == null) return into;
            void Add(string l, string v, bool good = false, bool bad = false) => into.Add(new Stat { label = l, value = v, good = good, bad = bad });
            switch (s.def)
            {
                case WeaponDefinition w when w.IsMelee:
                    float dm = s.ModMult(m => m.damageMultiplier), sw = s.ModMult(m => m.swingSpeedMultiplier), stm = s.ModMult(m => m.staminaMultiplier);
                    Add("Damage", (w.damage * dm).ToString("0", Inv), dm > 1.001f);
                    Add("Swing", (w.swingTime / Mathf.Max(0.01f, sw)).ToString("0.00", Inv) + " s", sw > 1.001f);
                    Add("Reach", w.reach.ToString("0.0", Inv) + " m");
                    Add("Stamina", (w.staminaCost * stm).ToString("0", Inv), stm < 0.999f);
                    break;
                case WeaponDefinition w:
                    float dmg = w.damage * s.ModMult(m => m.damageMultiplier);
                    Add("Damage", w.pellets > 1 ? dmg.ToString("0", Inv) + " x" + w.pellets : dmg.ToString("0", Inv));
                    Add("Fire", (w.pellets > 1 ? "Pump" : w.automatic ? "Auto" : "Semi") + "  " + (60f / Mathf.Max(0.01f, w.fireInterval)).ToString("0", Inv) + " rpm");
                    Add("Magazine", s.MagSize.ToString(Inv), s.MagSize > w.magSize);
                    Add("Ammo", w.ammo ? w.ammo.caliber : "-");
                    float rec = w.recoilVertical * s.ModMult(m => m.recoilMultiplier);
                    Add("Recoil", rec.ToString("0.0", Inv), rec < w.recoilVertical - 0.01f);
                    Add("Spread", (w.hipSpread * s.ModMult(m => m.hipSpreadMultiplier)).ToString("0.0", Inv) + " deg");
                    float noise = w.noiseRadius * s.ModMult(m => m.noiseMultiplier);
                    Add("Heard at", noise.ToString("0", Inv) + " m", noise < w.noiseRadius - 0.5f, noise > w.noiseRadius + 0.5f);
                    if (w.penetration > 0) Add("Pierces", w.penetration + (w.penetration == 1 ? " body" : " bodies"));
                    break;
                case ConsumableDefinition c:
                    if (c.hunger != 0) Add("Food", c.hunger.ToString("+0;-0", Inv), c.hunger > 0, c.hunger < 0);
                    if (c.thirst != 0) Add("Water", c.thirst.ToString("+0;-0", Inv), c.thirst > 0, c.thirst < 0);
                    if (c.health != 0) Add("Health", c.health.ToString("+0;-0", Inv), c.health > 0);
                    if (c.stamina != 0) Add("Stamina", c.stamina.ToString("+0;-0", Inv), c.stamina > 0);
                    if (c.stopsBleeding) Add("Bleeding", "Stops it", true);
                    Add("Takes", c.UseTime.ToString("0.0", Inv) + " s");
                    break;
                case BackpackDefinition b:
                    Add("Space", "+" + b.extraSlots + " slots", true);
                    break;
                case ModDefinition m:
                    if (Mathf.Abs(m.damageMultiplier - 1f) > 0.001f) Add("Damage", Pct(m.damageMultiplier), m.damageMultiplier > 1f, m.damageMultiplier < 1f);
                    if (Mathf.Abs(m.recoilMultiplier - 1f) > 0.001f) Add("Recoil", Pct(m.recoilMultiplier), m.recoilMultiplier < 1f);
                    if (Mathf.Abs(m.adsSpreadMultiplier - 1f) > 0.001f) Add("Aimed spread", Pct(m.adsSpreadMultiplier), m.adsSpreadMultiplier < 1f);
                    if (Mathf.Abs(m.noiseMultiplier - 1f) > 0.001f) Add("Noise", Pct(m.noiseMultiplier), m.noiseMultiplier < 1f, m.noiseMultiplier > 1f);
                    if (Mathf.Abs(m.magMultiplier - 1f) > 0.001f) Add("Magazine", Pct(m.magMultiplier), true);
                    if (Mathf.Abs(m.swingSpeedMultiplier - 1f) > 0.001f) Add("Swing speed", Pct(m.swingSpeedMultiplier), m.swingSpeedMultiplier > 1f, m.swingSpeedMultiplier < 1f);
                    if (Mathf.Abs(m.staminaMultiplier - 1f) > 0.001f) Add("Stamina", Pct(m.staminaMultiplier), m.staminaMultiplier < 1f);
                    if (m.compatibleWeapons != null && m.compatibleWeapons.Count > 0) Add("Fits", m.compatibleWeapons.Count == 1 ? m.compatibleWeapons[0].displayName : m.compatibleWeapons.Count + " weapons");
                    break;
                case AmmoDefinition a:
                    Add("Calibre", a.caliber);
                    break;
            }
            if (s.def.maxStack > 1) Add("Stack", s.amount + " / " + s.def.maxStack);
            return into;
        }

        static string Pct(float mult) => ((mult - 1f) * 100f).ToString("+0;-0", Inv) + "%";
    }

    /// <summary>
    /// Item pictures for the UI (rework 2). The inventory uses full renders of each item's own 3D model
    /// (IconBaker: studio light, outline, transparent background) from Resources/ItemIcons; the HUD's quick slots
    /// and toasts use flat ink silhouettes of the same renders (flat white HUD items, research S5). Falls back to
    /// the item's older baked icon when a render is missing.
    /// </summary>
    public static class UIIcons
    {
        static readonly Dictionary<string, Texture2D> full = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Texture2D> sil = new Dictionary<string, Texture2D>();

        /// <summary>
        /// placeholderIcon: items whose 3D model is still a primitive stand-in (an orange cylinder for a tin, a box with
        /// three pegs for ammunition). A render of a stand-in reads as a toy, so these show a pictogram from the UI's
        /// glyph set instead (lead's call, 30 Nov). When the art stream's real model lands (master plan ART13), move
        /// the id to <see cref="RealModel"/> and rerun IconBaker: the swap is mechanical. Weapons always use renders.
        /// </summary>
        public static readonly HashSet<string> PlaceholderIcon = new HashSet<string>
        {
            "canned_beans", "canned_soup", "chips", "chocolate", "apple", "mre", "water_bottle", "soda", "energy_drink",
            "bandage", "medkit", "painkillers", "ammo_9mm", "ammo_50ae", "ammo_762", "ammo_12g", "ammo_357",
            "weapon_parts", "duct_tape", "scrap_metal", "cloth", "wood_planks", "nails", "fuel_can", "engine_parts", "gunpowder",
            "kit_workbench", "kit_workshop", "mod_reddot", "mod_compensator", "mod_suppressor", "mod_extmag", "mod_light",
            "mod_nails", "mod_grip", "backpack_daypack", "backpack_hiking", "rucksack_military",
        };

        /// <summary>Non-weapon items that have a real model now (their renders are used). Empty until ART13 lands.</summary>
        public static readonly HashSet<string> RealModel = new HashSet<string>();

        /// <summary>True when the item shows a pictogram: listed as a placeholder, or any non-weapon item without a
        /// real model yet (new items from other streams start as procedural stand-ins too).</summary>
        public static bool IsPlaceholder(ItemDefinition def)
        {
            if (!def || def is WeaponDefinition) return false;
            string id = def.id ?? "";
            if (PlaceholderIcon.Contains(id)) return true;
            return !RealModel.Contains(id);
        }

        /// <summary>The pictogram for a placeholder item, by its kind of stand-in model.</summary>
        public static string PlaceholderGlyph(ItemDefinition def)
        {
            if (!def) return "generic";
            // the survival stream's new kinds (rework 2 integration): blueprints and radio transcripts are paper,
            // the collectible badges are badges, and the sleeping bag a rolled cloth
            string id = def.id ?? "";
            if (id.StartsWith("bp_") || id.StartsWith("radio_")) return "item_paper";
            if (id.StartsWith("badge_")) return "item_badge";
            if (id == "sleeping_bag") return "item_cloth";
            switch (def.shape)
            {
                case ItemShape.Can: return def.category == ItemCategory.Drink ? "item_drink" : "item_can";
                case ItemShape.Bottle: return "item_bottle";
                case ItemShape.Bar: return "item_bar";
                case ItemShape.ChipsBag: return "item_crisps";
                case ItemShape.Fruit: return "item_apple";
                case ItemShape.Box: return def.category == ItemCategory.Food ? "item_ration" : "crate";
                case ItemShape.Medkit: return "item_medkit";
                case ItemShape.Bandage: return "item_bandage";
                case ItemShape.Pills: return "pills";
                case ItemShape.AmmoBox: return "item_ammo";
                case ItemShape.Parts: return "item_gear";
                case ItemShape.Scrap: return "item_scrap";
                case ItemShape.Tape: return "item_tape";
                case ItemShape.Backpack: return "backpack";
                case ItemShape.ModSight: return "item_sight";
                case ItemShape.ModMuzzle: return "item_muzzle";
                case ItemShape.ModSuppressor: return "item_suppressor";
                case ItemShape.ModMag: return "item_magazine";
                case ItemShape.ModNails: return "item_nails";
                case ItemShape.ModGrip: return "item_grip";
                case ItemShape.ModLight: return "torch";
                case ItemShape.Cloth: return "item_cloth";
                case ItemShape.Planks: return "item_planks";
                case ItemShape.Nails: return "item_nails";
                case ItemShape.Powder: return "item_powder";
                case ItemShape.Kit: return "item_toolbox";
                case ItemShape.FuelCan: return "item_jerrycan";
                case ItemShape.EngineParts: return "item_piston";
            }
            return def.category == ItemCategory.Ammo ? "item_ammo" : def.category == ItemCategory.Medical ? "item_medkit" : "crate";
        }

        /// <summary>
        /// Draws an item's picture in a rect: its render (fitted, full colour), or for a placeholder its pictogram in
        /// ink at 72% of the rect's short side. dim: the faded look of a dragged or unusable item.
        /// </summary>
        public static void Draw(Rect r, ItemDefinition def, float alpha = 1f)
        {
            if (!def) return;
            if (IsPlaceholder(def))
            {
                float s = Mathf.Min(r.width, r.height) * 0.72f;
                UIStyles.Tex(new Rect(r.center.x - s * 0.5f, r.center.y - s * 0.5f, s, s), Glyphs.Get(PlaceholderGlyph(def)), UIStyles.A(UIStyles.Text, 0.92f * alpha));
                return;
            }
            var t = Item(def);
            if (t) UIStyles.Tex(r, t, new Color(1f, 1f, 1f, alpha), ScaleMode.ScaleToFit);
        }

        public static Texture2D Item(ItemDefinition def)
        {
            if (!def) return null;
            string id = def.id ?? "";
            if (!full.TryGetValue(id, out var t))
            {
                t = Resources.Load<Texture2D>("ItemIcons/" + id);
                full[id] = t;
            }
            return t ? t : def.icon;
        }

        public static Texture2D Silhouette(ItemDefinition def)
        {
            if (!def) return null;
            if (IsPlaceholder(def)) return Glyphs.Get(PlaceholderGlyph(def));
            string id = def.id ?? "";
            if (!sil.TryGetValue(id, out var t))
            {
                t = Resources.Load<Texture2D>("ItemIcons/" + id + "_sil");
                sil[id] = t;
            }
            return t ? t : def.silhouette ? def.silhouette : def.icon;
        }

        /// <summary>The glyph for a container, by what it is called.</summary>
        public static string ContainerGlyph(LootContainer c)
        {
            if (!c) return "ground";
            if (c is CorpseLoot) return "body";
            // whole words only: "cabinet" contains "bin", "scarf" contains "car" (the first tour drew a kitchen
            // cabinet as a wheelie bin)
            string n = " " + (c.containerName ?? "").ToLowerInvariant().Replace('-', ' ') + " ";
            bool Has(params string[] words) { foreach (var w in words) if (n.Contains(" " + w + " ") || n.Contains(" " + w + "s ")) return true; return false; }
            if (Has("body", "corpse")) return "body";
            if (Has("fridge", "freezer")) return "fridge";
            if (Has("cabinet", "cupboard", "drawer", "wardrobe", "shelf", "dresser", "counter")) return "cupboard";
            if (Has("boot", "trunk", "glovebox", "glove", "car", "van")) return "car";
            if (Has("bin", "skip", "dumpster")) return "bin";
            if (Has("crate", "box", "locker", "chest", "toolbox")) return "crate";
            return "cupboard";
        }
    }
}
