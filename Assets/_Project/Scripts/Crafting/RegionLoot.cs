using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Loot that belongs to a part of the map (rework 2): a container inside a named region rolls one extra item from
    /// that region's table now and then. The funfair's holiday-camp collectibles and seaside food come from here, so
    /// the section's flavour needs no change to the map builders. Lives at Resources/RegionLoot (made by
    /// ItemCatalogBuilder).
    /// </summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Region Loot", fileName = "RegionLoot")]
    public class RegionLoot : ScriptableObject
    {
        [Serializable]
        public class Rule
        {
            public string name;
            [Tooltip("A region whose name contains any of these words (ordinal, case-sensitive) counts")]
            public List<string> regionWords = new List<string>();
            public LootTable table;
            [Range(0, 1)] public float chance = 0.25f;
        }

        public List<Rule> rules = new List<Rule>();

        static RegionLoot loaded;
        static bool tried;

        public static RegionLoot Instance
        {
            get
            {
                if (!tried) { tried = true; loaded = Resources.Load<RegionLoot>("RegionLoot"); }
                return loaded;
            }
        }

        /// <summary>The rule for a world position, or null.</summary>
        public Rule RuleAt(Vector3 position)
        {
            var gm = GameManager.I;
            if (!gm || gm.regions == null) return null;
            foreach (var r in gm.regions)
            {
                if (!r || !r.Contains(position)) continue;
                foreach (var rule in rules)
                    foreach (var w in rule.regionWords)
                        if (!string.IsNullOrEmpty(w) && r.regionName.IndexOf(w, StringComparison.Ordinal) >= 0) return rule;
            }
            return null;
        }

        /// <summary>Rolls the region's extra for a container being searched here; null most of the time.</summary>
        public static ItemStack RollExtra(Vector3 position)
        {
            if (!WorldRules.Active.regionLootOn) return null;
            var inst = Instance;
            var rule = inst ? inst.RuleAt(position) : null;
            if (rule == null || !rule.table || UnityEngine.Random.value >= rule.chance) return null;
            return rule.table.Roll();
        }
    }
}
