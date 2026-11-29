using UnityEngine;

namespace ZS
{
    [CreateAssetMenu(menuName = "Zombie Survival/Backpack", fileName = "Backpack")]
    public class BackpackDefinition : ItemDefinition
    {
        [Min(1)] public int extraSlots = 6;
        public override string GetStatsText() => $"+{extraSlots} inventory slots (Use to wear)";
    }
}
