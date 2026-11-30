using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Zombie brain: wander -> hear/see -> chase -> attack. Runs on NavMesh.
    /// Stats are editable on the prefabs in Assets/_Project/Prefabs/Zombies.
    /// When killed the body stays and can be searched (50% chance of cloth).
    /// Rework 2 (Project Zomboid senses with Left 4 Dead drama): senses, hearing and memory in Zombie.Senses.cs; the
    /// lunge, grab and bite in Zombie.Grab.cs; thumping and vaulting in Zombie.Obstacles.cs; stability, escalating hit
    /// reactions and leg hits here in TakeDamage.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public partial class Zombie : MonoBehaviour, IDamageable
    {
        public static readonly List<Zombie> All = new List<Zombie>();

        public enum State { Idle, Wander, Investigate, Chase, Attack, Stagger, Dead, Grab, Thump, Vault, ThumpVehicle }

        // ------------------------------------------------------------------ hooks for other systems (rework 2)
        /// <summary>Where a zombie that wants the player should go instead (true + a point), e.g. an anchor outside the car the player sits in.</summary>
        public delegate bool GoalProvider(Zombie z, out Vector3 point);
        /// <summary>
        /// For the vehicles stream (VehicleZombies): asked before every chase step. Return true with a point and the zombie
        /// goes there instead of to the player, and swings when it is in reach of that point. Null: the player.
        /// </summary>
        public static GoalProvider GoalOverride;
        /// <summary>For the vehicles stream: called at the moment a swing lands; return true if it was handled (the car took it).</summary>
        public static System.Func<Zombie, bool> StrikeOverride;

        [Header("Stats")]
        public ZombieVariant variant;
        public float maxHealth = 100f;
        public float health = 100f;
        public float wanderSpeed = 0.8f;
        public float chaseSpeed = 3.2f;
        public float damage = 12f;
        public float attackRange = 1.6f;
        public float attackCooldown = 1.2f;
        public float sightRange = 28f;
        [Tooltip("Multiplier on how far away it hears noises")] public float hearing = 1f;
        [Tooltip("Cannot see: only reacts to noise, and to you bumping into it")] public bool blind;
        [Tooltip("Speeds up by this factor in the last few metres (the lunge)")] public float lungeBoost = 1.3f;
        public float lungeRange = 3.5f;
        [Range(0, 1)] public float bleedChance = 0.2f;
        public float staggerResist = 0.3f;
        [Tooltip("Rework 2 (Dead Island 2's Stability): each hit drains its force; at zero it goes down (or a heavy one staggers). Refills at 30/s after 1 s without hits")]
        public float maxStability = 60f;
        [Tooltip("Rework 2 (Unturned's stun): one hit of at least this much damage staggers it for a second (commons 25, brute 90, giant 250)")]
        public float staggerThreshold = 25f;
        [Tooltip("Extra loot roll on the body (from the GameManager's zombie loot table)")]
        [Range(0, 1)] public float lootChance = 0.12f;
        [Range(0, 1)] public float clothChance = 0.5f;
        public float corpseLifetime = 150f;

        [Header("References")]
        public CharacterRig rig;

        public State CurrentState { get; private set; } = State.Idle;
        public bool IsDead => CurrentState == State.Dead;
        public bool IsChasing => CurrentState == State.Chase || CurrentState == State.Attack || CurrentState == State.Grab;
        /// <summary>After you in any way: chasing, holding, thumping its way to you, climbing over, or searching from memory.</summary>
        public bool IsHunting => IsChasing || CurrentState == State.Thump || CurrentState == State.Vault || CurrentState == State.ThumpVehicle || Searching;
        public float AttackAnim { get; private set; } = -1f;
        public float StaggerAnim { get; private set; }
        public CharacterRig Rig => rig;
        public NavMeshAgent Agent => agent;
        public ZombieSpawner Spawner { get; set; }

        NavMeshAgent agent;
        Transform player;
        PlayerStats playerStats;
        PlayerController playerController;
        LootContainer corpseLoot;

        float thinkTimer, stateTimer, attackTimer, lostSight, groanTimer, repathTimer, nextAttackTime, deathTime;
        bool attackHitDone, staggerResumeInvestigate;
        Vector3 staggerGoal;
        Vector3 lastKnown, knockVel;
        float fallSign = 1f;
        const float AttackDuration = 0.9f;

        // ------------------------------------------------------------------ remaster: reactions, horde, idle life
        ZombieReactions reactions;
        public ZombieReactions Reactions => reactions;
        /// <summary>On the ground after a shotgun blast or a shove, getting up (part of the Stagger state).</summary>
        public bool KnockedDown { get; private set; }
        /// <summary>Counts knockdowns; the Animator driver plays the fall and get-up when it changes.</summary>
        public int Knockdowns { get; private set; }
        /// <summary>Kneeling over a body, feeding (idle life).</summary>
        public bool Feeding { get; private set; }
        /// <summary>Beating on a wall or door (idle life); counts blows for the Animator driver.</summary>
        public bool Banging { get; private set; }
        public int Bangs { get; private set; }
        /// <summary>Degrees it swings round the player while closing in (packs surround instead of queueing).</summary>
        public float FlankAngle { get; private set; }
        /// <summary>Its place in the ring round the player (HordeCrowd), -1 if none.</summary>
        public int Slot { get; private set; } = -1;
        public bool HasSlot => Slot >= 0;
        /// <summary>Waiting on the outer ring for a place to free up.</summary>
        public bool WaitingForSlot { get; private set; }
        public Vector3 SlotPoint { get; private set; }
        public void SetSlot(int slot, Vector3 point, bool waiting) { Slot = slot; SlotPoint = point; WaitingForSlot = waiting; }
        public void ClearSlot() { Slot = -1; WaitingForSlot = false; }
        enum IdleAct { None, Feed, Bang }
        IdleAct idleAct;
        Transform idleTarget;
        Vector3 idleSpot, idleFace, lastPathTarget;
        float nextBang, nextCue, bangSoundAt = -1f, downTurnUntil;
        Quaternion downFacing = Quaternion.identity;

        // ------------------------------------------------------------------ creation
        /// <summary>Spawns a zombie from the ZombieLibrary prefabs (falls back to a procedural one).</summary>
        public static Zombie Spawn(ZombieVariant v, Vector3 position, Quaternion rotation, ZombieSpawner spawner)
        {
            var lib = GameManager.I ? GameManager.I.zombieLibrary : null;
            var prefab = lib ? lib.Pick(v) : null;
            Zombie z;
            if (prefab)
            {
                var go = Instantiate(prefab, position, rotation);
                z = go.GetComponent<Zombie>();
                // the rules live in code (rework 2): a prefab baked before a rule change still gets today's numbers
                z.ApplyVariantDefaults();
                HitchLog.Note("spawned " + v);
            }
            else
            {
                z = CreateProcedural(v, Random.Range(0, 100000));
                z.transform.SetPositionAndRotation(position, rotation);
                z.ApplyVariantDefaults();
            }
            z.Spawner = spawner;
            // small per-zombie variation so a horde doesn't move in lockstep (walkers already rolled their own band)
            if (v != ZombieVariant.Walker) z.chaseSpeed *= Random.Range(0.94f, 1.06f);
            z.wanderSpeed *= Random.Range(0.85f, 1.15f);
            if (DayNightCycle.I) z.ApplyDayScaling(DayNightCycle.I.Day);
            return z;
        }

        /// <summary>
        /// Each day zombies are a little tougher, hit a little harder and move a little faster (see <see cref="Progression"/>).
        /// Rework 2's speed rule holds on every day: by day nothing common outruns your sprint (5.3 m/s) and walkers stay
        /// under your walk (3.3 m/s); only runners at night are faster than a sprint (roster research ZR1).
        /// </summary>
        public void ApplyDayScaling(int day)
        {
            maxHealth *= Progression.HealthScale(day);
            health = maxHealth;
            damage *= Progression.DamageScale(day);
            chaseSpeed *= Progression.SpeedScale(day);
            if (IsWalkerLike) chaseSpeed = Mathf.Min(chaseSpeed, 3.2f);
            if (variant == ZombieVariant.Runner) chaseSpeed = Mathf.Min(chaseSpeed, RunnerDaySpeedCap);
        }

        public const float PlayerSprint = 5.3f, PlayerWalk = 3.3f, RunnerDaySpeedCap = 5.15f, RunnerNightBoost = 1.12f;
        /// <summary>Walkers and the uniformed walkers (police, soldiers, firefighters): never faster than your walk.</summary>
        bool IsWalkerLike => variant == ZombieVariant.Walker || variant == ZombieVariant.Police || variant == ZombieVariant.Soldier || variant == ZombieVariant.Firefighter;
        /// <summary>Recently turned (the "fresh" look): the faster walkers (2.8-3.1 m/s), one in five.</summary>
        public bool Fresh { get; private set; }

        /// <summary>
        /// Its chase speed now: runners are 5.0 m/s by day (94% of your sprint) and about 5.6 at night (106%), Left 4 Dead
        /// at night, Project Zomboid by day; everyone else as rolled.
        /// </summary>
        public float ChaseSpeedNow => variant == ZombieVariant.Runner && DayNightCycle.I ? chaseSpeed * Mathf.Lerp(1f, RunnerNightBoost, DayNightCycle.I.NightFactor) : chaseSpeed;

        // ------------------------------------------------------------------ bosses
        /// <summary>The boss currently alive, if any (the HUD shows its health bar).</summary>
        public static Zombie Boss { get; private set; }
        [HideInInspector] public bool isBoss;
        [HideInInspector] public int bossNumber;
        [HideInInspector] public string bossName;

        /// <summary>Turns a giant into the horde-night boss. Each boss is stronger than the last.</summary>
        public void MakeBoss(int number)
        {
            number = Mathf.Max(1, number);
            isBoss = true;
            bossNumber = number;
            bossName = number == 1 ? "THE BEHEMOTH" : "THE BEHEMOTH  " + new[] { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" }[Mathf.Min(10, number)];
            maxHealth = 1800f * (1f + 0.6f * (number - 1)) * (DayNightCycle.I ? Progression.HealthScale(DayNightCycle.I.Day) : 1f);
            health = maxHealth;
            damage = 55f * (1f + 0.2f * (number - 1));
            chaseSpeed = 2.5f + 0.15f * (number - 1);
            staggerResist = 6f;
            attackRange = 2.6f;
            lootChance = 1f;
            transform.localScale *= 1.15f;
            name = "Boss_" + number;
            Boss = this;
        }

        /// <summary>Builds a zombie GameObject in code. Used by the prefab baker and as a fallback.</summary>
        public static Zombie CreateProcedural(ZombieVariant v, int seed)
        {
            var go = new GameObject("Zombie_" + v);
            go.layer = Layers.Zombie;
            var rig = CharacterModelFactory.BuildZombie(go.transform, v, seed);
            float s = rig.transform.localScale.x;

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.32f * s * (v == ZombieVariant.Brute ? 1.15f : 1f);
            agent.height = 1.8f * s;
            agent.angularSpeed = 420f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 1.1f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            agent.avoidancePriority = 50;

            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var z = go.AddComponent<Zombie>();
            z.variant = v;
            z.rig = rig;
            z.ApplyVariantDefaults();

            var body = go.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0, 0.78f * s, 0);
            body.height = 1.5f * s;
            body.radius = 0.28f * s * (v == ZombieVariant.Brute ? 1.3f : 1f);
            var bz = go.AddComponent<HitZone>();
            bz.owner = z;

            var headCol = rig.head.gameObject.AddComponent<SphereCollider>();
            headCol.center = new Vector3(0, 0.2f, 0);
            headCol.radius = 0.22f;
            var hz = rig.head.gameObject.AddComponent<HitZone>();
            hz.owner = z;
            hz.isHead = true;
            hz.multiplier = v == ZombieVariant.Soldier || v == ZombieVariant.Firefighter ? 0.6f : 1f; // helmets!

            ModelBuilder.SetLayerRecursive(go, Layers.Zombie);
            var anim = go.AddComponent<ZombieAnimator>();
            anim.zombie = z;
            anim.rig = rig;
            return z;
        }

        public void ApplyVariantDefaults()
        {
            // The player walks at 3.3 m/s and sprints at 5.3 (on limited stamina). Ordinary zombies shamble slower
            // than a walk, but lunge in the last few metres, hit hard and slow you when they connect, so the danger
            // is being cornered or surrounded rather than being outrun. Only the rare runner is faster than you.
            hearing = 1f; blind = false; lungeBoost = 1.3f; lungeRange = 3.5f; attackRange = 1.6f;
            grabs = true; grabHold = 1.3f;
            // rework 2 (roster research ZR1): day plays like Project Zomboid, night like Left 4 Dead. Walkers roll their
            // own speed: the rotten ones 2.0-2.4 m/s, the fresh ones (recently turned, the "fresh" look) 2.8-3.1, just
            // under your walk; runners 5.0 by day and about 5.6 at night (ChaseSpeedNow)
            var look = GetComponent<ZombieLook>();
            Fresh = look && look.looks > 1 ? look.current == 0 : Random.value < 0.25f;
            float walkerChase = Fresh ? Random.Range(2.8f, 3.1f) : Random.Range(2.0f, 2.4f);
            float walkerWander = Fresh ? Random.Range(0.6f, 0.9f) : Random.Range(0.5f, 0.8f);
            staggerThreshold = 25f;
            switch (variant)
            {
                case ZombieVariant.Walker:
                    maxHealth = 100f; wanderSpeed = walkerWander; chaseSpeed = walkerChase; damage = 15f; attackCooldown = 1.3f; sightRange = 26f; bleedChance = 0.25f; staggerResist = 0.3f; lootChance = 0.12f;
                    break;
                case ZombieVariant.Runner:
                    // rare, fast and fragile: the one you have to shoot first
                    maxHealth = 55f; wanderSpeed = 0.9f; chaseSpeed = 5.0f; damage = 9f; attackCooldown = 0.95f; sightRange = 34f; bleedChance = 0.25f; staggerResist = 0.15f; lootChance = 0.1f; lungeBoost = 1.05f;
                    break;
                case ZombieVariant.Brute:
                    maxHealth = 300f; wanderSpeed = 0.6f; chaseSpeed = 2.1f; damage = 28f; attackCooldown = 1.8f; sightRange = 24f; bleedChance = 0.35f; staggerResist = 1.4f; lootChance = 0.3f; attackRange = 1.9f; lungeBoost = 1.2f;
                    staggerThreshold = 90f;
                    break;
                case ZombieVariant.Soldier:
                    maxHealth = 150f; wanderSpeed = walkerWander; chaseSpeed = 2.7f; damage = 17f; attackCooldown = 1.2f; sightRange = 30f; bleedChance = 0.25f; staggerResist = 0.5f; lootChance = 0.4f;
                    break;
                case ZombieVariant.Police:
                    maxHealth = 125f; wanderSpeed = walkerWander; chaseSpeed = walkerChase; damage = 15f; attackCooldown = 1.2f; sightRange = 30f; bleedChance = 0.2f; staggerResist = 0.4f; lootChance = 0.35f;
                    break;
                case ZombieVariant.Firefighter:
                    maxHealth = 170f; wanderSpeed = walkerWander; chaseSpeed = 2.3f; damage = 18f; attackCooldown = 1.4f; sightRange = 26f; bleedChance = 0.2f; staggerResist = 0.7f; lootChance = 0.3f;
                    break;
                case ZombieVariant.Crawler:
                    // drags itself along: slow, low to the ground, easy to miss in long grass. The belly crawl clip
                    // covers 0.43 m/s; 0.8 m/s is as fast as it can be played (1.9x) without the body sliding (ZOM002).
                    // It goes for your legs, and its scratches make you bleed (Unturned's crawler rule)
                    maxHealth = 60f; wanderSpeed = 0.3f; chaseSpeed = 0.8f; damage = 12f; attackCooldown = 1.1f; sightRange = 18f; bleedChance = 0.9f; staggerResist = 0.5f; lootChance = 0.1f; attackRange = 1.3f; lungeBoost = 1.5f;
                    break;
                case ZombieVariant.Blind:
                    // eyeless: stands listening, then comes fast for whatever made a noise. Crouch past it.
                    maxHealth = 85f; wanderSpeed = 0.6f; chaseSpeed = 4.4f; damage = 18f; attackCooldown = 1.0f; sightRange = 0f; bleedChance = 0.3f; staggerResist = 0.3f; lootChance = 0.15f;
                    blind = true; hearing = 2.2f; lungeBoost = 1.1f;
                    break;
                case ZombieVariant.Hound:
                    // infected dog: the fast, weak one. Low to the ground, hard to hit, goes down in a couple of shots.
                    maxHealth = 40f; wanderSpeed = 1.5f; chaseSpeed = 6.2f; damage = 8f; attackCooldown = 0.85f; sightRange = 30f; bleedChance = 0.4f; staggerResist = 0.1f; lootChance = 0f;
                    hearing = 1.5f; lungeBoost = 1f; attackRange = 1.4f; clothChance = 0f;
                    staggerThreshold = 20f;
                    break;
                case ZombieVariant.Giant:
                    // very rare, huge and nearly unstoppable: run, or spend a lot of ammunition
                    maxHealth = 750f; wanderSpeed = 0.5f; chaseSpeed = 2.0f; damage = 42f; attackCooldown = 2.1f; sightRange = 26f; bleedChance = 0.5f; staggerResist = 3f; lootChance = 0.8f; attackRange = 2.3f; lungeBoost = 1.25f;
                    staggerThreshold = 250f;
                    break;
            }
            // rework 2: Stability (Dead Island 2): walker 60, runner 45, crawler 30, brute 250 (melee research spec 8)
            maxStability = variant switch
            {
                ZombieVariant.Runner => 45f,
                ZombieVariant.Crawler => 30f,
                ZombieVariant.Brute => 250f,
                ZombieVariant.Giant => 600f,
                ZombieVariant.Soldier => 80f,
                ZombieVariant.Police => 70f,
                ZombieVariant.Firefighter => 100f,
                ZombieVariant.Hound => 40f,
                ZombieVariant.Blind => 50f,
                _ => 60f,
            };
            stability = maxStability;
            grabs = variant != ZombieVariant.Brute && variant != ZombieVariant.Giant && variant != ZombieVariant.Hound;
            health = maxHealth;
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (!rig) rig = GetComponentInChildren<CharacterRig>();
            health = maxHealth;
            reactions = GetComponent<ZombieReactions>();
            if (!reactions) reactions = gameObject.AddComponent<ZombieReactions>();
            RollSenses();
            // links (canal edges, horde entries, fence crossings) are climbed in code, not glided across
            if (agent) agent.autoTraverseOffMeshLink = false;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable()
        {
            All.Remove(this);
            PlayerGrab.Remove(this);
            if (thumpTarget) thumpTarget.Leave(this);
            if (siegeCar) Siege.Release(this, siegeCar);
        }

        void Start()
        {
            groanTimer = Random.Range(4f, 16f);          // the first sound 4-16 s after it appears (ZR3)
            thinkTimer = Random.Range(0f, 0.3f);
            agent.avoidancePriority = Random.Range(30, 70);
            nextCue = Time.time + Random.Range(1.5f, 4f);     // a special announces itself soon after it arrives
            HordeCrowd.Ensure();
            wanderHeading = Random.Range(0f, 360f);
            // a zombie told where to go before its first frame (a director's horde, a rush) keeps that order
            if (CurrentState == State.Idle && stateTimer <= 0f) EnterIdle(Random.Range(0.5f, 4f));
        }

        // ------------------------------------------------------------------ update
        static readonly Unity.Profiling.ProfilerMarker UpdateMarker = new Unity.Profiling.ProfilerMarker("ZS.Zombie.Update");

        void Update()
        {
            using (UpdateMarker.Auto()) Tick();
        }

        void Tick()
        {
            float dt = Time.deltaTime;
            if (IsDead) { UpdateDeath(); return; }

            var gm = GameManager.I;
            if (gm && gm.Player && !player)
            {
                player = gm.Player.transform;
                playerStats = gm.Stats;
                playerController = gm.Player;
            }

            // voices (roster research ZR3, Unturned's cadence): idle, a one-in-five chance every 4-8 s; chasing every
            // 2.5-4 s; brutes and giants every 2-4 s
            groanTimer -= dt;
            if (groanTimer <= 0f)
            {
                bool big = variant == ZombieVariant.Brute || variant == ZombieVariant.Giant;
                groanTimer = big ? Random.Range(2f, 4f) : IsChasing ? Random.Range(2.5f, 4f) : Random.Range(4f, 8f);
                if (IsChasing || big || Random.value < 0.2f) ZombieVoice(IsChasing ? "zombie_chase" : "zombie_idle", IsChasing ? 0.8f : 0.55f);
            }

            thinkTimer -= dt;
            if (thinkTimer <= 0f)
            {
                thinkTimer = 0.2f + Random.value * 0.05f;
                Think();
            }

            UpdateCue();
            RegenStability(dt);
            if (CurrentState == State.Vault) { UpdateVault(); return; }
            if (!agent.isOnNavMesh) return;
            // a link under its feet (canal edge, horde entry, fence crossing): climb it
            if (agent.isOnOffMeshLink && CurrentState != State.Stagger) { StartLinkVault(); return; }
            GuardPath();

            switch (CurrentState)
            {
                case State.Idle:
                    stateTimer -= dt;
                    if (idleAct != IdleAct.None) UpdateIdleAct(dt);
                    else LookAround(dt);
                    if (stateTimer <= 0f) StartWander();
                    break;
                case State.Wander:
                case State.Investigate:
                    if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.3f)
                    {
                        if (CurrentState == State.Wander && idleAct != IdleAct.None) BeginIdleAct();
                        else if (CurrentState == State.Investigate && (JoinThumpNear() || SearchOn())) { }
                        // night changes how they move, not how many there are (ZOM2): half the standing about after dark
                        else EnterIdle((CurrentState == State.Investigate ? Random.Range(3f, 6f) : Random.Range(3f, 10f))
                                       * Mathf.Lerp(1f, 0.5f, DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f));
                    }
                    break;
                case State.Chase:
                    repathTimer -= dt;
                    if (repathTimer <= 0f && player)
                    {
                        float pd = FlatDistance(player.position);
                        // near ones re-plan often, far ones (a rush 60 m out) a few times a second at most (AI research #1)
                        repathTimer = pd < 10f ? 0.25f : pd < 35f ? 0.5f : 1f;
                        // the blind only know where they last heard or touched you; the rest go for you while they
                        // see you (and a moment after: rounding a corner), then for where you were going (Think)
                        Vector3 target = blind ? lastKnown : ChaseTarget(pd);
                        // never restart a request still being worked out (that starved paths to unreachable places
                        // forever), nor while it walks the straight line after one (GuardPath)
                        if (!agent.pathPending && Time.time >= straightUntil
                            && (pd < 10f || !agent.hasPath || (target - lastPathTarget).sqrMagnitude > 0.6f))
                        {
                            lastDestOk = agent.SetDestination(target);
                            lastPathTarget = target;
                        }
                        // the lunge: a burst of speed over the last few metres
                        agent.speed = ChaseSpeedNow * limp * (pd < lungeRange ? lungeBoost : 1f);
                    }
                    if (player && Time.time >= nextAttackTime && InReach() && HordeCrowd.MaySwing(this)) StartAttack();
                    break;
                case State.Attack:
                    UpdateAttack(dt);
                    break;
                case State.Grab:
                    UpdateGrab(dt);
                    break;
                case State.Thump:
                    UpdateThump(dt);
                    break;
                case State.ThumpVehicle:
                    UpdateSiege(dt);
                    break;
                case State.Stagger:
                    stateTimer -= dt;
                    if (!KnockedDown) StaggerAnim = Mathf.Clamp01(stateTimer / 0.4f);
                    else if (Time.time < downTurnUntil) transform.rotation = Quaternion.Slerp(transform.rotation, downFacing, 1f - Mathf.Exp(-22f * dt));
                    agent.Move(knockVel * dt);
                    knockVel = Vector3.Lerp(knockVel, Vector3.zero, 1f - Mathf.Exp((KnockedDown ? -4f : -8f) * dt));
                    if (stateTimer <= 0f)
                    {
                        StaggerAnim = 0f;
                        KnockedDown = false;
                        agent.isStopped = false;
                        // up again: after you if it knows where you are, otherwise on to where it was going (a fence fall)
                        if (staggerResumeInvestigate && Time.time - LastSeenTime > 2f) { staggerResumeInvestigate = false; Investigate(staggerGoal, true); }
                        else { staggerResumeInvestigate = false; StartChase(); }
                    }
                    break;
            }
        }

        bool lastDestOk;
        float pendingSince = -1f, straightUntil = -1f;
        float baseStopping = -1f;
        /// <summary>It is walking straight at its goal because the real path could not be found in time (likely unreachable).</summary>
        public bool WalkingStraight => Time.time < straightUntil + 1f;
        public int StraightLines { get; private set; }

        /// <summary>
        /// A path to a place it cannot reach (inside a closed house, a garden pen) floods the whole 3 x 3 km navmesh and
        /// can take many seconds; re-asking every 0.25 s restarted it for ever and the zombie stood still (2026-11-30).
        /// A request still pending after 0.6 s is dropped: it walks straight at the goal as far as the walkable ground
        /// goes (Project Zomboid's straight-line walk to a sound), which also marks the way as blocked for CheckObstacles
        /// (thump the door, vault the wall).
        /// </summary>
        void GuardPath()
        {
            if (!agent.pathPending) { pendingSince = -1f; return; }
            if (pendingSince < 0f) { pendingSince = Time.time; return; }
            if (Time.time - pendingSince < 0.6f) return;
            pendingSince = -1f;
            Vector3 goal = CurrentState == State.Chase && player ? (blind ? lastKnown : player.position)
                         : CurrentState == State.Investigate ? investigateGoal
                         : CurrentState == State.Thump ? thumpStand
                         : CurrentState == State.ThumpVehicle ? siegeStand
                         : agent.destination;
            agent.ResetPath();
            Vector3 to = goal;
            if (NavMesh.Raycast(transform.position, goal, out var hit, NavMesh.AllAreas)) to = hit.position;
            agent.SetDestination(to);
            straightUntil = Time.time + 2f;
            StraightLines++;
        }

        /// <summary>Walking up to a stand point (a door, a place at a car): stop on it, not 1.1 m short.</summary>
        void Precise(bool on)
        {
            if (!agent) return;
            if (baseStopping < 0f) baseStopping = agent.stoppingDistance;
            agent.stoppingDistance = on ? 0.1f : baseStopping;
        }

        /// <summary>One line of its state for tests and the debug overlay.</summary>
        public string DebugLine
        {
            get
            {
                string a = agent && agent.enabled ? $"speed {agent.speed:0.00} vel {agent.velocity.magnitude:0.00} stopped {agent.isStopped} path {agent.pathStatus} has {agent.hasPath} pending {agent.pathPending} left {agent.remainingDistance:0.0} dest {(agent.destination - transform.position).magnitude:0.0} m (set ok {lastDestOk}, target {(lastPathTarget - transform.position).magnitude:0.0} m) onMesh {agent.isOnNavMesh} upd {agent.updatePosition} link {agent.isOnOffMeshLink}" : "no agent";
                float d = player ? FlatDistance(player.position) : -1f;
                return $"{variant} {CurrentState} d={d:0.00} aware {Awareness:0.00} seen {Time.time - LastSeenTime:0.0}s ago, slot {Slot} waiting {WaitingForSlot}, attack {AttackAnim:0.00} next {nextAttackTime - Time.time:0.0}s, grabs {GrabsMade}, {a}";
            }
        }

        /// <summary>In reach to swing: at the player (or the vehicles stream's anchor), with a clear line.</summary>
        bool InReach()
        {
            if (GoalOverride != null && GoalOverride(this, out var goal)) return FlatDistance(goal) <= attackRange;
            return FlatDistance(player.position) <= attackRange + CarReach && HasLineOfSight(1.0f);
        }

        // ------------------------------------------------------------------ idle life: wandering (rework 2)
        float wanderHeading, lookYaw, nextLook;

        /// <summary>Standing about: now and then it turns its body a little, as if listening (not frozen in place).</summary>
        void LookAround(float dt)
        {
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + Random.Range(2.5f, 7f);
                lookYaw = transform.eulerAngles.y + Random.Range(-70f, 70f);
            }
            var want = Quaternion.Euler(0f, lookYaw, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 35f * dt);
        }

        /// <summary>
        /// Where a chaser heads: straight for you when close, alone, or blind; in a pack each one swings round to its
        /// own side (its flank angle, shrinking as it closes in), so a mob surrounds you and some come from behind
        /// instead of queueing in one file (research: Days Gone's horde uses the ground to surround the player).
        /// </summary>
        Vector3 ChaseTarget(float dist)
        {
            // the vehicles stream's anchor round the car the player sits in
            if (GoalOverride != null && GoalOverride(this, out var goal)) return goal;
            Vector3 p = player.position;
            var rules = ZombieDirector.I ? ZombieDirector.I.pacing : null;
            // close in: its place in the ring round the player, or the waiting ring outside it (HordeCrowd); the last
            // metre and a half straight in, from that side
            if (HasSlot) return dist < (rules != null ? rules.slotRadius : 1.2f) + 1.4f ? p : SlotPoint;
            if (WaitingForSlot) return SlotPoint;
            if (rules != null && !rules.flank) return p;
            if (Mathf.Abs(FlankAngle) < 1f || dist < 4f || HordeCrowd.ChasersNearPlayer < 3) return p;
            Vector3 away = transform.position - p; away.y = 0f;
            if (away.sqrMagnitude < 0.01f) return p;
            float w = Mathf.InverseLerp(4f, 16f, dist);
            Vector3 t = p + Quaternion.Euler(0f, FlankAngle * w, 0f) * away.normalized * (Mathf.Min(dist * 0.55f, 7f) * w);
            // keep the point in the open ground around the player (never behind a house: that path could be long)
            if (NavMesh.Raycast(p, t, out var h, NavMesh.AllAreas)) t = h.position;
            return t;
        }

        // ------------------------------------------------------------------ idle life
        /// <summary>
        /// Some wanderers go to a body and feed on it, some beat on a wall, so a street looks lived in (dead) before
        /// you are seen. Any sound or sight of you ends it at once.
        /// </summary>
        bool TryIdleAct()
        {
            idleAct = IdleAct.None;
            if (blind || variant == ZombieVariant.Crawler || variant == ZombieVariant.Hound || isBoss || Legless) return false;
            var mec = GetComponent<ZombieMecanim>();
            if (!mec || !mec.CanIdleAct) return false;
            float roll = Random.value;
            if (roll < 0.4f)
            {
                var corpse = ZombieGore.NearestCorpse(transform.position, 20f);
                if (corpse)
                {
                    Vector2 o = Random.insideUnitCircle.normalized * 0.75f;
                    if (NavMesh.SamplePosition(corpse.position + new Vector3(o.x, 0f, o.y), out var h, 1.2f, NavMesh.AllAreas))
                    {
                        idleAct = IdleAct.Feed; idleTarget = corpse; idleSpot = h.position; idleFace = corpse.position;
                        return true;
                    }
                }
            }
            if (roll > 0.82f)
            {
                // a wall within a few metres ahead or to a side
                Vector3 eye = transform.position + Vector3.up * 1.2f;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 d = Quaternion.Euler(0f, (i - 1) * 90f + Random.Range(-20f, 20f), 0f) * transform.forward;
                    if (!Physics.Raycast(eye, d, out var w, 7f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    if (Mathf.Abs(w.normal.y) > 0.3f || w.collider.GetComponentInParent<Vehicle>()) continue;
                    Vector3 stand = w.point + w.normal * 0.7f; stand.y = transform.position.y;
                    if (!NavMesh.SamplePosition(stand, out var h, 1f, NavMesh.AllAreas)) continue;
                    idleAct = IdleAct.Bang; idleSpot = h.position; idleFace = w.point;
                    return true;
                }
            }
            return false;
        }

        void BeginIdleAct()
        {
            var act = idleAct;
            var target = idleTarget;
            EnterIdle(act == IdleAct.Feed ? Random.Range(14f, 32f) : Random.Range(6f, 13f));
            idleAct = act;
            idleTarget = target;          // EnterIdle cleared it (the first test run: walkers stood at the body and never knelt)
            if (act == IdleAct.Feed) Feeding = true;
            else { Banging = true; nextBang = Time.time + Random.Range(0.3f, 1f); }
        }

        void UpdateIdleAct(float dt)
        {
            if (idleAct == IdleAct.Feed && !idleTarget) { ClearIdleAct(); return; }
            Vector3 to = idleFace - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-4f * dt));
            if (idleAct == IdleAct.Bang)
            {
                if (Time.time >= nextBang)
                {
                    nextBang = Time.time + Random.Range(1.1f, 2.2f);
                    Bangs++;
                    bangSoundAt = Time.time + 0.38f;
                }
                if (bangSoundAt > 0f && Time.time >= bangSoundAt)
                {
                    bangSoundAt = -1f;
                    AudioFX.Play(Random.value < 0.5f ? "melee_wood" : "door", idleFace, 0.55f, Random.Range(0.75f, 0.95f), 0.1f, 28f);
                }
            }
            else if (Random.value < dt * 0.25f) ZombieVoice("zombie_idle", 0.4f);
        }

        void ClearIdleAct()
        {
            idleAct = IdleAct.None;
            idleTarget = null;
            Feeding = false;
            Banging = false;
            bangSoundAt = -1f;
        }

        // ------------------------------------------------------------------ special cues
        /// <summary>
        /// Specials announce themselves before they are seen (research: Booth's "dramatic anticipation"): a brute's low
        /// roar and stamp, a giant's deeper one, a hound's howl, the blind one's thin keening, a runner pack's shriek.
        /// </summary>
        void UpdateCue()
        {
            if (Time.time < nextCue || !player) return;
            nextCue = Time.time + Random.Range(9f, 17f);
            float d = FlatDistance(player.position);
            if (d < 10f || d > 75f) return;
            Vector3 at = transform.position + Vector3.up * 1.6f;
            switch (variant)
            {
                case ZombieVariant.Brute:
                    AudioFX.Play("zombie_screech", at, 1f, 0.62f, 0.05f, 85f);
                    AudioFX.Play("body_fall", transform.position, 0.45f, 0.55f, 0.05f, 50f);
                    break;
                case ZombieVariant.Giant:
                    AudioFX.Play("zombie_screech", at, 1f, 0.45f, 0.04f, 110f);
                    AudioFX.Play("body_fall", transform.position, 0.8f, 0.42f, 0.05f, 80f);
                    break;
                case ZombieVariant.Hound:
                    AudioFX.Play("zombie_screech", at, 0.85f, 1.75f, 0.06f, 80f);
                    break;
                case ZombieVariant.Blind:
                    AudioFX.Play("zombie_idle", at, 0.7f, 1.45f, 0.06f, 50f);
                    break;
                case ZombieVariant.Runner:
                    if (IsChasing || Rushing) AudioFX.Play("zombie_screech", at, 0.9f, 1.2f, 0.08f, 75f);
                    break;
            }
        }

        /// <summary>Plays a zombie sound; brutes are deeper, runners higher.</summary>
        float nextPain;
        float voice = -1f;

        void ZombieVoice(string clip, float volume)
        {
            // rework 2 (ZR3): only zombies within 40 m speak (a runner's shriek 60 m), and at most 12 voices at once,
            // nearest first: a 60-zombie rush is a crowd bed and a dozen voices, not 60 sources fighting for the mix
            bool shriek = clip == "zombie_screech";
            float range = shriek ? 60f : 40f;
            if (player && (player.position - transform.position).sqrMagnitude > range * range) return;
            if (!TakeVoice(clip == "zombie_die" || clip == "zombie_attack" || shriek)) return;
            // every zombie has its own voice: the same recordings at a pitch that differs per individual
            if (voice < 0f) voice = Random.Range(0.86f, 1.14f);
            float pitch = variant == ZombieVariant.Giant ? 0.6f : variant == ZombieVariant.Brute ? 0.75f : variant == ZombieVariant.Runner ? 1.18f : variant == ZombieVariant.Blind ? 1.3f : variant == ZombieVariant.Hound ? 1.55f : 1f;
            AudioFX.PlayVariant(clip, transform.position + Vector3.up * 1.6f, volume, pitch * voice, 0.05f, range);
        }

        /// <summary>Most zombie voices at once (ZR3).</summary>
        public const int MaxVoices = 12;
        static readonly float[] voiceEnds = new float[MaxVoices];
        /// <summary>Voices that wanted to speak but had no slot (tests, debug).</summary>
        public static int VoicesDropped { get; private set; }
        public static int VoicesNow { get { int n = 0; for (int i = 0; i < MaxVoices; i++) if (voiceEnds[i] > Time.time) n++; return n; } }

        /// <summary>A free voice slot for about 1.6 s; an important sound (a death, an attack, a shriek) may take the slot ending soonest.</summary>
        static bool TakeVoice(bool important)
        {
            int soonest = 0;
            for (int i = 0; i < MaxVoices; i++)
            {
                if (voiceEnds[i] <= Time.time) { voiceEnds[i] = Time.time + 1.6f; return true; }
                if (voiceEnds[i] < voiceEnds[soonest]) soonest = i;
            }
            if (!important) { VoicesDropped++; return false; }
            voiceEnds[soonest] = Time.time + 1.6f;
            return true;
        }

        /// <summary>Extra reach needed to hit someone sitting in the middle of a car.</summary>
        static float CarReach => Vehicle.Driven ? Vehicle.Driven.halfExtents.z * 0.8f : 0f;

        float FlatDistance(Vector3 p)
        {
            var d = p - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        void Think()
        {
            float dt = lastThinkTime > 0f ? Mathf.Min(0.5f, Time.time - lastThinkTime) : 0.2f;
            lastThinkTime = Time.time;
            if (!player || playerStats == null || playerStats.IsDead)
            {
                if (IsHunting) { if (CurrentState == State.Grab) ReleaseGrab(); if (CurrentState == State.Thump) EndThump(false); Searching = false; StartWander(); }
                return;
            }
            if (CurrentState == State.Vault || CurrentState == State.Grab) return;
            float dist = Vector3.Distance(transform.position, player.position);
            if (dist > 90f && !Rushing && !IsHunting) { Awareness = 0f; return; }
            // in a rush they know where you are, the way a Left 4 Dead mob does (the director's crescendos)
            bool noclip = playerController && playerController.Noclip;
            bool sees = !noclip && (Rushing || (CurrentState != State.Stagger && Perceive(dist, dt)));
            // the player sits in a car: the siege runs it (Zombie.Vehicle.cs); a chaser near a car goes to besiege it
            if (CurrentState == State.ThumpVehicle) { if (sees) Spotted(); return; }
            if (Vehicle.Driven && !noclip && (CurrentState == State.Chase || (CurrentState == State.Investigate && Searching) || (sees && CurrentState != State.Stagger && CurrentState != State.Attack)))
            {
                if (sees) Spotted();
                if (ConsiderSiege(sees)) return;
            }
            if (sees)
            {
                lostSight = 0f;
                Spotted();
                if (CurrentState == State.Thump) ThinkThump(true);
                else if (CurrentState != State.Chase && CurrentState != State.Attack && CurrentState != State.Stagger)
                {
                    bool fresh = CurrentState != State.Investigate || !Searching;
                    StartChase();
                    if (fresh)
                    {
                        // runners shriek when they spot you; the rest groan, and the groan turns the idle ones near it
                        ZombieVoice(variant == ZombieVariant.Runner ? "zombie_screech" : "zombie_alert", variant == ZombieVariant.Runner ? 1f : 0.8f);
                        NoiseSystem.Emit(transform.position, variant == ZombieVariant.Runner ? 16f : 10f, NoiseKind.Voice, 8f, true);
                        HordeCrowd.AlertGroup(this);
                    }
                }
            }
            else
            {
                if (CurrentState == State.Chase && !Rushing)
                {
                    lostSight += dt;
                    // a moment of object permanence (it rounds the corner after you), then where you were going
                    if (lostSight > (blind ? 0.8f : 1.2f)) { if (blind) Investigate(lastKnown, true); else Hunt(); }
                }
                else if (CurrentState == State.Thump) ThinkThump(false);
            }
            // something in the way: thump it or climb over it
            if (CurrentState == State.Chase || CurrentState == State.Investigate)
                CheckObstacles(CurrentState == State.Chase ? (blind ? lastKnown : player.position) : investigateGoal);
        }

        bool HasLineOfSight(float eyeHeight)
        {
            if (!player) return false;
            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Vector3 target = player.position + Vector3.up * 1.4f;
            if (!Physics.Linecast(eye, target, out var block, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return true;
            // the car you are sitting in doesn't hide you
            return Vehicle.Driven && block.collider.GetComponentInParent<Vehicle>() == Vehicle.Driven;
        }

        float rushUntil;
        /// <summary>True while this zombie is part of a rush (ZombieDirector.StartRush).</summary>
        public bool Rushing => Time.time < rushUntil;

        /// <summary>
        /// Joins a rush: for this long it knows where you are and comes for you. Walkers jog instead of shuffling,
        /// like Left 4 Dead's commons when a mob is called (fourth playtest: hordes far too small and slow).
        /// </summary>
        public void Rush(float seconds)
        {
            if (IsDead) return;
            rushUntil = Time.time + seconds;
            if (variant == ZombieVariant.Walker || variant == ZombieVariant.Police || variant == ZombieVariant.Soldier || variant == ZombieVariant.Firefighter)
                chaseSpeed = Mathf.Max(chaseSpeed, 3.6f);
            if (CurrentState != State.Attack && CurrentState != State.Stagger && CurrentState != State.Grab && CurrentState != State.Vault && CurrentState != State.ThumpVehicle) StartChase();
        }

        // ------------------------------------------------------------------ states
        void EnterIdle(float duration)
        {
            ClearIdleAct();
            CurrentState = State.Idle;
            stateTimer = duration;
            if (agent && agent.isOnNavMesh) agent.ResetPath();
        }

        /// <summary>
        /// Where an idle zombie shuffles next (rework 2): to its group's leader if it is in one (packs with empty streets
        /// between them, Project Zomboid's rally groups), towards a place where loud noise keeps coming from (horde
        /// drift), or on along a slowly wandering heading. Some go to feed or to beat on a wall instead.
        /// </summary>
        void StartWander()
        {
            ClearIdleAct();
            Searching = false;
            CurrentState = State.Wander;
            if (!agent.isOnNavMesh) return;
            Precise(false);
            agent.isStopped = false;
            agent.speed = wanderSpeed;
            Vector3 pos = transform.position;
            // horde drift: repeated gunfire, alarms or horns somewhere out of earshot pull it that way, a few metres at a time
            bool leader = !Leader || Leader == this;
            if (leader && ZombieNoise.HotSpot(pos, DriftHeat, out var spot, out _) && FlatDistance(spot) > 8f)
            {
                Vector3 to = spot - pos; to.y = 0f;
                float step = Mathf.Min(to.magnitude, Random.Range(12f, 22f));
                Vector3 p = pos + Quaternion.Euler(0f, Random.Range(-20f, 20f), 0f) * to.normalized * step;
                if (NavMesh.SamplePosition(p, out var dh, 4f, NavMesh.AllAreas))
                {
                    Drifting = true;
                    agent.speed = wanderSpeed * 1.25f;
                    agent.SetDestination(dh.position);
                    return;
                }
            }
            Drifting = false;
            if (TryIdleAct())
            {
                agent.SetDestination(idleSpot);
                return;
            }
            // in a group: stay near the leader
            if (!leader)
            {
                Vector2 c = Random.insideUnitCircle * 3.5f;
                if (NavMesh.SamplePosition(Leader.transform.position + new Vector3(c.x, 0f, c.y), out var lh, 2f, NavMesh.AllAreas))
                {
                    agent.SetDestination(lh.position);
                    return;
                }
            }
            // on along a heading that wanders, turning back from walls and the edge of the walkable ground
            for (int i = 0; i < 6; i++)
            {
                wanderHeading += Random.Range(-40f, 40f) + (i > 2 ? 180f : 0f);
                Vector3 dir = Quaternion.Euler(0f, wanderHeading, 0f) * Vector3.forward;
                Vector3 p = pos + dir * Random.Range(5f, 13f);
                if (!NavMesh.SamplePosition(p, out var hit, 2.5f, NavMesh.AllAreas)) continue;
                if (NavMesh.Raycast(pos, hit.position, out _, NavMesh.AllAreas) && i < 4) continue;
                agent.SetDestination(hit.position);
                return;
            }
            EnterIdle(2f);
        }

        /// <summary>The heat (ZombieNoise) a place needs before idle zombies drift to it: about three pistol shots.</summary>
        public static float DriftHeat = 5f;
        /// <summary>Wandering towards a hot place (tests, debug).</summary>
        public bool Drifting { get; private set; }
        /// <summary>The leader of its idle group (HordeCrowd), itself if it leads one, null if alone.</summary>
        public Zombie Leader { get; set; }
        /// <summary>Where it was sent to investigate (the asked-for point; a partial path ends short of it).</summary>
        Vector3 investigateGoal;

        void Investigate(Vector3 pos, bool urgent)
        {
            if (!agent.isOnNavMesh) return;
            ClearIdleAct();
            if (CurrentState == State.Thump) EndThump(false);
            CurrentState = State.Investigate;
            investigateGoal = pos;
            Precise(false);
            agent.isStopped = false;
            agent.speed = (urgent ? ChaseSpeedNow * (blind ? 1f : 0.8f) : Mathf.Max(wanderSpeed * 1.6f, ChaseSpeedNow * 0.45f)) * limp;
            if (NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
            else agent.SetDestination(pos);
        }

        void StartChase()
        {
            ClearIdleAct();
            if (CurrentState == State.Thump) EndThump(false);
            Searching = false;
            if (CurrentState != State.Chase && CurrentState != State.Attack)
            {
                // each chaser keeps its own side of you: runners swing wide (and some come round behind), walkers less
                float wide = variant == ZombieVariant.Runner || variant == ZombieVariant.Hound ? Random.Range(35f, 90f) : Random.Range(10f, 60f);
                FlankAngle = blind ? 0f : wide * (Random.value < 0.5f ? -1f : 1f);
            }
            CurrentState = State.Chase;
            lostSight = 0f;
            if (!agent.isOnNavMesh) return;
            Precise(false);
            agent.isStopped = false;
            agent.speed = ChaseSpeedNow * limp;
            repathTimer = 0f;
        }

        void StartAttack()
        {
            ClearIdleAct();
            CurrentState = State.Attack;
            attackTimer = 0f;
            attackHitDone = false;
            AttackAnim = 0f;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            ZombieVoice("zombie_attack", 0.85f);
            ZombieSounds.Play("zombie_lunge", "zombie_attack", transform.position + Vector3.up * 1.4f, 0.5f, 1f, 18f);
        }

        /// <summary>
        /// The attack (rework 2): a readable wind-up with a lunge forward (up to 0.6 m in the first half), then at the
        /// moment it lands an ordinary zombie grabs you (see Zombie.Grab.cs) and a brute, giant or hound strikes.
        /// </summary>
        void UpdateAttack(float dt)
        {
            attackTimer += dt;
            AttackAnim = attackTimer / AttackDuration;
            bool overridden = GoalOverride != null && GoalOverride(this, out _);
            if (player)
            {
                Vector3 to = player.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-10f * dt));
                // the lunge: it throws itself the last half metre at you
                float d = to.magnitude;
                if (!overridden && !Vehicle.Driven && AttackAnim > 0.15f && AttackAnim < 0.5f && d > 0.9f && agent.isOnNavMesh)
                    agent.Move(to / Mathf.Max(0.01f, d) * Mathf.Min(d - 0.9f, 1.7f * dt));
            }
            if (!attackHitDone && AttackAnim >= 0.5f)
            {
                attackHitDone = true;
                if (player && playerStats && !playerStats.IsDead)
                {
                    float d = FlatDistance(player.position);
                    Vector3 to = player.position - transform.position; to.y = 0;
                    if (StrikeOverride != null && overridden && StrikeOverride(this)) { }
                    else if (d <= attackRange + 0.6f + CarReach && Vector3.Angle(transform.forward, to) < 80f && HasLineOfSight(1.2f))
                    {
                        if (Vehicle.Driven) { Vehicle.Driven.TakeHit(damage); ZombieDirector.I?.OnPlayerHurt(damage); }      // it beats on the bodywork instead
                        else if (WillGrab()) { BeginGrab(); return; }
                        else
                        {
                            playerStats.TakeDamage(damage, transform.position, bleedChance);
                            AudioFX.PlayVariant("hit_flesh", player.position + Vector3.up, 0.7f, 0.85f);
                            ZombieDirector.I?.OnPlayerHurt(damage);
                        }
                    }
                }
            }
            if (attackTimer >= AttackDuration)
            {
                AttackAnim = -1f;
                nextAttackTime = Time.time + attackCooldown - AttackDuration * 0.5f;
                agent.isStopped = false;
                StartChase();
            }
        }

        // ------------------------------------------------------------------ damage
        public bool TakeDamage(in DamageInfo info)
        {
            if (IsDead) return false;
            // caught unaware (it hadn't noticed you): ×1.25 (Unturned's backstab multiplier; roster research ZR10)
            wasUnaware = Unaware;
            health -= info.amount * (wasUnaware ? 1.25f : 1f);
            Effects.I?.BloodHit(info.point, info.direction, info.headshot || info.amount >= 45f);
            if (reactions) reactions.OnHit(info, health <= 0f);
            // legs hurt worth 40% of its health: it limps for good (also while it holds you or climbs)
            if (reactions && (reactions.LastRegion == ZombieReactions.Region.LegL || reactions.LastRegion == ZombieReactions.Region.LegR))
            {
                legDamage += info.amount;
                if (limp >= 1f && !Legless && legDamage >= maxHealth * 0.4f && variant != ZombieVariant.Crawler && health > 0f)
                {
                    limp = 0.65f;
                    ZombieSounds.Play("zombie_trip", "bone_break", transform.position + Vector3.up * 0.4f, 0.7f, 1f, 25f);
                }
            }

            if (player) lastKnown = player.position;
            if (health <= 0f)
            {
                Die(info);
                return true;
            }
            // it hurts: a grunt or a howl, not on every pellet
            if (Time.time > nextPain && Random.value < 0.8f)
            {
                nextPain = Time.time + Random.Range(0.7f, 1.5f);
                ZombieVoice("zombie_hurt", 0.85f);
            }
            // a melee blow on the one holding you breaks its grip (the shove's partner)
            if (CurrentState == State.Grab && info.melee) { ShovedOff(info.direction); return false; }
            // on the ground: it keeps taking damage, but nothing cuts the fall and get-up short
            if (KnockedDown) return false;
            // shot or struck by you: it knows where you are
            if (player && !(playerController && playerController.Noclip)) { lastKnown = player.position; huntUntil = Time.time + memory; }
            if (CurrentState == State.Vault || CurrentState == State.Grab) return false;
            React(info);
            return false;
        }

        // ------------------------------------------------------------------ stability and hit reactions (rework 2)
        float stability, lastHitTime = -10f, poiseUntil, firstInterrupt = -10f, limp = 1f, legDamage;
        int hitStreak, interrupts;
        bool wasUnaware;
        /// <summary>It hasn't noticed you: idle, wandering or following a sound, not after you.</summary>
        public bool Unaware => !IsHunting && !Rushing && Awareness < 1f && CurrentState != State.Stagger;
        public float Stability => stability;
        /// <summary>Hits in a row (each within 2 s of the last): 1 flinch, 2 a step back, 3 a heavy stagger or a fall.</summary>
        public int HitStreak => hitStreak;
        /// <summary>1, or slower once its legs are badly hurt (it limps).</summary>
        public float Limp => limp;
        public int Staggers { get; private set; }

        void RegenStability(float dt)
        {
            if (stability < maxStability && Time.time - lastHitTime > 1f) stability = Mathf.Min(maxStability, stability + 30f * dt);
        }

        /// <summary>
        /// A hit's Force (Dead Island 2): melee 10 + knockback × 25 (fists about 19, a machete 25, a crowbar 35, a bat 45),
        /// gunfire 0.45 × damage. Legs take ×1.3 (they give way), the head ×1.2, arms ×0.7.
        /// </summary>
        float Force(in DamageInfo info, ZombieReactions.Region region)
        {
            float f = info.melee ? 10f + info.knockback * 25f : info.amount * 0.45f;
            switch (region)
            {
                case ZombieReactions.Region.LegL:
                case ZombieReactions.Region.LegR: return f * 1.3f;
                case ZombieReactions.Region.Head: return f * 1.2f;
                case ZombieReactions.Region.ArmL:
                case ZombieReactions.Region.ArmR: return f * 0.7f;
                default: return f;
            }
        }

        /// <summary>
        /// How the body answers a hit that didn't kill it (Dead Island 2's Stability plus Dying Light 2's escalation;
        /// melee research spec 8):
        ///  - each hit drains its Force from Stability (refills at 30/s after 1 s); at zero an ordinary zombie goes down
        ///    (a leg shot trips it), a heavy one staggers for 0.8 s;
        ///  - hits in a row escalate: the first is the flinch (ZombieReactions), the second a step back (0.5-0.7 s), the
        ///    third a heavy stagger, or a fall if its Force is 35 or more;
        ///  - a wind-up is cut off by Force 20 (walkers) or 30 (runners); brutes, giants and bosses only flinch; cut off
        ///    twice in 3 s it gets 1.5 s of poise, so it stays a threat;
        ///  - legs: damage to the legs worth 40% of its health makes it limp (×0.65 speed) for good.
        /// </summary>
        void React(in DamageInfo info)
        {
            var region = reactions ? reactions.LastRegion : ZombieReactions.Region.Torso;
            float force = Force(info, region);
            bool leg = region == ZombieReactions.Region.LegL || region == ZombieReactions.Region.LegR;
            // the pellets of one blast (and the bodies of one swing) arrive as separate hits in one frame: one blow
            bool sameFrame = Time.frameCount == lastHitFrame;
            lastHitFrame = Time.frameCount;
            if (!sameFrame)
            {
                hitStreak = Time.time - lastHitTime < 2f ? hitStreak + 1 : 1;
                lastHitTime = Time.time;
            }
            stability -= force;
            float blast = frameForce(force);
            bool heavy = staggerResist >= 1f || isBoss;
            bool poised = Time.time < poiseUntil;
            Vector3 push = info.direction; push.y = 0f;
            if (push.sqrMagnitude < 1e-4f) push = -transform.forward;
            Vector3 runVel = agent.enabled ? agent.velocity : Vector3.zero; runVel.y = 0f;
            bool running = (variant == ZombieVariant.Runner || variant == ZombieVariant.Hound) && runVel.magnitude > 3f;

            // the wind-up cut off
            bool interrupt = CurrentState == State.Attack && !attackHitDone && !heavy && !poised
                             && force >= (variant == ZombieVariant.Runner || variant == ZombieVariant.Hound ? 30f : 20f);
            if (stability <= 0f)
            {
                stability = maxStability;
                if (!heavy)
                {
                    // a runner hit mid-sprint goes down along its run (Fatshark's running stagger); a leg gives way
                    if (running && Knockdown(runVel, 1.4f)) return;
                    if ((info.melee || leg || force >= 28f || blast >= 40f) && Knockdown(push, Mathf.Clamp(blast / 40f, 0.6f, 2f)))
                    {
                        if (leg) ZombieSounds.Play("zombie_trip", "body_fall", transform.position, 0.6f, 1f, 25f);
                        return;
                    }
                    Stagger(push, 0.6f, 3.5f);
                }
                else Stagger(push, 0.8f, 1.5f);
                return;
            }
            if (sameFrame) return;
            // one big hit (Unturned's stun threshold): commons 25, a brute 90, a giant 250
            bool big = info.amount >= staggerThreshold;
            // a melee blow to the head of one that hadn't noticed you, from behind, always staggers it
            Vector3 fromMe = player ? transform.position - player.position : -push; fromMe.y = 0f;
            bool ambush = wasUnaware && info.melee && region == ZombieReactions.Region.Head && Vector3.Dot(transform.forward, fromMe) > 0.3f;
            if (heavy)
            {
                if (big && !poised) { CountStagger(); Stagger(push, 0.8f, 1.5f); }
                else if (!IsChasing && CurrentState != State.Thump) StartChase();
                return;
            }
            if (poised && !ambush) { if (!IsChasing && CurrentState != State.Thump) StartChase(); return; }
            if (hitStreak >= 3 && force >= 35f && Knockdown(push, Mathf.Clamp(force / 40f, 0.6f, 2f))) return;
            if (hitStreak >= 3) { CountStagger(); Stagger(push, 0.75f, 4.2f); return; }
            if (hitStreak == 2 || interrupt || force >= 28f || big || ambush)
            {
                CountStagger();
                // a runner keeps going and stumbles on instead of stopping dead
                if (running && !info.melee) { Stagger(runVel.normalized, 0.45f, runVel.magnitude * 0.7f); return; }
                Stagger(push, big || ambush ? 1.0f : Random.Range(0.5f, 0.7f), 3.2f);       // about 0.4 m back
                return;
            }
            if (!IsChasing && CurrentState != State.Thump) StartChase();
        }

        /// <summary>Staggered twice in 3 s: 1.5 s of poise (only flinches), so it can't be stun-locked and stays a threat.</summary>
        void CountStagger()
        {
            if (Time.time - firstInterrupt > 3f) { firstInterrupt = Time.time; interrupts = 0; }
            if (++interrupts >= 2) poiseUntil = Time.time + 1.5f;
        }

        int lastHitFrame = -1;
        float frameForceSum;
        int frameForceFrame = -1;
        /// <summary>The Force of everything that hit it this frame (a shotgun blast), this hit included.</summary>
        float frameForce(float f)
        {
            if (frameForceFrame != Time.frameCount) { frameForceFrame = Time.frameCount; frameForceSum = 0f; }
            frameForceSum += f;
            return frameForceSum;
        }

        /// <summary>A step back along the blow (or along its run), for this long.</summary>
        void Stagger(Vector3 dir, float seconds, float speed)
        {
            if (!agent.isOnNavMesh) return;
            ClearIdleAct();
            if (CurrentState == State.Thump) EndThump(false);
            if (CurrentState == State.Grab) ReleaseGrab();
            if (CurrentState == State.ThumpVehicle) EndSiege();
            CurrentState = State.Stagger;
            KnockedDown = false;
            stateTimer = seconds;
            StaggerAnim = 1f;
            Staggers++;
            knockVel = dir.normalized * speed;
            agent.isStopped = true;
            AttackAnim = -1f;
        }

        /// <summary>
        /// Knocks it off its feet (a close shotgun blast, a heavy blow, or a shove from the weapons code): it falls
        /// along <paramref name="direction"/>, lies a moment and gets up, then comes again. Crawlers, brutes, giants and
        /// bosses don't go down. False when it can't be knocked down now.
        /// </summary>
        public bool Knockdown(Vector3 direction, float force = 1f)
        {
            if (IsDead || KnockedDown || isBoss || staggerResist >= 1f || variant == ZombieVariant.Crawler || Legless) return false;
            var mec = GetComponent<ZombieMecanim>();
            if (!mec || !mec.CanKnockdown || !agent.isOnNavMesh) return false;
            ClearIdleAct();
            CurrentState = State.Stagger;
            KnockedDown = true;
            Knockdowns++;
            stateTimer = mec.downTime;
            StaggerAnim = 0f;
            AttackAnim = -1f;
            Vector3 push = direction; push.y = 0f;
            knockVel = push.sqrMagnitude > 1e-4f ? push.normalized * Mathf.Clamp(force, 0.5f, 2f) * 1.6f : Vector3.zero;
            agent.isStopped = true;
            // it turns, as it goes over, so that the fall clip's direction is the blow's (a quick turn, not a snap)
            downFacing = push.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(mec.fallsBackward ? -push.normalized : push.normalized) : transform.rotation;
            downTurnUntil = Time.time + 0.25f;
            AudioFX.Play("body_fall", transform.position, 0.7f, 0.9f, 0.08f, 30f);
            return true;
        }

        /// <summary>A shove (for the weapons code): always knocks an ordinary zombie down if it can go down.</summary>
        public bool Shove(Vector3 direction) => Knockdown(direction, 1f);

        void Die(in DamageInfo info)
        {
            if (isBoss) BossDown();
            if (CurrentState == State.Grab) ReleaseGrab();
            if (CurrentState == State.Thump) EndThump(false);
            if (CurrentState == State.ThumpVehicle) EndSiege();
            if (CurrentState == State.Vault && agent && agent.enabled) agent.updatePosition = true;
            PlayerGrab.Remove(this);
            CurrentState = State.Dead;
            health = 0f;
            AttackAnim = -1f;
            All.Remove(this);
            deathTime = Time.time;
            Vector3 dir = info.direction; dir.y = 0;
            fallSign = Vector3.Dot(transform.forward, dir) >= 0f ? 1f : -1f;
            // bodies keep a little of their walking speed, so they slump forward instead of flying
            Vector3 momentum = agent && agent.enabled ? Vector3.ClampMagnitude(agent.velocity * 0.4f, 1.5f) : Vector3.zero;
            if (agent.isOnNavMesh) agent.ResetPath();
            agent.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            if (Spawner) Spawner.OnZombieDied(this);
            ZombieVoice("zombie_die", 0.8f);
            // the remaster's gore (ZombieReactions, ZombieGore) sprays its own darker blood; the old bright burst only without it
            if (info.headshot && ZombieGore.Level == GoreLevel.Off) Effects.I?.Blood(info.point, info.direction, 16);
            var gm = GameManager.I;
            if (gm) gm.OnZombieKilled(this, info);
            ZombieDirector.I?.OnZombieKilled(this);
            ClearIdleAct();
            KnockedDown = false;
            CreateCorpseLoot(gm);
            // physics ragdoll (and maybe a limb torn off) instead of a canned fall
            var rag = gameObject.AddComponent<ZombieRagdoll>();
            ragdolled = rag.Activate(this, info, momentum, corpseLoot ? corpseLoot.transform : null);
            AudioFX.Play("body_fall", transform.position, 0.7f);
        }

        /// <summary>
        /// A body that was dead before you arrived (CorpseProp): falls as a ragdoll where it stands and stays for the
        /// session. No kill, no XP, no voice, no spawner bookkeeping; it can be searched like any corpse.
        /// </summary>
        public void LieDead(Vector3 push)
        {
            // already killed in the frame before it lay down (a car ran it over): it has its ragdoll already
            if (IsDead) return;
            if (CurrentState == State.Grab) ReleaseGrab();
            if (CurrentState == State.Thump) EndThump(false);
            if (CurrentState == State.ThumpVehicle) EndSiege();
            PlayerGrab.Remove(this);
            CurrentState = State.Dead;
            health = 0f;
            AttackAnim = -1f;
            All.Remove(this);
            deathTime = Time.time;
            corpseLifetime = float.PositiveInfinity;
            fallSign = Random.value < 0.5f ? 1f : -1f;
            if (agent) { if (agent.enabled && agent.isOnNavMesh) agent.ResetPath(); agent.enabled = false; }
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            CreateCorpseLoot(GameManager.I);
            var rag = gameObject.AddComponent<ZombieRagdoll>();
            var info = new DamageInfo { amount = 20f, point = transform.position + Vector3.up, direction = push.sqrMagnitude > 0f ? push.normalized : transform.forward };
            ragdolled = rag.Activate(this, info, push, corpseLoot ? corpseLoot.transform : null);
        }

        /// <summary>A boss leaves real rewards: weapon parts, ammunition, medicine and a rare mod.</summary>
        void BossDown()
        {
            if (Boss == this) Boss = null;
            ZombieDirector.I?.AnnounceText($"{bossName} IS DOWN");
            var db = GameManager.I ? GameManager.I.database : null;
            if (!db) return;
            void Drop(string id, int amount)
            {
                var def = db.Get(id);
                if (!def) return;
                var s = new ItemStack(def, amount) { durability = 1f };
                if (def is WeaponDefinition w && w.IsFirearm) s.ammo = w.magSize;
                WorldItem.Spawn(s, transform.position + Vector3.up * 1.2f + Random.insideUnitSphere * 0.6f, Quaternion.Euler(0, Random.Range(0, 360f), 0), true);
            }
            Drop("weapon_parts", 2 + bossNumber);
            Drop(Random.value < 0.5f ? "ammo_762" : "ammo_12g", 20);
            Drop("medkit", 1);
            var mods = new[] { "mod_reddot", "mod_extmag", "mod_suppressor", "mod_compensator", "mod_grip" };
            Drop(mods[Random.Range(0, mods.Length)], 1);
            if (bossNumber >= 2) Drop(Random.value < 0.5f ? "ak47" : "deagle", 1);
        }

        bool ragdolled;
        /// <summary>True once the body has become a physics ragdoll (false for models without one, which play a death clip).</summary>
        public bool Ragdolled => ragdolled;

        /// <summary>The body becomes a container: 50% chance of cloth, small chance of other bits.</summary>
        void CreateCorpseLoot(GameManager gm)
        {
            var search = new GameObject("SearchBody");
            search.layer = Layers.Interactable;
            search.transform.SetParent(transform, false);
            // the body falls forward/backward along the zombie's facing
            search.transform.localPosition = new Vector3(0f, 0.3f, fallSign * 0.95f);
            var col = search.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(0.9f, 0.6f, 1.9f);

            corpseLoot = search.AddComponent<CorpseLoot>();
            corpseLoot.containerName = "Body";
            corpseLoot.searchTime = 1.4f;
            corpseLoot.respawns = false;
            corpseLoot.capacity = 6;
            corpseLoot.weaponPartsChance = 0.06f;
            var cl = (CorpseLoot)corpseLoot;
            cl.clothChance = clothChance;
            cl.extraChance = lootChance;
            cl.extraTable = gm ? gm.zombieLoot : null;
        }

        void UpdateDeath()
        {
            float t = Time.time - deathTime;
            if (ragdolled)
            {
                // the ragdoll freezes on its own; at the end of its life the body sinks into the ground
                if (t > corpseLifetime - 4f) transform.position += Vector3.down * Time.deltaTime * 0.25f;
            }
            else if (rig)
            {
                float k = Mathf.Clamp01(t / 0.55f);
                k = k * k;
                rig.transform.localRotation = Quaternion.Euler(88f * k * fallSign, 0f, 0f);
                float sink = t > corpseLifetime - 4f ? (t - (corpseLifetime - 4f)) * 0.25f : 0f;
                rig.transform.localPosition = new Vector3(0f, 0.16f * k - sink, 0f);
            }
            bool beingLooted = GameManager.I && corpseLoot && GameManager.I.OpenedContainer == corpseLoot;
            if (t > corpseLifetime && !beingLooted) Destroy(gameObject);
        }

        public void Despawn()
        {
            All.Remove(this);
            Destroy(gameObject);
        }
    }
}
