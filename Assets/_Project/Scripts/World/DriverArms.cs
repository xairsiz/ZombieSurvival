using UnityEngine;
using UnityEngine.Rendering;

namespace ZS
{
    /// <summary>
    /// The driver's gloved arms in a real car's cockpit (VEH005): the fists rig the player punches with (ART001, closed
    /// fists in worn gloves), placed in the seat and posed every frame by two-bone IK after its Animator:
    ///   - both hands hold the steering wheel at ten to two and turn with it (up to about 100 degrees; past that the
    ///     rim slides through them);
    ///   - on a gear change the hand on the lever's side goes to the knob, follows the lever through the gate and comes
    ///     back (0.45 s);
    ///   - getting in, the hand on the outboard side reaches the key, turns it and comes back.
    /// The hand bones sit under the rig's own IK controls, so they are placed directly; the upper arm and forearm are
    /// turned so the forearm's end meets the wrist (law of cosines; the elbow drops down and out). A hand's pose comes
    /// from its anatomical frame (wrist to middle knuckle, index to little-finger knuckle), the same frame the Blender
    /// retarget used for the punches, so a fist grips a rim the way it grips a handle.
    /// </summary>
    public class DriverArms : MonoBehaviour
    {
        class Arm
        {
            public bool right;
            public Transform up, fore, wristEnd, hand;
            public float a, b;                                    // upper arm and forearm (to the wrist) lengths
            public Vector3 fwdLocal, acrossLocal, gripLocal;      // in the hand bone's space
            public Vector3 handPos; public Quaternion handRot;    // this frame's target, for tests
            public float reachError;
            public Transform[] twist;                             // forearm twist bones, elbow to wrist (null: none)
            public Quaternion[] twistBase;
            public Vector3[] twistAxis;                           // each one's own length axis, local
            public Quaternion restRel;                            // the hand's turn against the last twist bone in the skin's bind pose
            public float twistSeen;                               // this frame's turn of the hand on the forearm, degrees (tests)
        }

        /// <summary>How far the hands turn with the wheel before it slides through them, degrees. At 100 the right hand
        /// went to the bottom of the rim, out of reach (4.3 cm short in the test).</summary>
        const float Follow = 70f;

        Cockpit cockpit;
        Arm armR, armL;
        Renderer[] renderers;
        bool visible = true;

        /// <summary>Largest gap between a hand and where it was sent this frame (metres), for tests.</summary>
        public float ReachError => Mathf.Max(armR != null ? armR.reachError : 0f, armL != null ? armL.reachError : 0f);
        public Vector3 HandR => armR != null ? armR.hand.position : Vector3.zero;
        public Vector3 HandL => armL != null ? armL.hand.position : Vector3.zero;
        public bool Visible => visible;

