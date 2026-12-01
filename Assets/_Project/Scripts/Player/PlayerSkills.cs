using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ZS
{
    // rework 2 (master plan SUR13): the Mechanic branch's perks moved into the Mechanics and Carpentry trades
    public enum SkillBranch { Survival, Scavenger, Combat }

    /// <summary>Perk ids, saved by name. FieldMedic, Tinkerer and Mechanic are retired (rework 2): kept so old saves
    /// parse, and their ranks are refunded as points on load.</summary>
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
    /// still levels each weapon by use. Rework 2 adds practice skills that grow by doing (PlayerSkills.Practice.cs),
    /// learned blueprints and the journal. Saved to skills.json like mastery. All state is here, in plain data, so it
    /// can be replicated later for co-op.
    /// </summary>
    public partial class PlayerSkills : MonoBehaviour
    {
        public static readonly SkillDef[] All =
        {
            new SkillDef { id = SkillId.IronLungs,   branch = SkillBranch.Survival,  name = "Iron Lungs",   effect = r => $"+{15 * r} max stamina" },
            new SkillDef { id = SkillId.Camel,       branch = SkillBranch.Survival,  name = "Camel",        effect = r => $"Hunger and thirst {15 * r}% slower" },
            new SkillDef { id = SkillId.ThickSkin,   branch = SkillBranch.Survival,  name = "Thick Skin",   effect = r => $"Take {6 * r}% less damage" },
            new SkillDef { id = SkillId.KeenEye,     branch = SkillBranch.Scavenger, name = "Keen Eye",     effect = r => $"{15 * r}% chance of an extra find when searching" },
            new SkillDef { id = SkillId.QuickHands,  branch = SkillBranch.Scavenger, name = "Quick Hands",  effect = r => $"Search {15 * r}% faster" },
            new SkillDef { id = SkillId.PackMule,    branch = SkillBranch.Scavenger, name = "Pack Mule",    effect = r => $"+{2 * r} inventory slots, carry {3 * r} kg more without tiring" },
            new SkillDef { id = SkillId.Maintenance, branch = SkillBranch.Combat,    name = "Maintenance",  effect = r => $"Weapons wear {15 * r}% slower" },
            new SkillDef { id = SkillId.SteadyHands, branch = SkillBranch.Combat,    name = "Steady Hands", effect = r => $"{8 * r}% tighter spread" },
            new SkillDef { id = SkillId.FastHands,   branch = SkillBranch.Combat,    name = "Fast Hands",   effect = r => $"Reload {10 * r}% faster" },
            new SkillDef { id = SkillId.HeavySwings, branch = SkillBranch.Combat,    name = "Heavy Swings", effect = r => $"Melee hits {10 * r}% harder" },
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
        /// <summary>Medicine heals 10% more per First Aid level (the retired Field Medic perk's job, SUR13).</summary>
        public float HealMultiplier => 1f + 0.10f * PracticeLevel(PracticeSkill.FirstAid);
        public float NeedsMultiplier => 1f - 0.15f * Rank(SkillId.Camel);
        public float DamageTakenMultiplier => 1f - 0.06f * Rank(SkillId.ThickSkin);
        public float ExtraFindChance => 0.15f * Rank(SkillId.KeenEye);
        public float SearchTimeMultiplier => 1f - 0.15f * Rank(SkillId.QuickHands);
        public int ExtraSlots => 2 * Rank(SkillId.PackMule);
        /// <summary>Maintenance perk, and the upgrade tier of the weapon in your hands (rework 2: each workbench tier
        /// adds 15% to its life). WeaponHandler applies it to the equipped weapon only.</summary>
        public float WearMultiplier
        {
            get
            {
                var held = GameManager.I && GameManager.I.Weapons ? GameManager.I.Weapons.EquippedStack : null;
                return (1f - 0.15f * Rank(SkillId.Maintenance)) * WeaponCare.WearMultiplier(held);
            }
        }
        public float SpreadMultiplier => 1f - 0.08f * Rank(SkillId.SteadyHands);
        public float ReloadMultiplier => 1f - 0.10f * Rank(SkillId.FastHands);
        /// <summary>Heavy Swings perk, the body's state (hunger, thirst, tiredness, a broken arm) and a badly worn weapon
        /// (x0.85 under 25% condition; master plan RC18; a broken one is WeaponHandler's x0.4). WeaponHandler
        /// multiplies every melee hit by it.</summary>
        public float MeleeMultiplier
        {
            get
            {
                var gm = GameManager.I;
                float body = gm && gm.Stats ? gm.Stats.MeleeConditionMultiplier : 1f;
                var held = gm && gm.Weapons ? gm.Weapons.EquippedStack : null;
                float worn = held != null && held.IsMelee && !held.IsBroken && held.durability < WeaponCare.BadlyWorn ? WorldRules.Active.meleeWornMultiplier : 1f;
                return (1f + 0.10f * Rank(SkillId.HeavySwings)) * body * worn;
            }
        }
        /// <summary>Car repairs restore 5% more per Mechanics level (the retired Tinkerer perk's job for cars, SUR13).
        /// Weapon repairs follow WeaponCare.</summary>
        public float RepairMultiplier => 1f + 0.05f * PracticeLevel(PracticeSkill.Mechanics);
        /// <summary>One engine part fewer from Mechanics 2 (the retired Mechanic perk).</summary>
        public int CarPartsDiscount => PracticeLevel(PracticeSkill.Mechanics) >= 2 ? 1 : 0;
        public float FuelMultiplier => 1f - 0.04f * PracticeLevel(PracticeSkill.Mechanics);

        /// <summary>The skills of the local player, or neutral values when there is none (procedural tests).</summary>
        public static PlayerSkills Local => GameManager.I ? GameManager.I.Skills : null;

        string SavePath => Path.Combine(Application.persistentDataPath, "skills.json");

        [Serializable] class RankEntry { public string id; public int rank; }
        [Serializable] class PracticeEntry { public string id; public int xp; }
        /// <summary>skills.json. Version 1 (remaster) had level, xp, points and ranks and no version field (it reads as
        /// 0); version 2 (rework 2) adds the trades, learned blueprints and the journal. Old files load and migrate:
        /// ranks in retired perks come back as points.</summary>
        [Serializable]
        class SaveData
        {
            public int version;
            public int level = 1, xp, points;
            public List<RankEntry> ranks = new List<RankEntry>();
            public List<PracticeEntry> practice = new List<PracticeEntry>();
            public List<string> blueprints = new List<string>();
            public List<string> journal = new List<string>();
        }
        public const int SaveVersion = 2;

        void Start()
        {
            if (saveToDisk) Load();
            Apply();
        }

        void OnApplicationQuit() { if (saveToDisk) Save(); }

        public void AddXp(int amount)
        {
            if (amount <= 0) return;
            // the world rules' XP multiplier (Story 1.5); anything that earned XP earns at least 1
            Xp += Mathf.Max(1, Mathf.RoundToInt(amount * WorldRules.Active.xpMultiplier));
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

        /// <summary>Dying costs a quarter of the way to the next level, never a level, a perk, a trade or mastery
        /// (rework 2, SUR8). One life (Hardcore) wipes the character instead.</summary>
        public void OnDied()
        {
            if (SurvivalRules.Death == DeathRule.OneLife) { WipeCharacter(); return; }
            Xp = Mathf.FloorToInt(Xp * 0.75f);
            if (saveToDisk) Save();
            Changed?.Invoke();
        }

        /// <summary>One life: a new survivor. Levels, perks, trades and blueprints go; the journal stays (it is the
        /// player's collection, not the character's).</summary>
        void WipeCharacter()
        {
            Level = 1; Xp = 0; Points = 0;
            ranks.Clear();
            ResetPractice(false);
            Apply();
            if (saveToDisk) Save();
            Changed?.Invoke();
        }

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
            ResetPractice(true);
            Apply();
            Changed?.Invoke();
        }

        public void Save()
        {
            var data = new SaveData { version = SaveVersion, level = Level, xp = Xp, points = Points };
            foreach (var kv in ranks) data.ranks.Add(new RankEntry { id = kv.Key.ToString(), rank = kv.Value });
            foreach (var kv in practiceXp) data.practice.Add(new PracticeEntry { id = kv.Key.ToString(), xp = kv.Value });
            data.blueprints.AddRange(knownBlueprints);
            data.journal.AddRange(journal);
            try { SaveFile.WriteText(SavePath, JsonUtility.ToJson(data)); } catch (Exception e) { Debug.LogWarning("[Skills] save failed: " + e.Message); }
        }

        void Load()
        {
            try
            {
                string text = SaveFile.ReadText(SavePath);
                if (text != null) LoadFromText(text);
            }
            catch (Exception e) { Debug.LogWarning("[Skills] load failed: " + e.Message); }
        }

        /// <summary>Reads a skills.json body. False (and nothing changed) if it is unreadable or from a newer build.</summary>
        public bool LoadFromText(string text)
        {
            SaveData data;
            try { data = string.IsNullOrEmpty(text) ? null : JsonUtility.FromJson<SaveData>(text); }
            catch (Exception e) { Debug.LogWarning("[Skills] unreadable skills.json: " + e.Message); return false; }
            {
                if (data == null) return false;
                if (data.version > SaveVersion) { Debug.LogWarning($"[Skills] skills.json is version {data.version}, newer than this build ({SaveVersion}): not loaded"); return false; }
                // version 1 files have no version field, no trades, blueprints or journal: those start empty
                Level = Mathf.Max(1, data.level); Xp = Mathf.Max(0, data.xp); Points = Mathf.Max(0, data.points);
                ranks.Clear();
                foreach (var e in data.ranks)
                {
                    if (!Enum.TryParse(e.id, out SkillId id)) continue;
                    var def = Def(id);
                    // a retired perk (Field Medic, Tinkerer, Mechanic): its points come back to spend again
                    if (def == null) { Points += Mathf.Max(0, e.rank); continue; }
                    ranks[id] = Mathf.Clamp(e.rank, 0, def.maxRank);
                }
                practiceXp.Clear();
                if (data.practice != null)
                    foreach (var e in data.practice)
                        if (Enum.TryParse(e.id, out PracticeSkill p)) practiceXp[p] = Mathf.Max(0, e.xp);
                knownBlueprints.Clear();
                if (data.blueprints != null) foreach (var b in data.blueprints) if (!string.IsNullOrEmpty(b)) knownBlueprints.Add(b);
                journal.Clear();
                if (data.journal != null) foreach (var n in data.journal) if (!string.IsNullOrEmpty(n) && !journal.Contains(n)) journal.Add(n);
            }
            Apply();
            Changed?.Invoke();
            return true;
        }
    }
}
