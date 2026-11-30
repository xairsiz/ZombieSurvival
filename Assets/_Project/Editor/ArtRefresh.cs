using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Rework 2 art stream (ART008): applies the art stream's work to the already built map without the 25-minute
    /// rebuild, for look-dev rounds. Re-bakes the tree and shrub prefabs in place (same paths, so every placed tree
    /// in the scene updates), re-applies the URP settings and the look (sun, sky exposure, fog, wetness, grade) to
    /// the scene's own objects, saves the scene, then takes the same-camera photos and runs the style audit.
    /// A full PrototypeBuilder.BatchBuild produces the same result from scratch.
    /// Batch: -executeMethod ZS.EditorTools.ArtRefresh.Batch -shotTag after1
    /// </summary>
    public static class ArtRefresh
    {
        public static void Batch()
        {
            try
            {
                var t0 = DateTime.Now;
                GraphicsSetup.ApplyUrp();
                var scene = EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath);
                // -auditBefore <tag>: the style audit of the scene as it was, before this refresh changes it
                var args = Environment.GetCommandLineArgs();
                int ab = Array.IndexOf(args, "-auditBefore");
                if (ab >= 0 && ab + 1 < args.Length)
                {
                    StyleAudit.Run();
                    string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Logs/Shots/graphics/" + args[ab + 1]));
                    System.IO.Directory.CreateDirectory(dir);
                    foreach (var f in new[] { "style-audit.txt", "style-audit.json" })
                        if (System.IO.File.Exists("Logs/" + f)) System.IO.File.Copy("Logs/" + f, System.IO.Path.Combine(dir, f), true);
                }
                DetailTextures.EnsureGrimeDecals();
                int trees = TreeImporter.BuildAll(PrefabBaker.PrefabDir, PrefabBaker.GenDir, (n, p, l) => { });
                Debug.Log($"[ArtRefresh] {trees} tree and shrub prefabs re-baked");
                GraphicsSetup.ApplyLook();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                Debug.Log($"[ArtRefresh] scene saved in {(DateTime.Now - t0).TotalSeconds:0}s");
                GraphicsShots.CaptureAndAudit();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
