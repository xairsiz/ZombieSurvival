using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>Trades that grow by doing (rework 2 master plan SUR13; Project Zomboid's skills in five levels).
    /// Values are saved by name: new ones go anywhere, but never rename one.</summary>
    public enum PracticeSkill { Carpentry, Mechanics, FirstAid, Gunsmithing }

    /// <summary>
    /// Doing-skills, learned blueprints and the journal (rework 2). Each trade has five levels that only grow by doing
    /// it: Carpentry by making and mending things at hand and at the workbench, Mechanics by car work, First Aid by
    /// treating wounds, Gunsmithing by gun crafts, gun repairs and upgrades. They sit beside weapon mastery (per weapon)
    /// and the perk tree (points from levels), and are never lost on death (SUR8).
    /// </summary>
    public partial class PlayerSkills
    {
        public const int PracticeMaxLevel = 5;
        /// <summary>Total XP to reach levels 1-5 (100, 250, 500, 900, 1,500 per level: SUR13).</summary>
        public static readonly int[] PracticeThresholds = { 100, 350, 850, 1750, 3250 };

        public static readonly PracticeSkill[] PracticeSkills = (PracticeSkill[])Enum.GetValues(typeof(PracticeSkill));

        readonly Dictionary<PracticeSkill, int> practiceXp = new Dictionary<PracticeSkill, int>();
        readonly HashSet<string> knownBlueprints = new HashSet<string>();
        readonly List<string> journal = new List<string>();

        /// <summary>(skill, new level)</summary>
        public event Action<PracticeSkill, int> PracticeLevelUp;

        public int PracticeXp(PracticeSkill s) => practiceXp.TryGetValue(s, out int x) ? x : 0;

        public int PracticeLevel(PracticeSkill s)
        {
            int xp = PracticeXp(s), l = 0;
            while (l < PracticeMaxLevel && xp >= PracticeThresholds[l]) l++;
            return l;
        }

        /// <summary>Progress 0-1 into the current level.</summary>
        public float PracticeProgress(PracticeSkill s)
        {
            int l = PracticeLevel(s);
            if (l >= PracticeMaxLevel) return 1f;
            int from = l == 0 ? 0 : PracticeThresholds[l - 1];
            return Mathf.InverseLerp(from, PracticeThresholds[l], PracticeXp(s));
        }

        public static string PracticeName(PracticeSkill s) => s == PracticeSkill.FirstAid ? "First Aid" : s.ToString();

        public static string PracticeEffect(PracticeSkill s, int level)
        {
            switch (s)
            {
                case PracticeSkill.Carpentry: return $"Bench and hand crafts {10 * level}% faster, melee repairs wear it {2 * level} points less";
                case PracticeSkill.Mechanics: return $"Car repairs {5 * level}% better{(level >= 2 ? ", one engine part fewer" : "")}, {4 * level}% less fuel";
                case PracticeSkill.FirstAid: return $"Treating wounds {0.3f * level:0.0} s faster, medicine heals {10 * level}% more";
                default: return $"Gun repairs wear it {2 * level} points less{(level >= 2 ? $", +{(level >= 4 ? 2 : 1)} rounds a batch" : "")}";
            }
        }

        /// <summary>Adds practice XP; a new level is one quiet line (no popup or jingle: the owner's rule).</summary>
        public void Practice(PracticeSkill s, int xp)
        {
            if (xp <= 0 || !WorldRules.Active.tradesOn) return;
            int before = PracticeLevel(s);
            if (before >= PracticeMaxLevel) return;
            practiceXp[s] = PracticeXp(s) + xp;
            int after = PracticeLevel(s);
            if (after > before)
            {
                GameManager.Notify($"{PracticeName(s).ToUpperInvariant()} {after}  ·  {PracticeEffect(s, after)}", UIStyles.Gold);
                PracticeLevelUp?.Invoke(s, after);
                if (saveToDisk) Save();
            }
        }

        // ------------------------------------------------------------------ effects
        /// <summary>Free load from the Pack Mule perk, kg (SUR6: +3 a rank).</summary>
        public float CarryBonus => 3f * Rank(SkillId.PackMule);
        /// <summary>Seconds a treatment takes less (SUR13: 0.3 s a First Aid level).</summary>
        public float TreatmentTimeSaving => 0.3f * PracticeLevel(PracticeSkill.FirstAid);
        /// <summary>Best-condition loss a repair saves, in points (SUR14: 2 a Carpentry or Gunsmithing level).</summary>
        public float RepairWearSaving(bool firearm) => 0.02f * PracticeLevel(firearm ? PracticeSkill.Gunsmithing : PracticeSkill.Carpentry);
        /// <summary>Extra rounds per ammunition craft (SUR13: +1 at Gunsmithing 2, +2 at 4).</summary>
        public int AmmoBonus => PracticeLevel(PracticeSkill.Gunsmithing) >= 4 ? 2 : PracticeLevel(PracticeSkill.Gunsmithing) >= 2 ? 1 : 0;

        /// <summary>The trade a recipe trains and is gated by: guns and ammo are Gunsmithing, car parts Mechanics,
        /// medicine First Aid, everything else Carpentry.</summary>
        public static PracticeSkill TradeOf(RecipeDefinition r)
        {
            if (!r) return PracticeSkill.Carpentry;
            if (r.category == RecipeCategory.Ammo) return PracticeSkill.Gunsmithing;
            if (r.category == RecipeCategory.Medical) return PracticeSkill.FirstAid;
            if (r.output && r.output.id == "engine_parts") return PracticeSkill.Mechanics;
            if (r.category == RecipeCategory.Mods && r.output is ModDefinition m && m.slot != ModSlot.MeleeHead && m.slot != ModSlot.MeleeGrip && m.slot != ModSlot.Light) return PracticeSkill.Gunsmithing;
            if (r.output && r.output.id == "weapon_parts") return PracticeSkill.Gunsmithing;
            return PracticeSkill.Carpentry;
        }

        /// <summary>Crafting time for you: Carpentry makes hand and bench work 10% faster a level (SUR13).</summary>
        public float CraftTimeMultiplier(RecipeDefinition r) => TradeOf(r) == PracticeSkill.Carpentry ? 1f - 0.10f * PracticeLevel(PracticeSkill.Carpentry) : 1f;

        void ResetPractice(bool includeJournal)
        {
            practiceXp.Clear();
            knownBlueprints.Clear();
            if (includeJournal) journal.Clear();
        }

        // ------------------------------------------------------------------ blueprints
        public bool KnowsBlueprintFor(RecipeDefinition r) => r && (!r.needsBlueprint || knownBlueprints.Contains(r.id));
        public int KnownBlueprints => knownBlueprints.Count;

        /// <summary>Learns every recipe on the blueprint. Returns how many were new.</summary>
        public int Learn(BlueprintDefinition bp)
        {
            if (!bp) return 0;
            int n = 0;
            foreach (var r in bp.teaches) if (r && knownBlueprints.Add(r.id)) n++;
            if (n > 0 && saveToDisk) Save();
            Changed?.Invoke();
            return n;
        }

        /// <summary>Tests and tools.</summary>
        public void LearnRecipe(RecipeDefinition r) { if (r) knownBlueprints.Add(r.id); }

        // ------------------------------------------------------------------ journal
        public IReadOnlyList<string> Journal => journal;
        public bool HasRead(NoteDefinition n) => n && journal.Contains(n.id);

        /// <summary>Keeps a note in the journal. True if it is new.</summary>
        public bool Read(NoteDefinition n)
        {
            if (!n || journal.Contains(n.id)) return false;
            journal.Add(n.id);
            if (saveToDisk) Save();
            Changed?.Invoke();
            return true;
        }
    }
}
