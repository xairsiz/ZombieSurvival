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
        public bool HasShellReload => shellLength > 0f;
        Quaternion craneRest = Quaternion.identity, cylinderRest = Quaternion.identity;

        /// <summary>0 at the hip, 1 aimed; WeaponHandler sets it every frame.</summary>
        [System.NonSerialized] public float aimWeight;
        WeaponModel weaponModel;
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
                lenUpper[s] = Vector3.Distance(upperArm[s].position, foreArm[s].position);
                lenFore[s] = Vector3.Distance(foreArm[s].position, armEnd[s].position);
                if (lenUpper[s] < 1e-4f || lenFore[s] < 1e-4f) armsFound = false;
            }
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
            if (aimArms < 0.01f) { CaptureHip(view); collarWritten[0] = collarWritten[1] = false; return; }
            ReachAt(view, aimArms);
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
                collarBase[s] = collar[s].localPosition;
                Vector3 aimed = shoulderAtHip[s] + new Vector3(s == 0 ? aimShoulder.x : -aimShoulder.x, aimShoulder.y, aimShoulder.z);
                Vector3 want = view.TransformPoint(Vector3.Lerp(shoulderCam, aimed, k));
                collar[s].position += want - upperArm[s].position;
                collarSet[s] = collar[s].localPosition;
                collarWritten[s] = true;
                Reach(s, view);
            }
        }

        /// <summary>Two-bone reach: the upper arm and forearm turn so the arm ends on the hand; the elbow stays on the
        /// side of the shoulder-to-hand line the clip put it on.</summary>
        void Reach(int s, Transform view)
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
            AimLock();
            ReachAimed();                                                    // after the rig is placed for the frame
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
