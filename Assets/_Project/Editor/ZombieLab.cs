using System;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Zombie remaster tools: rebuild only the zombie prefabs (Mixamo looks, knockdown clips, gore kit) without the
    /// whole map, for quick iterations. Batch: -executeMethod ZS.EditorTools.ZombieLab.Rebuild (exits by itself).
    /// The map scene keeps working: the prefabs and the ZombieLibrary asset are overwritten in place.
    /// </summary>
    public static class ZombieLab
    {
        [MenuItem("Zombie Survival/Rebuild Zombies Only", priority = 70)]
        public static void RebuildMenu() => RebuildZombies();

        public static void Rebuild()
        {
            try
            {
                RebuildZombies();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static void RebuildZombies()
        {
            var t0 = DateTime.Now;
            MaterialLibrary.ClearCache();
            MeshFactory.ClearCache();
            var lib = PrefabBaker.BakeZombies();
            AssetDatabase.SaveAssets();
            int n = lib.walkers.Count + lib.runners.Count + lib.brutes.Count + lib.giants.Count + lib.blind.Count + lib.crawlers.Count
                    + lib.police.Count + lib.soldiers.Count + lib.firefighters.Count + lib.hounds.Count;
            Debug.Log($"[ZombieLab] {n} zombie prefabs rebuilt in {(DateTime.Now - t0).TotalSeconds:0} s");
        }
    }
}
