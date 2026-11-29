using UnityEngine;

namespace ZS
{
    /// <summary>
    /// All tuning for the weapon mastery system lives here so it can be tweaked in the inspector.
    /// Level 1 = untrained, maxLevel = master. Bonuses scale smoothly between those.
    /// </summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Mastery Config", fileName = "MasteryConfig")]
    public class MasteryConfig : ScriptableObject
    {
        [Header("Levels")]
        public int maxLevel = 10;
        [Tooltip("XP for level L -> L+1 = xpBase * L^xpExponent")]
        public float xpBase = 50f;
        public float xpExponent = 1.4f;

        [Header("XP rewards")]
        public int xpPerHit = 4;
        public int xpPerHeadshot = 9;
        public int xpPerKill = 20;
        public int xpHeadshotKillBonus = 10;
        public int xpPerMeleeHit = 6;

        [Header("Unlocks")]
        public int repairUnlockLevel = 4;
        public int modUnlockLevel = 7;
        public int masterLevel = 10;

        [Header("Firearm bonuses at max level (1 = none)")]
        public float recoilAtMax = 0.45f;
        public float spreadAtMax = 0.55f;
        public float reloadTimeAtMax = 0.65f;
        public float swayAtMax = 0.3f;
        public float adsSpeedAtMax = 1.6f;
        public float recoilRecoveryAtMax = 1.6f;
        [Tooltip("Chance to fumble a reload (extra time) at level 1, falls to 0 by the repair unlock level")]
        public float fumbleChanceAtLevel1 = 0.15f;

        [Header("Melee bonuses at max level")]
        public float swingSpeedAtMax = 1.3f;
        public float meleeStaminaAtMax = 0.6f;
        public float meleeDamageAtMax = 1.25f;
        public float knockbackAtMax = 1.4f;

        [Header("Master perks")]
        public float masterHeadshotBonus = 1.2f;
        public float masterDurabilityLoss = 0.6f;

        [Header("Repair")]
        public float repairBaseAmount = 0.35f;
        public float repairPerLevel = 0.06f;

        [Header("Death")]
        [Tooltip("Fraction of each weapon's total XP lost on death")]
        [Range(0, 1)] public float xpLossOnDeath = 0.1f;

        public static readonly string[] FirearmTitles = { "Untrained", "Novice", "Rookie", "Familiar", "Field Tech", "Steady", "Seasoned", "Gunsmith", "Veteran", "Expert", "Master" };
        public static readonly string[] MeleeTitles = { "Untrained", "Clumsy", "Scrapper", "Brawler", "Mender", "Bruiser", "Seasoned", "Craftsman", "Veteran", "Expert", "Master" };

        public int XpForNextLevel(int level) => level >= maxLevel ? 0 : Mathf.RoundToInt(xpBase * Mathf.Pow(level, xpExponent));

        public int TotalXpForLevel(int level)
        {
            int total = 0;
            for (int l = 1; l < level; l++) total += XpForNextLevel(l);
            return total;
        }

        public int LevelFromXp(int xp)
        {
            int level = 1;
            while (level < maxLevel && xp >= TotalXpForLevel(level + 1)) level++;
            return level;
        }

        public float T(int level) => maxLevel <= 1 ? 1f : Mathf.Clamp01((level - 1f) / (maxLevel - 1f));

        public string Title(WeaponDefinition w, int level)
        {
            var arr = w != null && w.IsMelee ? MeleeTitles : FirearmTitles;
            return arr[Mathf.Clamp(level, 0, arr.Length - 1)];
        }
    }
}
