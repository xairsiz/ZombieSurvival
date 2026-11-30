using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Rework 2: gore that changes behaviour (gore research G3, roster research ZR8 and ZR12; Dead Island's FLESH idea
    /// that the body you damage is the body that fights you).
    ///  - An arm off: its blows are weaker (×0.6); both arms off: it can't grab, only lunge and bite. A brute that loses
    ///    an arm (120 damage to it) loses its smash.
    ///  - A leg off: it drops (the knockdown fall) and goes on as a crawler: the crawl clips on its own Animator, crawler
    ///    speed and reach, its scratches make you bleed, and it keeps the health it had. Bodies built before the crawl
    ///    states existed fall and drag the leg instead (limping at 0.45).
    /// </summary>
    public partial class Zombie
    {
        public int ArmsLost { get; private set; }
        /// <summary>Lost a leg and crawls now.</summary>
        public bool Legless { get; private set; }

        /// <summary>A limb's health (gore zone): 60 on a walker (60% of its health, at least 40), 120 on a brute.</summary>
        public float LimbHealth => variant == ZombieVariant.Brute ? 120f : variant == ZombieVariant.Giant ? 300f : Mathf.Max(40f, maxHealth * 0.6f);

        /// <summary>Upright bodies can lose a leg (crawlers, hounds and the boss can't).</summary>
        public bool CanLoseLeg => !Legless && !isBoss && variant != ZombieVariant.Crawler && variant != ZombieVariant.Hound && variant != ZombieVariant.Giant;

        public void LoseArm()
        {
            if (IsDead) return;
            ArmsLost = Mathf.Min(2, ArmsLost + 1);
            damage *= ArmsLost == 1 ? 0.6f : 1f;
            if (ArmsLost >= 2) { grabs = false; attackRange = Mathf.Max(0.9f, attackRange - 0.3f); }    // a bite only, a shorter reach
            // the brute's smash goes with its arm: it shoves now, it can't crush
            if (variant == ZombieVariant.Brute) attackRange = Mathf.Min(attackRange, 1.6f);
            ZombieVoice("zombie_hurt", 1f);
        }

        /// <summary>A leg is gone: it falls, then crawls at you.</summary>
        public void LoseLeg(Vector3 dir)
        {
            if (IsDead || !CanLoseLeg) return;
            Legless = true;
            if (CurrentState == State.Grab) ReleaseGrab();
            if (CurrentState == State.Thump) EndThump(false);
            ZombieSounds.Play("zombie_leg_sever", "bone_break", transform.position + Vector3.up * 0.5f, 1f, 0.9f, 35f);
            var mec = GetComponent<ZombieMecanim>();
            bool crawls = mec && mec.CanCrawl;
            // a crawler from now on, with the health it has left
            wanderSpeed = 0.3f;
            chaseSpeed = crawls ? Random.Range(0.6f, 0.8f) : chaseSpeed * 0.45f;
            attackRange = crawls ? 1.3f : attackRange;
            lungeBoost = 1.5f;
            bleedChance = 0.9f;
            maxStability = stability = 30f;
            sightRange *= 0.7f;
            limp = 1f;
            if (crawls)
            {
                mec.BeginCrawl();
                // lying along the ground: the body's hit capsule turns along the body, the agent gets low
                var body = GetComponent<CapsuleCollider>();
                if (body && body.direction == 1)
                {
                    float k = body.height / 1.12f;
                    body.direction = 2; body.center = new Vector3(0f, 0.25f * k, 0.05f * k); body.height = 1.7f * k; body.radius = 0.28f * k;
                }
                if (agent) { agent.height = 0.8f; agent.radius = 0.35f; }
            }
            else limp = 0.45f;
            if (!agent || !agent.isOnNavMesh) return;
            if (!crawls)
            {
                // no crawl states on this body: it falls (the knockdown) and gets up dragging the leg
                Knockdown(dir, 1f);
                return;
            }
            // it collapses forward onto its hands (the Animator blends from standing into the crawl) and lies a moment
            ClearIdleAct();
            ClearSlot();
            CurrentState = State.Stagger;
            KnockedDown = true;
            stateTimer = 0.9f;
            StaggerAnim = 0f;
            AttackAnim = -1f;
            Vector3 push = dir; push.y = 0f;
            knockVel = push.sqrMagnitude > 1e-4f ? push.normalized * 0.8f : Vector3.zero;
            agent.isStopped = true;
            AudioFX.Play("body_fall", transform.position, 0.7f, 0.9f, 0.08f, 30f);
        }
    }
}
