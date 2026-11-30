using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Zombie brain: wander -> hear/see -> chase -> attack. Runs on NavMesh.
    /// Stats are editable on the prefabs in Assets/_Project/Prefabs/Zombies.
    /// When killed the body stays and can be searched (50% chance of cloth).
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class Zombie : MonoBehaviour, IDamageable
    {
        public static readonly List<Zombie> All = new List<Zombie>();

        public enum State { Idle, Wander, Investigate, Chase, Attack, Stagger, Dead }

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
        [Tooltip("Extra loot roll on the body (from the GameManager's zombie loot table)")]
        [Range(0, 1)] public float lootChance = 0.12f;
        [Range(0, 1)] public float clothChance = 0.5f;
        public float corpseLifetime = 150f;

        [Header("References")]
        public CharacterRig rig;

        public State CurrentState { get; private set; } = State.Idle;
        public bool IsDead => CurrentState == State.Dead;
        public bool IsChasing => CurrentState == State.Chase || CurrentState == State.Attack;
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
        bool attackHitDone;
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
        float nextBang, nextInterrupt, nextCue, bangSoundAt = -1f, downTurnUntil;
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
                HitchLog.Note("spawned " + v);
            }
            else
            {
                z = CreateProcedural(v, Random.Range(0, 100000));
                z.transform.SetPositionAndRotation(position, rotation);
                z.ApplyVariantDefaults();
            }
            z.Spawner = spawner;
            // small per-zombie variation so a horde doesn't move in lockstep
            z.chaseSpeed *= Random.Range(0.9f, 1.1f);
            if (DayNightCycle.I) z.ApplyDayScaling(DayNightCycle.I.Day);
            return z;
        }

        /// <summary>Each day zombies are a little tougher, hit a little harder and move a little faster (see <see cref="Progression"/>).</summary>
        public void ApplyDayScaling(int day)
        {
            maxHealth *= Progression.HealthScale(day);
            health = maxHealth;
            damage *= Progression.DamageScale(day);
            chaseSpeed *= Progression.SpeedScale(day);
        }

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
            switch (variant)
            {
                case ZombieVariant.Walker:
                    maxHealth = 100f; wanderSpeed = 0.55f; chaseSpeed = 2.4f; damage = 15f; attackCooldown = 1.3f; sightRange = 26f; bleedChance = 0.25f; staggerResist = 0.3f; lootChance = 0.12f;
                    break;
                case ZombieVariant.Runner:
                    // rare, fast and fragile: the one you have to shoot first
                    maxHealth = 55f; wanderSpeed = 0.9f; chaseSpeed = 5.7f; damage = 9f; attackCooldown = 0.95f; sightRange = 34f; bleedChance = 0.25f; staggerResist = 0.15f; lootChance = 0.1f; lungeBoost = 1.05f;
                    break;
                case ZombieVariant.Brute:
                    maxHealth = 300f; wanderSpeed = 0.5f; chaseSpeed = 2.1f; damage = 28f; attackCooldown = 1.8f; sightRange = 24f; bleedChance = 0.35f; staggerResist = 1.4f; lootChance = 0.3f; attackRange = 1.9f; lungeBoost = 1.2f;
                    break;
                case ZombieVariant.Soldier:
                    maxHealth = 150f; wanderSpeed = 0.6f; chaseSpeed = 2.7f; damage = 17f; attackCooldown = 1.2f; sightRange = 30f; bleedChance = 0.25f; staggerResist = 0.5f; lootChance = 0.4f;
                    break;
                case ZombieVariant.Police:
                    maxHealth = 125f; wanderSpeed = 0.6f; chaseSpeed = 2.6f; damage = 15f; attackCooldown = 1.2f; sightRange = 30f; bleedChance = 0.2f; staggerResist = 0.4f; lootChance = 0.35f;
                    break;
                case ZombieVariant.Firefighter:
                    maxHealth = 170f; wanderSpeed = 0.5f; chaseSpeed = 2.3f; damage = 18f; attackCooldown = 1.4f; sightRange = 26f; bleedChance = 0.2f; staggerResist = 0.7f; lootChance = 0.3f;
                    break;
                case ZombieVariant.Crawler:
                    // drags itself along: slow, low to the ground, easy to miss in long grass. The belly crawl clip
                    // covers 0.43 m/s; 0.8 m/s is as fast as it can be played (1.9x) without the body sliding (ZOM002)
                    maxHealth = 60f; wanderSpeed = 0.25f; chaseSpeed = 0.8f; damage = 12f; attackCooldown = 1.1f; sightRange = 18f; bleedChance = 0.35f; staggerResist = 0.5f; lootChance = 0.1f; attackRange = 1.3f; lungeBoost = 1.5f;
                    break;
                case ZombieVariant.Blind:
                    // eyeless: stands listening, then comes fast for whatever made a noise. Crouch past it.
                    maxHealth = 85f; wanderSpeed = 0.35f; chaseSpeed = 4.4f; damage = 18f; attackCooldown = 1.0f; sightRange = 0f; bleedChance = 0.3f; staggerResist = 0.3f; lootChance = 0.15f;
                    blind = true; hearing = 2.2f; lungeBoost = 1.1f;
                    break;
                case ZombieVariant.Hound:
                    // infected dog: the fast, weak one. Low to the ground, hard to hit, goes down in a couple of shots.
                    maxHealth = 40f; wanderSpeed = 1.0f; chaseSpeed = 6.2f; damage = 8f; attackCooldown = 0.85f; sightRange = 30f; bleedChance = 0.4f; staggerResist = 0.1f; lootChance = 0f;
                    hearing = 1.5f; lungeBoost = 1f; attackRange = 1.4f; clothChance = 0f;
                    break;
                case ZombieVariant.Giant:
                    // very rare, huge and nearly unstoppable: run, or spend a lot of ammunition
                    maxHealth = 750f; wanderSpeed = 0.45f; chaseSpeed = 2.0f; damage = 42f; attackCooldown = 2.1f; sightRange = 26f; bleedChance = 0.5f; staggerResist = 3f; lootChance = 0.8f; attackRange = 2.3f; lungeBoost = 1.25f;
                    break;
            }
            health = maxHealth;
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (!rig) rig = GetComponentInChildren<CharacterRig>();
            health = maxHealth;
            reactions = GetComponent<ZombieReactions>();
            if (!reactions) reactions = gameObject.AddComponent<ZombieReactions>();
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        void Start()
        {
            groanTimer = Random.Range(2f, 10f);
            thinkTimer = Random.Range(0f, 0.3f);
            agent.avoidancePriority = Random.Range(30, 70);
            nextCue = Time.time + Random.Range(1.5f, 4f);     // a special announces itself soon after it arrives
            HordeCrowd.Ensure();
            EnterIdle(Random.Range(0.5f, 4f));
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

            groanTimer -= dt;
            if (groanTimer <= 0f)
            {
                groanTimer = Random.Range(IsChasing ? 3f : 6f, IsChasing ? 6f : 15f);
                ZombieVoice(IsChasing ? "zombie_chase" : "zombie_idle", IsChasing ? 0.8f : 0.55f);
            }

            thinkTimer -= dt;
            if (thinkTimer <= 0f)
            {
                thinkTimer = 0.2f + Random.value * 0.05f;
                Think();
            }

            UpdateCue();
            if (!agent.isOnNavMesh) return;

            switch (CurrentState)
            {
                case State.Idle:
                    stateTimer -= dt;
                    if (idleAct != IdleAct.None) UpdateIdleAct(dt);
                    if (stateTimer <= 0f) StartWander();
                    break;
                case State.Wander:
                case State.Investigate:
                    if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.3f)
                    {
                        if (CurrentState == State.Wander && idleAct != IdleAct.None) BeginIdleAct();
                        else EnterIdle(CurrentState == State.Investigate ? Random.Range(2f, 4f) : Random.Range(2f, 7f));
                    }
                    break;
                case State.Chase:
                    repathTimer -= dt;
                    if (repathTimer <= 0f && player)
                    {
                        float pd = FlatDistance(player.position);
                        // near ones re-plan often, far ones (a rush 60 m out) a few times a second at most (AI research #1)
                        repathTimer = pd < 10f ? 0.25f : pd < 35f ? 0.5f : 1f;
                        // the blind only know where they last heard or touched you
                        Vector3 target = blind ? lastKnown : ChaseTarget(pd);
                        if (pd < 10f || !agent.hasPath || (target - lastPathTarget).sqrMagnitude > 0.6f)
                        {
                            agent.SetDestination(target);
                            lastPathTarget = target;
                        }
                        // the lunge: a burst of speed over the last few metres
                        agent.speed = chaseSpeed * (pd < lungeRange ? lungeBoost : 1f);
                    }
                    if (player && Time.time >= nextAttackTime && FlatDistance(player.position) <= attackRange + CarReach && HasLineOfSight(1.0f) && HordeCrowd.MaySwing(this)) StartAttack();
                    break;
                case State.Attack:
                    UpdateAttack(dt);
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
                        StartChase();
                    }
                    break;
            }
        }

        /// <summary>
        /// Where a chaser heads: straight for you when close, alone, or blind; in a pack each one swings round to its
        /// own side (its flank angle, shrinking as it closes in), so a mob surrounds you and some come from behind
        /// instead of queueing in one file (research: Days Gone's horde uses the ground to surround the player).
        /// </summary>
        Vector3 ChaseTarget(float dist)
        {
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
            if (blind || variant == ZombieVariant.Crawler || variant == ZombieVariant.Hound || isBoss) return false;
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
            // every zombie has its own voice: the same recordings at a pitch that differs per individual
            if (voice < 0f) voice = Random.Range(0.86f, 1.14f);
            float pitch = variant == ZombieVariant.Giant ? 0.6f : variant == ZombieVariant.Brute ? 0.75f : variant == ZombieVariant.Runner ? 1.18f : variant == ZombieVariant.Blind ? 1.3f : variant == ZombieVariant.Hound ? 1.55f : 1f;
            AudioFX.PlayVariant(clip, transform.position + Vector3.up * 1.6f, volume, pitch * voice, 0.05f, 32f);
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
            if (!player || playerStats == null || playerStats.IsDead)
            {
                if (IsChasing) StartWander();
                return;
            }
            float dist = Vector3.Distance(transform.position, player.position);
            if (dist > 90f && !Rushing) return;
            // in a rush they know where you are, the way a Left 4 Dead mob does
            bool sees = (Rushing || CanSeePlayer(dist)) && !(playerController && playerController.Noclip);
            if (sees)
            {
                lostSight = 0f;
                lastKnown = player.position;
                if (CurrentState != State.Chase && CurrentState != State.Attack && CurrentState != State.Stagger)
                {
                    StartChase();
                    // runners shriek when they spot you; the rest groan
                    ZombieVoice(variant == ZombieVariant.Runner ? "zombie_screech" : "zombie_alert", variant == ZombieVariant.Runner ? 1f : 0.8f);
                }
            }
            else if (CurrentState == State.Chase)
            {
                lostSight += 0.2f;
                if (lostSight > (blind ? 0.8f : 5f)) Investigate(lastKnown, blind);
            }
        }

        bool CanSeePlayer(float dist)
        {
            if (blind) return dist < 2.1f; // it only notices you when you are close enough to touch
            float range = sightRange * (playerController && playerController.IsCrouching ? 0.6f : 1f) * Flashlight.SightMultiplier();
            if (dist > range) return false;
            if (dist < 2.2f) return true;
            Vector3 to = player.position - transform.position;
            to.y = 0f;
            float angle = Vector3.Angle(transform.forward, to);
            if (angle > 70f && dist > 5f) return false;
            return HasLineOfSight(1.6f);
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
            if (CurrentState != State.Attack && CurrentState != State.Stagger) StartChase();
        }

        public void Hear(Vector3 pos, float radius)
        {
            if (IsDead || IsChasing || CurrentState == State.Stagger) return;
            radius *= hearing;
            float d = Vector3.Distance(transform.position, pos);
            if (d > radius) return;
            lastKnown = pos;
            Vector2 jitter = Random.insideUnitCircle * (blind ? Mathf.Min(1.5f, d * 0.05f) : Mathf.Min(8f, d * 0.12f));
            Investigate(pos + new Vector3(jitter.x, 0f, jitter.y), blind || radius > 25f);
        }

        // ------------------------------------------------------------------ states
        void EnterIdle(float duration)
        {
            ClearIdleAct();
            CurrentState = State.Idle;
            stateTimer = duration;
            if (agent && agent.isOnNavMesh) agent.ResetPath();
        }

        void StartWander()
        {
            ClearIdleAct();
            CurrentState = State.Wander;
            if (!agent.isOnNavMesh) return;
            agent.isStopped = false;
            agent.speed = wanderSpeed;
            if (TryIdleAct())
            {
                agent.SetDestination(idleSpot);
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                Vector2 c = Random.insideUnitCircle * 12f;
                Vector3 p = transform.position + new Vector3(c.x, 0, c.y);
                if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas))
                {
                    agent.SetDestination(hit.position);
                    return;
                }
            }
            EnterIdle(2f);
        }

        void Investigate(Vector3 pos, bool urgent)
        {
            if (!agent.isOnNavMesh) return;
            ClearIdleAct();
            CurrentState = State.Investigate;
            agent.isStopped = false;
            agent.speed = urgent ? chaseSpeed * (blind ? 1f : 0.8f) : Mathf.Max(wanderSpeed * 1.6f, chaseSpeed * 0.45f);
            if (NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
            else agent.SetDestination(pos);
        }

        void StartChase()
        {
            ClearIdleAct();
            if (CurrentState != State.Chase && CurrentState != State.Attack)
            {
                // each chaser keeps its own side of you: runners swing wide (and some come round behind), walkers less
                float wide = variant == ZombieVariant.Runner || variant == ZombieVariant.Hound ? Random.Range(35f, 90f) : Random.Range(10f, 60f);
                FlankAngle = blind ? 0f : wide * (Random.value < 0.5f ? -1f : 1f);
            }
            CurrentState = State.Chase;
            if (!agent.isOnNavMesh) return;
            agent.isStopped = false;
            agent.speed = chaseSpeed;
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
        }

        void UpdateAttack(float dt)
        {
            attackTimer += dt;
            AttackAnim = attackTimer / AttackDuration;
            if (player)
            {
                Vector3 to = player.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-10f * dt));
            }
            if (!attackHitDone && AttackAnim >= 0.5f)
            {
                attackHitDone = true;
                if (player && playerStats && !playerStats.IsDead)
                {
                    float d = FlatDistance(player.position);
                    Vector3 to = player.position - transform.position; to.y = 0;
                    if (d <= attackRange + 0.6f + CarReach && Vector3.Angle(transform.forward, to) < 80f && HasLineOfSight(1.2f))
                    {
                        if (Vehicle.Driven) Vehicle.Driven.TakeHit(damage);       // it beats on the bodywork instead
                        else
                        {
                            playerStats.TakeDamage(damage, transform.position, bleedChance);
                            AudioFX.PlayVariant("hit_flesh", player.position + Vector3.up, 0.7f, 0.85f);
                        }
                        ZombieDirector.I?.OnPlayerHurt(damage);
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
            health -= info.amount;
            Effects.I?.BloodHit(info.point, info.direction, info.headshot || info.amount >= 45f);
            if (reactions) reactions.OnHit(info, health <= 0f);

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
            // on the ground: it keeps taking damage, but nothing cuts the fall and get-up short
            if (KnockedDown) return false;

            bool stagger = info.melee ? info.knockback > staggerResist : (info.amount >= 45f && Random.value < 0.5f && staggerResist < 1f);
            // a solid hit during the wind-up cuts the attack off (not more than once every 1.6 s, so it can't be
            // stun-locked; brutes, giants and bosses shrug it off)
            if (!stagger && CurrentState == State.Attack && !attackHitDone && !isBoss && staggerResist < 1f && Time.time >= nextInterrupt
                && (info.melee || info.headshot || info.amount >= 25f))
            {
                stagger = true;
                nextInterrupt = Time.time + 1.6f;
            }
            // a runner or hound hit mid-sprint keeps going, stumbles on a metre or two, and sometimes goes down
            // (Fatshark's "running stagger": far better than an instant stop)
            Vector3 runVel = agent.enabled ? agent.velocity : Vector3.zero; runVel.y = 0f;
            bool running = (variant == ZombieVariant.Runner || variant == ZombieVariant.Hound) && runVel.magnitude > 3f;
            if (stagger && running && !info.melee && Random.value < 0.3f && Knockdown(runVel, 1.4f)) return false;
            if (stagger && agent.isOnNavMesh)
            {
                ClearIdleAct();
                CurrentState = State.Stagger;
                stateTimer = info.melee ? 0.3f + 0.15f * info.knockback : 0.22f;
                Vector3 push = info.direction; push.y = 0f;
                knockVel = push.normalized * (info.melee ? Mathf.Clamp(info.knockback - staggerResist, 0.3f, 2.5f) * 3.5f : 1f);
                if (running && !info.melee) { knockVel = runVel * 0.7f; stateTimer = 0.45f; }
                agent.isStopped = true;
                AttackAnim = -1f;
            }
            else if (!IsChasing)
            {
                StartChase();
            }
            return false;
        }

        /// <summary>
        /// Knocks it off its feet (a close shotgun blast, a heavy blow, or a shove from the weapons code): it falls
        /// along <paramref name="direction"/>, lies a moment and gets up, then comes again. Crawlers, brutes, giants and
        /// bosses don't go down. False when it can't be knocked down now.
        /// </summary>
        public bool Knockdown(Vector3 direction, float force = 1f)
        {
            if (IsDead || KnockedDown || isBoss || staggerResist >= 1f || variant == ZombieVariant.Crawler) return false;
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
