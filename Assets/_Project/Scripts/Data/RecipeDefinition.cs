using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// What you need to be standing at to craft something. Higher tiers can craft everything lower tiers can.
    /// Add new tiers at the end (e.g. Machinist = 3) and give a station prefab that tier.
    /// </summary>
    public enum StationTier { Hands = 0, Workbench = 1, Workshop = 2, Machinist = 3 }

    public enum RecipeCategory { Survival, Medical, Melee, Ammo, Mods, Stations }

    [Serializable]
    public struct Ingredient
    {
        public ItemDefinition item;
        [Min(1)] public int amount;
    }

    /// <summary>
    /// One crafting recipe. Create new ones with Create → Zombie Survival → Recipe, then add them to
    /// Resources/RecipeBook so the game knows about them.
    /// </summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Recipe", fileName = "Recipe")]
    public class RecipeDefinition : ScriptableObject
    {
        public string id;
        public ItemDefinition output;
        [Min(1)] public int outputAmount = 1;
        public List<Ingredient> ingredients = new List<Ingredient>();
        public StationTier station = StationTier.Hands;
        public RecipeCategory category = RecipeCategory.Survival;
        [Min(0.1f)] public float craftSeconds = 3f;
        [Tooltip("Optional: highest weapon mastery level (any weapon) needed to learn this recipe. 0 = always known.")]
        [Range(0, 10)] public int requiredMastery = 0;
        [Tooltip("Learned only from a blueprint found in the world (rework 2: Dead Island's workbench blueprints, Unturned's recipes)")]
        public bool needsBlueprint;
        [Tooltip("Level of its trade (Carpentry, Gunsmithing, First Aid or Mechanics: PlayerSkills.TradeOf) needed, 0-5 (rework 2)")]
        [Range(0, 5)] public int requiredSkill;
        [TextArea(1, 3)] public string note;

        public string DisplayName => output ? (outputAmount > 1 ? $"{output.displayName} x{outputAmount}" : output.displayName) : name;

        /// <summary>Trade XP for making it once (master plan SUR13: about 10 x craft seconds x station tier).</summary>
        public int PracticeXp => Mathf.Max(5, Mathf.RoundToInt(10f * craftSeconds * ((int)station + 1)));

        public static string TierName(StationTier t)
        {
            switch (t)
            {
                case StationTier.Hands: return "Hands";
                case StationTier.Workbench: return "Workbench";
                case StationTier.Workshop: return "Gunsmith Workshop";
                case StationTier.Machinist: return "Machinist Bench";
                default: return t.ToString();
            }
        }
    }
}
