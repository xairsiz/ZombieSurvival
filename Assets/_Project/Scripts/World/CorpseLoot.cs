using UnityEngine;

namespace ZS
{
    /// <summary>Loot on a dead zombie: a 50% chance of cloth, plus a small chance of something from the zombie loot table.</summary>
    public class CorpseLoot : LootContainer
    {
        [Range(0, 1)] public float clothChance = 0.5f;
        [Range(0, 1)] public float extraChance = 0.12f;
        public LootTable extraTable;

        public override void Generate()
        {
            items.Clear();
            var gm = GameManager.I;
            if (gm && gm.database)
            {
                var cloth = gm.database.Get("cloth");
                if (cloth && Random.value < clothChance) Add(new ItemStack(cloth, Random.Range(1, 3)));
                var parts = gm.database.Get("weapon_parts");
                if (parts && Random.value < weaponPartsChance) Add(new ItemStack(parts, 1));
            }
            if (extraTable && Random.value < extraChance)
            {
                var s = extraTable.Roll();
                if (s != null) Add(s);
            }
            MarkSearched();
            if (items.Count == 0) GameManager.NotifyThrottled("Nothing on the body.", UIStyles.Muted);
            NotifyChanged();
        }
    }
}
