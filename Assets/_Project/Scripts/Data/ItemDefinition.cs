using UnityEngine;

namespace ZS
{
    public enum ItemCategory { Weapon, Ammo, Food, Drink, Medical, Material, Mod, Backpack }

    /// <summary>Which procedural placeholder model is used for the item when it lies in the world.</summary>
    public enum ItemShape { Box, Can, Bottle, Bar, ChipsBag, Medkit, Bandage, Pills, AmmoBox, Parts, Scrap, Tape, Fruit, Backpack, ModSight, ModMuzzle, ModSuppressor, ModMag, ModNails, ModGrip, Weapon, Cloth, Planks, Nails, Powder, Kit, ModLight, FuelCan, EngineParts }

    [CreateAssetMenu(menuName = "Zombie Survival/Item", fileName = "Item")]
    public class ItemDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string id;
        public string displayName;
        [TextArea(2, 4)] public string description;
        public ItemCategory category;
        [Min(1)] public int maxStack = 1;

        [Header("Inventory icon (baked by Zombie Survival → Bake Item Icons)")]
        public Texture2D icon;
        [Tooltip("Flat white shape of the icon (HUD weapon panel). Baked with the icons.")]
        public Texture2D silhouette;

        [Header("Placeholder visual")]
        public ItemShape shape = ItemShape.Box;
        public Color primaryColor = new Color(0.6f, 0.6f, 0.6f);
        public Color secondaryColor = Color.white;
        public float visualScale = 1f;
        [Tooltip("Optional: drop a real model prefab here later to replace the placeholder.")]
        public GameObject modelPrefab;

        public bool Stackable => maxStack > 1;

        public virtual string GetStatsText() => "";
    }
}
