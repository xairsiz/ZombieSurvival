using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Rework 2: what a zombie does when something stands between it and what it wants (research "zombie
    /// AI, senses and hordes" §4 and specs 8-9).
    ///  - Thumping: a door, window, barricade or fence (<see cref="Thumpable"/>) on its way gets beaten on, a thump every
    ///    1.4-2.0 s, until it gives; every thump is a 25 m noise that brings more of them (at most six at one opening).
    ///    It stops when it sees you somewhere else, when a loud sound comes from behind it (unless it saw you in the last
    ///    5 s), or, once it has forgotten you, with a small chance as time goes by.
    ///  - Vaulting: a low wall or fence (0.35-1.3 m) straight ahead, with walkable ground behind it, is climbed over when
    ///    the way round is long or there is none. Over anything above 0.9 m it lands flat and needs a moment to get up
    ///    (runners also trip one time in ten); landing next to you it may lunge. NavMesh links (canal edges, horde
    ///    entries) are crossed the same way instead of gliding. Giants and the boss don't vault.
    ///    Rework 3: how it gets over is Zombie.Traverse.cs (a vault, a climb or a drop, each with its clip, hands
    ///    and feet on the obstacle and a ballistic fall).
    /// </summary>
    public partial class Zombie
    {
        Thumpable thumpTarget;
        float nextThump, thumpSoundAt = -1f, thumpDeadline;
        Vector3 thumpStand;
        bool thumpArrived;

        public Thumpable ThumpTarget => thumpTarget;
        public int Thumps { get; private set; }
        public int Vaults { get; private set; }

        /// <summary>Damage of one thump (roster research ZR5): walker 4, runner 3, brute 30, giant 120.</summary>
        public float ThumpPower => (variant switch
        {
            ZombieVariant.Brute => 30f,
            ZombieVariant.Giant => 120f,
            ZombieVariant.Firefighter => 6f,
            ZombieVariant.Soldier => 5f,
            ZombieVariant.Runner => 3f,
            ZombieVariant.Crawler => 2f,
            ZombieVariant.Hound => 1f,
            _ => 4f,
        }) * (isBoss ? 2f : 1f) * (ArmsLost >= 2 ? 0.3f : ArmsLost == 1 ? 0.6f : 1f);

        // ------------------------------------------------------------------ deciding
        /// <summary>From Think while it chases or investigates: thump what is in the way, or climb over it.</summary>
        void CheckObstacles(Vector3 goal)
        {
            if (!agent.isOnNavMesh || agent.pathPending) return;
            bool stuck = agent.pathStatus != NavMeshPathStatus.PathComplete || WalkingStraight || Detour(goal);
            // blocked: walk right up to whatever is in the way (not 1.1 m short of the path's end), to beat on it or climb it
            if (CurrentState == State.Chase || CurrentState == State.Investigate) Precise(stuck && agent.pathStatus != NavMeshPathStatus.PathComplete);
            if (!stuck) return;
            Vector3 pos = transform.position;
            // thump: an intact thumpable within reach that lies between it and where it wants to be
            var all = Thumpable.All;
            for (int i = 0; i < all.Count; i++)
            {
                var t = all[i];
                if (!t || t.Broken) continue;
                Vector3 c = t.WorldBounds.ClosestPoint(pos);
                c.y = pos.y;
                if ((c - pos).sqrMagnitude > 2.6f * 2.6f) continue;
                if (!t.Blocks(pos, goal)) continue;
                if (StartThump(t)) return;
            }
            if (CanVault && (TryVault(goal) || TryDrop(goal))) return;
            // no way in at all: the dead know a door gives. Head for the thumpable that leads closest to the goal
            // (zombies path through doors and windows as if they were open, then beat on them)
            if ((agent.pathStatus == NavMeshPathStatus.PathPartial || WalkingStraight) && all.Count > 0)
            {
                Vector3 end = agent.hasPath ? agent.pathEndPosition : transform.position;
                float endToGoal = FlatDist(end, goal);
                if (endToGoal < 2f) return;
                Thumpable best = null; float bestScore = float.MaxValue;
                for (int i = 0; i < all.Count; i++)
                {
                    var t = all[i];
                    if (!t || t.Broken || t.Thumpers >= t.MaxThumpers) continue;
                    // through it, the goal is nearer than the path's end can get
                    float through = FlatDist(t.StandPoint(goal), goal), toMe = FlatDist(t.WorldBounds.center, pos);
                    if (through > endToGoal - 0.3f || toMe > 35f) continue;
                    float score = through + toMe * 0.5f;
                    if (score < bestScore) { bestScore = score; best = t; }
                }
                if (best) StartThump(best);
            }
        }

        static float FlatDist(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        /// <summary>The way round is much longer than the straight line (or unknown).</summary>
        bool Detour(Vector3 goal)
        {
            float straight = FlatDistance(goal);
            if (straight < 1.5f) return false;
            float along = agent.remainingDistance;
            if (float.IsInfinity(along) || float.IsNaN(along)) return true;
            return along > straight * 1.6f + 4f;
        }

        bool CanVault => !isBoss && !Legless && variant != ZombieVariant.Giant && agent.enabled && agent.isOnNavMesh;

        /// <summary>
        /// The highest wall or fence it gets over (roster research ZR6): everyone steps over 0.6 m (crawlers drag over a
        /// 0.4 m kerb), walkers, brutes and hounds vault 1.2 m, only runners climb 2 m. Higher: it goes round.
        /// </summary>
        float MaxClimb => variant switch
        {
            ZombieVariant.Crawler => 0.45f,
            ZombieVariant.Runner => 2.0f,
            _ => 1.2f,
        };

        // ------------------------------------------------------------------ thumping
        bool StartThump(Thumpable t)
        {
            if (!t || t.Broken || !t.Join(this)) return false;
            if (thumpTarget && thumpTarget != t) thumpTarget.Leave(this);
            ClearIdleAct();
            ClearSlot();
            CurrentState = State.Thump;
            thumpTarget = t;
            thumpArrived = false;
            thumpStand = t.StandPoint(transform.position, t.IndexOf(this));
            thumpDeadline = Time.time + 6f + FlatDistance(thumpStand) / Mathf.Max(0.3f, wanderSpeed);
            Precise(true);
            agent.isStopped = false;
            agent.speed = Mathf.Max(wanderSpeed * 1.6f, chaseSpeed * 0.5f);
            agent.SetDestination(thumpStand);
            nextThump = Time.time + Random.Range(0.3f, 0.9f);
            return true;
        }

        void UpdateThump(float dt)
        {
            if (!thumpTarget || thumpTarget.Broken) { EndThump(true); return; }
            if (!thumpArrived)
            {
                if (agent.pathPending) return;
                // it can't get to it after all (a stand point across another wall): give it up
                if (Time.time > thumpDeadline) { EndThump(false); EnterIdle(Random.Range(2f, 5f)); return; }
                float left = FlatDistance(thumpStand);
                bool there = left <= 0.5f || (left < 1.2f && (!agent.hasPath || agent.remainingDistance <= 0.4f || agent.velocity.sqrMagnitude < 0.0025f));
                if (!there) return;
                thumpArrived = true;
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
            Vector3 face = thumpTarget.FacePoint(transform.position) - transform.position; face.y = 0f;
            if (face.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), 1f - Mathf.Exp(-8f * dt));
            if (Time.time >= nextThump)
            {
                nextThump = Time.time + Random.Range(1.4f, 2.0f);
                Banging = true;
                Bangs++;                       // the Animator plays a blow (ZombieMecanim)
                thumpSoundAt = Time.time + 0.38f;
            }
            if (thumpSoundAt > 0f && Time.time >= thumpSoundAt)
            {
                thumpSoundAt = -1f;
                Thumps++;
                var t = thumpTarget;
                if (t.Thump(this, ThumpPower, thumpTarget.FacePoint(transform.position))) EndThump(true);
            }
        }

        /// <summary>Stops thumping; <paramref name="resume"/>: carries on to what it wanted (you, or the sound).</summary>
        void EndThump(bool resume)
        {
            if (thumpTarget) thumpTarget.Leave(this);
            thumpTarget = null;
            Banging = false;
            thumpSoundAt = -1f;
            Precise(false);
            if (CurrentState != State.Thump) return;
            CurrentState = State.Idle;
            if (!agent.isOnNavMesh) return;
            agent.isStopped = false;
            if (!resume) return;
            if (player && Time.time - LastSeenTime < 3f) StartChase();
            else Investigate(lastKnown, true);
        }

        /// <summary>Thinking while it thumps: you in plain view elsewhere ends it; once it has forgotten you, it may give up.</summary>
        void ThinkThump(bool sees)
        {
            if (!thumpTarget || thumpTarget.Broken) { EndThump(true); return; }
            if (sees && player && !thumpTarget.Blocks(transform.position, player.position))
            {
                EndThump(false);
                StartChase();
                return;
            }
            // a small chance of losing interest once there is no reason left (2% per 10 s here)
            if (Time.time > huntUntil && Random.value < 0.002f) EndThump(false);
        }

        /// <summary>Arrived where a thump was heard: if the thumping is still going on there, it joins in.</summary>
        bool JoinThumpNear()
        {
            var all = Thumpable.All;
            Vector3 pos = transform.position;
            for (int i = 0; i < all.Count; i++)
            {
                var t = all[i];
                if (!t || t.Broken || t.Thumpers == 0) continue;
                Vector3 c = t.WorldBounds.ClosestPoint(pos); c.y = pos.y;
                if ((c - pos).sqrMagnitude > 4.5f * 4.5f) continue;
                if (StartThump(t)) return true;
            }
            return false;
        }

        /// <summary>A walker's chance to tumble over a wall or fence of 0.6 m or more and lie a moment (ZR6: 25%).</summary>
        public static float FenceTumbleChance = 0.25f;
        public int FenceFalls { get; private set; }
        public int FenceLunges { get; private set; }
    }
}