        public static DriverArms Create(Cockpit c)
        {
            var gm = GameManager.I;
            var def = gm && gm.database ? gm.database.Get<WeaponDefinition>("fists") : null;
            if (!def || !def.viewModelPrefab || !c.eye) return null;
            var go = Instantiate(def.viewModelPrefab, c.eye.parent);
            go.name = "DriverArms";
            // the rig is built with its camera bone at its origin: put that on the driver's eyes, facing the car's way
            // (under the body pivot, so it leans with the car but not with the free-look camera)
            go.transform.localPosition = c.eye.localPosition;
            go.transform.localRotation = Quaternion.identity;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true; }
            foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var arms = go.AddComponent<DriverArms>();
            arms.cockpit = c;
            if (!arms.Bind()) { Destroy(go); return null; }
            return arms;
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        bool Bind()
        {
            armR = BindArm("R");
            armL = BindArm("L");
            renderers = GetComponentsInChildren<Renderer>(true);
            if (armR == null || armL == null) { Debug.LogWarning("[DriverArms] the fists rig has no arm bones it can pose"); return false; }
            // A weapon rig keeps its shoulders near its camera bone; from the seat the open tops of the sleeves filled the
            // corners of the view (first in-game shots). A driver's shoulders sit about 22 cm under the eyes: the rig
            // goes down to put them there, then forward until ten to two is at 85% of the arms' full stretch (they are
            // short, 0.5 m, as first-person arms are).
            Vector3 up = cockpit.transform.up, fwd = cockpit.transform.forward;
            Vector3 shoulders = (armR.up.position + armL.up.position) * 0.5f;
            transform.position -= up * (Vector3.Dot(shoulders - cockpit.eye.position, up) + 0.22f);
            // every grip the hands take on the rim must be in reach (at most 90% of full stretch): ten to two and the
            // ends of what they follow. Checking only ten to two left the hand 4 cm short at the bottom of the rim.
            float reach = (armR.a + armR.b) * 0.9f;
            float Worst()
            {
                float w = 0f;
                foreach (float c in new[] { 60f - Follow, 60f, 60f + Follow })
                {
                    cockpit.RimPoint(c, out var gr, out _, out _);
                    cockpit.RimPoint(-c, out var gl, out _, out _);
                    w = Mathf.Max(w, Vector3.Distance(armR.up.position, gr), Vector3.Distance(armL.up.position, gl));
                }
                return w;
            }
            for (int i = 0; i < 40 && Worst() > reach; i++) transform.position += fwd * 0.01f;
            return true;
        }

        Arm BindArm(string s)
        {
            var arm = new Arm
            {
                right = s == "R",
                up = Find(transform, "UpArm_" + s),
                fore = Find(transform, "Forearm_" + s),
                wristEnd = Find(transform, "BoneTwist_01." + s + "_end") ?? Find(transform, "BoneTwist_01." + s),
                hand = Find(transform, "Hand_" + s),
            };
            var kIndex = Find(transform, "Bone_" + s + ".005");
            var kMiddle = Find(transform, "Bone_" + s + ".009");
            var kPinky = Find(transform, "Bone_" + s + ".017");
            var thumb = Find(transform, "Bone_" + s + ".021");
            if (!arm.up || !arm.fore || !arm.wristEnd || !arm.hand || !kIndex || !kMiddle || !kPinky) return null;
            arm.a = Vector3.Distance(arm.up.position, arm.fore.position);
            arm.b = Vector3.Distance(arm.fore.position, arm.wristEnd.position);
            var h = arm.hand;
            arm.fwdLocal = h.InverseTransformDirection(kMiddle.position - h.position).normalized;
            arm.acrossLocal = Vector3.ProjectOnPlane(h.InverseTransformDirection(kPinky.position - kIndex.position), arm.fwdLocal).normalized;
            // the rim runs through the fist: just under the knuckles on the palm side, a little back towards the wrist
            Vector3 knuckles = (kIndex.position + kPinky.position) * 0.5f;
            Vector3 palm = Vector3.Cross(h.TransformDirection(arm.fwdLocal), h.TransformDirection(arm.acrossLocal)).normalized;
            if (thumb && Vector3.Dot(palm, thumb.position - knuckles) < 0f) palm = -palm;
            arm.gripLocal = h.InverseTransformPoint(knuckles + palm * 0.03f - h.TransformDirection(arm.fwdLocal) * 0.015f);
            BindTwist(arm, s);
            return arm;
        }

