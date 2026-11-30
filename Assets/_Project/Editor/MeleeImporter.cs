using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools
{
    /// <summary>
    /// The melee weapons' and the fists' first-person arms (rework 2, melee stream: WPN008, WPN009). Kept apart from
    /// the guns' import (ViewmodelImporter.cs) so the two can change in parallel; it shares the importer's helpers
    /// (model import, controller, materials, the grip measure) as the other half of the same class.
    /// </summary>
    public static partial class ViewmodelImporter
    {
        // ------------------------------------------------------------------ melee weapons and fists
        // The pistol package's gloved arms again, posed and animated in Blender (Tools/Blender/fp_melee_retarget.py,
        // configs in Tools/Blender/fp_melee): a held ready pose for the bat, crowbar, machete and wrench, whose swings
        // stay the game's own (WeaponHandler.SwingPose turns the whole rig), and Mixamo boxing for the fists (idle,
        // a left jab and a right cross, timed so the blow lands when the game's does). The FBX files sit in the pistol
        // package's folder so they share its arm textures.

        class MeleePack
        {
            public string id, fbx, report;
            public string[] weapons;                      // weapon ids held this way
            public bool fists;
            public Dictionary<string, string> clips;      // role -> take name suffix
            // the left arm folded away: the game's swing turns the whole rig, and the parked left hand rose into view
            // with every blow ("the left arm rises for no reason when I swing the wrench", sixth playtest)
            public bool hideLeft;
            public float idleSpeed = 1f;                  // the idle clip's pace
            // the grip-pose rule for a fist round a handle (WPN003): the wrist bent no more than this in the ready pose
            // (the torch was held along the forearm with the wrist bent 93 degrees, 2026-11-30)
            public float wristMax = 25f;
        }

        static readonly MeleePack[] MeleePacks =
        {
            new MeleePack { id = "melee1h", fbx = "source/ArmMelee1H.fbx", report = "source/ArmMelee1H.json", hideLeft = true,
                            weapons = new[] { "baseball_bat", "crowbar", "machete", "wrench" },
                            clips = new Dictionary<string, string> { { "Idle", "Idle" } } },
            // the torch pointed ahead, low on the right (Tools/Blender/fp_melee/torch.json): it was still the old box
            // hand (sixth playtest)
            // Re-posed 2026-11-30 (WPN003): it was held pointing ahead along the forearm with the wrist bent 93 degrees.
            // Now pointed ahead-left and up from a fist low on the right, the wrist bent 50: the rig's 20 cm upper arm
            // can't bring a fist far enough out to hold a torch level with a straight wrist (the beam is the camera's)
            new MeleePack { id = "torch", fbx = "source/ArmTorch.fbx", report = "source/ArmTorch.json", hideLeft = true, wristMax = 55f,
                            weapons = new[] { "flashlight" },
                            clips = new Dictionary<string, string> { { "Idle", "Idle" } } },
            // the boxing guard, calmed to 30% of its bounce in Blender and played slower: standing still, the hands
            // pumped as if running (sixth playtest)
            new MeleePack { id = "fists", fbx = "source/ArmFists.fbx", report = "source/ArmFists.json", fists = true, idleSpeed = 0.6f,
                            weapons = new[] { "fists" },
                            clips = new Dictionary<string, string> { { "Idle", "Idle" }, { "PunchL", "Jab" }, { "PunchR", "Cross" } } },
        };

        /// <summary>Builds every melee and fists viewmodel and points its weapon at it. Returns how many were built.</summary>
        static int BuildMeleeAll(Dictionary<string, WeaponDefinition> byId)
        {
            int melee = 0;
            foreach (var mp in MeleePacks)
                foreach (var id in mp.weapons)
                {
                    if (!byId.TryGetValue(id, out var def)) { Debug.LogWarning($"[Viewmodel] no weapon '{id}'"); continue; }
                    if (!File.Exists($"{Src}/{PistolFolder}/{mp.fbx}")) { Debug.LogError($"[Viewmodel] {id}: {mp.fbx} missing (Tools/Blender/fp_melee_retarget.py), keeps the procedural arms"); def.viewModelPrefab = null; continue; }
                    var go = BuildMelee(mp, def);
                    if (!go) { def.viewModelPrefab = null; continue; }
                    def.viewModelPrefab = PrefabBaker.Save(go, $"{PrefabBaker.PrefabDir}/Weapons/VM_{id}.prefab", false);
                    EditorUtility.SetDirty(def);
                    melee++;
                }
            return melee;
        }

        static GameObject BuildMelee(MeleePack mp, WeaponDefinition def)
        {
            var pistol = Packs.First(x => x.id == "glock");
            // named per weapon: MakeController deletes and remakes its file, which would cut an earlier weapon of the
            // same pack off its controller
            var p = new Pack { id = def.id, folder = PistolFolder, fbx = mp.fbx, armsMaterial = "arms", clips = mp.clips, idleSpeed = mp.idleSpeed,
                               mats = new Dictionary<string, Mat> { { "arms", pistol.mats["arms"] } } };
            var asset = ImportModel(p, out var clips);
            if (!asset || !clips.ContainsKey("Idle")) { Debug.LogError($"[Viewmodel] {def.id}: {mp.fbx} or its Idle missing"); return null; }
            var report = JsonUtility.FromJson<ArmReport>(File.ReadAllText($"{Src}/{PistolFolder}/{mp.report}"));

            var go = new GameObject($"VM_{def.id}");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            rig.name = "Rig";
            rig.transform.SetParent(go.transform, false);
            foreach (var c in rig.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var c in rig.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);

            clips["Idle"].SampleAnimation(rig, 0f);
            var head = FindDeep(rig.transform, "Head_Cam");
            var shR = FindDeep(rig.transform, "UpArm_R");
            var shL = FindDeep(rig.transform, "UpArm_L");
            if (!head || !shR || !shL) { Debug.LogError($"[Viewmodel] {def.id}: no Head_Cam or shoulders"); Object.DestroyImmediate(go); return null; }
            // face +Z (the shoulders' line is the rig's right), then the camera bone on the root
            Vector3 face = Vector3.Cross(shR.position - shL.position, Vector3.up);
            face.y = 0f;
            float yaw = Vector3.SignedAngle(face.normalized, Vector3.forward, Vector3.up);
            rig.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * rig.transform.rotation;
            rig.transform.position += go.transform.position - head.position;
            DressRenderers(p, rig);

            var model = go.AddComponent<WeaponModel>();
            model.kind = def.model;
            model.hipOffset = Vector3.zero;
            model.hipEuler = Vector3.zero;
            model.oneHanded = true;
            string held = "fists";
            if (!mp.fists)
            {
                // the weapon in the fist: its model's origin is where the hand holds it, its +Y runs up the handle
                // (WeaponModelFactory's melee models); the grip markers were measured where the pistol's grip sat
                var grip = FindDeep(rig.transform, "Grip_R");
                var gUp = FindDeep(rig.transform, "GripUp_R");
                var gFwd = FindDeep(rig.transform, "GripFwd_R");
                if (!grip || !gUp || !gFwd) { Debug.LogError($"[Viewmodel] {def.id}: the rig has no grip markers"); Object.DestroyImmediate(go); return null; }
                var w = WeaponModelFactory.Create(def);
                Vector3 U = (gUp.position - grip.position).normalized;
                Vector3 F = Vector3.ProjectOnPlane(gFwd.position - grip.position, U).normalized;
                w.transform.SetParent(grip, true);
                w.transform.SetPositionAndRotation(grip.position, Quaternion.LookRotation(F, U));
                Vector3 ls = grip.lossyScale;
                w.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
                w.name = "Held";
                foreach (var r in w.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true; }
                // its mod mounts (nails on the bat) work through the viewmodel's own WeaponModel
                model.attachments = w.attachments;
                model.nails = w.nails;
                model.headMount = w.headMount;
                model.gripMount = w.gripMount;
                held = $"{w.name} at {grip.position}, handle {U}";
                Object.DestroyImmediate(w);                                      // the component only; the mesh stays
            }

            var animator = rig.GetComponent<Animator>() ?? rig.AddComponent<Animator>();
            animator.runtimeAnimatorController = MakeController(p, clips);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var vm = go.AddComponent<RiggedViewModel>();
            vm.animator = animator;
            vm.headCam = head;
            vm.reloadLength = 1f;
            // the grip-pose rule: a fist round a handle keeps its wrist near straight (the fists' guard is only reported)
            var hold = MeasureHold(go.transform, rig.transform, "arms", Vector3.forward, Vector3.zero);
            vm.wristBend = hold.wristBend;
            vm.forearmFromLowerRight = hold.fromLowerRight;
            vm.wristLimit = mp.wristMax;
            vm.rakeRange = Vector2.zero;
            vm.handInView = !mp.fists;
            if (!mp.fists && (hold.wristBend < 0f || hold.wristBend > mp.wristMax))
                Debug.LogError($"[Viewmodel] {def.id}: the right wrist is bent {hold.wristBend:0} deg holding it (allowed {mp.wristMax:0}); re-pose it in Tools/Blender/fp_melee/{mp.id}.json");
            else Debug.Log($"[Viewmodel] {def.id}: grip pose {hold.note}");
            // the arm from the shoulder, and the hand, which hangs on its IK controller under the rig's root
            if (mp.hideLeft) vm.foldAway = new[] { shL, FindDeep(rig.transform, "IK_Hand_Cntrl_L") }.Where(t => t).ToArray();
            ClipReport Rep(string take) => report?.clips?.FirstOrDefault(c => c.name == take);
            if (mp.fists)
            {
                var jab = Rep(mp.clips["PunchL"]);
                var cross = Rep(mp.clips["PunchR"]);
                vm.punchLLength = clips.TryGetValue("PunchL", out var cl) ? cl.length : 0f;
                vm.punchRLength = clips.TryGetValue("PunchR", out var cr) ? cr.length : 0f;
                vm.punchLHit = jab != null ? jab.hitTime : vm.punchLLength * 0.3f;
                vm.punchRHit = cross != null ? cross.hitTime : vm.punchRLength * 0.3f;
                if (jab == null || cross == null) Debug.LogError($"[Viewmodel] {def.id}: no hit times in {mp.report}; the punches land at 30% of their clips");
            }
            ModelBuilder.SetLayerRecursive(go, Layers.Default);
            Debug.Log($"[Viewmodel] {def.id}: gloved arms ({mp.id}), turned {yaw:0} deg; held: {held}; clips {string.Join(", ", clips.Select(c => $"{c.Key} {c.Value.length:0.00}s"))}" +
                      (mp.fists ? $"; jab lands at {vm.punchLHit:0.00}s, cross at {vm.punchRHit:0.00}s" : ""));
            return go;
        }
    }
}
