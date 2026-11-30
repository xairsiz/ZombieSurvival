using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Diagnostic for ZOM002 (sixth playtest: "crawling zombies fly left and right along the ground", "this zombie's
    /// walk goes wrong"): plays each zombie prefab's Animator in place at its gait speeds and records where the hips go
    /// in the zombie's own space. A clip whose ground travel stays in the pose carries the body away from the agent
    /// and snaps it back at every loop. Also lists each locomotion clip's root settings.
    /// Writes Logs/zombie-gait-probe.txt. Batch: -executeMethod ZS.EditorTools.ZombieGaitProbe.Batch
    /// </summary>
    public static class ZombieGaitProbe
    {
        public static void Batch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        [MenuItem("Zombie Survival/Zombies/Probe Gaits", priority = 82)]
        public static void Run()
        {
            var sb = new StringBuilder();
            var seen = new HashSet<string>();
            foreach (var path in Directory.GetFiles($"{PrefabBaker.PrefabDir}/Zombies", "Zombie_*.prefab").OrderBy(p => p))
            {
                string kind = Path.GetFileNameWithoutExtension(path).Split('_')[1];
                if (!seen.Add(kind)) continue;                                  // one of each kind
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                var go = Object.Instantiate(prefab);
                var an = go.GetComponentInChildren<Animator>();
                var drv = go.GetComponent<ZombieMecanim>();
                var hips = an && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
                if (!an || !an.runtimeAnimatorController || !hips) { sb.AppendLine($"{kind}: no humanoid animator"); Object.DestroyImmediate(go); continue; }
                sb.AppendLine($"{kind} ({Path.GetFileName(path)}): controller {an.runtimeAnimatorController.name}, stride scale {(drv ? drv.strideScale : 0f):0.00}, crawling {(drv && drv.crawling)}");
                foreach (var clip in an.runtimeAnimatorController.animationClips.Distinct())
                {
                    var mi = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as ModelImporter;
                    var ca = mi ? mi.clipAnimations.FirstOrDefault(c => c.name == clip.name) : null;
                    if (ca == null || !clip.isLooping) continue;
                    // the clip sampled over two loops: where the hips go in the zombie's own space
                    var pts = new List<Vector3>();
                    float jump = 0f, rootMoved = 0f;
                    int n = Mathf.Max(8, Mathf.CeilToInt(clip.length * 30f));
                    Vector3 animHome = an.transform.localPosition;
                    Quaternion animTurn = an.transform.localRotation;
                    for (int i = 0; i <= 2 * n; i++)
                    {
                        // sampling a humanoid clip moves the Animator's own object by the clip's root motion; in play
                        // that motion is dropped (applyRootMotion off), so put the object back and measure the pose only
                        an.transform.localPosition = animHome; an.transform.localRotation = animTurn;
                        clip.SampleAnimation(an.gameObject, (i % (n + 1)) * clip.length / n);
                        rootMoved = Mathf.Max(rootMoved, (an.transform.localPosition - animHome).magnitude);
                        Vector3 h = go.transform.InverseTransformPoint(hips.position - (an.transform.position - an.transform.parent.TransformPoint(animHome)));
                        if (pts.Count > 0) jump = Mathf.Max(jump, new Vector2(h.x - pts[pts.Count - 1].x, h.z - pts[pts.Count - 1].z).magnitude);
                        pts.Add(h);
                    }
                    sb.AppendLine($"  clip {clip.name}: {clip.length:0.00} s, root XZ baked into the pose {ca.lockRootPositionXZ} (original {ca.keepOriginalPositionXZ}), rotation baked {ca.lockRootRotation}; " +
                                  $"hips sideways {pts.Min(q => q.x):0.00}..{pts.Max(q => q.x):0.00} m, forward {pts.Min(q => q.z):0.00}..{pts.Max(q => q.z):0.00} m, " +
                                  $"height {pts.Min(q => q.y):0.00}..{pts.Max(q => q.y):0.00} m, biggest jump in a frame {jump * 100f:0.0} cm; root motion taken out up to {rootMoved:0.00} m");
                    an.transform.localPosition = animHome; an.transform.localRotation = animTurn;
                }
                Object.DestroyImmediate(go);
            }
            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/zombie-gait-probe.txt"));
            File.WriteAllText(outPath, sb.ToString());
            Debug.Log("[GaitProbe]\n" + sb);
        }
    }
}
