using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ZS
{
    public enum SkillBranch { Survival, Scavenger, Combat, Mechanic }

    public enum SkillId { IronLungs, FieldMedic, Camel, ThickSkin, KeenEye, QuickHands, PackMule, Maintenance, SteadyHands, FastHands, HeavySwings, Tinkerer, Mechanic }

    /// <summary>One perk of the skill tree.</summary>
    public class SkillDef
    {
        public SkillId id;
        public SkillBranch branch;
        public string name;
        public int maxRank = 3;
        /// <summary>What a given rank does, e.g. "Weapons wear 30% slower".</summary>
        public Func<int, string> effect;
    }

    /// <summary>
    /// The player's level and RPG skill tree (third playtest). XP comes from kills, searching, crafting, repairing and
    /// surviving horde nights; every level gives one point to spend on a perk. Separate from weapon mastery, which
    /// still levels each weapon by use. Saved to skills.json like mastery. All state is here, in plain data, so it
    /// can be replicated later for co-op.
    /// </summary>
    public class PlayerSkills : MonoBehaviour
    {
        public static readonly SkillDef[] All =
        {
            new SkillDef { id = SkillId.IronLungs,   branch = SkillBranch.Survival,  name = "Iron Lungs",   effect = r => $"+{15 * r} max stamina" },
            new SkillDef { id = SkillId.FieldMedic,  branch = SkillBranch.Survival,  name = "Field Medic",  effect = r => $"Medicine heals {25 * r}% more" },
            new SkillDef { id = SkillId.Camel,       branch = SkillBranch.Survival,  name = "Camel",        effect = r => $"Hunger and thirst {15 * r}% slower" },
            new SkillDef { id = SkillId.ThickSkin,   branch = SkillBranch.Survival,  name = "Thick Skin",   effect = r => $"Take {6 * r}% less damage" },
            new SkillDef { id = SkillId.KeenEye,     branch = SkillBranch.Scavenger, name = "Keen Eye",     effect = r => $"{15 * r}% chance of an extra find when searching" },
            new SkillDef { id = SkillId.QuickHands,  branch = SkillBranch.Scavenger, name = "Quick Hands",  effect = r => $"Search {15 * r}% faster" },
            new SkillDef { id = SkillId.PackMule,    branch = SkillBranch.Scavenger, name = "Pack Mule",    effect = r => $"+{2 * r} inventory slots" },
            new SkillDef { id = SkillId.Maintenance, branch = SkillBranch.Combat,    name = "Maintenance",  effect = r => $"Weapons wear {15 * r}% slower" },
            new SkillDef { id = SkillId.SteadyHands, branch = SkillBranch.Combat,    name = "Steady Hands", effect = r => $"{8 * r}% tighter spread" },
            new SkillDef { id = SkillId.FastHands,   branch = SkillBranch.Combat,    name = "Fast Hands",   effect = r => $"Reload {10 * r}% faster" },
            new SkillDef { id = SkillId.HeavySwings, branch = SkillBranch.Combat,    name = "Heavy Swings", effect = r => $"Melee hits {10 * r}% harder" },
            new SkillDef { id = SkillId.Tinkerer,    branch = SkillBranch.Mechanic,  name = "Tinkerer",     effect = r => $"Repairs restore {25 * r}% more" },
            new SkillDef { id = SkillId.Mechanic,    branch = SkillBranch.Mechanic,  name = "Mechanic",     maxRank = 2, effect = r => r <= 1 ? "Cars need one engine part less, burn 20% less fuel" : $"Cars need one engine part less, burn {20 * r}% less fuel" },
        };

        public static SkillDef Def(SkillId id) { foreach (var d in All) if (d.id == id) return d; return null; }

        public bool saveToDisk = true;
        public int Level { get; private set; } = 1;
        public int Xp { get; private set; }
        public int Points { get; private set; }
        readonly Dictionary<SkillId, int> ranks = new Dictionary<SkillId, int>();

        public event Action Changed;

        public int XpToNext => 100 + 40 * (Level - 1);
        public int Rank(SkillId id) => ranks.TryGetValue(id, out int r) ? r : 0;

        // ------------------------------------------------------------------ effects (read by the systems they change)
        public float StaminaBonus => 15f * Rank(SkillId.IronLungs);
        public float HealMultiplier => 1f + 0.25f * Rank(SkillId.FieldMedic);
        public float NeedsMultiplier => 1f - 0.15f * Rank(SkillId.Camel);
        public float DamageTakenMultiplier => 1f - 0.06f * Rank(SkillId.ThickSkin);
        public float ExtraFindChance => 0.15f * Rank(SkillId.KeenEye);
        public float SearchTimeMultiplier => 1f - 0.15f * Rank(SkillId.QuickHands);
        public int ExtraSlots => 2 * Rank(SkillId.PackMule);
        public float WearMultiplier => 1f - 0.15f * Rank(SkillId.Maintenance);
        public float SpreadMultiplier => 1f - 0.08f * Rank(SkillId.SteadyHands);
        public float ReloadMultiplier => 1f - 0.10f * Rank(SkillId.FastHands);
        public float MeleeMultiplier => 1f + 0.10f * Rank(SkillId.HeavySwings);
        public float RepairMultiplier => 1f + 0.25f * Rank(SkillId.Tinkerer);
        public int CarPartsDiscount => Rank(SkillId.Mechanic) > 0 ? 1 : 0;
        public float FuelMultiplier => 1f - 0.20f * Rank(SkillId.Mechanic);

        /// <summary>The skills of the local player, or neutral values when there is none (procedural tests).</summary>
        public static PlayerSkills Local => GameManager.I ? GameManager.I.Skills : null;

        string SavePath => Path.Combine(Application.persistentDataPath, "skills.json");

        [Serializable] class RankEntry { public string id; public int rank; }
        [Serializable] class SaveData { public int level = 1, xp, points; public List<RankEntry> ranks = new List<RankEntry>(); }

        void Start()
        {
            if (saveToDisk) Load();
            Apply();
        }

        void OnApplicationQuit() { if (saveToDisk) Save(); }

        public void AddXp(int amount)
        {
            if (amount <= 0) return;
            Xp += amount;
            bool up = false;
            while (Xp >= XpToNext)
            {
                Xp -= XpToNext;
                Level++;
                Points++;
                up = true;
            }
            if (up)
            {
                // a quiet line, no banner or jingle (the user asked for no level-up popups)
                GameManager.Notify($"LEVEL {Level}  ·  skill point to spend (TAB → Skills)", UIStyles.Gold);
                if (saveToDisk) Save();
            }
            Changed?.Invoke();
        }

        public bool CanBuy(SkillId id) { var d = Def(id); return d != null && Points > 0 && Rank(id) < d.maxRank; }

        public bool Buy(SkillId id)
        {
            if (!CanBuy(id)) return false;
            ranks[id] = Rank(id) + 1;
            Points--;
            Apply();
            if (saveToDisk) Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Dying costs a quarter of the way to the next level, never a level or a skill.</summary>
        public void OnDied() { Xp = Mathf.FloorToInt(Xp * 0.75f); Changed?.Invoke(); }

        /// <summary>Pushes the perks that are stored on other components (stamina cap, inventory slots).</summary>
        public void Apply()
        {
            var gm = GameManager.I;
            if (!gm) return;
            if (gm.Stats)
            {
                gm.Stats.maxStamina = 100f + StaminaBonus;
                gm.Stats.stamina = Mathf.Min(gm.Stats.stamina, gm.Stats.maxStamina);
            }
            if (gm.Inventory && gm.Inventory.bonusSlots != ExtraSlots) { gm.Inventory.bonusSlots = ExtraSlots; gm.Inventory.NotifyChanged(); }
        }

        public void ResetAll()
        {
            Level = 1; Xp = 0; Points = 0;
            ranks.Clear();
            Apply();
            Changed?.Invoke();
        }

        public void Save()
        {
            var data = new SaveData { level = Level, xp = Xp, points = Points };
            foreach (var kv in ranks) data.ranks.Add(new RankEntry { id = kv.Key.ToString(), rank = kv.Value });
            try { File.WriteAllText(SavePath, JsonUtility.ToJson(data)); } catch (Exception e) { Debug.LogWarning("[Skills] save failed: " + e.Message); }
        }

        void Load()
        {
            try
            {
                if (!File.Exists(SavePath)) return;
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
                if (data == null) return;
                Level = Mathf.Max(1, data.level); Xp = Mathf.Max(0, data.xp); Points = Mathf.Max(0, data.points);
                ranks.Clear();
                foreach (var e in data.ranks)
                    if (Enum.TryParse(e.id, out SkillId id)) ranks[id] = Mathf.Clamp(e.rank, 0, Def(id)?.maxRank ?? 0);
            }
            catch (Exception e) { Debug.LogWarning("[Skills] load failed: " + e.Message); }
        }
    }
}
