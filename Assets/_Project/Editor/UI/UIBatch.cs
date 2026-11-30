using System;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>UI stream batch entry points (remaster). Item text and the credits roll without rebuilding the map:
    /// -executeMethod ZS.EditorTools.UIBatch.ItemsAndCredits</summary>
    public static class UIBatch
    {
        /// <summary>Re-renders the item icons, silhouettes and the HUD portrait (the copies in the main checkout were
        /// blank: solid 0xCD, never rendered). Must run with graphics (no -nographics).
        /// -executeMethod ZS.EditorTools.UIBatch.BakeIcons</summary>
        public static void BakeIcons()
        {
            try
            {
                var cat = ItemCatalogBuilder.Build(false);
                PrefabBaker.BakeIcons(cat);
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void ItemsAndCredits()
        {
            try
            {
                ItemCatalogBuilder.Build(true);
                CreditsBuilder.Build();
                AssetDatabase.SaveAssets();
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
