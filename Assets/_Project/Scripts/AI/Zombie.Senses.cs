using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>How well a zombie sees (rolled per zombie at spawn, Project Zomboid style).</summary>
    public enum SightSense { Poor, Normal, Eagle, None }
    /// <summary>How well a zombie hears.</summary>
    public enum HearingSense { Poor, Normal, Pinpoint }

    /// <summary>
    /// Rework 2: senses and memory (research "Project Zomboid zombie AI, senses and hordes" §1-3 and specs 5-7).
    ///  - Every zombie rolls its own sight and hearing (Eagle/Pinpoint 10%, Normal 45%, Poor 45%) and memory (Long 60 s,
    ///    Normal 30 s, Short 12 s), so a horde arrives as a trickle: the sharp ones first.
    ///  - Sight is a cone (full to 70 degrees, half to 110, nothing behind) whose reach shrinks in the dark (unless your
    ///    torch is on), in fog and when you crouch. Inside it, an awareness meter fills at a rate that falls from point
    ///    blank to the edge, times stance (crouched 0.4), stillness (0.7), light and cover (head showing over a car or a
    ///    low wall 0.35). It notices you when the meter is full; a zombie that is after you keeps you while it can see you.
    ///  - Hearing uses each noise's radius times the zombie's hearing; footsteps are rolls (50% walking, 25% sneaking);
    ///    an unseen sound is placed with an error (Pinpoint none, Normal 2-10 m, Poor 5-15 m); the loudest sound of the
    ///    last two seconds wins.
    ///  - Memory: when it loses sight it keeps your position for a moment, then heads for where you were going (your
    ///    last position plus your velocity times 2-4 s), searches a little further along that line while it remembers,
    ///    and settles back to idle. No zombie is ever told where you are (except in a director's rush).
    /// </summary>
    public partial class Zombie
    {
        [Header("Senses (rework 2; rolled per zombie at spawn)")]
        public SightSense sight = SightSense.Normal;
        public HearingSense hearingSense = HearingSense.Normal;
        [Tooltip("Seconds it keeps hunting you after losing you")] public float memory = 30f;

        /// <summary>0..1+ how sure it is that it has seen you (fills in sight, drains out of it).</summary>
        public float Awareness { get; private set; }
        /// <summary>When it last saw you (Time.time), or -100.</summary>
        public float LastSeenTime { get; private set; } = -100f;
        /// <summary>Where it thinks you are (seen, predicted or heard).</summary>
        public Vector3 LastKnown => lastKnown;
        /// <summary>True while it is searching for you from memory (lost sight, still remembers).</summary>
        public bool Searching { get; private set; }
        public float HuntUntil => huntUntil;

        float huntUntil = -100f, heardTime = -100f, heardVolume, lastThinkTime = -1f;
        Vector3 lastSeenVel;
        bool sensesRolled;

        /// <summary>Rolls this zombie's senses (Awake; tests may set them after Zombie.Spawn).</summary>
        void RollSenses()
        {
            if (sensesRolled) return;
            sensesRolled = true;
            float s = Random.value, h = Random.value, m = Random.value;
            sight = s < 0.1f ? SightSense.Eagle : s < 0.55f ? SightSense.Normal : SightSense.Poor;
            hearingSense = h < 0.1f ? HearingSense.Pinpoint : h < 0.55f ? HearingSense.Normal : HearingSense.Poor;
            memory = m < 0.15f ? 60f : m < 0.75f ? 30f : 12f;
            switch (variant)
            {
                case ZombieVariant.Runner:      // fresh: the alert ones
                    if (sight == SightSense.Poor) sight = SightSense.Normal;
                    if (hearingSense == HearingSense.Poor) hearingSense = HearingSense.Normal;
                    break;
                case ZombieVariant.Blind:
                    sight = SightSense.None; hearingSense = HearingSense.Pinpoint; memory = 12f;
                    break;
                case ZombieVariant.Hound:
                    hearingSense = HearingSense.Pinpoint;
                    break;
                case ZombieVariant.Brute:
                case ZombieVariant.Giant:
                    if (sight == SightSense.Eagle) sight = SightSense.Normal;
                    break;
            }
        }

        /// <summary>Sets the senses outright (tests, scripted zombies).</summary>
        public void SetSenses(SightSense s, HearingSense h, float memorySeconds)
        {
            sensesRolled = true;
            sight = s; hearingSense = h; memory = memorySeconds;
        }

        public float SightMul => sight == SightSense.Eagle ? 1.25f : sight == SightSense.Poor ? 0.65f : sight == SightSense.None ? 0f : 1f;
        public float HearingMul => hearing * (hearingSense == HearingSense.Pinpoint ? 1.25f : hearingSense == HearingSense.Poor ? 0.6f : 1f);

        /// <summary>How far it can see you now: its type's range times its eyes, the light (night, your torch) and the fog.</summary>
        public float SightRadius()
        {
            float r = sightRange * SightMul * Flashlight.SightMultiplier();
            if (RenderSettings.fog)
            {
                float vis = RenderSettings.fogMode == FogMode.Linear ? RenderSettings.fogEndDistance
                          : RenderSettings.fogDensity > 1e-5f ? 2.6f / RenderSettings.fogDensity : 9999f;
                r = Mathf.Min(r, Mathf.Max(8f, vis * 0.8f));
            }
            return r;
        }

        // ------------------------------------------------------------------ sight
        /// <summary>
        /// One look (every think, about 5 Hz): fills or drains the awareness meter; true when it has noticed you and can
        /// see you now.
        /// </summary>
        bool Perceive(float dist, float dt)
        {
            if (blind || sight == SightSense.None)
            {
                // it only notices you when you are close enough to touch
                bool touch = dist < 2.1f;
                Awareness = touch ? 1f : 0f;
                return touch;
            }
            float r = SightRadius();
            bool crouch = playerController && playerController.IsCrouching;
            bool moving = playerController && playerController.IsMoving;
            if (crouch) r *= 0.8f;
            // once it is after you it keeps its eyes on you further out
            if (IsChasing || CurrentState == State.Thump) r *= 1.5f;
            bool visible = false;
            float rate = 0f;
            if (dist < 2.2f)
            {
                visible = dist < 1.4f || HasLineOfSight(1.6f);
                rate = visible ? 50f : 0f;
            }
            else if (dist <= r)
            {
                Vector3 to = player.position - transform.position; to.y = 0f;
                float angle = Vector3.Angle(transform.forward, to);
                float cone = angle <= 70f ? 1f : angle <= 110f ? 0.5f : (dist < 4f ? 0.3f : 0f);
                if (IsChasing) cone = Mathf.Max(cone, 0.8f);        // turning its head as it runs
                if (cone > 0f)
                {
                    // the chest first; if it is hidden, the head (behind a car, a low wall, a fence)
                    float chestH = crouch ? 0.65f : 1.1f, headH = crouch ? 1.0f : 1.55f;
                    bool chest = LineClear(chestH), head = chest || LineClear(headH);
                    if (head)
                    {
                        visible = true;
                        rate = SpotRate(dist, r, cone, crouch, moving, chest, Flashlight.SightMultiplier());
                    }
                }
            }
            if (visible && rate > 0f) Awareness = Mathf.Min(1.5f, Awareness + rate * dt);
            else Awareness = Mathf.Max(0f, Awareness - 0.5f * dt);
            return visible && (Awareness >= 1f || IsChasing && Time.time - LastSeenTime < 1.5f);
        }

        /// <summary>
        /// How fast the awareness meter fills (per second) for a target in view: 3.5 × a chance that falls from 1 at
        /// point blank to 0.3 at the edge of sight, × the cone (1 ahead, 0.5 to the side), × stance (crouched 0.4), ×
        /// stillness (0.7), × cover (only the head showing 0.35), × light (night without a torch about 0.65).
        /// </summary>
        public static float SpotRate(float dist, float radius, float cone, bool crouched, bool moving, bool chestVisible, float light)
        {
            if (radius <= 0f || dist > radius) return 0f;
            float p = Mathf.Lerp(1f, 0.3f, dist / radius);
            p *= cone * (crouched ? 0.4f : 1f) * (moving ? 1f : 0.7f) * (chestVisible ? 1f : 0.35f) * Mathf.Clamp01(light + 0.1f);
            return p * 3.5f;
        }

        bool LineClear(float targetHeight)
        {
            Vector3 eye = transform.position + Vector3.up * 1.6f * Mathf.Abs(transform.lossyScale.y);
            Vector3 target = player.position + Vector3.up * targetHeight;
            if (!Physics.Linecast(eye, target, out var block, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return true;
            // the car you are sitting in doesn't hide you; a see-through thumpable (window, bars, low barricade) doesn't either
            if (Vehicle.Driven && block.collider.GetComponentInParent<Vehicle>() == Vehicle.Driven) return true;
            var t = block.collider.GetComponentInParent<Thumpable>();
            return t && t.seeThrough;
        }

        /// <summary>Saw you this think: remember where and which way you were going.</summary>
        void Spotted()
        {
            LastSeenTime = Time.time;
            lastKnown = player.position;
            lastSeenVel = HordeCrowd.PlayerVelocity;
            huntUntil = Time.time + memory;
            Searching = false;
        }

        /// <summary>
        /// Lost you: head for where you were going (last position plus velocity times 2-4 s, kept on the walkable mesh
        /// and short of walls), urgently, then search along that line while it remembers.
        /// </summary>
        void Hunt()
        {
            Vector3 v = lastSeenVel; v.y = 0f;
            Vector3 predicted = lastKnown + Vector3.ClampMagnitude(v * Random.Range(2f, 4f), 12f);
            if (NavMesh.SamplePosition(lastKnown, out var from, 2f, NavMesh.AllAreas))
            {
                if (NavMesh.Raycast(from.position, predicted, out var hit, NavMesh.AllAreas)) predicted = hit.position;
            }
            Searching = true;
            Investigate(predicted, true);
        }

        /// <summary>Reached where it thought you were: search a little further along your heading while it remembers.</summary>
        bool SearchOn()
        {
            if (!Searching || Time.time > huntUntil) { Searching = false; return false; }
            Vector3 v = lastSeenVel; v.y = 0f;
            Vector3 dir = v.sqrMagnitude > 0.04f ? v.normalized : transform.forward;
            dir = Quaternion.Euler(0f, Random.Range(-45f, 45f), 0f) * dir;
            Vector3 p = transform.position + dir * Random.Range(5f, 10f);
            if (!NavMesh.SamplePosition(p, out var h, 3f, NavMesh.AllAreas)) { Searching = false; return false; }
            Investigate(h.position, false);
            Searching = true;
            return true;
        }

        // ------------------------------------------------------------------ hearing
        /// <summary>The old call (director hordes, tests): a lure it will go to, heard like any sound.</summary>
        public void Hear(Vector3 pos, float radius)
        {
            var ev = new NoiseEvent { position = pos, radius = radius, volume = radius, kind = NoiseKind.Lure, time = Time.time };
            Hear(in ev);
        }

        /// <summary>A noise reaches this zombie (from <see cref="ZombieNoise.Broadcast"/>). True if it acts on it.</summary>
        public bool Hear(in NoiseEvent ev)
        {
            if (IsDead) return false;
            float r = ev.radius * HearingMul;
            Vector3 d3 = ev.position - transform.position;
            float d2 = d3.sqrMagnitude;
            if (d2 > r * r) return false;
            switch (CurrentState)
            {
                case State.Stagger:
                case State.Vault:
                case State.Grab:
                case State.Attack:
                case State.ThumpVehicle:
                    return false;
                case State.Chase:
                    // chasing what it sees: a noise doesn't pull it off you
                    if (Time.time - LastSeenTime < 0.5f || Rushing) return false;
                    break;
                case State.Thump:
                    // Project Zomboid 42.9: a loud, non-zombie sound behind a thumping zombie pulls it off, unless it saw
                    // you in the last 5 s
                    if (ev.sourceIsZombie || Time.time - LastSeenTime < 5f || ev.volume < 30f || d2 > 30f * 30f || Vector3.Dot(d3, transform.forward) > 0f) return false;
                    EndThump(false);
                    break;
            }
            // zombies' own noises (thumps, alert groans) bring the idle ones over, not the busy ones
            if (ev.sourceIsZombie && (IsChasing || Searching)) return false;
            // footsteps are rolls: half are heard walking, a quarter sneaking
            if (ev.kind == NoiseKind.Footstep && Random.value > 0.5f) return false;
            if (ev.kind == NoiseKind.FootstepSneak && Random.value > 0.25f) return false;
            // the loudest of the last two seconds wins
            if (CurrentState == State.Investigate && Time.time - heardTime < 2f && ev.volume < heardVolume * 0.8f) return false;
            heardTime = Time.time;
            heardVolume = ev.volume;
            float d = Mathf.Sqrt(d2);
            Vector2 j = Random.insideUnitCircle * HearingError(d, r);
            Vector3 guess = ev.position + new Vector3(j.x, 0f, j.y);
            if (!ev.sourceIsZombie)
            {
                lastKnown = guess;
                huntUntil = Mathf.Max(huntUntil, Time.time + memory * 0.5f);
            }
            bool urgent = blind || ev.volume >= 30f || (!ev.sourceIsZombie && d < 12f && ev.kind != NoiseKind.Voice);
            HeardFrom = ev.kind;
            bool wasSearching = Searching;
            Investigate(guess, urgent);
            // a zombie hunting you that hears you keeps hunting (and searching on from the new point)
            Searching = wasSearching && !ev.sourceIsZombie;
            return true;
        }

        /// <summary>What it last went to listen to (debug, tests).</summary>
        public NoiseKind HeardFrom { get; private set; }

        /// <summary>How far off its guess at an unseen sound is: Pinpoint ~0, Normal 2-10 m, Poor 5-15 m (by distance).</summary>
        float HearingError(float d, float r)
        {
            float k = Mathf.Clamp01(d / Mathf.Max(1f, r));
            if (blind) return Mathf.Min(1.5f, d * 0.05f);
            // close by, the guess can't be off by more than a part of the distance
            switch (hearingSense)
            {
                case HearingSense.Pinpoint: return Mathf.Min(1f, d * 0.02f);
                case HearingSense.Poor: return Mathf.Min(Mathf.Lerp(5f, 15f, k), d * 0.6f);
                default: return Mathf.Min(Mathf.Lerp(2f, 10f, k), d * 0.4f);
            }
        }
    }
}
