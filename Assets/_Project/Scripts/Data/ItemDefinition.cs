using UnityEngine;

namespace ZS
{
    // new values go at the end: assets store the index
    public enum ItemCategory { Weapon, Ammo, Food, Drink, Medical, Material, Mod, Backpack, Paper, Tool }

    /// <summary>Which procedural placeholder model is used for the item when it lies in the world.</summary>
    public enum ItemShape { Box, Can, Bottle, Bar, ChipsBag, Medkit, Bandage, Pills, AmmoBox, Parts, Scrap, Tape, Fruit, Backpack, ModSight, ModMuzzle, ModSuppressor, ModMag, ModNails, ModGrip, Weapon, Cloth, Planks, Nails, Powder, Kit, ModLight, FuelCan, EngineParts, Paper, Badge, Roll }

    [CreateAssetMenu(menuName = "Zombie Survival/Item", fileName = "Item")]
    public class ItemDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string id;
        public string displayName;
        [TextArea(2, 4)] public string description;
        public ItemCategory category;
        [Min(1)] public int maxStack = 1;
        [Tooltip("Real weight of one item in kg (encumbrance, rework 2). 0 = the category's default")]
        [Min(0)] public float weight;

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

        /// <summary>Weight of one item in kg: the authored value, or a plain default for its category.</summary>
        public float Weight => weight > 0f ? weight : DefaultWeight(category);

        public static float DefaultWeight(ItemCategory c)
        {
            switch (c)
            {
                case ItemCategory.Weapon: return 1.5f;
                case ItemCategory.Ammo: return 0.02f;
                case ItemCategory.Food: return 0.4f;
                case ItemCategory.Drink: return 0.5f;
                case ItemCategory.Medical: return 0.15f;
                case ItemCategory.Mod: return 0.3f;
                case ItemCategory.Backpack: return 1f;
                case ItemCategory.Paper: return 0.02f;
                case ItemCategory.Tool: return 1f;
                default: return 0.5f;
            }
        }

        public virtual string GetStatsText() => "";
    }
}
