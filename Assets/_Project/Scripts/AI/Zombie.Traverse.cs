using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>How a zombie gets over or down something: none, a vault (a low wall or fence), a climb (a high wall,
    /// a link up a canal edge) or a drop (off a ledge or a link down).</summary>
    public enum TraverseKind { None = 0, Vault = 1, Climb = 2, Drop = 3 }

    /// <summary>
    /// Rework 3 (ZOM006, ninth playtest item 14: "zombies jump over obstacles and walls oddly, like floating").
    ///
    /// The cause: rework 2 moved the body along a straight line with a sine bump on top (Zombie.Obstacles UpdateVault)
    /// while the Animator played an attack clip. The feet rose up to 0.2 m over the wall top with the body upright, no
    /// hand touched the wall, and the fall on the far side was as slow as the rise: a standing body gliding up, over
    /// and down.
    ///
    /// Now each crossing is planned from the obstacle it measured (the wall's face, its top, the ground behind it) as a
    /// chain of segments, each with its own root path and its own stretch of an authored clip (Traverse_Vault,
    /// Traverse_Climb, Traverse_Drop; MixamoZombies/ZombieTraversalClips build them as humanoid clips):
    ///   - Vault: walk up to the wall, plant both hands on the top (Animator IK), put the lead foot up on it, step up
    ///     onto the top, push off and fall ballistically (g = 9.81) to the ground behind, land crouched and rise.
    ///   - Climb: walk up, reach (or hop) to grab the top, pull the body up the face with the hands on the top, knee
    ///     onto it, mantle over, then the same push-off, fall and landing.
    ///   - Drop: walk to the edge, step off, fall ballistically, land deep and rise.
    /// The clip's time follows the segments exactly (the Animator state's motion time is TraverseClipTime), so hands
    /// reach the top when the body gets there, whatever the wall's height. Outside the airborne segments a foot stands
    /// on the ground or the top, or both hands are on the top.
    /// </summary>
    public partial class Zombie
    {
        // ------------------------------------------------------------------ state read by the Animator, the IK and tests
        TraverseKind trKind;
        /// <summary>The crossing under way (None when not crossing anything).</summary>
        public TraverseKind Traversal => CurrentState == State.Vault ? trKind : TraverseKind.None;
        /// <summary>Crossings started (the Animator starts the clip when this changes).</summary>
        public int Traversals { get; private set; }
        /// <summary>Where the authored clip is (0-1): the Animator state's motion time.</summary>
        public float TraverseClipTime { get; private set; }
        /// <summary>In a ballistic segment (nothing holds it up).</summary>
        public bool TraverseAirborne { get; private set; }
        /// <summary>The top of what it crosses (the ledge for a drop), world height.</summary>
        public float TraverseTopY { get; private set; }
        /// <summary>Animator IK targets and weights (ZombieTraversalIK): hands on the top, the lead foot on the top.</summary>
        public Vector3 HandTargetL, HandTargetR, FootTarget;
        public float HandWeight { get; private set; }
        public float FootWeight { get; private set; }
        public bool FootLeft { get; private set; }
        /// <summary>The segment index and its progress (tests).</summary>
        public int TraverseSegment { get; private set; }

        struct Seg
        {
            public float dur, c0, c1;           // seconds; clip time at the start and the end
            public Vector3 p0, p1;              // root from, to (ballistic: p1 is the starting velocity)
            public byte move;                   // 0 ease along, 1 up then over (height first, then across the top), 2 ballistic, 3 hold
            public float h0, h1, f0, f1;        // hand and lead-foot IK weights at the start and the end
            public float hu0, hu1, fu0, fu1;    // where in the segment each weight changes (0-1)
            public bool air;
            public byte down;                   // feet kept on the ground by IK: 0 none, 1 the trailing foot, 2 both
        }

        /// <summary>
        /// Feet the IK keeps on the ground now: 0 none, 1 the trailing foot, 2 both. The clips are authored on the X Bot;
        /// retargeted to a body of other proportions a crouched key can lift the feet 0.2 m off the ground (tests-rw3t12:
        /// 0.28 m on one walker while it planted its hands).
        /// </summary>
        public int FeetDown { get; private set; }

        readonly Seg[] trSegs = new Seg[8];
        int trCount;
        float trStart, trTotal;
        Vector3 trDir, trLand;
        bool vaultOnLink, vaultFall;
        State vaultResume;
        Vector3 vaultGoal;
        const float G = 9.81f;
        /// <summary>The chance a fall of more than 1.6 m floors it (tests pin it).</summary>
        public static float LongDropFallChance = 0.5f;

        float BodyScale => agent ? Mathf.Clamp(agent.height / 1.8f, 0.5f, 1.6f) : 1f;

        /// <summary>How quick it is over an obstacle (roster research ZR6): runners and hounds vault fast, brutes are heavy.</summary>
        float TraverseSpeed => variant switch
        {
            ZombieVariant.Runner => 1.55f,
            ZombieVariant.Hound => 1.7f,
            ZombieVariant.Brute => 0.85f,
            ZombieVariant.Crawler => 0.6f,
            _ => 1f,
        } * (Legless ? 0.6f : 1f);

        // ------------------------------------------------------------------ deciding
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
            // the top: the first surface down from above, a hand's width past the face
            Vector3 over = wall.point + dir * 0.12f;
            if (!Physics.Raycast(over + Vector3.up * 2.4f, Vector3.down, out var top, 2.4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return false;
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
                Vector3 face = wall.point; face.y = pos.y;
                BeginTraverse(h > 1.3f ? TraverseKind.Climb : TraverseKind.Vault, pos, face, top.point, nh.position, false);
                return true;
            }
            return false;
        }

        /// <summary>
        /// A ledge straight ahead (a drop of 0.8-3.5 m) with walkable ground below, when the way round is long or there
        /// is none: step off it.
        /// </summary>
        bool TryDrop(Vector3 goal)
        {
            Vector3 pos = transform.position;
            if (goal.y > pos.y - 0.6f) return false;                      // it wants to go down
            Vector3 dir = goal - pos; dir.y = 0f;
            float dist = dir.magnitude;
            if (dist < 1.2f) return false;
            dir /= dist;
            // nothing in the way at knee height, and the ground ends within 1.5 m
            if (Physics.Raycast(pos + Vector3.up * 0.45f, dir, 1.6f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return false;
            Vector3 edge = Vector3.zero; bool found = false;
            for (float k = 0.25f; k <= 1.5f; k += 0.1f)
            {
                Vector3 p = pos + dir * k;
                if (Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out var g, 1.1f, Layers.WorldMask, QueryTriggerInteraction.Ignore) && g.point.y > pos.y - 0.4f) continue;
                edge = pos + dir * (k - 0.1f); found = true; break;
            }
            if (!found) return false;
            for (float k = 0.5f; k <= 1.6f; k += 0.35f)
            {
                Vector3 p = edge + dir * k;
                if (!Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out var low, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                float drop = pos.y - low.point.y;
                if (drop < 0.8f || drop > 3.5f) continue;
                if (!NavMesh.SamplePosition(low.point, out var nh, 0.5f, NavMesh.AllAreas) || Mathf.Abs(nh.position.y - low.point.y) > 0.3f) continue;
                BeginTraverse(TraverseKind.Drop, pos, edge, edge, nh.position, false);
                return true;
            }
            return false;
        }

        /// <summary>Crossing a NavMesh link (canal edges, horde entries): climbed, vaulted or dropped, never glided.</summary>
        void StartLinkVault()
        {
            var data = agent.currentOffMeshLinkData;
            Vector3 a = transform.position, b = data.endPos;
            Vector3 dir = b - a; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = transform.forward;
            dir.Normalize();
            // the highest thing under the link, and where it starts
            float topY = Mathf.Max(a.y, b.y);
            Vector3 topAt = Vector3.Lerp(a, b, 0.5f);
            for (int i = 1; i <= 7; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / 8f);
                if (Physics.Raycast(new Vector3(p.x, topY + 2.5f, p.z), Vector3.down, out var hit, 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore) && hit.point.y > topY + 0.02f)
                { topY = hit.point.y; topAt = hit.point; }
            }
            float rise = b.y - a.y;
            TraverseKind kind;
            Vector3 face, topPoint;
            if (topY <= Mathf.Max(a.y, b.y) + 0.3f && rise < -0.8f)
            {
                // nothing to get over, the far end is lower: a drop off the edge (the near end of the link)
                kind = TraverseKind.Drop;
                face = a + dir * 0.1f; topPoint = face;
            }
            else
            {
                if (topY <= Mathf.Max(a.y, b.y) + 0.05f) { topAt = rise > 0f ? b : a; topY = topAt.y; }
                face = a + dir * Mathf.Max(0f, Vector3.Dot(topAt - a, dir) - 0.12f); face.y = a.y;
                topPoint = new Vector3(face.x, topY, face.z) + dir * 0.12f;
                kind = topY - a.y > 1.3f ? TraverseKind.Climb : TraverseKind.Vault;
            }
            BeginTraverse(kind, a, face, topPoint, b, true);
        }

        // ------------------------------------------------------------------ planning
        /// <summary>
        /// Plans and starts a crossing. from: where it stands; face: the obstacle's near face (or the ledge's edge) at
        /// its feet' height; top: a point on the top surface (for a drop, the edge); to: where it lands (on the NavMesh).
        /// Public for tests and probes.
        /// </summary>
        public void BeginTraverse(TraverseKind kind, Vector3 from, Vector3 face, Vector3 top, Vector3 to, bool onLink)
        {
            ClearIdleAct();
            ClearSlot();
            if (CurrentState != State.Vault)
            {
                vaultResume = CurrentState == State.Investigate ? State.Investigate : State.Chase;
                vaultGoal = CurrentState == State.Investigate ? investigateGoal : lastKnown;
            }
            CurrentState = State.Vault;
            trKind = kind;
            vaultOnLink = onLink;
            float s = BodyScale, m = TraverseSpeed;
            Vector3 dir = to - from; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = transform.forward;
            dir.Normalize();
            trDir = dir;
            trLand = to;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float h = top.y - from.y;
            TraverseTopY = top.y;
            FootLeft = Random.value < 0.5f;

            // the top's near edge, where the hands go (each one measured: a coping stone or a fence rail is not flat)
            Vector3 edge = new Vector3(face.x, top.y, face.z) + dir * 0.07f * s;
            HandTargetL = TopPoint(edge - side * 0.2f * s, top.y) + Vector3.up * 0.03f * s;
            HandTargetR = TopPoint(edge + side * 0.2f * s, top.y) + Vector3.up * 0.03f * s;
            FootTarget = TopPoint(edge + dir * 0.05f * s + side * (FootLeft ? -0.1f : 0.1f) * s, top.y) + Vector3.up * 0.08f * s;
            // on the top: the feet stand about 0.1 m behind the root (as in the idle), so the root goes far enough across
            // for them to be on it; how far the top goes is measured (a 10 cm fence rail, a 25 cm wall, a coping stone).
            // With the root 14 cm past a 25 cm wall's face the feet hung off its near edge (tests-rw3t4).
            float depth = TopDepth(edge, dir, top.y);
            float across = Mathf.Clamp(depth * 0.5f + 0.1f * s, 0.05f, Mathf.Max(0.05f, depth - 0.02f));
            Vector3 onTop = edge + dir * across;
            onTop.y = TopPoint(onTop, top.y).y;

            trCount = 0;
            Vector3 at = from;
            void Add(float dur, float c0, float c1, Vector3 p1, byte move, float h0, float h1, float f0, float f1, bool air = false,
                     float hu0 = 0f, float hu1 = 1f, float fu0 = 0f, float fu1 = 1f)
            {
                trSegs[trCount++] = new Seg { dur = Mathf.Max(0.04f, dur), c0 = c0, c1 = c1, p0 = at, p1 = p1, move = move, h0 = h0, h1 = h1, f0 = f0, f1 = f1, air = air,
                                              hu0 = hu0, hu1 = hu1, fu0 = fu0, fu1 = fu1 };
                if (move != 2) at = p1;
            }
            // the fall from the top (or off the edge) to the landing: ballistic, a small hop up first
            void Fall(Vector3 start, float c0, float c1, float hop)
            {
                float d = start.y - to.y;
                if (d < -0.2f)
                {
                    // the far side is higher (a link up a canal edge): no fall, it stands up and steps on
                    Add(Mathf.Max(0.2f, FlatDist(start, to) / (1.2f * m)), c0, c1, to, 0, 0f, 0f, 0f, 0f);
                    return;
                }
                float vy = hop;
                float tau = (vy + Mathf.Sqrt(vy * vy + 2f * G * Mathf.Max(0f, d))) / G;
                tau = Mathf.Max(0.12f, tau);
                Vector3 hv = to - start; hv.y = 0f;
                Vector3 v0 = hv / tau + Vector3.up * vy;
                // the exact landing: the parabola through start with v0 reaches to.y at tau
                v0.y = (to.y - start.y + 0.5f * G * tau * tau) / tau;
                at = start;
                Add(tau, c0, c1, v0, 2, 0f, 0f, 0f, 0f, true);
                at = to;
            }

            switch (kind)
            {
                case TraverseKind.Vault:
                {
                    Vector3 plant = face - dir * 0.38f * s; plant.y = from.y;
                    if (Vector3.Dot(plant - from, dir) < 0f) plant = from;
                    // over a knee-high wall it just steps (bent double, hands would not reach); above that, hands down
                    bool hands = h >= 0.75f;
                    Add(FlatDist(from, plant) / (1.3f * m), 0f, 0.12f, plant, 0, 0f, hands ? 0.3f : 0f, 0f, 0f);
                    // both hands on the top's edge, the lead foot up onto it
                    Add(0.28f / m, 0.12f, 0.25f, plant + dir * 0.04f, 0, hands ? 0.3f : 0f, hands ? 1f : 0f, 0f, 1f, false, 0f, 0.8f, 0f, 1f);
                    // standing up on that foot: the body rises first, then comes over the top (the trailing foot never
                    // passes through the wall); the hands push off as it rises, the foot holds until it is up
                    // the lead foot stays planted until the body has crouched over the top (the clip's feet trail the
                    // root while it leans; tests-rw3t8 caught both feet off a climb's top as the IK let go too early)
                    // the hands push down until the arms are straight (about a fifth of the rise), then let go
                    Add((0.3f + 0.35f * h) / m, 0.25f, 0.55f, onTop, 1, hands ? 1f : 0f, 0f, 1f, 1f, false, 0.2f, 0.55f);
                    Add((h < 0.7f ? 0.1f : 0.16f) / m, 0.55f, 0.62f, onTop + dir * 0.04f, 3, 0f, 0f, 1f, 0f, false, 0f, 1f, 0.3f, 1f);
                    Fall(at, 0.62f, 0.78f, 0.8f * Mathf.Sqrt(m));
                    float d = TraverseTopY - to.y;
                    Add(Mathf.Clamp(0.3f + 0.1f * d, 0.3f, 0.6f) / m, 0.78f, 1f, to, 3, 0f, 0f, 0f, 0f);
                    break;
                }
                case TraverseKind.Climb:
                {
                    // close in under the top: arms up, the wrists reach about 0.55 m above the shoulders
                    Vector3 plant = face - dir * 0.12f * s; plant.y = from.y;
                    if (Vector3.Dot(plant - from, dir) < 0f) plant = from;
                    // standing under the wall its wrists reach the top up to about 1.7 m (a 1.8 m body, measured: at
                    // 1.85 m a 1.71 m runner's hands stayed 21 cm short); higher than that it jumps and catches the top
                    // at the top of the jump
                    float reach = 1.6f * s;           // 10 cm in hand

                    float hangY = Mathf.Max(from.y, top.y - reach);
                    Add(FlatDist(from, plant) / (1.3f * m), 0f, 0.08f, plant, 0, 0f, 0f, 0f, 0f);
                    float jump = hangY - from.y;
                    if (jump > 0.05f)
                    {
                        Add(0.16f / m, 0.08f, 0.13f, plant, 3, 0f, 0.2f, 0f, 0f);                      // crouched to spring
                        // ballistic up to the apex (v = sqrt(2 g h), there in v / g), the hands closing on the top
                        float vy = Mathf.Sqrt(2f * G * jump);
                        trSegs[trCount++] = new Seg { dur = vy / G, c0 = 0.13f, c1 = 0.18f, p0 = plant, p1 = Vector3.up * vy, move = 2,
                                                      h0 = 0.2f, h1 = 1f, f0 = 0f, f1 = 0f, hu0 = 0.3f, hu1 = 0.95f, fu0 = 0f, fu1 = 1f, air = true };
                        at = new Vector3(plant.x, hangY, plant.z);
                    }
                    else Add(0.32f / m, 0.08f, 0.18f, plant, 3, 0f, 1f, 0f, 0f, false, 0f, 0.9f);
                    // pulling up the face on its hands, the lead knee coming up onto the top
                    Vector3 kneeUp = face - dir * 0.15f * s; kneeUp.y = top.y - 0.95f * s;
                    kneeUp.y = Mathf.Max(kneeUp.y, hangY);
                    Add((0.5f + 0.35f * h) / m, 0.18f, 0.42f, kneeUp, 0, 1f, 1f, 0f, 1f, false, 0f, 1f, 0.5f, 1f);
                    // over: the body comes up onto that knee and foot, the hands let go as it rises
                    Add(0.42f / m, 0.42f, 0.56f, onTop, 1, 1f, 0f, 1f, 1f, false, 0f, 0.45f);
                    Add(0.16f / m, 0.56f, 0.62f, onTop + dir * 0.04f, 3, 0f, 0f, 1f, 0f, false, 0f, 1f, 0.3f, 1f);
                    Fall(at, 0.62f, 0.78f, 0.7f * Mathf.Sqrt(m));
                    float d = TraverseTopY - to.y;
                    Add(Mathf.Clamp(0.32f + 0.1f * d, 0.32f, 0.65f) / m, 0.78f, 1f, to, 3, 0f, 0f, 0f, 0f);
                    break;
                }
                default:
                {
                    // a drop: to the edge, a step off, the fall, a deep landing
                    // it stops a short step back from the edge (both feet on it), steps and goes: the feet leave the
                    // ledge rising a little, so no foot hangs over the drop before the fall begins
                    Vector3 lip = face - dir * 0.3f * s; lip.y = from.y;
                    if (Vector3.Dot(lip - from, dir) < 0f) lip = from;
                    TraverseTopY = from.y;
                    Add(FlatDist(from, lip) / (1.3f * m), 0f, 0.15f, lip, 0, 0f, 0f, 0f, 0f);
                    Add(0.25f / m, 0.15f, 0.3f, lip + dir * 0.05f, 0, 0f, 0f, 0f, 0f);
                    Fall(at, 0.3f, 0.6f, 0.9f);
                    float d = from.y - to.y;
                    Add(Mathf.Clamp(0.35f + 0.12f * d, 0.35f, 0.8f) / m, 0.6f, 1f, to, 3, 0f, 0f, 0f, 0f);
                    break;
                }
            }

            trTotal = 0f;
            for (int i = 0; i < trCount; i++) trTotal += trSegs[i].dur;
            // feet on the ground: the trailing foot while it walks up and plants (both while crouched to jump), both on landing
            trSegs[0].down = 1;
            if (trCount > 1 && !trSegs[1].air && trSegs[1].move != 2 && Mathf.Abs(trSegs[1].p1.y - from.y) < 0.05f)
                trSegs[1].down = (byte)(trSegs[1].move == 3 ? 2 : 1);
            trSegs[trCount - 1].down = 2;
            FeetDown = 0;
            trStart = Time.time;
            // walkers throw themselves over and tumble one time in four, runners trip one time in ten;
            // a long drop may floor anyone
            bool walkerLike = variant != ZombieVariant.Runner && variant != ZombieVariant.Hound && variant != ZombieVariant.Brute && variant != ZombieVariant.Crawler;
            vaultFall = (kind != TraverseKind.Drop && !onLink && h >= 0.6f && ((walkerLike && Random.value < FenceTumbleChance) || (variant == ZombieVariant.Runner && Random.value < 0.1f)))
                        || (from.y - to.y > 1.6f && Random.value < LongDropFallChance);
            if (!onLink) { agent.isStopped = true; agent.updatePosition = false; }
            transform.rotation = Quaternion.LookRotation(dir);
            Vaults++;
            Traversals++;
            HandWeight = FootWeight = 0f;
            TraverseClipTime = 0f;
            TraverseSegment = 0;
            TraverseAirborne = false;
            if (kind != TraverseKind.Drop)
                ZombieSounds.Play("zombie_vault", "impact_wood", edge + Vector3.up * 0.1f, 0.6f, 0.9f, 25f);
        }

        /// <summary>How far the top runs on from a point on its near edge, along dir (metres, 0 when it ends at once).</summary>
        static float TopDepth(Vector3 edge, Vector3 dir, float y)
        {
            float depth = 0f;
            for (float k = 0.02f; k <= 0.8f; k += 0.03f)
            {
                Vector3 p = edge + dir * k;
                if (!Physics.Raycast(new Vector3(p.x, y + 0.3f, p.z), Vector3.down, out var hit, 0.6f, Layers.WorldMask, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(hit.point.y - y) > 0.1f) break;
                depth = k;
            }
            return depth;
        }

        /// <summary>The top surface under a point (a wall's coping is not flat); the given height when there is none.</summary>
        static Vector3 TopPoint(Vector3 p, float y)
        {
            if (Physics.Raycast(new Vector3(p.x, y + 0.4f, p.z), Vector3.down, out var hit, 0.8f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                return hit.point;
            return new Vector3(p.x, y, p.z);
        }

        // ------------------------------------------------------------------ playing it
        void UpdateVault()
        {
            float t = Time.time - trStart;
            int i = 0;
            float segStart = 0f;
            while (i < trCount - 1 && t > segStart + trSegs[i].dur) { segStart += trSegs[i].dur; i++; }
            var sg = trSegs[i];
            float u = Mathf.Clamp01((t - segStart) / sg.dur);
            TraverseSegment = i;
            TraverseAirborne = sg.air;
            FeetDown = sg.down;
            Vector3 p;
            switch (sg.move)
            {
                case 2:
                {
                    float tau = Mathf.Min(t - segStart, sg.dur);
                    p = sg.p0 + sg.p1 * tau + 0.5f * Vector3.down * G * tau * tau;
                    break;
                }
                case 1:
                {
                    // up, then over: the height is all there by 60% of the way, and only then does it cross the top,
                    // so the trailing foot never passes through the wall
                    float ky = Smooth(u / 0.6f), kx = Smooth((u - 0.35f) / 0.65f);
                    p = Vector3.Lerp(sg.p0, sg.p1, kx);
                    p.y = Mathf.Lerp(sg.p0.y, sg.p1.y, ky);
                    break;
                }
                case 3:
                    p = Vector3.Lerp(sg.p0, sg.p1, Smooth(u));
                    break;
                default:
                    p = Vector3.Lerp(sg.p0, sg.p1, Smooth(u));
                    break;
            }
            transform.position = p;
            TraverseClipTime = Mathf.Lerp(sg.c0, sg.c1, u);
            HandWeight = Mathf.Lerp(sg.h0, sg.h1, Smooth((u - sg.hu0) / Mathf.Max(0.01f, sg.hu1 - sg.hu0)));
            FootWeight = Mathf.Lerp(sg.f0, sg.f1, Smooth((u - sg.fu0) / Mathf.Max(0.01f, sg.fu1 - sg.fu0)));

            // a tumble: the body goes over flat at the landing instead of on its feet
            bool landed = i == trCount - 1;
            if (landed && vaultFall) { FinishTraverse(true); return; }
            if (t < trTotal) return;
            FinishTraverse(false);
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        void FinishTraverse(bool tumble)
        {
            transform.position = trLand;
            HandWeight = FootWeight = 0f;
            TraverseAirborne = false;
            TraverseClipTime = 1f;
            if (vaultOnLink) { if (agent.isOnOffMeshLink) agent.CompleteOffMeshLink(); }
            else { agent.Warp(trLand); agent.updatePosition = true; }
            agent.isStopped = false;
            CurrentState = vaultResume;
            if (tumble && Knockdown(trDir, 0.8f))
            {
                FenceFalls++;
                staggerResumeInvestigate = vaultResume == State.Investigate;
                staggerGoal = vaultGoal;
                ZombieSounds.Play("zombie_land_fall", "body_fall", transform.position, 0.8f, 0.9f, 30f);
                return;
            }
            // landing next to you it lunges (the fence lunge: half the time, if you are close)
            if (player && !Vehicle.Driven && FlatDistance(player.position) < 1.9f && Time.time - LastSeenTime < 2f && Random.value < 0.5f)
            {
                FenceLunges++;
                StartAttack();
                return;
            }
            if (vaultResume == State.Chase) StartChase();
            else Investigate(vaultGoal, true);
        }
    }
}