        /// <summary>The forearm's twist bones and the hand's turn on them in the skin's bind pose (from the bind poses, not
        /// the animated pose), so ShareTwist can roll the forearm with the hand.</summary>
        void BindTwist(Arm arm, string s)
        {
            var t3 = Find(transform, "BoneTwist_03." + s);
            var t2 = Find(transform, "BoneTwist_02." + s);
            var t1 = Find(transform, "BoneTwist_01." + s);
            if (!t3 || !t2 || !t1 || arm.wristEnd == t1) return;
            Quaternion? b1 = null, bh = null;
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = smr.bones;
                var binds = smr.sharedMesh ? smr.sharedMesh.bindposes : null;
                if (binds == null) continue;
                for (int i = 0; i < bones.Length && i < binds.Length; i++)
                {
                    if (bones[i] == t1) b1 = binds[i].inverse.rotation;
                    else if (bones[i] == arm.hand) bh = binds[i].inverse.rotation;
                }
                if (b1.HasValue && bh.HasValue) break;
            }
            if (!b1.HasValue || !bh.HasValue) return;
            arm.twist = new[] { t3, t2, t1 };
            arm.twistBase = new[] { t3.localRotation, t2.localRotation, t1.localRotation };
            Transform[] next = { t2, t1, arm.wristEnd };
            arm.twistAxis = new Vector3[3];
            for (int i = 0; i < 3; i++) arm.twistAxis[i] = arm.twist[i].InverseTransformDirection(next[i].position - arm.twist[i].position).normalized;
            arm.restRel = Quaternion.Inverse(b1.Value) * bh.Value;
        }

