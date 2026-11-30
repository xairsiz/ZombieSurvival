using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Survival stream batch entry (rework 2): rewrites the item, loot and recipe data from ItemCatalogBuilder without
    /// rebuilding the map, and points new consumables at the existing first-person use arms.
    /// -executeMethod ZS.EditorTools.SurvivalBatch.Catalog
    /// </summary>
    public static class SurvivalBatch
    {
        const string UseArms = "Assets/_Project/Prefabs/Weapons/VM_use.prefab";

        public static void Catalog()
        {
            try
            {
                var cat = ItemCatalogBuilder.Build(true);
                var arms = AssetDatabase.LoadAssetAtPath<GameObject>(UseArms);
                int linked = 0;
                foreach (var c in cat.items.Values.OfType<ConsumableDefinition>())
                {
                    if (c.useViewModel || !arms) continue;
                    c.useViewModel = arms;
                    EditorUtility.SetDirty(c);
                    linked++;
                }
                if (!arms) Debug.LogWarning($"[Survival] {UseArms} not found: new consumables are used at once until the full build makes the arms");
                AssetDatabase.SaveAssets();
                int recipes = Resources.Load<RecipeBook>("RecipeBook")?.recipes.Count ?? 0;
                Debug.Log($"[Survival] catalog rebuilt: {cat.items.Count} items, {cat.loot.Count} loot tables, {recipes} recipes, use arms linked to {linked} new consumables");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
