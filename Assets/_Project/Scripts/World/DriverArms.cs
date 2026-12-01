using UnityEngine;
using UnityEngine.Rendering;

namespace ZS
{
    /// <summary>
    /// The driver's gloved arms in a real car's cockpit (VEH005): the fists rig the player punches with (ART001, closed
    /// fists in worn gloves), placed in the seat and posed every frame by two-bone IK after its Animator:
    ///   - both hands hold the steering wheel at nine and three (rework 3, VEH009) and turn with it; each hand keeps to
    ///     its own half of the wheel: when it reaches the end of its reach (50 degrees either side of nine or three) it
    ///     slides back along the rim while the other hand holds (push-pull, the way driving schools teach it), or, if
    ///     the other hand is already moving, the rim slides through it. With the wheel still, the hands go back to nine
    ///     and three. No arm ever crosses the column (ninth playtest: an arm reached across the dashboard);
    ///   - the fingers close round the rim's own tube (its thickness measured per car), not the punching fist;
    ///   - on a gear change the hand on the lever's side goes to the knob, follows the lever through the gate and comes
    ///     back (0.45 s);
    ///   - getting in, the hand on the outboard side reaches the key, turns it and comes back.
    /// The hand bones sit under the rig's own IK controls, so they are placed directly; the upper arm and forearm are
    /// turned so the forearm's end meets the wrist (law of cosines; the elbow drops down and out). A hand's pose comes
    /// from its anatomical frame (wrist to middle knuckle, index to little-finger knuckle), the same frame the Blender
    /// retarget used for the punches, so a fist grips a rim the way it grips a handle.
    /// </summary>
    [DefaultExecutionOrder(9000)]       // rework 3: after every other late pose (the fists rig's own scripts), so the grip is what is drawn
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
            public Transform[][] fingers;                         // index, middle, ring, little: three phalanges each, knuckle first
            public Transform[] tips;                              // each finger's tip (the last phalanx's end)
            // on the wheel (rework 3): where it holds the rim, in the wheel's own clock degrees; sliding along it
            public float home, hold, from, to, t, dur;
            public bool sliding;
            public float off;                                     // 0..1 how far it is off the wheel this frame (lever, key)
        }

        /// <summary>Each hand keeps within this many degrees of nine or three (rework 3). Past that it slides back along the
        /// rim; the bottom of its range (half past four, half past seven) stays inside the arms' reach.</summary>
        const float Band = 50f;
        /// <summary>How fast a hand slides back along the rim, degrees per second.</summary>
        const float SlideSpeed = 650f;

        Cockpit cockpit;
        Arm armR, armL;
        Renderer[] renderers;
        bool visible = true;
        float lastWheel, stillFor;

        /// <summary>Where each hand holds the rim now, as the driver sees it (clock degrees, 0 twelve, +90 three), for tests.</summary>
        public float ClockR => armR != null ? armR.hold + (cockpit ? cockpit.WheelAngle : 0f) : 0f;
        public float ClockL => armL != null ? armL.hold + (cockpit ? cockpit.WheelAngle : 0f) : 0f;
        /// <summary>0..1 how far a hand is off the wheel this frame (at the gear lever or the key), for tests.</summary>
        public float OffWheel(bool right) { var a = right ? armR : armL; return a != null ? a.off : 1f; }
        /// <summary>Each finger tip of a hand (index, middle, ring, little) as drawn, for tests.</summary>
        public Vector3[] Tips(bool right)
        {
            var a = right ? armR : armL;
            if (a == null || a.tips == null) return new Vector3[0];
            var p = new Vector3[a.tips.Length];
            for (int i = 0; i < p.Length; i++) p[i] = a.tips[i] ? a.tips[i].position : Vector3.zero;
            return p;
        }

        /// <summary>Largest gap between a hand and where it was sent this frame (metres), for tests.</summary>
        public float ReachError => Mathf.Max(armR != null ? armR.reachError : 0f, armL != null ? armL.reachError : 0f);
        public Vector3 HandR => armR != null ? armR.hand.position : Vector3.zero;
        public Vector3 HandL => armL != null ? armL.hand.position : Vector3.zero;
        /// <summary>Where the rim runs through each fist as drawn this frame (world), for tests.</summary>
        public Vector3 GripR => armR != null ? armR.hand.TransformPoint(armR.gripLocal) : Vector3.zero;
        public Vector3 GripL => armL != null ? armL.hand.TransformPoint(armL.gripLocal) : Vector3.zero;
        /// <summary>The upper arm, elbow and wrist of each arm as drawn (world), for tests.</summary>
        public void Joints(bool right, out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist)
        {
            var a = right ? armR : armL;
            shoulder = a != null ? a.up.position : Vector3.zero;
            elbow = a != null ? a.fore.position : Vector3.zero;
            wrist = a != null ? a.wristEnd.position : Vector3.zero;
        }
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
            // every grip the hands take on the rim must be in reach (at most 90% of full stretch): nine and three and
            // the ends of each hand's range. Checking only the rest grip left the hand 4 cm short at the bottom of the rim.
            float reach = (armR.a + armR.b) * 0.9f;
            float Worst()
            {
                float w = 0f;
                foreach (float c in new[] { 90f - Band, 90f, 90f + Band })
                {
                    cockpit.RimPoint(c, out var gr, out _, out _);
                    cockpit.RimPoint(-c, out var gl, out _, out _);
                    w = Mathf.Max(w, Vector3.Distance(armR.up.position, gr), Vector3.Distance(armL.up.position, gl));
                }
                return w;
            }
            for (int i = 0; i < 40 && Worst() > reach; i++) transform.position += fwd * 0.01f;
            armR.home = armR.hold = 90f;
            armL.home = armL.hold = -90f;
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
            // the rim runs through the fist: under the knuckles on the palm side by the tube's own radius plus the
            // fingers' thickness (rework 3: the tube is measured per car, 0.9-2.5 cm; it was a fixed 3 cm), a little back
            // towards the wrist
            Vector3 knuckles = (kIndex.position + kPinky.position) * 0.5f;
            Vector3 palm = Vector3.Cross(h.TransformDirection(arm.fwdLocal), h.TransformDirection(arm.acrossLocal)).normalized;
            if (thumb && Vector3.Dot(palm, thumb.position - knuckles) < 0f) palm = -palm;
            float tube = cockpit.rimTube > 0.005f ? cockpit.rimTube : 0.015f;
            arm.gripLocal = h.InverseTransformPoint(knuckles + palm * Mathf.Clamp(tube + 0.012f, 0.02f, 0.04f) - h.TransformDirection(arm.fwdLocal) * 0.012f);
            BindTwist(arm, s);
            // the fingers, knuckle to tip: index .005-.007, middle .009-.011, ring .013-.015, little .017-.019
            var fingers = new System.Collections.Generic.List<Transform[]>();
            var tips = new System.Collections.Generic.List<Transform>();
            foreach (int k in new[] { 5, 9, 13, 17 })
            {
                var p0 = Find(transform, $"Bone_{s}.{k:000}");
                var p1 = Find(transform, $"Bone_{s}.{k + 1:000}");
                var p2 = Find(transform, $"Bone_{s}.{k + 2:000}");
                var tip = Find(transform, $"Bone_{s}.{k + 2:000}_end");
                if (!p0 || !p1 || !p2 || p1.parent != p0 || p2.parent != p1) continue;
                fingers.Add(new[] { p0, p1, p2 });
                tips.Add(tip ? tip : p2);
            }
            if (fingers.Count == 4) { arm.fingers = fingers.ToArray(); arm.tips = tips.ToArray(); }
            else Debug.LogWarning($"[DriverArms] the {s} hand's finger bones were not found: the fingers keep the fist's pose");
            return arm;
        }

        /// <summary>What Wrap did to one phalanx this frame, for tests: how far its joint was from the tube's centre line,
        /// its length, where its end went, and how it was placed ('c' both ends on the circle; 't' along the tangent
        /// because the circle had no point at that distance, 'p' because the chord would have cut into the tube).</summary>
        struct WrapStep { public float d, L, end; public char how; }
        readonly WrapStep[][] wrapSeen = { new WrapStep[12], new WrapStep[12] };
        float wrapRho;

        /// <summary>The last frame's wrap of a hand's four fingers, phalanx by phalanx (centimetres), for tests.</summary>
        public string WrapReport(bool right)
        {
            var s = wrapSeen[right ? 0 : 1];
            var sb = new System.Text.StringBuilder($"circle {wrapRho * 100f:0.0} cm:");
            string[] names = { "index", "middle", "ring", "little" };
            for (int f = 0; f < 4; f++)
            {
                sb.Append(' ').Append(names[f]).Append(" [");
                for (int j = 0; j < 3; j++)
                {
                    var w = s[f * 3 + j];
                    sb.Append(j > 0 ? " | " : "").Append(w.how).Append($" joint {w.d * 100f:0.0} long {w.L * 100f:0.0} end {w.end * 100f:0.0}");
                }
                sb.Append(']');
            }
            return sb.ToString();
        }

        /// <summary>Closest distance from c to the segment a-b.</summary>
        static float SegmentDistance(Vector3 c, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-9f ? Mathf.Clamp01(Vector3.Dot(c - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(c, a + ab * t);
        }

        /// <summary>
        /// The fingers close round the rim's tube (rework 3, VEH009: "the hands don't hold the wheel"): each phalanx in
        /// turn, knuckle to tip, is turned about the knuckle line round the tube, the way the fist curls. The bones' line
        /// keeps to a circle of the tube's radius plus half a finger:
        ///   - if the phalanx can have both ends on that circle without its middle cutting into the tube, it does;
        ///   - otherwise (a phalanx longer than the circle's chord on a thin rim, or one whose chord would cut the tube)
        ///     it lies along the tangent from its joint to the clearance circle (the tube plus 4 mm): it rests on the tube.
        /// The tangent case replaces an aim at the nearest point of the circle, which from a joint already on the circle
        /// is the joint itself: a zero vector, so the phalanx kept the punching fist's pose (the 4x4's thin rim with the
        /// melee stream's new, more open fist: a finger tip 4.5 cm off the tube, merged suite 2026-12-01).
        /// </summary>
        void Wrap(Arm arm, Vector3 gripPoint, Vector3 rimDir)
        {
            if (arm.fingers == null) return;
            float tube = cockpit.rimTube > 0.005f ? cockpit.rimTube : 0.015f;
            float rho = tube + 0.009f;                 // the finger bones' line: the tube's surface plus half a finger
            float clear = tube + 0.004f;               // no bone nearer the tube's centre line than this (the glove's skin)
            wrapRho = rho;
            var seen = wrapSeen[arm.right ? 0 : 1];
            rimDir.Normalize();
            Vector3 fwdW = arm.hand.TransformDirection(arm.fwdLocal);
            for (int f = 0; f < arm.fingers.Length; f++)
            {
                var chain = arm.fingers[f];
                // the way this finger wraps: on from the knuckle the way the hand points (wrist to knuckles), round the far
                // side of the tube and back into the palm; the same sense for all three phalanges
                Vector3 K = chain[0].position;
                Vector3 e1k = K - (gripPoint + rimDir * Vector3.Dot(K - gripPoint, rimDir));
                float sense = Mathf.Sign(Vector3.Dot(fwdW, Vector3.Cross(rimDir, e1k)));
                if (sense == 0f) sense = 1f;
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = chain[j];
                    Vector3 J = bone.position;
                    Vector3 N = j < 2 ? chain[j + 1].position : arm.tips[f].position;
                    if (j == 2 && arm.tips[f] == bone) break;                 // no tip to aim
                    float L = Vector3.Distance(J, N);
                    if (L < 1e-4f) continue;
                    // in the plane across the tube through J: C the tube's centre, u from it to J
                    Vector3 C = gripPoint + rimDir * Vector3.Dot(J - gripPoint, rimDir);
                    Vector3 u = J - C;
                    float d = u.magnitude;
                    if (d < 1e-4f) continue;
                    Vector3 e1 = u / d, e2 = Vector3.Cross(rimDir, e1);
                    // both ends on the circle of radius rho (circle-circle), on the wrap's side, if the bone then stays clear
                    float x = (d * d + rho * rho - L * L) / (2f * d);
                    float y2 = rho * rho - x * x;
                    Vector3 want = J;
                    char how = 'x';
                    if (y2 >= 0f)
                    {
                        want = C + e1 * x + e2 * (sense * Mathf.Sqrt(y2));
                        how = SegmentDistance(C, J, want) >= clear ? 'c' : 'p';
                    }
                    if (how != 'c')
                    {
                        // resting on the tube: along the tangent from the joint to the clearance circle, round the wrap's
                        // way (from a joint on or inside it, straight round it). The rig's phalanges are long (index
                        // 5.2 / 3.0 / 4.0 cm) for a 1.3-1.6 cm tube: a tangent to the bones' own circle flung their ends
                        // 3.7-4.6 cm out (job rw3-g); touching the clearance circle they lie on the tube
                        float s = d > clear + 1e-4f ? clear / d : 1f;
                        Vector3 dir = -e1 * Mathf.Sqrt(Mathf.Max(0f, 1f - s * s)) + e2 * (sense * s);
                        want = J + dir * L;
                        how = how == 'p' ? 'p' : 't';
                    }
                    bone.rotation = Quaternion.FromToRotation(N - J, want - J) * bone.rotation;
                    Vector3 w0 = want - C;
                    seen[f * 3 + j] = new WrapStep { d = d, L = L, end = (w0 - rimDir * Vector3.Dot(w0, rimDir)).magnitude, how = how };
                }
            }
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

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);

            // ---- off the wheel this frame: the hand on the lever's side during a gear change, the outboard hand at the key
            var shiftArm = cockpit.rightHandDrive ? armL : armR;
            float st = (now - cockpit.ShiftStarted) / 0.45f;
            float shiftW = cockpit.knob && st >= 0f && st < 1f ? (st < 0.35f ? Smooth(st / 0.35f) : st > 0.7f ? Smooth((1f - st) / 0.3f) : 1f) : 0f;
            var keyArm = cockpit.rightHandDrive ? armR : armL;
            float seq = v ? v.StartSequence : -1f;
            float keyW = cockpit.key && seq >= 0f && seq < Cockpit.DoneAt
                ? (seq < Cockpit.SeatedAt ? 0f : seq < Cockpit.KeyAt ? Smooth((seq - Cockpit.SeatedAt) / (Cockpit.KeyAt - Cockpit.SeatedAt))
                   : seq < Cockpit.EngineAt + 0.05f ? 1f : Smooth(1f - (seq - Cockpit.EngineAt - 0.05f) / (Cockpit.DoneAt - Cockpit.EngineAt - 0.05f)))
                : 0f;
            float OffWheel(Arm a) => Mathf.Max(a == shiftArm ? shiftW : 0f, a == keyArm ? keyW : 0f);
            armR.off = OffWheel(armR); armL.off = OffWheel(armL);

            // ---- the wheel: nine and three, push-pull past the ends of each hand's range (rework 3)
            float W = cockpit.WheelAngle;
            stillFor = Mathf.Abs(W - lastWheel) / dt < 15f ? stillFor + dt : 0f;
            lastWheel = W;
            Shuffle(armR, armL, W, dt, OffWheel(armR) > 0.01f, OffWheel(armL) > 0.01f);
            Shuffle(armL, armR, W, dt, OffWheel(armL) > 0.01f, OffWheel(armR) > 0.01f);
            WheelTarget(armR, armR.hold, out var pR, out var rR, out var tanR);
            WheelTarget(armL, armL.hold, out var pL, out var rL, out var tanL);
            Vector3 gripR = pR, gripL = pL;

            // ---- a gear change: the hand on the lever's side (left in a right-hand-drive car)
            if (shiftW > 0f)
            {
                Vector3 across = car.right * (shiftArm.right ? 1f : -1f);
                Vector3 fwd = Vector3.Slerp(car.forward, -car.up, 0.35f);
                var q = Frame(shiftArm, fwd, across);
                if (shiftArm == armL) { pL = Vector3.Lerp(pL, cockpit.knob.position, shiftW); rL = Quaternion.Slerp(rL, q, shiftW); }
                else { pR = Vector3.Lerp(pR, cockpit.knob.position, shiftW); rR = Quaternion.Slerp(rR, q, shiftW); }
            }

            // ---- the key while starting: the outboard hand
            if (keyW > 0f)
            {
                Vector3 across = Quaternion.AngleAxis(-cockpit.KeyAngle, car.forward) * -car.up;
                var q = Frame(keyArm, car.forward, across);
                Vector3 at = cockpit.key.position - car.forward * 0.03f;
                if (keyArm == armR) { pR = Vector3.Lerp(pR, at, keyW); rR = Quaternion.Slerp(rR, q, keyW); }
                else { pL = Vector3.Lerp(pL, at, keyW); rL = Quaternion.Slerp(rL, q, keyW); }
            }

            Place(armR, pR, rR, car);
            Place(armL, pL, rL, car);
            // the fingers round the tube while the hand is on the wheel
            if (OffWheel(armR) < 0.5f) Wrap(armR, gripR, tanR);
            if (OffWheel(armL) < 0.5f) Wrap(armL, gripL, tanL);
        }

        /// <summary>
        /// One hand on the wheel this frame (rework 3). It holds the rim at a fixed place (it turns with the wheel) while
        /// that stays within Band degrees of its home (three for the right hand, nine for the left). Past that, if the
        /// other hand holds the rim, it slides back along the rim to the far end of its range (push-pull); if the other
        /// hand is moving or off the wheel, it stays at the end of its range and the rim slides through it. With the
        /// wheel still for a moment it slides back home. A hand off the wheel (lever, key) keeps its place.
        /// </summary>
        void Shuffle(Arm a, Arm other, float W, float dt, bool offWheel, bool otherOff)
        {
            float lo = a.home - Band, hi = a.home + Band;
            if (a.sliding)
            {
                a.t += dt / a.dur;
                float s = Smooth(a.t);
                a.hold = Mathf.Lerp(a.from, a.to, s) - W;
                if (a.t >= 1f) { a.sliding = false; a.hold = a.to - W; }
                return;
            }
            if (offWheel) return;
            float clock = a.hold + W;
            bool otherHolds = !other.sliding && !otherOff;
            if (clock > hi || clock < lo)
            {
                float edge = Mathf.Clamp(clock, lo, hi);
                if (otherHolds) StartSlide(a, edge, clock > hi ? lo + 10f : hi - 10f, W);
                else a.hold = edge - W;                                   // the rim slides through the fist
            }
            else if (stillFor > 0.35f && Mathf.Abs(clock - a.home) > 12f && otherHolds)
                StartSlide(a, clock, a.home, W);                           // back to nine and three
        }

        static void StartSlide(Arm a, float fromClock, float toClock, float W)
        {
            a.sliding = true;
            a.t = 0f;
            a.from = fromClock; a.to = toClock;
            a.dur = Mathf.Clamp(Mathf.Abs(toClock - fromClock) / SlideSpeed, 0.08f, 0.2f);
            a.hold = fromClock - W;
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>A hand on the rim: the rim runs through the fist along the knuckle line (index on the upper side for
        /// both hands), the knuckles point away from the driver and a little out. clock: the place on the rim in the
        /// wheel's own degrees.</summary>
        void WheelTarget(Arm arm, float clock, out Vector3 gripPoint, out Quaternion rot, out Vector3 tangent)
        {
            cockpit.RimPoint(clock, out gripPoint, out tangent, out var axis);
            Vector3 radial = (gripPoint - cockpit.RimCentre).normalized;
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
            // gripLocal is in the hand bone's own (scaled) space: the rig is imported scaled, so the offset to the wrist
            // takes the bone's scale (rework 3: without it every fist stood about 14 cm short of the rim, towards the
            // driver, since VEH005; the reach check measured only the wrist and read 0)
            Vector3 wrist = gripPoint - handRot * Vector3.Scale(arm.gripLocal, arm.hand.lossyScale);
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