        /// <summary>
        /// The forearm rolls with the hand, as a real one does: the hand's turn about the forearm, against its bind-pose
        /// turn, is shared a quarter to each twist bone, a quarter left at the wrist. The hand set straight onto the rim
        /// on an unturned forearm twists the skin between them to a thin stalk (the fists' left wrist, sixth playtest).
        /// Rolls move no joint, so the reach is unchanged.
        /// </summary>
        static void ShareTwist(Arm arm)
        {
            if (arm.twist == null) return;
            for (int i = 0; i < 3; i++) arm.twist[i].localRotation = arm.twistBase[i];
            var t1 = arm.twist[2];
            Quaternion d = Quaternion.Inverse(t1.rotation) * arm.hand.rotation * Quaternion.Inverse(arm.restRel);
            float ang = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), arm.twistAxis[2]), d.w) * Mathf.Rad2Deg);
            arm.twistSeen = ang;
            for (int i = 0; i < 3; i++) arm.twist[i].localRotation = arm.twistBase[i] * Quaternion.AngleAxis(ang * 0.25f, arm.twistAxis[i]);
        }

        public void SetVisible(bool show)
        {
            visible = show;
            if (renderers != null) foreach (var r in renderers) if (r) r.enabled = show;
        }

        void LateUpdate()
        {
            if (!cockpit || armR == null || armL == null) return;
            var v = cockpit.GetComponent<Vehicle>();
            Transform car = cockpit.transform;
            float now = Time.time;

            // ---- the wheel: ten to two, turning with the rim up to Follow degrees (past that it slides through them)
            float turn = Mathf.Clamp(cockpit.WheelAngle, -Follow, Follow) - cockpit.WheelAngle;   // what the hands don't follow
            WheelTarget(armR, 60f + turn, out var pR, out var rR);
            WheelTarget(armL, -60f + turn, out var pL, out var rL);

            // ---- a gear change: the hand on the lever's side (left in a right-hand-drive car)
            var shiftArm = cockpit.rightHandDrive ? armL : armR;
            float st = (now - cockpit.ShiftStarted) / 0.45f;
            if (cockpit.knob && st >= 0f && st < 1f)
            {
                float w = st < 0.35f ? Smooth(st / 0.35f) : st > 0.7f ? Smooth((1f - st) / 0.3f) : 1f;
                Vector3 across = car.right * (shiftArm.right ? 1f : -1f);
                Vector3 fwd = Vector3.Slerp(car.forward, -car.up, 0.35f);
                var q = Frame(shiftArm, fwd, across);
                if (shiftArm == armL) { pL = Vector3.Lerp(pL, cockpit.knob.position, w); rL = Quaternion.Slerp(rL, q, w); }
                else { pR = Vector3.Lerp(pR, cockpit.knob.position, w); rR = Quaternion.Slerp(rR, q, w); }
            }

            // ---- the key while starting: the outboard hand
            float seq = v ? v.StartSequence : -1f;
            if (cockpit.key && seq >= 0f && seq < Cockpit.DoneAt)
            {
                var keyArm = cockpit.rightHandDrive ? armR : armL;
                float w = seq < Cockpit.SeatedAt ? 0f : seq < Cockpit.KeyAt ? Smooth((seq - Cockpit.SeatedAt) / (Cockpit.KeyAt - Cockpit.SeatedAt))
                        : seq < Cockpit.EngineAt + 0.05f ? 1f : Smooth(1f - (seq - Cockpit.EngineAt - 0.05f) / (Cockpit.DoneAt - Cockpit.EngineAt - 0.05f));
                Vector3 across = Quaternion.AngleAxis(-cockpit.KeyAngle, car.forward) * -car.up;
                var q = Frame(keyArm, car.forward, across);
                Vector3 at = cockpit.key.position - car.forward * 0.03f;
                if (keyArm == armR) { pR = Vector3.Lerp(pR, at, w); rR = Quaternion.Slerp(rR, q, w); }
                else { pL = Vector3.Lerp(pL, at, w); rL = Quaternion.Slerp(rL, q, w); }
            }

            Place(armR, pR, rR, car);
            Place(armL, pL, rL, car);
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>A hand on the rim: the rim runs through the fist along the knuckle line (index on the upper side for
        /// both hands), the knuckles point away from the driver and a little out.</summary>
        void WheelTarget(Arm arm, float clock, out Vector3 gripPoint, out Quaternion rot)
        {
            cockpit.RimPoint(clock, out gripPoint, out var tangent, out var axis);
            Vector3 radial = (gripPoint - cockpit.steer.position).normalized;
            Vector3 across = arm.right ? tangent : -tangent;
            Vector3 fwd = (-axis * 0.8f + radial * 0.35f).normalized;
            rot = Frame(arm, fwd, across);
        }

        /// <summary>The hand bone's rotation that points its anatomical frame along fwd (wrist to knuckles) and across
        /// (index to little finger).</summary>
        static Quaternion Frame(Arm arm, Vector3 fwd, Vector3 across)
        {
            across = Vector3.ProjectOnPlane(across, fwd).normalized;
            var world = Quaternion.LookRotation(fwd, Vector3.Cross(fwd, across));
            var local = Quaternion.LookRotation(arm.fwdLocal, Vector3.Cross(arm.fwdLocal, arm.acrossLocal));
            return world * Quaternion.Inverse(local);
        }

        /// <summary>The hand to its grip point, the arm bent to meet it.</summary>
        void Place(Arm arm, Vector3 gripPoint, Quaternion handRot, Transform car)
        {
            Vector3 wrist = gripPoint - handRot * arm.gripLocal;
            Vector3 S = arm.up.position;
            Vector3 toW = wrist - S;
            float d = Mathf.Clamp(toW.magnitude, 0.05f, (arm.a + arm.b) * 0.999f);
            Vector3 dir = toW.normalized;
            float cosA = Mathf.Clamp((arm.a * arm.a + d * d - arm.b * arm.b) / (2f * arm.a * d), -1f, 1f);
            Vector3 pole = S + car.right * (arm.right ? 0.3f : -0.3f) - car.up * 0.4f - car.forward * 0.1f;
            Vector3 bend = Vector3.ProjectOnPlane(pole - S, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = -car.up;
            Vector3 elbow = S + dir * (arm.a * cosA) + bend.normalized * (arm.a * Mathf.Sqrt(1f - cosA * cosA));
            arm.up.rotation = Quaternion.FromToRotation(arm.fore.position - S, elbow - S) * arm.up.rotation;
            arm.fore.rotation = Quaternion.FromToRotation(arm.wristEnd.position - arm.fore.position, wrist - arm.fore.position) * arm.fore.rotation;
            arm.hand.SetPositionAndRotation(wrist, handRot);
            ShareTwist(arm);
            arm.handPos = wrist; arm.handRot = handRot;
            arm.reachError = Vector3.Distance(arm.wristEnd.position, wrist);
        }
    }
}
