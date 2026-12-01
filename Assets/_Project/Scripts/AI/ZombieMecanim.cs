using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Drives a Mixamo zombie's Animator (ZOM002/ZOM003, research A1, A5, A7). The NavMeshAgent moves the zombie;
    /// this only tells the Animator how fast, and when an attack or a stagger starts. No bone is written by code
    /// (the old driver bent the spine and arms every frame); the animation is the pose.
    ///
    /// Speed matching (A7): the locomotion blend tree's thresholds are each clip's own ground speed, measured in
    /// Blender (Tools/Blender/clip_speeds.py) on the Mixamo skeleton. The agent's speed is divided by strideScale
    /// (this body's hip height over the Mixamo skeleton's) and fed to the tree, so the feet cover the ground the
    /// agent moves. Above the fastest clip the playback speeds up, to at most maxMul.
    /// </summary>
    [DisallowMultipleComponent]
    public class ZombieMecanim : MonoBehaviour
    {
        public Animator animator;
        public Zombie zombie;
        [Tooltip("This body's hip height over the Mixamo animation skeleton's: a taller body covers more ground per step")]
        public float strideScale = 1f;
        [Tooltip("Ground speed of the fastest locomotion clip, in animation-skeleton metres per second")]
        public float topSpeed = 3.1f;
        [Tooltip("Fastest playback above topSpeed (runners sprint faster than any Mixamo run)")]
        public float maxMul = 1.35f;
        public int attackCount = 1;
        public int hitCount = 1;
        [Tooltip("Crawlers play one crawl clip at a rate set by their speed instead of a blend tree")]
        public bool crawling;
        public float crawlReference = 0.43f;
        [Tooltip("Crawlers: the bones that can touch the ground (hips, chest, head, arms, legs). Each frame the body is " +
                 "lowered or raised so the lowest of them rests on the ground, like gravity. Humanoid root height " +
                 "settings left the lying body floating 0.6-0.7 m up (2026-11-29).")]
        public Transform[] groundBones;
        [Tooltip("Height of the lowest bone above the ground: bones run through the middle of limbs, not their skin")]
        public float groundClearance = 0.07f;

        [Header("Remaster: knockdown and idle life (set by the importer)")]
        [Tooltip("The controller has the Down (fall + get up) states")] public bool hasKnockdown;
        [Tooltip("Seconds from the blow until it is back on its feet (fall + lying + get-up clips)")] public float downTime = 3f;
        [Tooltip("The fall clip falls backwards (the body turns to face the blow as it goes over)")] public bool fallsBackward = true;
        [Tooltip("The controller has the Feed (kneeling over a body) state")] public bool hasFeed;

        [Header("Rework 2: a leg lost, it crawls (set by the importer)")]
        [Tooltip("The controller has the Legless crawl states")] public bool hasLegless;
        [Tooltip("Ground speed of the crawl clip, animation-skeleton m/s")] public float legCrawlReference = 0.43f;
        [Tooltip("The bones that touch the ground once it crawls")] public Transform[] legGroundBones;

        [Header("Rework 3: vault, climb and drop clips (set by the importer)")]
        [Tooltip("The controller has the Traverse_Vault/Climb/Drop states, driven by TraverseT, and the IK pass")]
        public bool hasTraversal;
        public static readonly int TraverseId = Animator.StringToHash("Traverse");
        public static readonly int TraverseKindId = Animator.StringToHash("TraverseKind");
        public static readonly int TraversingId = Animator.StringToHash("Traversing");
        public static readonly int TraverseTId = Animator.StringToHash("TraverseT");
        ZombieTraversalIK traversalIK;
        int lastTraversals;

        public bool CanKnockdown => hasKnockdown && animator && animator.enabled && !crawling;
        public bool CanIdleAct => hasFeed && animator && !crawling;
        public bool CanCrawl => hasLegless && animator && animator.enabled && !crawling;
        public static readonly int LeglessId = Animator.StringToHash("Legless");
        public static readonly int LegOffId = Animator.StringToHash("LegOff");

        /// <summary>A leg is gone: from now on it plays the crawl (it collapses forward into it) and lies on the ground.</summary>
        public void BeginCrawl()
        {
            if (!CanCrawl) return;
            crawling = true;
            crawlReference = legCrawlReference;
            if (legGroundBones != null && legGroundBones.Length > 0) groundBones = legGroundBones;
            groundClearance = 0.07f * Mathf.Max(0.5f, strideScale);
            animator.ResetTrigger(AttackId);
            animator.ResetTrigger(HitId);
            animator.SetBool(LeglessId, true);
            animator.SetTrigger(LegOffId);
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;   // it lies outside its standing bounds
        }

        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int MoveMulId = Animator.StringToHash("MoveMul");
        public static readonly int AttackId = Animator.StringToHash("Attack");
        public static readonly int AttackIndexId = Animator.StringToHash("AttackIndex");
        public static readonly int HitId = Animator.StringToHash("Hit");
        public static readonly int HitIndexId = Animator.StringToHash("HitIndex");
        public static readonly int DownId = Animator.StringToHash("Down");
        public static readonly int FeedId = Animator.StringToHash("Feed");

        NavMeshAgent agent;
        float lastAttack = -1f, lastStagger, jitter = 1f;
        int lastDowns, lastBangs, lastVaults, lastBites;
        bool feedShown;

        /// <summary>The speed the Animator was last given (agent speed in animation-skeleton units).</summary>
        public float SpeedShown { get; private set; }
        public int Attacks { get; private set; }
        public int Hits { get; private set; }

        void Awake()
        {
            if (!zombie) zombie = GetComponent<Zombie>();
            if (!animator) animator = GetComponentInChildren<Animator>();
            agent = GetComponent<NavMeshAgent>();
            if (hasTraversal && animator)
            {
                traversalIK = animator.GetComponent<ZombieTraversalIK>();
                if (!traversalIK) traversalIK = animator.gameObject.AddComponent<ZombieTraversalIK>();
                traversalIK.zombie = zombie;
                traversalIK.enabled = false;
            }
        }

        /// <summary>The crossing clip under way: the Animator follows the zombie's segments (rework 3).</summary>
        void UpdateTraversal()
        {
            var kind = zombie.Traversal;
            bool on = kind != TraverseKind.None;
            if (zombie.Traversals != lastTraversals)
            {
                lastTraversals = zombie.Traversals;
                if (on)
                {
                    animator.ResetTrigger(AttackId);
                    animator.ResetTrigger(HitId);
                    animator.SetInteger(TraverseKindId, (int)kind);
                    animator.SetTrigger(TraverseId);
                }
            }
            animator.SetBool(TraversingId, on);
            animator.SetFloat(TraverseTId, on ? zombie.TraverseClipTime : 0f);
            if (traversalIK && traversalIK.enabled != on) traversalIK.enabled = on;
        }

        /// <summary>Which clip the Animator shows now (tests): the current state's name hash, or the next one in a blend.</summary>
        public bool InTraverseState(out string name)
        {
            name = null;
            if (!animator || !animator.isActiveAndEnabled) return false;
            var cur = animator.GetCurrentAnimatorStateInfo(0);
            foreach (var n in new[] { "Traverse_Vault", "Traverse_Climb", "Traverse_Drop" })
                if (cur.shortNameHash == Animator.StringToHash(n)) { name = n; return true; }
            return false;
        }

        void Start()
        {
            if (!animator || !animator.runtimeAnimatorController) return;
            // no two zombies in step: start the cycle anywhere and vary the pace a little (seeded by position)
            Vector3 p = transform.position;
            float h = Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.5453f) % 1f;
            jitter = 0.93f + h * 0.14f;
            animator.Play(0, 0, h);
            animator.SetFloat(MoveMulId, jitter);
            // Posed before the first frame, also when spawned out of sight: a culled Animator writes nothing, and a
            // zombie that dies before it is ever seen would otherwise fall as a T-pose ragdoll.
            var culling = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Update(0f);
            animator.cullingMode = culling;
        }

        [Tooltip("Degrees the body turns while the fall blends into the get-up, so the head keeps pointing the same way (measured by the importer)")]
        public float downYaw;
        public static readonly int GetUpHash = Animator.StringToHash("Down_GetUp");
        float yawApplied;
        int yawForDown = -1;

        /// <summary>
        /// The fall and the get-up are different recordings: the body lies at a different angle at the end of one and
        /// the start of the other. While the Animator blends from one to the other, the zombie turns by the measured
        /// difference, so the lying body stays put and only the limbs move.
        /// </summary>
        void TurnForGetUp()
        {
            if (zombie.Knockdowns != yawForDown) { yawForDown = zombie.Knockdowns; yawApplied = 0f; }
            float w = 0f;
            if (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == GetUpHash) w = animator.GetAnimatorTransitionInfo(0).normalizedTime;
            else if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == GetUpHash) w = 1f;
            float want = downYaw * Mathf.Clamp01(w);
            if (Mathf.Abs(want - yawApplied) > 1e-3f) { transform.Rotate(0f, want - yawApplied, 0f, Space.World); yawApplied = want; }
        }

        void LateUpdate()
        {
            if (hasKnockdown && zombie && zombie.KnockedDown && !zombie.IsDead && animator && animator.enabled && Mathf.Abs(downYaw) > 0.5f) TurnForGetUp();
            // after the Animator has posed the bones: rest the crawler's lowest point on the ground
            if (!crawling || groundBones == null || groundBones.Length == 0 || !animator || !animator.enabled) return;
            if (zombie && zombie.IsDead) return;
            float low = float.MaxValue;
            for (int i = 0; i < groundBones.Length; i++)
                if (groundBones[i]) low = Mathf.Min(low, groundBones[i].position.y);
            if (low == float.MaxValue) return;
            float err = transform.position.y + groundClearance - low;     // > 0 sunk into the ground, < 0 floating
            if (Mathf.Abs(err) > 0.001f) animator.transform.position += Vector3.up * err;
        }

        /// <summary>
        /// A body bone by its humanoid role, found through the avatar's bone map (works with the Animator disabled,
        /// as it is once the ragdoll has the body). Null for non-humanoid models.
        /// </summary>
        public static Transform Bone(Component c, HumanBodyBones hb)
        {
            var an = c ? c.GetComponentInChildren<Animator>(true) : null;
            if (!an || !an.avatar || !an.avatar.isHuman || hb < 0 || hb >= HumanBodyBones.LastBone) return null;
            string human = HumanTrait.BoneName[(int)hb];
            foreach (var hbn in an.avatar.humanDescription.human)
                if (hbn.humanName == human) return RagdollProfile.Find(an.transform, hbn.boneName);
            return null;
        }

        /// <summary>
        /// A bone by its old (Quaternius) name, for code and tests written against those rigs: "Hips", "Torso",
        /// "Head", "UpperArm.L", "LowerLeg.R", "Foot.L"... Humanoid models answer through their bone map.
        /// </summary>
        public static Transform Bone(Component c, string legacyName)
        {
            HumanBodyBones hb = legacyName switch
            {
                "Hips" => HumanBodyBones.Hips, "Abdomen" => HumanBodyBones.Spine, "Torso" => HumanBodyBones.Chest,
                "Neck" => HumanBodyBones.Neck, "Head" => HumanBodyBones.Head,
                "UpperArm.L" => HumanBodyBones.LeftUpperArm, "UpperArm.R" => HumanBodyBones.RightUpperArm,
                "LowerArm.L" => HumanBodyBones.LeftLowerArm, "LowerArm.R" => HumanBodyBones.RightLowerArm,
                "Hand.L" => HumanBodyBones.LeftHand, "Hand.R" => HumanBodyBones.RightHand,
                "UpperLeg.L" => HumanBodyBones.LeftUpperLeg, "UpperLeg.R" => HumanBodyBones.RightUpperLeg,
                "LowerLeg.L" => HumanBodyBones.LeftLowerLeg, "LowerLeg.R" => HumanBodyBones.RightLowerLeg,
                "Foot.L" => HumanBodyBones.LeftFoot, "Foot.R" => HumanBodyBones.RightFoot,
                _ => HumanBodyBones.LastBone,
            };
            var t = hb != HumanBodyBones.LastBone ? Bone(c, hb) : null;
            return t ? t : (c ? RagdollProfile.Find(c.transform, legacyName) : null);
        }

        void Update()
        {
            if (!animator || !animator.enabled || !zombie) return;
            if (zombie.IsDead) return;   // the ragdoll disables the Animator and takes the bones

            float dt = Time.deltaTime;
            float v = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            float s = v / Mathf.Max(0.05f, strideScale);
            SpeedShown = s;
            animator.SetFloat(SpeedId, s, 0.12f, dt);
            float mul = crawling
                ? Mathf.Clamp(s / Mathf.Max(0.05f, crawlReference), 0.3f, 1.9f)
                : (s > topSpeed ? Mathf.Min(s / topSpeed, maxMul) : 1f);
            animator.SetFloat(MoveMulId, mul * jitter);

            // knocked down: the fall and get-up play through; nothing else may cut in
            if (hasKnockdown && zombie.Knockdowns != lastDowns)
            {
                lastDowns = zombie.Knockdowns;
                animator.ResetTrigger(AttackId);
                animator.ResetTrigger(HitId);
                animator.SetTrigger(DownId);
            }
            if (hasTraversal) UpdateTraversal();
            if (zombie.KnockedDown) { lastAttack = zombie.AttackAnim; lastStagger = zombie.StaggerAnim; lastBangs = zombie.Bangs; lastVaults = zombie.Vaults; lastBites = zombie.BitesMade; return; }
            if (hasTraversal && zombie.Traversal != TraverseKind.None) { lastAttack = zombie.AttackAnim; lastStagger = zombie.StaggerAnim; lastVaults = zombie.Vaults; return; }

            // idle life: kneeling over a body, or beating on a wall (one attack clip per blow)
            if (hasFeed && zombie.Feeding != feedShown) { feedShown = zombie.Feeding; animator.SetBool(FeedId, feedShown); }
            if (zombie.Bangs != lastBangs)
            {
                lastBangs = zombie.Bangs;
                if (zombie.Banging && attackCount > 0)
                {
                    animator.SetInteger(AttackIndexId, Random.Range(0, attackCount));
                    animator.SetTrigger(AttackId);
                }
            }

            // rework 2: clambering over a fence and the bite at the end of a grab each play a blow
            // (rework 3: a body with the crossing clips plays those instead; the blow stays for older controllers)
            if ((zombie.Vaults != lastVaults && !hasTraversal) || zombie.BitesMade != lastBites)
            {
                lastVaults = zombie.Vaults; lastBites = zombie.BitesMade;
                if (attackCount > 0)
                {
                    animator.SetInteger(AttackIndexId, Random.Range(0, attackCount));
                    animator.SetTrigger(AttackId);
                }
            }

            // an attack starts when AttackAnim appears (from -1) or restarts (drops back toward 0)
            float a = zombie.AttackAnim;
            if (a >= 0f && (lastAttack < 0f || a < lastAttack - 0.01f))
            {
                animator.SetInteger(AttackIndexId, attackCount > 1 ? Random.Range(0, attackCount) : 0);
                animator.SetTrigger(AttackId);
                Attacks++;
            }
            lastAttack = a;

            float st = zombie.StaggerAnim;
            if (st > lastStagger + 0.01f && hitCount > 0)
            {
                animator.SetInteger(HitIndexId, hitCount > 1 ? Random.Range(0, hitCount) : 0);
                animator.SetTrigger(HitId);
                Hits++;
            }
            lastStagger = st;
        }
    }
}
