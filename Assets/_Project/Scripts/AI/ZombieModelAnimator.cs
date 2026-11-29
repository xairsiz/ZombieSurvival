using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Plays the baked animation clips of an imported zombie model (Legacy Animation component):
    /// idle / walk / run blended by movement speed, attack and hit reactions on top.
    ///
    /// After the clips have been sampled each frame it does two more things to the skeleton (LateUpdate):
    ///  1. Reshape: the source models are chibi (huge head, short legs). Bone scaling gives them longer legs
    ///     and arms and a smaller head, so they read as people rather than toys.
    ///  2. Posture: hunched, head lolling, arms reaching when it is after you. This is what turns an ordinary
    ///     human walk cycle into a shamble.
    /// Clip names are set by the importer; change them in the inspector if you swap the model.
    /// </summary>
    public class ZombieModelAnimator : MonoBehaviour
    {
        public Zombie zombie;
        public Animation anim;
        public string idle = "Idle", walk = "Walk", run = "Run", attack = "Punch", runAttack = "Run_Attack", hit = "HitReact", crawl = "", death = "";
        [Tooltip("Speed (m/s) at which the walk clip looks right")] public float walkReference = 1.0f;
        [Tooltip("Speed (m/s) at which the run clip looks right")] public float runReference = 4.2f;
        [Tooltip("Above this speed the run clip is used")] public float runThreshold = 2.2f;
        [Tooltip("Bend the skeleton into a hunched, reaching zombie pose on top of the clips (human models)")] public bool zombiePosture;
        [Tooltip("Lies on the ground and drags itself along (uses the end of the death clip as its pose)")] public bool crawling;
        public int seed;

        [Header("Reshape (human models)")]
        public bool reshape;
        public float legScale = 1.55f;
        [Tooltip("Keep at 1. A non-uniform bone scale skews the child bones and breaks the ragdoll colliders; legs are slimmed in the mesh by the importer instead.")] public float legThin = 1f;
        public float armScale = 1.22f;
        public float headScale = 0.66f;
        public float footScale = 1.12f;
        [Tooltip("Rest distance from hip joint down to the foot bone, in the skeleton root's units (set by the importer)")] public float legDrop;

        NavMeshAgent agent;
        float lastAttack = -1f, lastStagger;
        float lockedUntil;
        string current;
        float reach;
        bool playedDeath;
        Transform root, body, torso, head, headEnd, armL, armR, foreL, foreR, shoulderL, shoulderR, legL, legR, footL, footR;
        bool bonesSearched;
        // what the animation last wrote (so the reshape never compounds when a clip doesn't key a bone)
        Vector3 bodyWritten = Vector3.one * float.NaN, bodyAnimated, footLWritten = Vector3.one * float.NaN, footLAnimated, footRWritten = Vector3.one * float.NaN, footRAnimated;
        // The same for the posture. Unity does not sample the animation of a zombie that is not being rendered,
        // so the bones still hold last frame's bent pose; bending that again would add up frame after frame.
        Transform[] poseBones;
        readonly Quaternion[] poseAnimated = new Quaternion[6], poseWritten = new Quaternion[6];
        readonly bool[] poseKnown = new bool[6];

        public Transform HeadEnd { get { FindBones(); return headEnd; } }
        public Transform FootL { get { FindBones(); return footL; } }
        public Transform LegL { get { FindBones(); return legL; } }
        public Transform SkeletonRoot { get { FindBones(); return root; } }

        void Start()
        {
            if (!zombie) zombie = GetComponent<Zombie>();
            if (!anim) anim = GetComponentInChildren<Animation>();
            agent = GetComponent<NavMeshAgent>();
            if (anim)
            {
                anim.cullingType = AnimationCullingType.BasedOnRenderers;
                foreach (AnimationState s in anim) { s.wrapMode = WrapMode.Loop; }
                SetOnce(attack); SetOnce(runAttack); SetOnce(hit);
                if (Has(death)) anim[death].wrapMode = WrapMode.ClampForever;
                if (crawling && Has(death)) HoldCrawlPose();
                else
                {
                    // desync identical zombies
                    Play(Has(crawl) ? crawl : idle, 0f);
                    if (current != null && anim[current]) anim[current].normalizedTime = Random.value;
                }
                // Pose it now. Animation is skipped while a zombie is off screen, and one that spawns out of view
                // would otherwise stand in the model's rest pose (a crawler: upside down in the ground) until seen.
                anim.Sample();
                if (crawling)
                    foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;   // its bounds are the standing rest pose, not where it lies
            }
        }

        // ------------------------------------------------------------------ crawlers on uneven ground
        Transform model;
        Vector3 modelBasePos;
        Quaternion modelBaseRot;
        bool modelBaseKnown;
        float fitPitch, fitLift;

        /// <summary>
        /// A crawler is a body 1.5 m long lying flat behind its navmesh point. On a slope or a kerb a rigid flat body
        /// sinks half into the rising ground (the playtest bug), so it is tilted and lifted to the ground under its
        /// head and its feet every frame.
        /// </summary>
        void FitToGround()
        {
            if (!modelBaseKnown)
            {
                model = anim ? anim.transform : null;
                if (!model || model == transform) return;
                modelBasePos = model.localPosition; modelBaseRot = model.localRotation;
                modelBaseKnown = true;
            }
            Vector3 p = transform.position, fwd = transform.forward;
            float head = GroundY(p + fwd * 0.15f, p.y), feet = GroundY(p - fwd * 1.35f, p.y);
            float pitch = Mathf.Clamp(Mathf.Atan2(head - feet, 1.5f) * Mathf.Rad2Deg, -35f, 35f);
            float lift = Mathf.Clamp(head - p.y, -0.5f, 0.5f);
            float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
            fitPitch = Mathf.Lerp(fitPitch, pitch, k);
            fitLift = Mathf.Lerp(fitLift, lift, k);
            var tilt = Quaternion.AngleAxis(-fitPitch, Vector3.right);
            model.localRotation = tilt * modelBaseRot;
            model.localPosition = tilt * modelBasePos + Vector3.up * fitLift;
        }

        static readonly RaycastHit[] groundHits = new RaycastHit[6];
        static float GroundY(Vector3 at, float fallback)
        {
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 1.2f, Vector3.down, groundHits, 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
            float best = float.MinValue;
            for (int i = 0; i < n; i++) if (groundHits[i].point.y > best) best = groundHits[i].point.y;
            return best > float.MinValue ? best : fallback;
        }

        void SetOnce(string clip) { if (Has(clip)) anim[clip].wrapMode = WrapMode.Once; }
        bool Has(string clip) => !string.IsNullOrEmpty(clip) && anim && anim[clip] != null;

        void Play(string clip, float fade, float speed = 1f)
        {
            if (!Has(clip)) return;
            anim[clip].speed = speed;
            if (current == clip) return;
            anim.CrossFade(clip, fade);
            current = clip;
        }

        void HoldCrawlPose()
        {
            var st = anim[death];
            st.speed = 0f;
            st.normalizedTime = 0.97f;
            if (current != death) { anim.Play(death); current = death; }
        }

        void Update()
        {
            if (!anim || !zombie) return;
            if (zombie.IsDead)
            {
                if (zombie.Ragdolled) { if (anim.enabled) { anim.Stop(); anim.enabled = false; } }
                else if (!playedDeath)
                {
                    // no ragdoll for this model (animals): play its death clip and stay down
                    playedDeath = true;
                    if (Has(death) && !crawling) { anim[death].speed = 1f; anim[death].time = 0f; anim.CrossFade(death, 0.1f, PlayMode.StopAll); }
                    else { anim.Stop(); anim.enabled = false; }
                }
                return;
            }
            if (crawling && Has(death)) { HoldCrawlPose(); lastAttack = zombie.AttackAnim; lastStagger = zombie.StaggerAnim; return; }

            // one-shot reactions
            if (zombie.AttackAnim >= 0f && zombie.AttackAnim < lastAttack - 0.01f || (zombie.AttackAnim >= 0f && lastAttack < 0f))
            {
                string clip = Has(runAttack) && agent && agent.velocity.magnitude > runThreshold ? runAttack : attack;
                if (Has(clip))
                {
                    anim.CrossFade(clip, 0.08f, PlayMode.StopSameLayer);
                    anim[clip].time = 0f;
                    current = clip;
                    lockedUntil = Time.time + anim[clip].length * 0.85f;
                }
            }
            lastAttack = zombie.AttackAnim;
            if (zombie.StaggerAnim > lastStagger + 0.01f && Has(hit))
            {
                anim.CrossFade(hit, 0.05f, PlayMode.StopSameLayer);
                anim[hit].time = 0f;
                current = hit;
                lockedUntil = Time.time + anim[hit].length * 0.7f;
            }
            lastStagger = zombie.StaggerAnim;
            if (Time.time < lockedUntil) return;

            // locomotion
            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            if (Has(crawl)) { Play(crawl, 0.2f, Mathf.Clamp(speed / Mathf.Max(0.2f, walkReference * 0.6f), 0.4f, 1.6f)); return; }
            if (speed < 0.12f) Play(idle, 0.25f);
            else if (speed < runThreshold) Play(walk, 0.2f, Mathf.Clamp(speed / walkReference, 0.45f, 1.9f));
            else Play(run, 0.15f, Mathf.Clamp(speed / runReference, 0.7f, 1.5f));
        }

        void LateUpdate()
        {
            if (!anim || !anim.enabled || !zombie || zombie.IsDead) return;
            if (crawling) FitToGround();
            if (reshape) Reshape();
            if (!zombiePosture) return;
            // arms come up when it is after you, drop while it punches (the clip does the work then)
            float target = Time.time < lockedUntil ? 0.35f : zombie.IsChasing ? 1f : zombie.CurrentState == Zombie.State.Investigate ? 0.55f : 0.15f;
            reach = Mathf.MoveTowards(reach, target, Time.deltaTime * 1.8f);
            ApplyPosture(reach, Time.time);
        }

        void FindBones()
        {
            if (bonesSearched) return;
            bonesSearched = true;
            var r = anim ? anim.transform : transform;
            Transform F(string n) => RagdollProfile.Find(r, n);
            root = F("Root"); body = F("Body"); torso = F("Torso"); head = F("Head"); headEnd = F("Head_end");
            armL = F("UpperArm.L"); armR = F("UpperArm.R"); foreL = F("LowerArm.L"); foreR = F("LowerArm.R");
            shoulderL = F("Shoulder.L"); shoulderR = F("Shoulder.R");
            legL = F("UpperLeg.L"); legR = F("UpperLeg.R"); footL = F("Foot.L"); footR = F("Foot.R");
        }

        static Vector3 Animated(Transform t, ref Vector3 written, ref Vector3 animated)
        {
            // if the value is not what we wrote last frame, the animation (or the importer) has set a fresh one
            if (t.localPosition != written) animated = t.localPosition;
            return animated;
        }

        /// <summary>
        /// Longer legs and arms, smaller head. Legs are scaled about the hip joints; the body is lifted by the extra
        /// leg length and the (separate, IK-driven) foot bones are moved to where the longer legs now end.
        /// Safe to call every frame; also used by the importer to measure the finished proportions.
        /// </summary>
        public void Reshape()
        {
            FindBones();
            if (!root || !body || !legL || !legR || !head) return;
            Vector3 up = root.InverseTransformDirection(transform.up);
            Vector3 bodyPos = Animated(body, ref bodyWritten, ref bodyAnimated);
            body.localPosition = bodyPos;                           // so the hip joints are where the clip put them
            float lift = crawling ? 0f : (legScale - 1f) * legDrop;
            if (footL && footR && footL.parent == root && footR.parent == root)
            {
                Vector3 hl = root.InverseTransformPoint(legL.position), hr = root.InverseTransformPoint(legR.position);
                Vector3 fl = Animated(footL, ref footLWritten, ref footLAnimated), fr = Animated(footR, ref footRWritten, ref footRAnimated);
                footL.localPosition = footLWritten = hl + up * lift + (fl - hl) * legScale;
                footR.localPosition = footRWritten = hr + up * lift + (fr - hr) * legScale;
                footL.localScale = footR.localScale = Vector3.one * footScale;
            }
            body.localPosition = bodyWritten = bodyPos + up * lift;
            legL.localScale = legR.localScale = new Vector3(legThin * legScale, legScale, legThin * legScale);
            if (shoulderL) shoulderL.localScale = Vector3.one * armScale;
            if (shoulderR) shoulderR.localScale = Vector3.one * armScale;
            head.localScale = Vector3.one * headScale;
        }

        /// <summary>Undoes <see cref="Reshape"/> (the importer saves prefabs in their original rest pose).</summary>
        public void Unshape()
        {
            FindBones();
            if (!root || !body || !legL || !legR || !head) return;
            if (!float.IsNaN(bodyWritten.x)) body.localPosition = bodyAnimated;
            if (footL && !float.IsNaN(footLWritten.x)) { footL.localPosition = footLAnimated; footL.localScale = Vector3.one; }
            if (footR && !float.IsNaN(footRWritten.x)) { footR.localPosition = footRAnimated; footR.localScale = Vector3.one; }
            legL.localScale = legR.localScale = Vector3.one;
            if (shoulderL) shoulderL.localScale = Vector3.one;
            if (shoulderR) shoulderR.localScale = Vector3.one;
            head.localScale = Vector3.one;
            bodyWritten = footLWritten = footRWritten = Vector3.one * float.NaN;
        }

        /// <summary>Bends the current animated pose into a zombie one. reach: 0 = arms down, 1 = arms out. Also used by the editor to pose previews.</summary>
        public void ApplyPosture(float reachAmount, float t)
        {
            FindBones();
            if (!torso) return;
            BeginPosture();
            ApplyPostureRotations(reachAmount, t);
            EndPosture();
        }

        /// <summary>Puts every bone the posture bends back to what the animation gave it, unless the animation has just written a fresh pose.</summary>
        void BeginPosture()
        {
            if (poseBones == null) poseBones = new[] { torso, head, armL, armR, foreL, foreR };
            for (int i = 0; i < poseBones.Length; i++)
            {
                var b = poseBones[i];
                if (!b) continue;
                if (!poseKnown[i] || b.localRotation != poseWritten[i]) { poseAnimated[i] = b.localRotation; poseKnown[i] = true; }
                else b.localRotation = poseAnimated[i];
            }
        }

        void EndPosture()
        {
            for (int i = 0; i < poseBones.Length; i++)
                if (poseBones[i]) poseWritten[i] = poseBones[i].localRotation;
        }

        void ApplyPostureRotations(float reachAmount, float t)
        {
            Vector3 right = transform.right, fwd = transform.forward, up = transform.up;
            float ph = seed * 1.37f;
            float sway = Mathf.Sin(t * 1.7f + ph);
            if (crawling)
            {
                // face down, arms thrown forward, hauling itself along one arm at a time
                float pull = Mathf.Sin(t * 2.6f + ph);
                Rot(armL, up, -62f - 22f * pull);
                Rot(armR, up, 62f - 22f * pull);
                Rot(head, right, -30f);
                return;
            }
            // hunched over, head lolling to one side, arms reaching for you
            Rot(torso, right, Mathf.Lerp(7f, 15f, reachAmount) + sway * 2f);
            float side = (seed & 1) == 0 ? 1f : -1f;
            Rot(head, fwd, side * (11f + 4f * sway));
            Rot(head, right, -Mathf.Lerp(2f, 14f, reachAmount));
            float lift = Mathf.Lerp(8f, 66f, reachAmount);
            Rot(armL, right, -(lift + 6f * sway));
            Rot(armR, right, -(lift * 0.8f - 6f * sway));
            Rot(foreL, right, -14f * reachAmount);
            Rot(foreR, right, -22f * reachAmount);
        }

        static void Rot(Transform bone, Vector3 worldAxis, float degrees)
        {
            if (bone) bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
        }
    }
}
