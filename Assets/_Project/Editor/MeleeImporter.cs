using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools
{
    /// <summary>Batch entry: rebuilds only the melee weapons' textured models and the melee and fists viewmodels, in
    /// place. -executeMethod ZS.EditorTools.MeleeImporter.Batch</summary>
    public static class MeleeImporter
    {
        public static void Batch()
        {
            try
            {
                ViewmodelImporter.WristBreaches = 0;
                int n = ViewmodelImporter.RebuildMelee();
                // the straight-wrist rule is a build error (master plan MEL6)
                EditorApplication.Exit(n > 0 && ViewmodelImporter.WristBreaches == 0 ? 0 : 1);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }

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

        // Rework 2 (WPN008, WPN009; eighth playtest: "with melee weapons you still haven't raised the left arm", "my right
        // wrist bends crooked: make proper fists"). Every clip is authored and solved frame by
        // frame in Blender (Tools/Blender/melee_rig.py; melee_arms.py with configs in Tools/Blender/melee, fists_arms.py
        // with Tools/Blender/fists/fists.json): both arms in every clip, the swings in the rig itself (PunchR the
        // forehand, PunchL the backhand), a bare fist's wrist straight on every frame.
        static readonly Dictionary<string, string> SwingClips = new Dictionary<string, string>
            { { "Idle", "Idle" }, { "Walk", "Walk" }, { "Run", "Run" }, { "PunchL", "PunchL" }, { "PunchR", "PunchR" } };

        static readonly MeleePack[] MeleePacks =
        {
            // the weapon in the right hand, the fingers closed round its handle (rework 3, ninth playtest item 4: the
            // handle sat in front of a fixed fist), the left fist up in a loose guard
            new MeleePack { id = "melee1h", fbx = "source/R2_Melee1H.fbx", report = "source/R2_Melee1H.json",
                            weapons = new[] { "crowbar", "machete", "wrench" }, clips = SwingClips },
            // the bat in both hands (rework 3): the right hand on the handle, the left a hand's width under it near the
            // knob, both closed round it (Tools/Blender/melee/bat.json); a forehand and an overhead chop
            new MeleePack { id = "bat", fbx = "source/R2_Bat.fbx", report = "source/R2_Bat.json",
                            weapons = new[] { "baseball_bat" }, clips = SwingClips },
            // the torch pointed ahead from a fist low on the right (the beam is the camera's), the left fist guarding
            new MeleePack { id = "torch", fbx = "source/R2_Torch.fbx", report = "source/R2_Torch.json", wristMax = 55f,
                            weapons = new[] { "flashlight" }, clips = SwingClips },
            // the guard low in both corners, breathing; a left jab, a right cross, the sprint and an inspect
            new MeleePack { id = "fists", fbx = "source/R2_Fists.fbx", report = "source/R2_Fists.json", fists = true,
                            weapons = new[] { "fists" },
                            clips = new Dictionary<string, string> { { "Idle", "Idle" }, { "Walk", "Walk" }, { "Run", "Run" }, { "PunchL", "Jab" }, { "PunchR", "Cross" }, { "Hook", "Hook" }, { "Inspect", "Inspect" } } },
        };

        /// <summary>Fists clips over the straight-wrist limits in the last melee build (MEL6).</summary>
        public static int WristBreaches;

        /// <summary>The melee weapons' textured models (pickups, icons and the one in the fist), then their viewmodels.</summary>
        public static int RebuildMelee()
        {
            var db = AssetDatabase.LoadAssetAtPath<ItemDatabase>("Assets/_Project/Data/ItemDatabase.asset");
            if (!db) { Debug.LogError("[Viewmodel] no ItemDatabase"); return 0; }
            var melee = db.items.OfType<WeaponDefinition>().Where(w => w.IsMelee).ToList();
            foreach (var w in melee)
            {
                var spec = WeaponImporter.SpecFor(w.model);
                if (spec == null || !spec.pbr) continue;
                var im = WeaponImporter.TryBuild(w);
                if (!im) { Debug.LogError($"[Viewmodel] {w.id}'s textured model didn't build"); continue; }
                im.gameObject.name = w.displayName;
                w.modelPrefab = PrefabBaker.Save(im.gameObject, $"{PrefabBaker.PrefabDir}/Weapons/{w.id}.prefab", false);
                EditorUtility.SetDirty(w);
            }
            int n = BuildMeleeAll(db.items.OfType<WeaponDefinition>().ToDictionary(w => w.id));
            AssetDatabase.SaveAssets();
            Debug.Log($"[Viewmodel] melee batch: {n} melee and fists viewmodels rebuilt");
            return n;
        }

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
            AddInspect((AnimatorController)animator.runtimeAnimatorController, clips);
            AddHook((AnimatorController)animator.runtimeAnimatorController, clips);
            var vm = go.AddComponent<RiggedViewModel>();
            vm.animator = animator;
            vm.headCam = head;
            vm.reloadLength = 1f;
            vm.hasWalk = clips.ContainsKey("Walk");
            vm.hasRun = clips.ContainsKey("Run");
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
            // the punches and the swings: the game's swing timer decides the damage, the clip lands with it
            if (mp.clips.ContainsKey("PunchL") && mp.clips.ContainsKey("PunchR"))
            {
                var left = Rep(mp.clips["PunchL"]);
                var right = Rep(mp.clips["PunchR"]);
                vm.punchLLength = clips.TryGetValue("PunchL", out var cl) ? cl.length : 0f;
                vm.punchRLength = clips.TryGetValue("PunchR", out var cr) ? cr.length : 0f;
                vm.punchLHit = left != null ? left.hitTime : vm.punchLLength * 0.3f;
                vm.punchRHit = right != null ? right.hitTime : vm.punchRLength * 0.3f;
                if (left == null || right == null) Debug.LogError($"[Viewmodel] {def.id}: no hit times in {mp.report}; the blows land at 30% of their clips");
            }
            // the inspect, the hit-stop and every clip's wrists measured again here, from Unity's own bind poses
            var mv = go.AddComponent<MeleeViewModel>();
            mv.animator = animator;
            mv.inspectLength = clips.TryGetValue("Inspect", out var ic) ? ic.length : 0f;
            // the heavy punch (master plan MEL5/MEL7: the right hook on the right mouse button)
            if (clips.TryGetValue("Hook", out var hc))
            {
                var hr = Rep(mp.clips["Hook"]);
                mv.hookLength = hc.length;
                mv.hookHit = hr != null ? hr.hitTime : hc.length * 0.35f;
                if (hr == null) Debug.LogError($"[Viewmodel] {def.id}: no hook hit time in {mp.report}");
            }
            mv.handR = FindDeep(rig.transform, "Hand_R");
            mv.handL = FindDeep(rig.transform, "Hand_L");
            mv.knuckleR = FindDeep(rig.transform, "Bone_R.009");
            mv.knuckleL = FindDeep(rig.transform, "Bone_L.009");
            var names = new List<string>();
            var wr = new List<float>();
            var wl = new List<float>();
            foreach (var kv in clips.OrderBy(c => c.Key))
            {
                names.Add(kv.Key);
                wr.Add(WorstWrist(rig, kv.Value, "R"));
                wl.Add(WorstWrist(rig, kv.Value, "L"));
            }
            mv.clipNames = names.ToArray();
            mv.wristR = wr.ToArray();
            mv.wristL = wl.ToArray();
            // the straight-wrist rule for the fists (master plan MEL6, X10): 15 degrees in the guard, 25 on any frame
            if (mp.fists)
                for (int i = 0; i < names.Count; i++)
                {
                    float worst = Mathf.Max(wr[i], wl[i]), limit = names[i] == "Idle" ? 15f : 25f;
                    if (worst > limit)
                    {
                        WristBreaches++;
                        Debug.LogError($"[Viewmodel] {def.id}: the {names[i]} clip bends a wrist {worst:0.0} degrees (limit {limit:0}, MEL6)");
                    }
                }
            clips["Idle"].SampleAnimation(rig, 0f);
            ModelBuilder.SetLayerRecursive(go, Layers.Default);
            Debug.Log($"[Viewmodel] {def.id}: gloved arms ({mp.id}), turned {yaw:0} deg; held: {held}; clips {string.Join(", ", clips.Select(c => $"{c.Key} {c.Value.length:0.00}s"))}" +
                      $"; left blow lands at {vm.punchLHit:0.00}s, right at {vm.punchRHit:0.00}s; worst wrist bends " +
                      string.Join(", ", names.Select((n, i) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} R {1:0.0} L {2:0.0}", n, wr[i], wl[i]))));
            return go;
        }

        /// <summary>Adds the heavy punch's state (when the rig has a Hook clip), timed by PunchSpeed like the punches.</summary>
        static void AddHook(AnimatorController ac, Dictionary<string, AnimationClip> clips)
        {
            if (!ac || !clips.TryGetValue("Hook", out var clip)) return;
            var sm = ac.layers[0].stateMachine;
            var loco = sm.states.FirstOrDefault(s => s.state.name == "Locomotion").state;
            var st = sm.AddState("Hook");
            st.motion = clip;
            st.speedParameterActive = true;
            st.speedParameter = "PunchSpeed";
            if (loco)
            {
                var back = st.AddTransition(loco);
                back.hasExitTime = true; back.exitTime = 0.9f; back.hasFixedDuration = true; back.duration = 0.15f;
            }
            EditorUtility.SetDirty(ac);
        }

        /// <summary>Adds the inspect state (when the rig has the clip): played once, then back to the idle.</summary>
        static void AddInspect(AnimatorController ac, Dictionary<string, AnimationClip> clips)
        {
            if (!ac || !clips.TryGetValue("Inspect", out var clip)) return;
            var sm = ac.layers[0].stateMachine;
            var loco = sm.states.FirstOrDefault(s => s.state.name == "Locomotion").state;
            var st = sm.AddState("Inspect");
            st.motion = clip;
            if (loco)
            {
                var back = st.AddTransition(loco);
                back.hasExitTime = true; back.exitTime = 0.95f; back.hasFixedDuration = true; back.duration = 0.2f;
            }
            EditorUtility.SetDirty(ac);
        }

        /// <summary>
        /// The worst wrist bend of one hand through a clip, degrees, sampled at 30 per second: the bind pose's forearm
        /// (elbow to wrist, which the rig's bind pose holds straight) carried by the posed hand, against the posed
        /// forearm. The same measure as MeasureHold, here for every frame and both hands.
        /// </summary>
        static float WorstWrist(GameObject rig, AnimationClip clip, string side)
        {
            var hand = FindDeep(rig.transform, $"Hand_{side}");
            var fore = FindDeep(rig.transform, $"Forearm_{side}");
            var arms = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => System.Array.IndexOf(s.bones, hand) >= 0);
            if (!hand || !fore || !arms || !arms.sharedMesh) return -1f;
            int ih = System.Array.IndexOf(arms.bones, hand), ifo = System.Array.IndexOf(arms.bones, fore);
            var bp = arms.sharedMesh.bindposes;
            if (ih < 0 || ifo < 0 || ih >= bp.Length || ifo >= bp.Length) return -1f;
            Vector3 handBind = bp[ih].inverse.GetColumn(3), foreBind = bp[ifo].inverse.GetColumn(3);
            Vector3 nLocal = bp[ih].MultiplyVector((handBind - foreBind).normalized).normalized;
            float worst = 0f;
            int n = Mathf.Max(1, Mathf.RoundToInt(clip.length * 30f));
            for (int i = 0; i <= n; i++)
            {
                clip.SampleAnimation(rig, clip.length * i / n);
                worst = Mathf.Max(worst, Vector3.Angle(hand.position - fore.position, hand.rotation * nLocal));
            }
            return worst;
        }
    }
}
