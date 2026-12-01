using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Runs <see cref="ZS.MapAudit"/> over the built world (MAP009) and writes the report to Logs/map-audit.txt.
    /// Menu: Zombie Survival/World/Map Audit. Batch: -executeMethod ZS.EditorTools.World.MapAuditTool.Batch
    /// (optional -auditOut &lt;file&gt;; -walkTag &lt;tag&gt; also runs the FlickerWalk on the loaded world). The same audit runs as the PlayMode test MapAuditTests.Map_Audit_IsClean.
    /// </summary>
    public static class MapAuditTool
    {
        [MenuItem("Zombie Survival/World/Map Audit")]
        public static void Menu()
        {
            var rep = ZS.MapAudit.Run();
            string path = Write(rep, null);
            Debug.Log($"[MapAudit] {rep.Summary()} -> {path}");
        }

        public static void Batch()
        {
            try
            {
                EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath, OpenSceneMode.Single);
                var t0 = DateTime.Now;
                var rep = ZS.MapAudit.Run();
                string path = Write(rep, Arg("-auditOut"));
                Debug.Log($"[MapAudit] {rep.Summary()} in {(DateTime.Now - t0).TotalSeconds:0}s -> {path}");
                rep = null;
                GC.Collect();
                // the flicker walk (item 17) reuses the loaded world when asked for
                var tag = Arg("-walkTag");
                if (tag != null) FlickerWalk.Run(tag);
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>
        /// The whole world build, then the audit and the flicker walk on it, and the item-17/18 photos, in one job
        /// (one 13 GB slot instead of two): -executeMethod ZS.EditorTools.World.MapAuditTool.BatchBuildAndAudit [-beforeOut file] [-auditOut file] [-walkTag after]
        /// </summary>
        public static void BatchBuildAndAudit()
        {
            try
            {
                // the audit of the world as it was (the same audit code as after), when asked for
                var beforeOut = Arg("-beforeOut");
                if (beforeOut != null)
                {
                    EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath, OpenSceneMode.Single);
                    var before = ZS.MapAudit.Run();
                    Write(before, beforeOut);
                    Debug.Log($"[MapAudit] before: {before.Summary()} -> {beforeOut}");
                    before = null;
                    Release();
                }
                PrototypeBuilder.Build(true);
                // the build's own objects out of the heap before the audit loads the scene again (lead, 13:40: an audit
                // and a build in one process left 14 GB in Mono's heap and the next phase crawled for 29 minutes)
                Release();
                EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath, OpenSceneMode.Single);
                var rep = ZS.MapAudit.Run();
                string path = Write(rep, Arg("-auditOut"));
                Debug.Log($"[MapAudit] {rep.Summary()} -> {path}");
                rep = null;
                GC.Collect();
                Photos();
                var tag = Arg("-walkTag");
                if (tag != null) FlickerWalk.Run(tag);
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>The owner's ninth-playtest spots (W9_*.png in Logs/Shots): the bog road towards the car park (the
        /// lamp on the centre line and the height barrier), and Morriston's high street at walking and driving height.</summary>
        public static void Photos()
        {
            var bog = WorldLayout.Centres["bog"];
            Vector3 G(float lx, float lz, float up)
            {
                float x = bog.x + lx, z = bog.y + lz, best = float.NegativeInfinity;
                foreach (var h in Physics.RaycastAll(new Vector3(x, 300f, z), Vector3.down, 600f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (h.point.y > best && h.normal.y > 0.6f) best = h.point.y;
                if (float.IsNegativeInfinity(best)) best = WorldBuilder.GroundY(x, z);
                return new Vector3(x, best + up, z);
            }
            Screenshots.Shot("W9_bog_road_owner_frame", G(-336f, 1.4f, 1.7f), G(-282f, 9.6f, 1.5f), 68);
            Screenshots.Shot("W9_bog_road_barrier_close", G(-306f, 3.2f, 1.7f), G(-288f, 9.2f, 1.6f), 68);
            Screenshots.Shot("W9_bog_road_from_west", G(-414f, -1.5f, 1.7f), G(-330f, 2f, 1.5f), 68);
            Screenshots.Shot("W9_bog_road_aerial", G(-360f, -40f, 38f), G(-330f, 4f, 0f), 60);
            var hs = GameObject.Find("PhotoSpot_S01_high_street");
            if (hs)
            {
                var t = hs.transform;
                Screenshots.Shot("W9_high_street_walk", t.position, t.position + t.forward * 30f, 68);
                Screenshots.Shot("W9_high_street_car", t.position - Vector3.up * 0.5f + t.forward * 20f, t.position + t.forward * 60f - Vector3.up * 0.4f, 68);
            }
        }

        /// <summary>An empty scene, unused assets unloaded, a full collection: what one phase leaves must not slow the next.</summary>
        static void Release()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorUtility.UnloadUnusedAssetsImmediate();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        static string Write(ZS.MapAudit.Report rep, string path)
        {
            path = path ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "map-audit.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, rep.Text());
            return path;
        }
    }
}
