using UnityEngine;

namespace ZS
{
    [CreateAssetMenu(menuName = "Zombie Survival/Ammo", fileName = "Ammo")]
    public class AmmoDefinition : ItemDefinition
    {
        public string caliber = "9mm";
        public override string GetStatsText() => $"Caliber: {caliber}";
    }
}
