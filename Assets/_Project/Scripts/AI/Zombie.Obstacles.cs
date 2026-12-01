using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Rework 2: what a zombie does when something stands between it and what it wants (research "Project Zomboid zombie
    /// AI, senses and hordes" §4 and specs 8-9).
    ///  - Thumping: a door, window, barricade or fence (<see cref="Thumpable"/>) on its way gets beaten on, a thump every
    ///    1.4-2.0 s, until it gives; every thump is a 25 m noise that brings more of them (at most six at one opening).
    ///    It stops when it sees you somewhere else, when a loud sound comes from behind it (unless it saw you in the last
    ///    5 s), or, once it has forgotten you, with a small chance as time goes by.
    ///  - Vaulting: a low wall or fence (0.35-1.3 m) straight ahead, with walkable ground behind it, is climbed over when
    ///    the way round is long or there is none. Over anything above 0.9 m it lands flat and needs a moment to get up
    ///    (runners also trip one time in ten); landing next to you it may lunge. NavMesh links (canal edges, horde
    ///    entries) are crossed the same way instead of gliding. Crawlers, brutes, giants and the boss don't vault.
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
            if (CanVault && TryVault(goal)) return;
            // no way in at all: the dead know a door gives. Head for the thumpable that leads closest to the goal
            // (Project Zomboid paths through doors and windows as if they were open, then beats on them)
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
            // Project Zomboid: a small chance of losing interest once there is no reason left (2% per 10 s here)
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

        // ------------------------------------------------------------------ vaulting
        Vector3 vaultFrom, vaultTo, vaultGoal;
        float vaultStart, vaultTime, vaultArc;
        bool vaultOnLink, vaultFall;
        State vaultResume;

        /// <summary>A low wall or fence straight ahead on the way to the goal, with walkable ground behind it: climb over.</summary>
        bool TryVault(Vector3 goal)
        {
            Vector3 pos = transform.position;
            Vector3 dir = goal - pos; dir.y = 0f;
            float dist = dir.magnitude;
            if (dist < 1.2f) return false;
            dir /= dist;
            if (!Physics.Raycast(pos + Vector3.up * 0.45f, dir, out var wall, 2.2f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return false;
            if (Mathf.Abs(wall.normal.y) > 0.5f) return false;                                     // a slope, not a wall
            if (wall.collider.GetComponentInParent<Vehicle>() || wall.collider.GetComponentInParent<Thumpable>()) return false;
            // a wall ahead but not yet at it: walk up to it first (the stopping distance is short while blocked)
            if (wall.distance > 0.9f)
            {
                if (!WalkingStraight && agent.pathStatus == NavMeshPathStatus.PathComplete) return false;
                Vector3 foot = wall.point - dir * 0.45f; foot.y = pos.y;
                if (NavMesh.SamplePosition(foot, out var fh, 0.8f, NavMesh.AllAreas)) { Precise(true); agent.SetDestination(fh.position); straightUntil = Time.time + 1f; }
                return false;
            }
            Vector3 over = wall.point + dir * 0.12f;
            if (!Physics.Raycast(over + Vector3.up * 1.7f, Vector3.down, out var top, 1.7f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return false;
            float h = top.point.y - pos.y;
            if (h < (variant == ZombieVariant.Crawler ? 0.2f : 0.35f) || h > MaxClimb) return false;
            // nothing above the top (a sill under a wall, a hedge under a branch)
            Vector3 above = new Vector3(pos.x, top.point.y + 0.35f, pos.z);
            if (Physics.Raycast(above, dir, Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(over.x, 0f, over.z)) + 1.1f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return false;
            // walkable ground on the far side
            for (float k = 0.45f; k <= 1.5f; k += 0.35f)
            {
                Vector3 land = over + dir * k;
                if (!NavMesh.SamplePosition(land, out var nh, 0.7f, NavMesh.AllAreas)) continue;
                if (Vector3.Dot(nh.position - wall.point, dir) < 0.3f) continue;               // that's still this side
                if (Mathf.Abs(nh.position.y - pos.y) > 1.5f) continue;
                StartVault(pos, nh.position, top.point.y, false);
                return true;
            }
            return false;
        }

        /// <summary>Crossing a NavMesh link (canal edges, horde entries): climbed or vaulted, never glided.</summary>
        void StartLinkVault()
        {
            var data = agent.currentOffMeshLinkData;
            Vector3 a = transform.position, b = data.endPos;
            // the highest thing under the link
            float topY = Mathf.Max(a.y, b.y);
            for (int i = 1; i <= 3; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / 4f);
                if (Physics.Raycast(new Vector3(p.x, topY + 2.5f, p.z), Vector3.down, out var hit, 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    topY = Mathf.Max(topY, hit.point.y);
            }
            StartVault(a, b, topY, true);
        }

        void StartVault(Vector3 from, Vector3 to, float topY, bool onLink)
        {
            ClearIdleAct();
            ClearSlot();
            vaultResume = CurrentState == State.Investigate ? State.Investigate : State.Chase;
            vaultGoal = CurrentState == State.Investigate ? investigateGoal : lastKnown;
            CurrentState = State.Vault;
            vaultFrom = from;
            vaultTo = to;
            vaultOnLink = onLink;
            vaultStart = Time.time;
            float h = topY - Mathf.Min(from.y, to.y);
            float rise = Mathf.Abs(to.y - from.y);
            vaultArc = Mathf.Max(0.15f, topY + 0.2f - Mathf.Max(from.y, to.y));
            // how long it takes (roster research ZR6): walkers clamber over a garden wall in 1.4 s, runners vault in 0.7 s
            // (and climb a 2 m wall in 1.8 s), brutes step over, crawlers drag themselves over a kerb
            if (rise > 0.8f) vaultTime = 0.7f + 0.35f * rise;                       // climbing a link up or down (a canal edge)
            else if (h < 0.6f) vaultTime = variant == ZombieVariant.Crawler ? 1.2f : 0.6f;
            else vaultTime = variant switch
            {
                ZombieVariant.Runner => h > 1.2f ? 1.8f : 0.7f,
                ZombieVariant.Hound => 0.6f,
                ZombieVariant.Brute => 0.9f,
                _ => 1.4f,
            };
            // walkers throw themselves over and tumble one time in four (Project Zomboid), runners trip one time in ten;
            // a long drop may floor anyone
            bool walkerLike = variant != ZombieVariant.Runner && variant != ZombieVariant.Hound && variant != ZombieVariant.Brute && variant != ZombieVariant.Crawler;
            vaultFall = (!onLink && h >= 0.6f && ((walkerLike && Random.value < FenceTumbleChance) || (variant == ZombieVariant.Runner && Random.value < 0.1f)))
                        || (from.y - to.y > 1.6f && Random.value < 0.5f);
            if (!onLink) { agent.isStopped = true; agent.updatePosition = false; }
            Vector3 d = to - from; d.y = 0f;
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(d);
            Vaults++;           // the Animator throws the arms up and over (an attack clip reads as clambering until a vault clip is imported)
            ZombieSounds.Play("zombie_vault", "impact_wood", Vector3.Lerp(from, to, 0.5f) + Vector3.up * 0.8f, 0.6f, 0.9f, 25f);
        }

        void UpdateVault()
        {
            float t = Mathf.Clamp01((Time.time - vaultStart) / Mathf.Max(0.05f, vaultTime));
            float k = t * t * (3f - 2f * t);
            Vector3 p = Vector3.Lerp(vaultFrom, vaultTo, k);
            p.y += Mathf.Sin(t * Mathf.PI) * vaultArc;
            transform.position = p;
            if (t < 1f) return;
            if (vaultOnLink) { if (agent.isOnOffMeshLink) agent.CompleteOffMeshLink(); }
            else { agent.Warp(vaultTo); agent.updatePosition = true; }
            agent.isStopped = false;
            CurrentState = vaultResume;
            Vector3 dir = vaultTo - vaultFrom; dir.y = 0f;
            if (vaultFall && Knockdown(dir, 0.8f))
            {
                FenceFalls++;
                staggerResumeInvestigate = vaultResume == State.Investigate;
                staggerGoal = vaultGoal;
                ZombieSounds.Play("zombie_land_fall", "body_fall", transform.position, 0.8f, 0.9f, 30f);
                return;
            }
            // landing next to you it lunges (Project Zomboid's fence lunge: half the time, if you are close)
            if (player && !Vehicle.Driven && FlatDistance(player.position) < 1.9f && Time.time - LastSeenTime < 2f && Random.value < 0.5f)
            {
                FenceLunges++;
                StartAttack();
                return;
            }
            if (vaultResume == State.Chase) StartChase();
            else Investigate(vaultGoal, true);
        }

        /// <summary>A walker's chance to tumble over a wall or fence of 0.6 m or more and lie a moment (ZR6: 25%).</summary>
        public static float FenceTumbleChance = 0.25f;
        public int FenceFalls { get; private set; }
        public int FenceLunges { get; private set; }
    }
}
