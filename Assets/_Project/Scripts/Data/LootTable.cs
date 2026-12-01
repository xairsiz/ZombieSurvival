using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// How dangerous and how rich a kind of place is (rework 2: Project Zomboid's place-specific loot and Unturned's
    /// tiers towards military sites). Higher tiers hold better kit in better condition, and the dead guard them.
    /// New values go at the end: assets store the index.
    /// </summary>
    public enum LootTier { Residential, Commercial, Industrial, Emergency, Military }

    /// <summary>World-wide loot rules: a rarity dial per item category, like Project Zomboid's sandbox loot settings
    /// (a float, not coarse presets: players found Rare to Normal a 3x jump). 1 = as authored.</summary>
    public static class LootRules
    {
        static readonly float[] categoryMultiplier = { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };

        public static float Multiplier(ItemCategory c)
        {
            int i = (int)c;
            return i >= 0 && i < categoryMultiplier.Length ? categoryMultiplier[i] : 1f;
        }

        public static void SetMultiplier(ItemCategory c, float m)
        {
            int i = (int)c;
            if (i >= 0 && i < categoryMultiplier.Length) categoryMultiplier[i] = Mathf.Max(0f, m);
        }

        public static void ResetMultipliers() { for (int i = 0; i < categoryMultiplier.Length; i++) categoryMultiplier[i] = 1f; }

        // ------------------------------------------------------------------ restocking (master plan SUR7, RC10; WorldRules)
        static WorldRules W => WorldRules.Active;
        /// <summary>Whether the tiered restock rules apply (off: every container refills on its own authored timer).</summary>
        public static bool TieredRestock => W.lootRestockOn;
        /// <summary>Homes (T1) never restock: a looted house stays looted. Everything else may, slowly.</summary>
        public static bool Restocks(LootTier t) => !TieredRestock || t != LootTier.Residential;
        /// <summary>A searched shop, station or base restocks 7 in-game days later if you are not near it then.</summary>
        public static float RestockDays => W.restockDays;
        /// <summary>A restock fills 30% of what a first search finds.</summary>
        public static float RestockShare => TieredRestock ? W.restockShare : 1f;
        public static float RestockSeconds => RestockDays * 24f * SurvivalRules.RealSecondsPerHour;
        /// <summary>Seconds before something searched may refill: the tiered rule, or the authored time with it off.</summary>
        public static float RestockDelay(float authoredSeconds) => TieredRestock ? RestockSeconds : authoredSeconds;
        /// <summary>Items per search x 1.5 / 1 / 0.6 by preset (SUR1).</summary>
        public static float CountMultiplier => W.lootMultiplier;

        // ------------------------------------------------------------------ condition and rounds (SUR7)
        /// <summary>Condition range of a weapon or tool found anywhere: 10-90% (Unturned's spawn quality).</summary>
        public static Vector2 ConditionRange(LootTier t) => new Vector2(0.10f, 0.90f);

        /// <summary>Chance a found weapon is in perfect condition.</summary>
        public static float PristineChance(LootTier t) => 0.10f;

        /// <summary>A found gun's magazine is 25% full on average (Story 50%, Hardcore 15%: WorldRules.gunMagazineFill),
        /// and full 5% of the time (SUR7, RC11; Unturned).</summary>
        public static int FoundAmmo(WeaponDefinition w)
        {
            if (w == null || !w.IsFirearm) return 0;
            if (UnityEngine.Random.value < 0.05f) return w.magSize;
            // the other 95% spread evenly from empty to the fill that makes the mean right
            float top = Mathf.Clamp01(2f * (W.gunMagazineFill - 0.05f) / 0.95f);
            return Mathf.RoundToInt(UnityEngine.Random.Range(0f, top) * w.magSize);
        }
    }

    [CreateAssetMenu(menuName = "Zombie Survival/Loot Table", fileName = "LootTable")]
    public class LootTable : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public ItemDefinition item;
            public float weight = 1f;
            public int minAmount = 1;
            public int maxAmount = 1;
        }

        [Tooltip("What kind of place this table fills: sets the condition of found weapons (rework 2)")]
        public LootTier tier = LootTier.Residential;
        public List<Entry> entries = new List<Entry>();

        /// <summary>Weight of an entry after the world's rarity dials.</summary>
        public static float EffectiveWeight(Entry e) => e == null || !e.item ? 0f : Mathf.Max(0f, e.weight) * LootRules.Multiplier(e.item.category);

        public ItemStack Roll()
        {
            float total = 0f;
            foreach (var e in entries) total += EffectiveWeight(e);
            if (total <= 0f) return null;
            float r = UnityEngine.Random.value * total;
            Entry last = null;
            foreach (var e in entries)
            {
                float w = EffectiveWeight(e);
                if (w <= 0f) continue;
                last = e;
                r -= w;
                if (r <= 0f) return CreateStack(e, tier);
            }
            return last != null ? CreateStack(last, tier) : null;
        }

        /// <summary>Chance (0-1) that one roll of this table gives this item: for tests and the loot debug overlay.</summary>
        public float ChanceOf(ItemDefinition item)
        {
            float total = 0f, mine = 0f;
            foreach (var e in entries)
            {
                float w = EffectiveWeight(e);
                total += w;
                if (e.item == item) mine += w;
            }
            return total > 0f ? mine / total : 0f;
        }

        /// <summary>Chance (0-1) that one roll gives anything of a category.</summary>
        public float ChanceOf(ItemCategory category)
        {
            float total = 0f, mine = 0f;
            foreach (var e in entries)
            {
                float w = EffectiveWeight(e);
                total += w;
                if (e.item && e.item.category == category) mine += w;
            }
            return total > 0f ? mine / total : 0f;
        }

        public static ItemStack CreateStack(Entry e) => CreateStack(e, LootTier.Residential);

        public static ItemStack CreateStack(Entry e, LootTier tier)
        {
            int amount = Mathf.Clamp(UnityEngine.Random.Range(e.minAmount, e.maxAmount + 1), 1, Mathf.Max(1, e.item.maxStack));
            var stack = new ItemStack(e.item, amount);
            if (e.item is WeaponDefinition w)
            {
                // scavenged weapons are worn, better kept the more official the place, and nearly empty
                var range = LootRules.ConditionRange(tier);
                stack.durability = UnityEngine.Random.value < LootRules.PristineChance(tier) ? 1f : UnityEngine.Random.Range(range.x, range.y);
                stack.ammo = LootRules.FoundAmmo(w);
            }
            return stack;
        }
    }
}
