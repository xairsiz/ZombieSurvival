using UnityEngine;

namespace ZS
{
    /// <summary>An item you can put down in the world (e.g. a workbench kit). Use it from the inventory to place it.</summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Placeable", fileName = "Placeable")]
    public class PlaceableDefinition : ItemDefinition
    {
        [Tooltip("Prefab spawned when the item is placed (should have a CraftingStation or other component)")]
        public GameObject placePrefab;
        [Tooltip("Footprint used to check there is room (metres)")]
        public Vector3 footprint = new Vector3(1.8f, 1.1f, 0.9f);

        public override string GetStatsText() => "Use it from your inventory to place it.";
    }
}
