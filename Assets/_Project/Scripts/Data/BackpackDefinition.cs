using UnityEngine;

namespace ZS
{
    [CreateAssetMenu(menuName = "Zombie Survival/Backpack", fileName = "Backpack")]
    public class BackpackDefinition : ItemDefinition
    {
        [Min(1)] public int extraSlots = 6;
        [Tooltip("Share of the weight of what is packed in it that you no longer feel (rework 2 encumbrance; 0 by the master plan, SUR6)")]
        [Range(0, 0.95f)] public float weightReduction = 0.5f;

        public override string GetStatsText() => $"+{extraSlots} inventory slots, carries {weightReduction * 100f:0}% lighter (Use to wear)";
    }
}
