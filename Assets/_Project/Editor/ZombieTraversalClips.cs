using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Rework 3 (ZOM006, ninth playtest item 14): the zombies' vault, climb and drop clips, authored here as humanoid
    /// muscle clips on the X Bot (the skeleton every zombie clip is retargeted from), so they play on every Mixamo body.
    /// No Mixamo download (it needs a sign-in) and no CC library had a zombie climb; Quaternius' CC0 libraries have
    /// jumps but no wall climb or vault.
    ///
    /// How: each key is the zombie idle's pose plus named changes ("lean 35 degrees", "right knee up", "arms forward
    /// and down"). The sign of every muscle is measured first on the X Bot (which way the knee, elbow or head moves when
    /// it grows), so a key says what it means, not a muscle's private convention. The body's height in each key puts
    /// the lowest foot on the root, so the game's root path is the path of the feet (Zombie.Traverse).
    /// The clip's time is driven by the game (the state's motion time), so the keys sit at the segment marks
    /// Zombie.Traverse uses: vault 0.12 plant, 0.25 step up, 0.55 on top, 0.62 push off, 0.78 land.
    /// </summary>
    public static class ZombieTraversalClips
    {
        public const string Vault = "Traverse_Vault", Climb = "Traverse_Climb", Drop = "Traverse_Drop";

        enum D { Spine, Chest, Head, ArmUpL, ArmUpR, ArmFwdL, ArmFwdR, ElbowL, ElbowR, ShoulderUpL, ShoulderUpR, HipFwdL, HipFwdR, KneeL, KneeR, HipOutL, HipOutR, FootUpL, FootUpR }

        static readonly Dictionary<D, string[]> Muscles = new Dictionary<D, string[]>
        {
            { D.Spine, new[] { "Spine Front-Back" } },
            { D.Chest, new[] { "Chest Front-Back", "UpperChest Front-Back" } },
            { D.Head, new[] { "Neck Nod Down-Up", "Head Nod Down-Up" } },
            { D.ArmUpL, new[] { "Left Arm Down-Up" } }, { D.ArmUpR, new[] { "Right Arm Down-Up" } },
            { D.ArmFwdL, new[] { "Left Arm Front-Back" } }, { D.ArmFwdR, new[] { "Right Arm Front-Back" } },
            { D.ElbowL, new[] { "Left Forearm Stretch" } }, { D.ElbowR, new[] { "Right Forearm Stretch" } },
            { D.ShoulderUpL, new[] { "Left Shoulder Down-Up" } }, { D.ShoulderUpR, new[] { "Right Shoulder Down-Up" } },
            { D.HipFwdL, new[] { "Left Upper Leg Front-Back" } }, { D.HipFwdR, new[] { "Right Upper Leg Front-Back" } },
            { D.KneeL, new[] { "Left Lower Leg Stretch" } }, { D.KneeR, new[] { "Right Lower Leg Stretch" } },
            { D.HipOutL, new[] { "Left Upper Leg In-Out" } }, { D.HipOutR, new[] { "Right Upper Leg In-Out" } },
            { D.FootUpL, new[] { "Left Foot Up-Down" } }, { D.FootUpR, new[] { "Right Foot Up-Down" } },
        };

        /// <summary>One key: its time (0-1), the forward lean of the whole body in degrees, and named changes.</summary>
        class Key
        {
            public float t, lean;
            public readonly Dictionary<D, float> d = new Dictionary<D, float>();
            public Key(float t, float lean) { this.t = t; this.lean = lean; }
            public Key Set(D k, float v) { d[k] = v; return this; }
            public Key Arms(float up, float fwd, float elbow) { d[D.ArmUpL] = d[D.ArmUpR] = up; d[D.ArmFwdL] = d[D.ArmFwdR] = fwd; d[D.ElbowL] = d[D.ElbowR] = elbow; return this; }
            public Key Legs(float hipL, float kneeL, float hipR, float kneeR) { d[D.HipFwdL] = hipL; d[D.KneeL] = kneeL; d[D.HipFwdR] = hipR; d[D.KneeR] = kneeR; return this; }
            public Key Crouch(float hip, float knee) => Legs(hip, knee, hip, knee);
        }

        // ------------------------------------------------------------------ the keys
        // Values are muscle changes from the zombie idle (1 = the muscle's whole range one way). Arms: up, forward,
        // elbow bend. Legs: hip forward (flexion), knee bend. Lean in degrees, forward positive.
        static Key[] VaultKeys() => new[]
        {
            new Key(0.00f, 0f),
            new Key(0.12f, 18f).Arms(0.15f, 0.45f, 0.15f).Legs(0.15f, 0.2f, 0.25f, 0.3f).Set(D.Head, 0.2f),            // reaching for the top
            new Key(0.25f, 38f).Arms(-0.05f, 0.55f, 0.05f).Legs(0.05f, 0.15f, 0.85f, 0.95f).Set(D.Head, 0.35f),       // hands down, the lead knee up
            new Key(0.40f, 42f).Arms(-0.2f, 0.4f, 0.25f).Legs(-0.15f, 0.25f, 0.8f, 0.9f).Set(D.Head, 0.35f),          // pushing up, the trailing leg behind
            new Key(0.55f, 34f).Arms(-0.15f, 0.35f, 0.25f).Crouch(0.75f, 0.9f).Set(D.Head, 0.3f),                    // crouched on the top
            new Key(0.62f, 22f).Arms(0.15f, 0.55f, 0.25f).Crouch(0.45f, 0.45f).Set(D.Head, 0.2f),                    // pushing off
            new Key(0.70f, 8f).Arms(0.35f, 0.65f, 0.3f).Legs(0.4f, 0.45f, 0.2f, 0.3f).Set(D.Head, 0.1f),             // in the air, arms reaching
            new Key(0.78f, 22f).Arms(0.1f, 0.5f, 0.3f).Crouch(0.55f, 0.65f).Set(D.Head, 0.15f),                      // touching down
            new Key(0.88f, 30f).Arms(0f, 0.4f, 0.3f).Crouch(0.7f, 0.8f).Set(D.Head, 0.2f),                           // the knees take it
            new Key(1.00f, 6f).Arms(0.1f, 0.25f, 0.1f),
        };

        static Key[] ClimbKeys() => new[]
        {
            new Key(0.00f, 0f),
            new Key(0.08f, 12f).Arms(0.3f, 0.35f, 0.15f).Set(D.Head, 0.35f),                                          // looking up at the top
            new Key(0.13f, 16f).Arms(0.35f, 0.3f, 0.25f).Crouch(0.45f, 0.55f).Set(D.Head, 0.4f),                      // crouched to spring
            new Key(0.18f, -4f).Arms(1f, 0.25f, 0f).Set(D.ShoulderUpL, 0.6f).Set(D.ShoulderUpR, 0.6f).Set(D.Head, 0.5f), // arms up, grabbing the top
            new Key(0.30f, 2f).Arms(1f, 0.2f, 0.3f).Set(D.ShoulderUpL, 0.6f).Set(D.ShoulderUpR, 0.6f).Legs(0.05f, 0.25f, 0.4f, 0.55f).Set(D.Head, 0.35f), // hanging, a foot scrabbling
            new Key(0.42f, 18f).Arms(0.7f, 0.35f, 0.85f).Set(D.ShoulderUpL, 0.3f).Set(D.ShoulderUpR, 0.3f).Legs(0.2f, 0.4f, 0.85f, 0.95f).Set(D.Head, 0.3f), // pulled up, the knee on the top
            new Key(0.52f, 52f).Arms(-0.1f, 0.35f, 0.2f).Legs(0.35f, 0.6f, 0.9f, 0.95f).Set(D.Head, 0.4f),            // chest over, pushing down
            new Key(0.58f, 34f).Arms(-0.15f, 0.35f, 0.25f).Crouch(0.75f, 0.9f).Set(D.Head, 0.3f),                    // crouched on the top
            new Key(0.62f, 22f).Arms(0.15f, 0.55f, 0.25f).Crouch(0.45f, 0.45f).Set(D.Head, 0.2f),
            new Key(0.70f, 8f).Arms(0.35f, 0.65f, 0.3f).Legs(0.4f, 0.45f, 0.2f, 0.3f).Set(D.Head, 0.1f),
            new Key(0.78f, 26f).Arms(0.1f, 0.5f, 0.3f).Crouch(0.65f, 0.75f).Set(D.Head, 0.15f),
            new Key(0.88f, 34f).Arms(0f, 0.45f, 0.3f).Crouch(0.8f, 0.9f).Set(D.Head, 0.2f),
            new Key(1.00f, 6f).Arms(0.1f, 0.25f, 0.1f),
        };

        static Key[] DropKeys() => new[]
        {
            new Key(0.00f, 0f),
            new Key(0.15f, 16f).Arms(0.2f, 0.3f, 0.15f).Legs(0.1f, 0.15f, 0.3f, 0.3f).Set(D.Head, -0.1f),            // at the edge, looking down
            new Key(0.30f, 10f).Arms(0.5f, 0.45f, 0.2f).Legs(0.05f, 0.1f, 0.6f, 0.4f).Set(D.Head, 0f),               // stepping off, arms out
            new Key(0.45f, 4f).Arms(0.65f, 0.4f, 0.25f).Legs(0.35f, 0.4f, 0.3f, 0.4f).Set(D.Head, 0.05f),            // falling
            new Key(0.60f, 30f).Arms(0.1f, 0.55f, 0.3f).Crouch(0.8f, 0.9f).Set(D.Head, 0.15f),                       // touching down
            new Key(0.75f, 42f).Arms(-0.15f, 0.6f, 0.35f).Crouch(0.95f, 1f).Set(D.Head, 0.25f),                     // deep, hands nearly down
            new Key(0.90f, 22f).Arms(0.05f, 0.4f, 0.25f).Crouch(0.45f, 0.5f),
            new Key(1.00f, 6f).Arms(0.1f, 0.25f, 0.1f),
        };

        // ------------------------------------------------------------------ building
        /// <summary>
        /// Builds the three clips on the X Bot from the idle clip's first frame, saves them in dir and returns them by
        /// name. Writes a report (signs measured, foot heights) to Logs/zombie-traversal-clips.txt.
        /// </summary>
        public static Dictionary<string, AnimationClip> Build(GameObject xbotAsset, Avatar xbotAvatar, AnimationClip idle, string dir, float length = 1.5f)
        {
            var result = new Dictionary<string, AnimationClip>();
            var report = new StringBuilder();
            var go = (GameObject)Object.Instantiate(xbotAsset);
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var an = go.GetComponent<Animator>();
                if (!an) an = go.AddComponent<Animator>();
                an.avatar = xbotAvatar;
                idle.SampleAnimation(go, 0f);
                // sampling a humanoid clip can move the object by its root motion: measure from the origin
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var handler = new HumanPoseHandler(xbotAvatar, go.transform);
                var basePose = new HumanPose();
                handler.GetHumanPose(ref basePose);
                Transform B(HumanBodyBones b) => an.GetBoneTransform(b);

                // which way each muscle moves the body (measured, not assumed)
                var index = new Dictionary<string, int>();
                for (int i = 0; i < HumanTrait.MuscleCount; i++) index[HumanTrait.MuscleName[i]] = i;
                var sign = new Dictionary<string, float>();
                float Measure(D k)
                {
                    switch (k)
                    {
                        case D.Spine: case D.Chest: return B(HumanBodyBones.Head).position.z;
                        case D.Head:
                        {
                            var h = B(HumanBodyBones.Head);
                            var tip = h.childCount > 0 ? h.GetChild(0) : null;
                            // nodding up tips the top of the head back
                            return tip ? -(tip.position.z - h.position.z) : h.forward.y;
                        }
                        case D.ArmUpL: return B(HumanBodyBones.LeftLowerArm).position.y;
                        case D.ArmUpR: return B(HumanBodyBones.RightLowerArm).position.y;
                        case D.ArmFwdL: return B(HumanBodyBones.LeftLowerArm).position.z;
                        case D.ArmFwdR: return B(HumanBodyBones.RightLowerArm).position.z;
                        case D.ElbowL: return -Vector3.Distance(B(HumanBodyBones.LeftUpperArm).position, B(HumanBodyBones.LeftHand).position);
                        case D.ElbowR: return -Vector3.Distance(B(HumanBodyBones.RightUpperArm).position, B(HumanBodyBones.RightHand).position);
                        case D.ShoulderUpL: return B(HumanBodyBones.LeftUpperArm).position.y;
                        case D.ShoulderUpR: return B(HumanBodyBones.RightUpperArm).position.y;
                        case D.HipFwdL: return B(HumanBodyBones.LeftLowerLeg).position.z;
                        case D.HipFwdR: return B(HumanBodyBones.RightLowerLeg).position.z;
                        case D.KneeL: return -Vector3.Distance(B(HumanBodyBones.LeftUpperLeg).position, B(HumanBodyBones.LeftFoot).position);
                        case D.KneeR: return -Vector3.Distance(B(HumanBodyBones.RightUpperLeg).position, B(HumanBodyBones.RightFoot).position);
                        case D.HipOutL: return -B(HumanBodyBones.LeftLowerLeg).position.x;
                        case D.HipOutR: return B(HumanBodyBones.RightLowerLeg).position.x;
                        case D.FootUpL: { var t = B(HumanBodyBones.LeftToes); return t ? t.position.y : 0f; }
                        case D.FootUpR: { var t = B(HumanBodyBones.RightToes); return t ? t.position.y : 0f; }
                    }
                    return 0f;
                }
                foreach (var kv in Muscles)
                    foreach (var name in kv.Value)
                    {
                        if (!index.TryGetValue(name, out int mi)) continue;
                        var p = basePose; p.muscles = (float[])basePose.muscles.Clone();
                        p.muscles[mi] = Mathf.Clamp(basePose.muscles[mi] + 0.25f, -1f, 1f);
                        handler.SetHumanPose(ref p);
                        float up = Measure(kv.Key);
                        p.muscles[mi] = Mathf.Clamp(basePose.muscles[mi] - 0.25f, -1f, 1f);
                        handler.SetHumanPose(ref p);
                        float down = Measure(kv.Key);
                        float sgn = up >= down ? 1f : -1f;
                        sign[name] = sgn;
                        report.AppendLine($"{kv.Key,-12} {name,-28} base {basePose.muscles[mi],6:0.00}  sign {sgn,2:+0;-0}  (moved {up - down:+0.000;-0.000})");
                    }

                // how far the body moves for a unit of body position (bodyPosition is in the avatar's normalised space)
                var bp = basePose; bp.muscles = (float[])basePose.muscles.Clone();
                handler.SetHumanPose(ref bp);
                float hips0 = B(HumanBodyBones.Hips).position.y;
                bp.bodyPosition += Vector3.up * 0.1f;
                handler.SetHumanPose(ref bp);
                float perUnit = Mathf.Max(0.01f, (B(HumanBodyBones.Hips).position.y - hips0) / 0.1f);
                report.AppendLine($"body position: {perUnit:0.000} m per unit; idle body at {basePose.bodyPosition}");

                float LowestFoot()
                {
                    float y = float.MaxValue;
                    foreach (var b in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes })
                    {
                        var t = B(b);
                        if (t) y = Mathf.Min(y, t.position.y);
                    }
                    return y;
                }
                // the lower ankle: the foot that carries the body
                Transform LowAnkle()
                {
                    var l = B(HumanBodyBones.LeftFoot); var r = B(HumanBodyBones.RightFoot);
                    return l.position.y <= r.position.y ? l : r;
                }
                handler.SetHumanPose(ref bp);
                bp.bodyPosition = basePose.bodyPosition;
                handler.SetHumanPose(ref bp);
                float footRest = LowestFoot();          // the idle's lowest bone above the ground (the ankle, not the sole)
                float ankleZ = LowAnkle().position.z;   // and how far ahead of the root its ankle stands
                report.AppendLine($"idle lowest foot bone at {footRest:0.000} m, ankle {ankleZ:0.000} m ahead of the root");

                foreach (var (name, keys) in new[] { (Vault, VaultKeys()), (Climb, ClimbKeys()), (Drop, DropKeys()) })
                {
                    var clip = new AnimationClip { name = name, frameRate = 30f };
                    var curves = new Dictionary<string, AnimationCurve>();
                    AnimationCurve C(string prop) { if (!curves.TryGetValue(prop, out var c)) curves[prop] = c = new AnimationCurve(); return c; }
                    report.AppendLine($"-- {name}");
                    foreach (var k in keys)
                    {
                        var p = basePose; p.muscles = (float[])basePose.muscles.Clone();
                        foreach (var kv in k.d)
                            foreach (var mname in Muscles[kv.Key])
                            {
                                if (!index.TryGetValue(mname, out int mi)) continue;
                                // the second spine muscle shares the lean
                                float v = kv.Key == D.Chest ? kv.Value * 0.6f : kv.Value;
                                p.muscles[mi] = Mathf.Clamp(basePose.muscles[mi] + v * sign[mname], -1f, 1f);
                            }
                        // the spine takes part of a forward lean (a hunch), the hips the rest (the body's rotation)
                        float spine = Mathf.Clamp(k.lean / 90f, -0.4f, 0.6f);
                        foreach (var mname in new[] { "Spine Front-Back", "Chest Front-Back" })
                            if (index.TryGetValue(mname, out int mi) && !k.d.ContainsKey(D.Spine))
                                p.muscles[mi] = Mathf.Clamp(p.muscles[mi] + spine * 0.35f * sign[mname], -1f, 1f);
                        // most of the lean is the whole body pitching about the hips (the X Bot's spine muscles barely
                        // move the head: +1 mm for a quarter of the range, Logs/zombie-traversal-clips.txt)
                        p.bodyRotation = Quaternion.AngleAxis(k.lean * 0.95f, Vector3.right) * basePose.bodyRotation;
                        p.bodyPosition = basePose.bodyPosition;
                        handler.SetHumanPose(ref p);
                        // the lowest foot on the root (as in the idle): the game's root path is the feet's path
                        float off = LowestFoot() - footRest;
                        p.bodyPosition -= Vector3.up * (off / perUnit);
                        // the hips stay over the root (moving the body over the carrying foot shifted the step-up keys
                        // 0.4-0.6 m forward, into the wall's face: the trailing leg pushes from far behind). The feet sit
                        // about 0.1 m behind the root, as in the idle; Zombie.Traverse puts the root far enough across
                        // the top for them. Logged: how far behind the idle's ankle the carrying ankle is.
                        handler.SetHumanPose(ref p);
                        float dz = LowAnkle().position.z - ankleZ;
                        float t = k.t * length;
                        for (int i = 0; i < HumanTrait.MuscleCount; i++)
                        {
                            string prop = ClipProperty(HumanTrait.MuscleName[i]);
                            if (prop != null) C(prop).AddKey(new Keyframe(t, p.muscles[i]));
                        }
                        C("RootT.x").AddKey(t, p.bodyPosition.x); C("RootT.y").AddKey(t, p.bodyPosition.y); C("RootT.z").AddKey(t, p.bodyPosition.z);
                        C("RootQ.x").AddKey(t, p.bodyRotation.x); C("RootQ.y").AddKey(t, p.bodyRotation.y);
                        C("RootQ.z").AddKey(t, p.bodyRotation.z); C("RootQ.w").AddKey(t, p.bodyRotation.w);
                        report.AppendLine($"  {k.t:0.00}: lean {k.lean,3:0}, body lowered {off:0.00} m, carrying ankle {dz:+0.00;-0.00} m from the idle's, hips {B(HumanBodyBones.Hips).position.y:0.00} m, hands L {B(HumanBodyBones.LeftHand).position:0.00} R {B(HumanBodyBones.RightHand).position:0.00}");
                    }
                    foreach (var kv in curves)
                    {
                        for (int i = 0; i < kv.Value.length; i++) AnimationUtility.SetKeyLeftTangentMode(kv.Value, i, AnimationUtility.TangentMode.ClampedAuto);
                        for (int i = 0; i < kv.Value.length; i++) AnimationUtility.SetKeyRightTangentMode(kv.Value, i, AnimationUtility.TangentMode.ClampedAuto);
                        clip.SetCurve("", typeof(Animator), kv.Key, kv.Value);
                    }
                    var settings = AnimationUtility.GetAnimationClipSettings(clip);
                    settings.loopTime = false;
                    // the pose as authored, relative to the zombie's own transform: no root motion (the game moves it)
                    settings.loopBlendOrientation = true; settings.keepOriginalOrientation = true;
                    settings.loopBlendPositionY = true; settings.keepOriginalPositionY = true;
                    settings.loopBlendPositionXZ = true; settings.keepOriginalPositionXZ = true;
                    settings.heightFromFeet = false;
                    AnimationUtility.SetAnimationClipSettings(clip, settings);
                    clip.EnsureQuaternionContinuity();
                    string path = $"{dir}/{name}.anim";
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (existing) AssetDatabase.DeleteAsset(path);
                    AssetDatabase.CreateAsset(clip, path);
                    result[name] = clip;
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                System.IO.Directory.CreateDirectory("Logs");
                System.IO.File.WriteAllText("Logs/zombie-traversal-clips.txt", report.ToString());
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Mixamo] traversal clips: {string.Join(", ", result.Keys)} (Logs/zombie-traversal-clips.txt)");
            return result;
        }

        /// <summary>The clip property of a muscle: body muscles by name, fingers as "LeftHand.Index.1 Stretched".</summary>
        static string ClipProperty(string muscle)
        {
            var parts = muscle.Split(' ');
            if (parts.Length >= 3 && (parts[0] == "Left" || parts[0] == "Right")
                && (parts[1] == "Thumb" || parts[1] == "Index" || parts[1] == "Middle" || parts[1] == "Ring" || parts[1] == "Little"))
                return $"{parts[0]}Hand.{parts[1]}.{string.Join(" ", parts.Skip(2))}";
            return muscle;
        }
    }
}
