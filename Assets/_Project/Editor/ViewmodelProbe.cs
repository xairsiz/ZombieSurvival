using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Diagnostic for the melee and fist viewmodels (ART001): what the saved prefab's Animator and clips really do.
    /// For each VM prefab: the controller, the avatar, how many of the clip's curves bind to the rig, and the right
    /// hand's place and a finger's bend after the Idle clip is sampled. Writes Logs/viewmodel-probe.txt.
    /// Batch: -executeMethod ZS.EditorTools.ViewmodelProbe.Batch
    /// </summary>
    public static class ViewmodelProbe
    {
        public static void Batch()
        {
            var sb = new StringBuilder();
            foreach (var id in new[] { "fists", "crowbar", "glock" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabBaker.PrefabDir}/Weapons/VM_{id}.prefab");
                if (!prefab) { sb.AppendLine($"{id}: no prefab"); continue; }
                var go = Object.Instantiate(prefab);
                var vm = go.GetComponent<RiggedViewModel>();
                var an = vm ? vm.animator : go.GetComponentInChildren<Animator>();
                sb.AppendLine($"{id}: animator {(an ? an.name : "none")}, controller {(an && an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "none")}, avatar {(an && an.avatar ? an.avatar.name + (an.avatar.isValid ? "" : " (invalid)") : "none")}");
                Transform Find(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var f = Find(c, n); if (f) return f; } return null; }
                var head = Find(go.transform, "Head_Cam");
                var hand = Find(go.transform, "Hand_R");
                var finger = Find(go.transform, "Bone_R.009");
                void Report(string when)
                {
                    Vector3 h = head && hand ? head.InverseTransformPoint(hand.position) : Vector3.zero;
                    Vector3 hw = hand && head ? hand.position - head.position : Vector3.zero;
                    sb.AppendLine($"  {when}: hand from the camera bone (world) {hw.ToString("0.00")}, finger .009 local {(finger ? finger.localRotation.eulerAngles.ToString("0") : "?")}");
                }
                Report("as saved");
                if (an && an.runtimeAnimatorController)
                {
                    foreach (var clip in an.runtimeAnimatorController.animationClips.Distinct())
                    {
                        var binds = AnimationUtility.GetCurveBindings(clip);
                        int bound = binds.Count(b => go.transform.Find(b.path) || (an.transform.Find(b.path) != null) || b.path == "");
                        var fingerBinds = binds.Where(b => b.path.EndsWith("Bone_R.009")).Select(b => b.propertyName).Distinct();
                        sb.AppendLine($"  clip {clip.name} {clip.length:0.00}s: {binds.Length} curves, {bound} find their bone from the Animator; finger .009 curves [{string.Join(",", fingerBinds)}]; sample path '{binds.FirstOrDefault().path}'");
                        clip.SampleAnimation(an.gameObject, clip.length * 0.5f);
                        Report($"after {clip.name} at half");
                    }
                }
                Object.DestroyImmediate(go);
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/viewmodel-probe.txt", sb.ToString());
            Debug.Log("[ViewmodelProbe]\n" + sb);
        }
    }
}
