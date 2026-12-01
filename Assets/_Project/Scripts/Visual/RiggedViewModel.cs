using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// First-person arms and gun from an animated FBX (ART001/WPN003: Cransh's FPS packages, gloved arms with jacket
    /// sleeves). WeaponHandler still owns every gameplay timer; this only plays the matching clip, time-scaled to
    /// that timer: the draw to the equip raise, a shot per Fire() (restarted for automatics), the reload to the
    /// reload's real length (mastery, a fumble, a tactical reload are all in it), and idle, walk and run by speed.
    /// The weapon handler still moves the whole rig for sway, recoil, aiming and the wall push.
    /// </summary>
    [DisallowMultipleComponent]
    public class RiggedViewModel : MonoBehaviour
    {
        public Animator animator;
        [Tooltip("The rig's camera bone: it sits on the game camera; its animated wobble can shake the view")]
        public Transform headCam;
        public bool hasDraw, hasRun, hasReloadEmpty;
        [Tooltip("The rig has its own walk clip (the procedural walk bob is cut to 30% then); melee rigs have only an idle")]
        public bool hasWalk;
        [Tooltip("Clip lengths at speed 1, seconds")]
        public float drawLength, fireLength, reloadLength, reloadEmptyLength;
        [Tooltip("When the slide or pump starts to move in the fire clip, seconds at speed 1 (measured by the importer; 0: unknown)")]
        public float slideStart;
        [Tooltip("Slope of the line from the gun's top to its front sight against the measured bore, degrees (importer check: a gun pitched in the hands reads below zero)")]
        public float sightSlope;
        [Tooltip("How far the idle pose rolls the gun, degrees (importer measurement; guns in the same hands on the same clips read the same)")]
        public float holdCant;
        [Tooltip("Fists: the jab (left) and cross (right) clips' lengths and the moment each blow lands, seconds at speed 1")]
        public float punchLLength, punchRLength, punchLHit, punchRHit;
        [Tooltip("Props the reload clips bring in (a spare magazine, the shotgun's shell): parked away from the gun, near the camera, between reloads. Shown only while a reload plays; aiming moved the parked shell into view")]
        public Renderer[] reloadOnly = new Renderer[0];
        [Tooltip("How far the visible gun's own mirror plane is rolled about the bore from the bone's, degrees (importer check: over 3 the gun aims tilted; the revolver was 19)")]
        public float meshRoll;
        [Tooltip("Handguns aim along their sight line (rear sight top to front sight top): its pitch against the bore, degrees (0: aimed along the bore)")]
        public float sightToBore;
        [Tooltip("The rear sight's top as the gun carries it (handguns; long guns: the top of the receiver's middle), for the sight-picture test")]
        public Transform rearSightOnGun;
        [Tooltip("The front sight as the gun bone carries it (the clips move it). Aiming locks it onto the WeaponModel's rigid Sight, so the sights line up whatever the idle clip is doing")]
        public Transform sightOnGun;
        [Tooltip("Bones folded to nothing every frame (the left arm and hand with one-handed melee weapons: the swing turns the whole rig and lifted the parked left hand into view)")]
        public Transform[] foldAway = new Transform[0];
        [Tooltip("A revolver's crane (its local Z along the bore, at the crane's pivot): the reload swings it out to the left")]
        public Transform crane;
        [Tooltip("A revolver's cylinder (local Z on its axis): a chamber turns per shot")]
        public Transform cylinder;
        [Tooltip("The hand (the gun's body bone) in the rig root's space: recoil and reload turns happen about it, not the eye")]
        public Vector3 handPivot;
        [Header("Grip pose (importer measurement, WPN003)")]
        [Tooltip("The right wrist's bend from straight in the idle, degrees (the seventh playtest's 'hand held too upright' read 43 on the pistol)")]
        public float wristBend = -1f;
        [Tooltip("The right hand's knuckle line (index to little finger) against the bore, degrees: a raked grip reads 108-122, a hand standing square to the bore 90")]
        public float knuckleRake = -1f;
        [Tooltip("The right forearm runs off towards the lower right of the view from the wrist")]
        public bool forearmFromLowerRight;
        [Tooltip("The limits this weapon is held to (data per weapon, ViewmodelImporter's packs): rake range and the wrist bend allowed")]
        public Vector2 rakeRange = new Vector2(108f, 122f);
        public float wristLimit = 10f;
        [Tooltip("False when the right hand is never on screen (the AK's sits behind the eye): the grip rule is not checked")]
        public bool handInView = true;
        [Tooltip("Shell-by-shell reload clips (the pump): turn and load the first, one more shell, turn back; seconds at speed 1")]
        public float shellStartLength, shellLength, shellEndLength;
        [Header("Rework 2 (WPN006, WPN007)")]
        [Tooltip("A revolver's cylinder gap on the bore line (the flash leaks a fan of fire out to both sides there)")]
        public Transform cylinderGap;
        [Tooltip("A revolver's cartridges in the cylinder: hidden from the dump of the empties until the new rounds go in")]
        public Renderer rounds;
        [Tooltip("The shoulders stay where a body keeps them (in the view's space, below and behind the eye) at the hip, aimed and through every clip; each arm re-reaches its hand with the elbow placed to keep the wrist straight and the arm out of the lens (eighth playtest: the revolver's reload turned the whole arms across the camera)")]
        public bool bodyArms;
        public Vector3 bodyShoulderR = new Vector3(0.16f, -0.34f, 0.04f), bodyShoulderL = new Vector3(-0.16f, -0.34f, 0.04f);
        [Tooltip("How far out to its own side each elbow is wanted, metres in the view's space")]
        public float elbowOut = 0.05f;
        [Tooltip("Aimed, both hands slide this far down the grip (metres; handguns), so the slide and the top of the frame show over them")]
        public float aimHandsDown;
        [Header("Rework 3 (WPN010, WPN011)")]
        [Tooltip("At the hip, where the support (left) shoulder goes against the clip's, in the view's space (x out to its own side, y up, z ahead); zero keeps the clip's. The pump's package holds its left shoulder 28 cm ahead of the eye, so its upper arm and a bent elbow showed in the lower left of the view (ninth playtest: 'the arm bugs out while walking with the pump'). Only while the support hand is on its grip; aimed, the clip's shoulder as before")]
        public Vector3 hipSupportShoulder;
        /// <summary>How much of hipSupportShoulder is applied now (0..1: the support hand on its grip; tests).</summary>
        [System.NonSerialized] public float SupportWeight;
        Vector3 supportGrip;
        bool supportGripKnown;
        readonly Vector3[] handBase = new Vector3[2], handSet = new Vector3[2];
        readonly bool[] handWritten = new bool[2];
        public bool HasShellReload => shellLength > 0f;
        Quaternion craneRest = Quaternion.identity, cylinderRest = Quaternion.identity;

        /// <summary>0 at the hip, 1 aimed; WeaponHandler sets it every frame.</summary>
        [System.NonSerialized] public float aimWeight;
        WeaponModel weaponModel;
        ViewmodelLens lens;
        float lockK;

        /// <summary>Speed of the last shot's clip.</summary>
        public float FireSpeed { get; private set; } = 1f;
        /// <summary>Seconds from the last shot to its slide or pump moving (the pump's rack sound goes here).</summary>
        public float SlideDelay => slideStart / Mathf.Max(0.01f, FireSpeed);

        public static readonly int MoveId = Animator.StringToHash("Move");
        public static readonly int DrawSpeedId = Animator.StringToHash("DrawSpeed");
        public static readonly int FireSpeedId = Animator.StringToHash("FireSpeed");
        public static readonly int ReloadSpeedId = Animator.StringToHash("ReloadSpeed");
        public static readonly int PunchSpeedId = Animator.StringToHash("PunchSpeed");
        static readonly int PunchLHash = Animator.StringToHash("PunchL");
        static readonly int PunchRHash = Animator.StringToHash("PunchR");
        static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
        static readonly int DrawHash = Animator.StringToHash("Draw");
        static readonly int FireHash = Animator.StringToHash("Fire");
        static readonly int ReloadHash = Animator.StringToHash("Reload");
        static readonly int ReloadEmptyHash = Animator.StringToHash("ReloadEmpty");
        static readonly int ReloadStartHash = Animator.StringToHash("ReloadStart");
        static readonly int ReloadShellHash = Animator.StringToHash("ReloadShell");
        static readonly int ReloadEndHash = Animator.StringToHash("ReloadEnd");

        public int Shots { get; private set; }
        public int Punches { get; private set; }
        public int Reloads { get; private set; }
        /// <summary>What the rig is doing, for tests and the dev overlay.</summary>
        public string State
        {
            get => state;
            private set { state = value; stateFrame = Time.frameCount; }
        }
        string state = "Locomotion";
        int stateFrame;

        void Awake()
        {
            if (crane) craneRest = crane.localRotation;
            if (cylinder) cylinderRest = cylinder.localRotation;
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (animator)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // always on screen; batch tests render nothing
                animator.applyRootMotion = false;
            }
            FindArms();
        }

        // ------------------------------------------------------------------ aimed arms
        // Aiming moves the whole rig so the sights reach the eye, shoulders included. With the re-held handguns (the
        // arm reaching out with a straight wrist, the elbow ahead of the shoulder) the right upper arm then hung in front
        // of the lens and filled the aimed view (2026-11-30). A body keeps its shoulders where they are and raises the
        // gun with the arms: aimed, each shoulder is put back where it sat at the hip (in the camera's space) and the
        // arm re-reaches the hand on the gun (two bones, the elbow kept on its animated side).
        readonly Transform[] collar = new Transform[2], upperArm = new Transform[2], foreArm = new Transform[2], handBone = new Transform[2], armEnd = new Transform[2];
        readonly float[] lenUpper = new float[2], lenFore = new float[2];
        readonly Vector3[] shoulderAtHip = new Vector3[2], collarBase = new Vector3[2], collarSet = new Vector3[2];
        readonly bool[] collarWritten = new bool[2];
        bool armsFound, hipKnown;
        float aimArms;
        [Tooltip("Aimed, where each shoulder goes against its place at the hip, in the view's space (x out to its own side, y up, z ahead). The packages' shoulders sit 5 cm under the eye; a body's are about 20 cm lower, so the arms rise to the gun from below the line of sight")]
        public Vector3 aimShoulder = new Vector3(-0.02f, -0.13f, 0.05f);

        /// <summary>How far the aimed arms are being re-reached (0..1, tests).</summary>
        public float AimArms => aimArms;

        /// <summary>Finds the arm bones if Awake hasn't run (the editor's photo probe).</summary>
        public void EnsureArms() { if (!armsFound) FindArms(); }

        /// <summary>The arms in the view's space (shoulder, elbow, hand of each side), for logs.</summary>
        public string ArmsReport(Transform view)
        {
            if (!armsFound || !view) return "arms not found";
            var sb = new System.Text.StringBuilder();
            for (int s = 0; s < 2; s++)
            {
                Vector3 a = view.InverseTransformPoint(upperArm[s].position), e = view.InverseTransformPoint(foreArm[s].position), h = view.InverseTransformPoint(handBone[s].position);
                float gap = Vector3.Distance(armEnd[s].position, handBone[s].position);
                sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}: shoulder ({1:0.00},{2:0.00},{3:0.00}) elbow ({4:0.00},{5:0.00},{6:0.00}) hand ({7:0.00},{8:0.00},{9:0.00}) gap {10:0.000}; ",
                    s == 0 ? "R" : "L", a.x, a.y, a.z, e.x, e.y, e.z, h.x, h.y, h.z, gap));
            }
            return sb.ToString();
        }

        void FindArms()
        {
            var root = animator ? animator.transform : transform;
            Transform Find(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var f = Find(c, n); if (f) return f; } return null; }
            armsFound = true;
            for (int s = 0; s < 2; s++)
            {
                string side = s == 0 ? "R" : "L";
                collar[s] = Find(root, $"Arm_{side}");
                upperArm[s] = Find(root, $"UpArm_{side}");
                foreArm[s] = Find(root, $"Forearm_{side}");
                handBone[s] = Find(root, $"Hand_{side}");
                armEnd[s] = Find(root, $"BoneTwist_01.{side}_end");
                if (!armEnd[s]) armEnd[s] = Find(root, $"BoneTwist_01.{side}");
                if (!collar[s] || !upperArm[s] || !foreArm[s] || !handBone[s] || !armEnd[s]) { armsFound = false; return; }
                // measured without the viewmodel lens's stretch across the view: found while it was on (a new viewmodel
                // starts under last frame's scale), the arms read up to 23% long, the solve thought a hand in reach that
                // wasn't, and the sleeve ended 7-10 cm short of the glove in the reloads (vt3, vt4)
                var lensT = GetComponentInParent<ViewmodelLens>();
                Vector3 P(Transform t) => lensT ? lensT.transform.InverseTransformPoint(t.position) : t.position;
                lenUpper[s] = Vector3.Distance(P(upperArm[s]), P(foreArm[s]));
                lenFore[s] = Vector3.Distance(P(foreArm[s]), P(armEnd[s]));
                if (lenUpper[s] < 1e-4f || lenFore[s] < 1e-4f) armsFound = false;
            }
            // the straight-wrist direction of each forearm in its hand's frame, from the arms mesh's bind pose (the
            // importer's grip-rule measurement uses the same)
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.sharedMesh) continue;
                var bones = smr.bones;
                var bp = smr.sharedMesh.bindposes;
                for (int s = 0; s < 2; s++)
                {
                    int ih = System.Array.IndexOf(bones, handBone[s]), ifo = System.Array.IndexOf(bones, foreArm[s]);
                    if (ih < 0 || ifo < 0 || ih >= bp.Length || ifo >= bp.Length) continue;
                    Vector3 handBind = bp[ih].inverse.GetColumn(3), foreBind = bp[ifo].inverse.GetColumn(3);
                    neutralLocal[s] = bp[ih].MultiplyVector((handBind - foreBind).normalized).normalized;
                }
            }
        }

        // ------------------------------------------------------------------ body-anchored arms (rework 2)
        readonly Vector3[] neutralLocal = new Vector3[2];
        readonly float[] elbowAngle = new float[2];
        readonly bool[] elbowKnown = new bool[2];
        /// <summary>Each wrist's bend from straight after the last solve, degrees (R, L; tests and the probe).</summary>
        public readonly float[] WristNow = new float[2];

        Transform ViewOf() => transform.parent ? transform.parent.parent : null;

        // where each shoulder may sit round its body place (it is never on screen): the solve picks the spot that lets the
        // wrist straighten best (master plan X10: wrist 10 degrees or less on every pistol-grip weapon)
        static readonly float[] ShoulderX = { -0.04f, 0f, 0.04f }, ShoulderY = { -0.06f, -0.03f, 0f, 0.03f }, ShoulderZ = { -0.06f, -0.02f, 0.02f, 0.06f };
        readonly Vector3[] shoulderOff = new Vector3[2];
        readonly bool[] shoulderKnown = new bool[2];

        /// <summary>Puts both shoulders on the body and re-reaches the hands (every frame after the Animator; the
        /// editor photo probe calls it with its own camera).</summary>
        public void SolveBody(Transform view)
        {
            if (!armsFound || !view) return;
            for (int s = 0; s < 2; s++)
                if (collarWritten[s] && collar[s].localPosition == collarSet[s]) collar[s].localPosition = collarBase[s];
            var cam = view.GetComponent<Camera>();
            float tanV = Mathf.Tan((cam ? cam.fieldOfView : 68f) * 0.5f * Mathf.Deg2Rad), tanH = tanV * (cam ? cam.aspect : 16f / 9f);
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? 1f : -1f;
                Vector3 basePlace = s == 0 ? bodyShoulderR : bodyShoulderL;
                // all in the view's space (pure arithmetic: about a thousand trials a frame cost tens of microseconds)
                Vector3 W = view.InverseTransformPoint(handBone[s].position);
                Vector3 neutral = neutralLocal[s].sqrMagnitude > 0.5f ? view.InverseTransformDirection(handBone[s].rotation * neutralLocal[s]) : Vector3.forward;
                // the shoulder's spot: a coarse elbow search at each, the change from last frame costed (no jumps)
                float best = float.MaxValue;
                Vector3 bestOff = shoulderOff[s];
                foreach (float ox in ShoulderX)
                    foreach (float oy in ShoulderY)
                        foreach (float oz in ShoulderZ)
                        {
                            var off = new Vector3(ox * side, oy, oz);
                            float c = ArmCost(s, basePlace + off, W, neutral, tanH, tanV, 15f, out _, out _);
                            if (shoulderKnown[s]) c += (off - shoulderOff[s]).magnitude * 120f;
                            if (c < best) { best = c; bestOff = off; }
                        }
                shoulderOff[s] = bestOff;
                shoulderKnown[s] = true;
                collarBase[s] = collar[s].localPosition;
                // a hand out of the arm's reach (the support hand at the belt for a magazine, the gun coming up from the
                // holster): the shoulder follows it, as the body leans into a reach, so the sleeve never ends short of the
                // glove (vt3: 6-9 cm gaps in the reloads and the machine pistol's draw)
                Vector3 place = basePlace + bestOff;
                float reach = (lenUpper[s] + lenFore[s]) * 0.97f, far = Vector3.Distance(place, W);
                if (far > reach) place += (W - place).normalized * (far - reach);
                // and a hand closer than the folded arm reaches (the support hand at the belt, 6 cm from the body's
                // shoulder in the pistol's tactical reload: the sleeve ended 7-10 cm short of the glove, vt6): the
                // shoulder backs off from it to the folded length
                float fold = Mathf.Abs(lenUpper[s] - lenFore[s]) + 0.04f;
                if (far < fold)
                {
                    Vector3 away = place - W;
                    if (away.sqrMagnitude < 1e-6f) away = Vector3.up;
                    place = W + away.normalized * fold;
                }
                Vector3 want = view.TransformPoint(place);
                collar[s].position += want - upperArm[s].position;
                collarSet[s] = collar[s].localPosition;
                collarWritten[s] = true;
                SolveArm(s, view, neutral, tanH, tanV);
            }
        }

        /// <summary>The best elbow cost for a shoulder at S (view space; elbow angles every step degrees).</summary>
        float ArmCost(int s, Vector3 S, Vector3 W, Vector3 neutral, float tanH, float tanV, float step, out float phi, out float bend)
        {
            phi = 0f; bend = 0f;
            float best = float.MaxValue;
            ElbowCircle(s, S, W, out var c, out var e1, out var e2, out float r, out var end);
            for (float p = 0f; p < 360f; p += step)
            {
                float cst = ElbowCost(s, S, W, c, e1, e2, r, end, neutral, tanH, tanV, p, out float bd);
                if (cst < best) { best = cst; phi = p; bend = bd; }
            }
            return best;
        }

        /// <summary>The circle the elbow can lie on for a shoulder at S and a hand at W (view space).</summary>
        void ElbowCircle(int s, Vector3 S, Vector3 W, out Vector3 c, out Vector3 e1, out Vector3 e2, out float r, out Vector3 end)
        {
            float a = lenUpper[s], b = lenFore[s];
            Vector3 d = W - S;
            float dist = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + 1e-3f, (a + b) * 0.999f);
            Vector3 u = d.normalized;
            float x = (a * a - b * b + dist * dist) / (2f * dist);
            r = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            c = S + u * x;
            e1 = Vector3.ProjectOnPlane(Vector3.down, u);
            if (e1.sqrMagnitude < 1e-8f) e1 = Vector3.ProjectOnPlane(Vector3.forward, u);
            e1.Normalize();
            e2 = Vector3.Cross(u, e1);
            end = S + u * dist;
        }

        float ElbowCost(int s, Vector3 S, Vector3 W, Vector3 c, Vector3 e1, Vector3 e2, float r, Vector3 end, Vector3 neutral, float tanH, float tanV, float phi, out float bend)
        {
            float side = s == 0 ? 1f : -1f;
            float t = phi * Mathf.Deg2Rad;
            Vector3 E = c + (e1 * Mathf.Cos(t) + e2 * Mathf.Sin(t)) * r;
            bend = Vector3.Angle(end - E, neutral);
            // aimed, a straight wrist puts the forearm on the line from the eye to the hand (the eye relief is a third of a
            // real shooter's): seen end-on, the sleeve rose as a dome over the hands and hid the gun up to its sights
            // (vt3 photos, every handgun). The forearm drops away from that line instead, the wrist allowed to cock
            // (hidden in the cuff), and the hands show under the gun.
            float aim = Mathf.Clamp01(aimWeight);
            float cost = bend * (1f - 0.6f * aim) + Mathf.Max(0f, bend - Mathf.Lerp(10f, 45f, aim)) * 3f;   // past 10 degrees a bend reads as crooked
            if (aim > 0f && end.sqrMagnitude > 1e-6f)
            {
                float away = Vector3.Angle(E - end, -end);
                if (away < 70f) cost += aim * (70f - away) * 3f;
            }
            float rise = E.y - (S.y + 0.03f);
            if (rise > 0f) cost += rise * 500f;                              // an elbow above the shoulder
            // elbows out to their own side: the forearms come up from the bottom corners, not as one sleeve up the middle
            float outBy = elbowOut - E.x * side;
            if (outBy > 0f) cost += outBy * 150f;
            cost += LensCost(E, tanH, tanV) + LensCost((E + end) * 0.5f, tanH, tanV);
            cost += (end - W).magnitude * 2000f;                             // an arm short of its hand: a gap at the wrist
            if (elbowKnown[s]) cost += 0.35f * Mathf.Abs(Mathf.DeltaAngle(phi, elbowAngle[s]));
            return cost;
        }

        static float LensCost(Vector3 p, float tanH, float tanV)
        {
            // a part of the arm close in front of the eye: the inside of the sleeve fills the view (eighth playtest)
            if (p.magnitude < 0.15f) return 200f;
            if (p.z <= 0f) return 0f;
            bool inside = Mathf.Abs(p.x) < p.z * tanH * 1.1f && Mathf.Abs(p.y) < p.z * tanV * 1.1f;
            if (!inside) return 0f;
            return 80f * (1f - Mathf.Clamp01(p.z / 0.45f));
        }

        /// <summary>
        /// Two-bone reach from the body's shoulder to the hand the clip placed. The elbow goes round the circle it can
        /// lie on to where the forearm lines up best with the hand (a straight wrist), kept low, out of the lens, and
        /// near where it was last frame (an arm solved frame by frame flipped between two answers once, 2026-11-30).
        /// </summary>
        void SolveArm(int s, Transform view, Vector3 neutral, float tanH, float tanV)
        {
            Vector3 S = view.InverseTransformPoint(upperArm[s].position), W = view.InverseTransformPoint(handBone[s].position);
            ElbowCircle(s, S, W, out var c, out var e1, out var e2, out float r, out var end);
            float best = float.MaxValue, bestPhi = 0f, bestBend = 0f;
            for (int k = 0; k < 72; k++)
            {
                float cst = ElbowCost(s, S, W, c, e1, e2, r, end, neutral, tanH, tanV, k * 5f, out float bd);
                if (cst < best) { best = cst; bestPhi = k * 5f; bestBend = bd; }
            }
            float coarse = bestPhi;
            for (int k = -5; k <= 5; k++)
            {
                float cst = ElbowCost(s, S, W, c, e1, e2, r, end, neutral, tanH, tanV, coarse + k, out float bd);
                if (cst < best) { best = cst; bestPhi = coarse + k; bestBend = bd; }
            }
            elbowAngle[s] = bestPhi;
            elbowKnown[s] = true;
            WristNow[s] = bestBend;
            float tt = bestPhi * Mathf.Deg2Rad;
            Vector3 elbow = view.TransformPoint(c + (e1 * Mathf.Cos(tt) + e2 * Mathf.Sin(tt)) * r);
            AimChild(upperArm[s], foreArm[s].position, elbow);
            AimChild(foreArm[s], armEnd[s].position, view.TransformPoint(end));
        }

        /// <summary>How far the arm's end is from its hand, metres (0 when the arm reaches it; the glove floats off the
        /// sleeve otherwise).</summary>
        public float ArmGap(int s) => armsFound ? Vector3.Distance(armEnd[s].position, handBone[s].position) : 0f;

        /// <summary>An arm's bones (side 0 right, 1 left; k 0 collar, 1 upper arm, 2 forearm (its head is the elbow), 3 hand,
        /// 4 the forearm's end), null if the rig has no arms; tests.</summary>
        public Transform ArmBone(int s, int k)
        {
            if (!armsFound) return null;
            switch (k) { case 0: return collar[s]; case 1: return upperArm[s]; case 2: return foreArm[s]; case 3: return handBone[s]; default: return armEnd[s]; }
        }

        /// <summary>Every arm and hand joint in the view's space (shoulder, elbow, twist bones, wrist, finger bones),
        /// for the test that no part of the arms ever crosses the camera's near plane or fills the view.</summary>
        public void ArmJoints(Transform view, List<Vector3> into)
        {
            into.Clear();
            if (!armsFound || !view) return;
            for (int s = 0; s < 2; s++)
            {
                Walk(upperArm[s], view, into);
                Walk(handBone[s], view, into);
                // the middles of the upper arm and the forearm (a bone can pass the lens between its two joints)
                into.Add(view.InverseTransformPoint((upperArm[s].position + foreArm[s].position) * 0.5f));
                into.Add(view.InverseTransformPoint((foreArm[s].position + armEnd[s].position) * 0.5f));
            }
        }

        static void Walk(Transform t, Transform view, List<Vector3> into)
        {
            into.Add(view.InverseTransformPoint(t.position));
            foreach (Transform ch in t) Walk(ch, view, into);
        }

        void ReachAimed()
        {
            if (!armsFound || foldAway.Length > 0) return;                    // melee rigs fold the left arm and never aim
            var view = transform.parent ? transform.parent.parent : null;
            if (!view) return;
            for (int s = 0; s < 2; s++)
                // the Animator keys the collar's place every frame; if it didn't this frame, take ours back off first
                if (collarWritten[s] && collar[s].localPosition == collarSet[s]) collar[s].localPosition = collarBase[s];
            aimArms = Mathf.MoveTowards(aimArms, aimWeight, Time.deltaTime * 6f);
            UpdateSupportWeight(view);
            if (aimArms < 0.01f)
            {
                CaptureHip(view); collarWritten[0] = collarWritten[1] = false; CloseGaps(view);
                if (SupportWeight > 0f) SupportAt(view, view.InverseTransformPoint(upperArm[1].position) + SupportShift(), SupportWeight);
                return;
            }
            ReachAt(view, aimArms);
        }

        // ------------------------------------------------------------------ the support shoulder at the hip (rework 3)
        /// <summary>The support hand's weight: 1 while it holds its grip (the pump's fore-end, through its stroke), fading
        /// to 0 as it leaves for a shell or the loading gate, so the reload keeps the clip's arm.</summary>
        void UpdateSupportWeight(Transform view)
        {
            SupportWeight = 0f;
            if (hipSupportShoulder.sqrMagnitude < 1e-8f || !sightOnGun) return;
            // the grip: where the support hand sits on the gun in the idle (the first frame at the hip with no clip but
            // walking and idling)
            if (!supportGripKnown)
            {
                if (State != "Locomotion" || aimWeight > 0.01f) return;
                supportGrip = sightOnGun.InverseTransformPoint(handBone[1].position);
                supportGripKnown = true;
            }
            float d = view.InverseTransformVector(handBone[1].position - sightOnGun.TransformPoint(supportGrip)).magnitude;
            // (the pump's stroke takes the hand 8.5 cm back along the bore: still on its grip)
            SupportWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.16f, d));
        }

        Vector3 SupportShift() => new Vector3(-hipSupportShoulder.x, hipSupportShoulder.y, hipSupportShoulder.z) * SupportWeight;

        /// <summary>Puts the support (left) shoulder at a view-space place and re-reaches its hand, the elbow drawn down by
        /// "down" (0..1) so the upper arm stays under the view and the forearm rises into it from the bottom edge.</summary>
        void SupportAt(Transform view, Vector3 shoulderView, float down)
        {
            const int s = 1;
            if (!collarWritten[s]) collarBase[s] = collar[s].localPosition;
            Vector3 W = view.InverseTransformPoint(handBone[s].position);
            // a hand beyond the arm's reach pulls the shoulder after it (no gap at the cuff)
            float reach = (lenUpper[s] + lenFore[s]) * 0.97f, far = Vector3.Distance(shoulderView, W);
            if (far > reach) shoulderView += (W - shoulderView).normalized * (far - reach);
            collar[s].position += view.TransformPoint(shoulderView) - upperArm[s].position;
            collarSet[s] = collar[s].localPosition;
            collarWritten[s] = true;
            Reach(s, view, down);
        }

        /// <summary>
        /// Aimed, the hands slide down the grip (down and a little back, along its rake). Seen from behind the gun at
        /// this eye relief, a high grip put the back of the hands right under the slide and hid the frame ("when I aim,
        /// my hand covers half the gun"; round 2). The arms then re-reach the hands.
        /// </summary>
        public void HandsDown(Transform view)
        {
            if (!armsFound) return;
            for (int s = 0; s < 2; s++)
            {
                // the Animator keys the hands every frame; if it didn't this frame, take our slide back off first
                if (handWritten[s] && handBone[s].localPosition == handSet[s]) handBone[s].localPosition = handBase[s];
                handWritten[s] = false;
                float k = aimHandsDown * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(aimWeight));
                if (k <= 1e-4f || !view) continue;
                handBase[s] = handBone[s].localPosition;
                handBone[s].position += view.TransformDirection(new Vector3(0f, -0.94f, -0.34f)) * k;
                handSet[s] = handBone[s].localPosition;
                handWritten[s] = true;
            }
        }

        /// <summary>A clip whose hand goes past the arm's reach (the rifle's support hand at the magazine pouch, vt3: 9 cm)
        /// leaves the glove floating off the sleeve: the shoulder follows the hand by the shortfall and the arm re-reaches.</summary>
        void CloseGaps(Transform view)
        {
            for (int s = 0; s < 2; s++)
            {
                if (ArmGap(s) <= 0.01f) continue;
                float reach = (lenUpper[s] + lenFore[s]) * 0.97f, far = Vector3.Distance(upperArm[s].position, handBone[s].position);
                collarBase[s] = collar[s].localPosition;
                if (far > reach) collar[s].position += (handBone[s].position - upperArm[s].position).normalized * (far - reach);
                collarSet[s] = collar[s].localPosition;
                collarWritten[s] = true;
                Reach(s, view);
            }
        }

        /// <summary>Remembers where the shoulders sit at the hip, in the view's space (the editor photo probe calls it too).</summary>
        public void CaptureHip(Transform view)
        {
            if (!armsFound || !view) return;
            for (int s = 0; s < 2; s++) shoulderAtHip[s] = view.InverseTransformPoint(upperArm[s].position);
            hipKnown = true;
        }

        /// <summary>Puts the shoulders back towards their hip places by k (0..1) and re-reaches the hands.</summary>
        public void ReachAt(Transform view, float k)
        {
            if (!armsFound || !hipKnown || !view) return;
            for (int s = 0; s < 2; s++)
            {
                Vector3 shoulderCam = view.InverseTransformPoint(upperArm[s].position);
                Vector3 aimed = shoulderAtHip[s] + new Vector3(s == 0 ? aimShoulder.x : -aimShoulder.x, aimShoulder.y, aimShoulder.z);
                collarBase[s] = collar[s].localPosition;
                collarWritten[s] = true;
                // the support shoulder starts from its hip place (rework 3), so raising the gun has no jump
                if (s == 1 && SupportWeight > 0f)
                {
                    SupportAt(view, Vector3.Lerp(shoulderCam + SupportShift(), aimed, k), SupportWeight * (1f - k));
                    continue;
                }
                Vector3 want = view.TransformPoint(Vector3.Lerp(shoulderCam, aimed, k));
                collar[s].position += want - upperArm[s].position;
                collarSet[s] = collar[s].localPosition;
                collarWritten[s] = true;
                Reach(s, view);
            }
        }

        /// <summary>Two-bone reach: the upper arm and forearm turn so the arm ends on the hand; the elbow stays on the
        /// side of the shoulder-to-hand line the clip put it on (drawn straight down by "down", 0..1: the support arm at
        /// the hip).</summary>
        void Reach(int s, Transform view, float down = 0f)
        {
            Vector3 S = upperArm[s].position, W = handBone[s].position, E0 = foreArm[s].position;
            float a = lenUpper[s], b = lenFore[s];
            Vector3 d = W - S;
            float dist = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + 1e-3f, (a + b) * 0.999f);
            Vector3 u = d.normalized;
            float x = (a * a - b * b + dist * dist) / (2f * dist);
            float r = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            Vector3 c = S + u * x;
            // the clip's elbow side, drawn down and out (aimed, the rig's shift had lifted the elbows towards the view)
            Vector3 clipSide = Vector3.ProjectOnPlane(E0 - c, u), downOut = Vector3.ProjectOnPlane(-view.up + (s == 0 ? view.right : -view.right) * 0.5f, u);
            Vector3 side = (clipSide.sqrMagnitude > 1e-8f ? clipSide.normalized : Vector3.zero) + (downOut.sqrMagnitude > 1e-8f ? downOut.normalized : Vector3.zero);
            if (side.sqrMagnitude < 1e-8f) side = Vector3.ProjectOnPlane(-view.up, u);
            if (down > 0f)
            {
                Vector3 dn = Vector3.ProjectOnPlane(-view.up + (s == 0 ? view.right : -view.right) * 0.3f, u);
                if (dn.sqrMagnitude > 1e-8f) side = Vector3.Lerp(side.normalized, dn.normalized, Mathf.Clamp01(down));
            }
            Vector3 E = c + side.normalized * r;
            AimChild(upperArm[s], foreArm[s].position, E);
            AimChild(foreArm[s], armEnd[s].position, S + u * dist);
        }

        static void AimChild(Transform bone, Vector3 childNow, Vector3 target)
        {
            Vector3 from = childNow - bone.position, to = target - bone.position;
            if (from.sqrMagnitude < 1e-10f || to.sqrMagnitude < 1e-10f) return;
            bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation;
        }

        /// <summary>The raise when the weapon comes out, played over the handler's equip time.</summary>
        public void Draw(float duration)
        {
            if (!animator) return;
            if (!hasDraw) { animator.Play(LocomotionHash, 0, 0f); State = "Locomotion"; return; }
            animator.SetFloat(DrawSpeedId, drawLength / Mathf.Max(0.05f, duration));
            animator.Play(DrawHash, 0, 0f);
            State = "Draw";
        }

        /// <summary>One shot. Automatics restart the kick every round; a pump or a pistol plays it through before the next.</summary>
        public void Fire(float fireInterval, bool automatic)
        {
            if (!animator) return;
            float speed = automatic ? 1f : Mathf.Max(1f, fireLength / Mathf.Max(0.05f, fireInterval * 0.95f));
            animator.SetFloat(FireSpeedId, speed);
            FireSpeed = speed;
            animator.Play(FireHash, 0, 0f);
            Shots++;
            State = "Fire";
        }

        /// <summary>
        /// A punch: the left jab or the right cross, sped up so the clip's blow lands when the game's hit does
        /// (WeaponHandler's swing timer decides the damage; the clip only has to agree with it).
        /// </summary>
        public void Punch(bool left, float duration, float hitFraction)
        {
            if (!animator) return;
            float len = left ? punchLLength : punchRLength, hit = left ? punchLHit : punchRHit;
            if (len <= 0f) return;
            float gameHit = Mathf.Max(0.05f, duration * hitFraction);
            float speed = hit > 0.02f ? hit / gameHit : len / Mathf.Max(0.05f, duration);
            animator.SetFloat(PunchSpeedId, speed);
            animator.Play(left ? PunchLHash : PunchRHash, 0, 0f);
            Punches++;
            State = left ? "PunchL" : "PunchR";
        }

        /// <summary>Reload clip over the reload's real length; from empty it plays the full one (the bolt or slide).</summary>
        public void Reload(bool fromEmpty, float duration)
        {
            if (!animator) return;
            bool full = fromEmpty && hasReloadEmpty;
            float len = full ? reloadEmptyLength : reloadLength;
            animator.SetFloat(ReloadSpeedId, len / Mathf.Max(0.1f, duration));
            animator.CrossFadeInFixedTime(full ? ReloadEmptyHash : ReloadHash, 0.08f, 0, 0f);
            Reloads++;
            State = full ? "ReloadEmpty" : "Reload";
        }

        /// <summary>Back to walking and idling (the reload finished, was cancelled or interrupted).</summary>
        public void EndReload()
        {
            if (!animator) return;
            // only a reload ends here: WeaponHandler calls this every frame no reload runs, and it used to reset a punch
            // or a shot to "Locomotion" on the frame it started (2026-11-29)
            if (State == "Reload" || State == "ReloadEmpty")
            {
                animator.CrossFadeInFixedTime(LocomotionHash, 0.15f, 0);
                State = "Locomotion";
            }
            else if (State == "ReloadStart" || State == "ReloadShell")
            {
                // the last shell is in (or a shot cut the loading short): the gun turns back, a little quicker than the take
                animator.SetFloat(ReloadSpeedId, 1.5f);
                animator.CrossFadeInFixedTime(ReloadEndHash, 0.1f, 0, 0f);
                State = "ReloadEnd";
            }
        }

        /// <summary>
        /// Shell by shell (the pump): the gun turns and the first shell goes in over firstShell seconds (the game's lead
        /// and its first shell), then each further shell plays one loading cycle over the game's time for it, so the
        /// hands push in exactly as many shells as the gun takes, at its pace. The take is cut where the hand comes back
        /// for the next shell, which goes in at 89% of each cycle, just before the game counts it.
        /// </summary>
        public void ShellsStart(float firstShell)
        {
            if (!animator || !HasShellReload) return;
            animator.SetFloat(ReloadSpeedId, shellStartLength / Mathf.Max(0.1f, firstShell));
            animator.CrossFadeInFixedTime(ReloadStartHash, 0.08f, 0, 0f);
            Reloads++;
            State = "ReloadStart";
            ShellsLoaded = 0;
        }

        /// <summary>One more shell, over this many seconds.</summary>
        public void ShellNext(float seconds)
        {
            if (!animator || !HasShellReload) return;
            animator.SetFloat(ReloadSpeedId, shellLength / Mathf.Max(0.1f, seconds));
            animator.Play(ReloadShellHash, 0, 0f);
            ShellsLoaded++;
            State = "ReloadShell";
        }

        /// <summary>Loading cycles started after the first shell (tests).</summary>
        public int ShellsLoaded { get; private set; }

        /// <summary>A revolver's crane swung out (0 shut, 1 fully out: 85 degrees to the left) and the cylinder's turn.</summary>
        public void PoseCylinder(float swing, float chamberDegrees)
        {
            if (crane) crane.localRotation = craneRest * Quaternion.AngleAxis(85f * swing, Vector3.forward);
            if (cylinder) cylinder.localRotation = cylinderRest * Quaternion.AngleAxis(-chamberDegrees, Vector3.forward);
        }

        /// <summary>How far the crane is swung out now, degrees (tests).</summary>
        public float CraneAngle => crane ? Quaternion.Angle(craneRest, crane.localRotation) : 0f;

        void LateUpdate()
        {
            bool show = State == "Reload" || State == "ReloadEmpty" || State == "ReloadStart" || State == "ReloadShell";
            foreach (var r in reloadOnly) if (r && r.enabled != show) r.enabled = show;
            foreach (var b in foldAway) if (b) b.localScale = Vector3.zero;    // after the Animator, which may key scale
            // the viewmodel lens's scale comes off while the arms are solved, and goes back on last in the frame
            if (!lens) lens = GetComponentInParent<ViewmodelLens>();
            if (lens) lens.Neutral();
            AimLock();
            HandsDown(ViewOf());
            // after the rig is placed for the frame
            if (bodyArms && foldAway.Length == 0) SolveBody(ViewOf());
            else ReachAimed();
        }

        /// <summary>Shows or hides a revolver's cartridges (the reload dumps the empties and loads new ones).</summary>
        public void ShowRounds(bool show)
        {
            if (rounds && rounds.enabled != show) rounds.enabled = show;
        }

        /// <summary>
        /// Aimed, the gun the clip is moving is put back on the pose the aim was measured in: the rig's root takes the
        /// difference between the front sight on the gun bone and the rigid Sight. The idle clip had drifted the
        /// Desert Eagle 7 mm sideways and a degree off, so its front post stood beside the rear notch (sixth playtest).
        /// A shot's clip shows through at 40%: the kick is the gun moving in the hand, but aimed it hid the target.
        /// Computed in the root's own space each frame, so it never builds up; the handler poses the parent.
        /// </summary>
        void AimLock()
        {
            if (!sightOnGun) return;
            if (!weaponModel) weaponModel = GetComponent<WeaponModel>();
            if (!weaponModel || !weaponModel.sight) return;
            var t = transform;
            float target = aimWeight * (State == "Fire" ? 0.6f : 1f);
            lockK = Mathf.MoveTowards(lockK, target, Time.deltaTime * 8f);
            if (lockK <= 0.001f)
            {
                if (t.localPosition != Vector3.zero || t.localRotation != Quaternion.identity) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; }
                return;
            }
            Quaternion inv = Quaternion.Inverse(t.rotation);
            Quaternion rRest = inv * weaponModel.sight.rotation, rGun = inv * sightOnGun.rotation;
            Vector3 pRest = t.InverseTransformPoint(weaponModel.sight.position), pGun = t.InverseTransformPoint(sightOnGun.position);
            Quaternion q = rRest * Quaternion.Inverse(rGun);
            t.localRotation = Quaternion.Slerp(Quaternion.identity, q, lockK);
            t.localPosition = (pRest - q * pGun) * lockK;
        }

        /// <summary>0 idle, 1 walk, 2 run (damped).</summary>
        public void SetMove(float move, float dt)
        {
            if (!animator) return;
            animator.SetFloat(MoveId, move, 0.12f, dt);
            // a one-shot clip that has played out returns to locomotion by itself; while a crossfade into it is
            // still running the current state is the old one, so wait for the transition (it reset reloads to
            // "Locomotion" on their first frame, 2026-11-29)
            // a clip started this frame or the last hasn't reached the Animator yet (Play and CrossFade apply on its next
            // update), so its current state still reads Locomotion: a punch read "Locomotion" on its own frame (2026-11-29)
            if (State != "Locomotion" && Time.frameCount - stateFrame > 1 && !animator.IsInTransition(0))
            {
                var st = animator.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == LocomotionHash) State = "Locomotion";
            }
        }
    }
}
