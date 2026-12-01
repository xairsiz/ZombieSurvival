using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Durability that matters (rework 2, master plan SUR14: Dead Island's workbench loop on Unturned's and Project
    /// Zomboid's scarcity).
    /// <list type="bullet">
    /// <item>Field repair, anywhere: duct tape restores 20% to a melee weapon, weapon parts 35% to a gun; at most twice
    /// between bench repairs; never on a broken weapon.</item>
    /// <item>Bench repair, at a workbench: back to the weapon's best condition for ceil(missing / 20%) scrap (melee) or
    /// weapon parts (guns), doubled below 25% condition and one more if it carries a mod (Dead Island 1's rules).</item>
    /// <item>Every repair takes 10 points off the best condition (never below 40), 2 fewer per Carpentry (melee) or
    /// Gunsmithing (guns) level, so a weapon has a life.</item>
    /// <item>Upgrades, three tiers: +10% damage and +15% life each, for 2 / 4 / 8 weapon parts (guns, at the gunsmith
    /// workshop) or scrap metal and tape (melee, at a workbench), at weapon mastery 3 / 5 / 7.</item>
    /// <item>Scrapping a weapon at a bench returns half the parts its upgrades cost, plus one.</item>
    /// </list>
    /// </summary>
    public static class WeaponCare
    {
        // the RC18 numbers live in WorldRules (rule R27)
        public static float FieldTape => WorldRules.Active.fieldTape;
        public static float FieldParts => WorldRules.Active.fieldParts;
        public const int MaxFieldRepairs = 2;
        public const float BenchCostStep = 0.20f, BadlyWorn = 0.25f;
        public static float RepairWear => WorldRules.Active.repairWear;
        public static float BestConditionFloor => WorldRules.Active.repairFloor;
        public static readonly int[] UpgradeCost = { 2, 4, 8 };
        public static readonly int[] UpgradeMastery = { 3, 5, 7 };
        public const float UpgradeLife = 0.15f;
        public const int MaxUpgrade = 3;

        public enum RepairKind { None, Field, Bench }

        public struct RepairPlan
        {
            public RepairKind kind;
            public ItemDefinition material;
            public int cost, have;
            public float restoreTo;
            /// <summary>Best condition after this repair.</summary>
            public float bestAfter;
            /// <summary>Why it can't be repaired now (null = it can).</summary>
            public string blocker;
        }

        static GameManager GM => GameManager.I;
        static ItemDefinition Item(string id) => GM && GM.database ? GM.database.Get(id) : null;
        static bool IsFists(ItemStack s) => GM && GM.database && s.def == GM.database.fists;

        /// <summary>The workbench within reach (at least this tier), or null.</summary>
        public static CraftingStation Bench(StationTier min = StationTier.Workbench)
        {
            if (!GM || !GM.player) return null;
            var tier = CraftingStation.BestTierNear(GM.player.transform.position, out var st);
            if (GM.OpenedStation && GM.OpenedStation.tier >= tier) { tier = GM.OpenedStation.tier; st = GM.OpenedStation; }
            return tier >= min ? st : null;
        }

        /// <summary>Wear per use for this weapon: each upgrade tier adds 15% to its life.</summary>
        public static float WearMultiplier(ItemStack s) => s == null ? 1f : 1f / (1f + UpgradeLife * Mathf.Clamp(s.UpgradeTier, 0, MaxUpgrade));

        public static int BenchCost(ItemStack s)
        {
            float missing = Mathf.Max(0f, s.maxDurability - s.durability);
            int cost = Mathf.Max(1, Mathf.CeilToInt(missing / BenchCostStep - 0.001f));
            if (s.durability < BadlyWorn) cost *= 2;
            foreach (var m in s.mods) if (m && m.slot != ModSlot.Upgrade && m.slot != ModSlot.Light) { cost++; break; }
            return cost;
        }

        /// <summary>Best condition left after one more repair.</summary>
        public static float BestAfterRepair(ItemStack s)
        {
            float saving = GM && GM.Skills ? GM.Skills.RepairWearSaving(s.IsFirearm) : 0f;
            return Mathf.Max(BestConditionFloor, s.maxDurability - Mathf.Max(0f, RepairWear - saving));
        }

        /// <summary>What a repair of this weapon would be right now.</summary>
        public static RepairPlan Plan(ItemStack s)
        {
            var p = new RepairPlan();
            if (s == null || !s.IsWeapon || IsFists(s)) { p.blocker = "Not a weapon"; return p; }
            if (s.durability >= s.maxDurability - 0.001f) { p.blocker = s.maxDurability < 0.999f ? $"As good as it gets ({s.maxDurability * 100f:0}%)" : "Already in perfect condition"; return p; }
            var inv = GM.Inventory;
            p.bestAfter = BestAfterRepair(s);
            if (Bench() != null)
            {
                p.kind = RepairKind.Bench;
                p.material = Item(s.IsFirearm ? "weapon_parts" : "scrap_metal");
                p.cost = BenchCost(s);
                p.have = p.material ? inv.Count(p.material) : 0;
                p.restoreTo = p.bestAfter;
                if (p.have < p.cost) p.blocker = $"Needs {p.cost} {(p.material ? p.material.displayName : "materials")} ({p.have})";
                return p;
            }
            p.kind = RepairKind.Field;
            if (s.IsBroken) { p.blocker = "Too far gone for a field fix: take it to a workbench"; return p; }
            if (s.fieldRepairs >= MaxFieldRepairs) { p.blocker = "Patched twice already: it needs a workbench"; return p; }
            p.material = Item(s.IsFirearm ? "weapon_parts" : "duct_tape");
            p.cost = 1;
            p.have = p.material ? inv.Count(p.material) : 0;
            p.restoreTo = Mathf.Min(p.bestAfter, s.durability + (s.IsFirearm ? FieldParts : FieldTape));
            if (p.have < 1) p.blocker = $"Needs {(p.material ? p.material.displayName : "materials")}";
            return p;
        }

        /// <summary>Repairs by the plan. True if it did.</summary>
        public static bool Repair(ItemStack s)
        {
            var p = Plan(s);
            if (p.blocker != null) { GameManager.Notify(p.blocker, UIStyles.Muted); return false; }
            GM.Inventory.Remove(p.material, p.cost);
            s.maxDurability = p.bestAfter;
            s.durability = p.restoreTo;
            if (p.kind == RepairKind.Bench) s.fieldRepairs = 0;
            else s.fieldRepairs++;
            var skills = GM.Skills;
            if (skills)
            {
                skills.AddXp(Progression.RepairXp);
                skills.Practice(s.IsFirearm ? PracticeSkill.Gunsmithing : PracticeSkill.Carpentry, p.kind == RepairKind.Bench ? 20 : 10);
            }
            AudioFX.Play2D("rack", 0.6f, 0.8f);
            GameManager.Notify($"{(p.kind == RepairKind.Bench ? "Bench-repaired" : "Patched up")} {s.DisplayName} to {s.durability * 100f:0}% (best now {s.maxDurability * 100f:0}%)", UIStyles.Green);
            GM.Inventory.NotifyChanged();
            return true;
        }

        // ------------------------------------------------------------------ upgrades
        public static ModDefinition UpgradeMod(int tier) => GM && GM.database ? GM.database.Get<ModDefinition>("upgrade_" + tier) : null;

        /// <summary>Why the weapon can't go up a tier now (null = it can), and what it costs.</summary>
        public static string UpgradeBlocker(ItemStack s, out ItemDefinition material, out int cost)
        {
            material = null; cost = 0;
            if (s == null || !s.IsWeapon || IsFists(s)) return "Not a weapon";
            if (!WorldRules.Active.upgradesOn) return "Upgrades are switched off in these world rules";
            int next = s.UpgradeTier + 1;
            if (next > MaxUpgrade) return "Fully upgraded";
            material = Item(s.IsFirearm ? "weapon_parts" : "scrap_metal");
            cost = UpgradeCost[next - 1];
            var mod = UpgradeMod(next);
            if (!mod) return "Upgrades missing from the item data";
            if (s.IsBroken) return "Repair it first";
            if (Bench(s.IsFirearm ? StationTier.Workshop : StationTier.Workbench) == null)
                return s.IsFirearm ? "Needs a Gunsmith Workshop" : "Needs a Workbench";
            int mastery = GM.Mastery ? GM.Mastery.GetLevel(s.Weapon) : 1;
            if (mastery < UpgradeMastery[next - 1]) return $"Needs {s.Weapon.displayName} mastery {UpgradeMastery[next - 1]}";
            if (!material || GM.Inventory.Count(material) < cost) return $"Needs {cost} {(material ? material.displayName : "materials")}";
            if (!s.IsFirearm)
            {
                var tape = Item("duct_tape");
                if (tape && GM.Inventory.Count(tape) < 1) return "Needs Duct Tape";
            }
            return null;
        }

        public static bool Upgrade(ItemStack s)
        {
            string why = UpgradeBlocker(s, out var material, out int cost);
            if (why != null) { GameManager.Notify(why, UIStyles.Muted); return false; }
            int next = s.UpgradeTier + 1;
            GM.Inventory.Remove(material, cost);
            if (!s.IsFirearm) GM.Inventory.Remove(Item("duct_tape"), 1);
            var old = s.GetMod(ModSlot.Upgrade);
            if (old) s.mods.Remove(old);
            s.mods.Add(UpgradeMod(next));
            var skills = GM.Skills;
            if (skills) { skills.AddXp(Progression.CraftXp); skills.Practice(s.IsFirearm ? PracticeSkill.Gunsmithing : PracticeSkill.Carpentry, 40 * next); }
            AudioFX.Play2D("craft_done", 0.8f);
            GameManager.Notify($"Upgraded to {s.DisplayName}: hits harder, lasts longer", UIStyles.Green);
            if (GM.Weapons && GM.Weapons.EquippedStack == s) GM.Weapons.RefreshModel();
            GM.Inventory.NotifyChanged();
            return true;
        }

        // ------------------------------------------------------------------ scrapping
        /// <summary>What scrapping this weapon at a bench gives back: half its upgrade parts, plus one.</summary>
        public static int ScrapReturn(ItemStack s)
        {
            int spent = 0;
            for (int t = 0; t < Mathf.Clamp(s.UpgradeTier, 0, MaxUpgrade); t++) spent += UpgradeCost[t];
            return 1 + spent / 2;
        }

        public static string ScrapBlocker(ItemStack s)
        {
            if (s == null || !s.IsWeapon || IsFists(s)) return "Not a weapon";
            if (Bench() == null) return "Needs a Workbench";
            return null;
        }

        /// <summary>Breaks the weapon in this slot down at a bench. True if it did.</summary>
        public static bool Scrap(int slot)
        {
            var s = GM.Inventory.Get(slot);
            string why = ScrapBlocker(s);
            if (why != null) { GameManager.Notify(why, UIStyles.Muted); return false; }
            if (GM.Weapons && GM.Weapons.EquippedStack == s) GM.Weapons.Equip(-1);
            var mat = Item(s.IsFirearm ? "weapon_parts" : "scrap_metal");
            int n = ScrapReturn(s);
            GM.Inventory.TakeAt(slot);
            if (mat)
            {
                int left = GM.Inventory.TryAdd(new ItemStack(mat, n));
                if (left > 0) WorldItem.Spawn(new ItemStack(mat, left), GM.Player.transform.position + Vector3.up, Quaternion.identity, true);
            }
            AudioFX.Play2D("craft_bench", 0.7f);
            GameManager.Notify($"Scrapped {s.DisplayName} for {n} {(mat ? mat.displayName : "parts")}", UIStyles.Green);
            return true;
        }
    }
}
