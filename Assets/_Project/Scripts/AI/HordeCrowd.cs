using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace ZS
{
    /// <summary>
    /// The horde as a crowd (remaster; AI research #1, #8, #16, horde research #5):
    ///  - separation: zombies near the player that overlap are eased apart every frame through their agents (a spatial
    ///    hash, so it stays linear at 100+), so a mob presses round you instead of standing inside one another, and the
    ///    ones behind push past at a door instead of stacking;
    ///  - pressure order: the closer a chaser is to the player, the higher its avoidance priority, so the front rank
    ///    holds and the rest flow round it;
    ///  - level of detail twice a second: avoidance quality by distance (medium near, low further, none far away) and
    ///    shadows only within 40 m of the camera;
    ///  - how many are chasing near the player (Zombie.ChaseTarget only flanks in a pack).
    /// </summary>
    public class HordeCrowd : MonoBehaviour
    {
        static HordeCrowd inst;
        /// <summary>Zombies chasing or attacking the player within 30 m (updated every frame).</summary>
        public static int ChasersNearPlayer { get; private set; }
        /// <summary>Separation pushes applied last frame (tests and the debug overlay).</summary>
        public static int Pushes { get; private set; }

        public const float CellSize = 1.2f;
        public const float SeparationRange = 40f;

        public static void Ensure()
        {
            if (inst) return;
            var go = new GameObject("HordeCrowd");
            inst = go.AddComponent<HordeCrowd>();
        }

        void Awake()
        {
            inst = this;
            // 100 agents on a 3 x 3 km navmesh: Unity's default of 100 search steps a frame left long paths pending for
            // seconds (rework 2)
            UnityEngine.AI.NavMesh.pathfindingIterationsPerFrame = Mathf.Max(UnityEngine.AI.NavMesh.pathfindingIterationsPerFrame, 1000);
        }
        void OnDestroy() { if (inst == this) inst = null; }

        readonly List<Zombie> near = new List<Zombie>(256);
        readonly Dictionary<int, int> head = new Dictionary<int, int>(512);
        int[] next = new int[256];
        Vector3[] pos = new Vector3[256];
        float[] rad = new float[256];
        float nextLod;

        class Cached { public Renderer[] renderers; public ShadowCastingMode[] modes; public bool shadows = true; }
        readonly Dictionary<Zombie, Cached> cache = new Dictionary<Zombie, Cached>();

        static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("ZS.HordeCrowd");

        void Update()
        {
            using (Marker.Auto()) Tick();
        }

        void Tick()
        {
            var gm = GameManager.I;
            Vector3 player = gm && gm.Player ? gm.Player.transform.position : Vector3.zero;
            bool havePlayer = gm && gm.Player;
            var all = Zombie.All;
            // the player's velocity, smoothed (zombies that lose sight of you head for where you were going)
            if (havePlayer && Time.deltaTime > 1e-4f)
            {
                Vector3 v = (player - lastPlayer) / Time.deltaTime;
                if (v.sqrMagnitude < 15f * 15f) PlayerVelocity = Vector3.Lerp(PlayerVelocity, v, 1f - Mathf.Exp(-8f * Time.deltaTime));
                lastPlayer = player;
            }
            PlayerGrab.Tick();
            if (Time.time >= nextGroups) { nextGroups = Time.time + 1f; Groups(); }

            // who is close enough to matter
            near.Clear();
            int chasers = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var z = all[i];
                if (!z || z.IsDead || !z.isActiveAndEnabled) continue;
                Vector3 p = z.transform.position;
                float d2 = havePlayer ? (p - player).sqrMagnitude : 0f;
                if (z.IsChasing && d2 < 30f * 30f) chasers++;
                if (d2 < SeparationRange * SeparationRange && z.Agent && z.Agent.enabled && z.Agent.isOnNavMesh) near.Add(z);
            }
            ChasersNearPlayer = chasers;
            Separate();

            if (Time.time >= nextLod)
            {
                nextLod = Time.time + 0.5f;
                Lod(player, havePlayer);
            }
            if (Time.time >= nextRing)
            {
                nextRing = Time.time + 0.25f;
                AssignSlots(player, havePlayer);
            }
            swingingNow = 0;
            // holding you counts as swinging (rework 2): at most maxSwinging attack or hold you at once
            for (int i = 0; i < all.Count; i++)
                if (all[i] && (all[i].CurrentState == Zombie.State.Attack || all[i].CurrentState == Zombie.State.Grab)) swingingNow++;
            grantedThisFrame = 0;
        }

        // ------------------------------------------------------------------ attack slot ring (remaster ZD4)
        /// <summary>
        /// Fatshark's slot system (studios research #7): eight places round the player at about 1.2 m. Every 0.25 s each
        /// chaser within range keeps or claims the free place nearest its own bearing (the nearest chasers choose first);
        /// the rest wait on a ring at about 3 m, drifting sideways, and press in when a place frees. Places behind a wall
        /// or off the navmesh are closed. A crowd wraps round the player instead of stacking into one body, and only a
        /// few (maxSwinging) may be swinging at once.
        /// </summary>
        float nextRing;
        int swingingNow, grantedThisFrame;
        const int WaitDirs = 12;
        readonly bool[] waitOpen = new bool[WaitDirs];
        readonly List<float> occupied = new List<float>(32);
        readonly List<Zombie> ringCandidates = new List<Zombie>(64);
        bool[] slotOpen = new bool[8];
        Vector3[] slotPoint = new Vector3[8];
        Zombie[] slotOwner = new Zombie[8];
        /// <summary>Zombies holding a place in the ring and waiting outside it (tests, overlay).</summary>
        public static int SlotsHeld { get; private set; }
        public static int Waiting { get; private set; }

        static DirectorProfile Rules => ZombieDirector.I ? ZombieDirector.I.pacing : null;

        /// <summary>May this zombie start a swing now? (Only a few at once while the ring is on.)</summary>
        public static bool MaySwing(Zombie z)
        {
            var r = Rules;
            if (!inst || r == null || !r.slotRing) return true;
            if (inst.swingingNow + inst.grantedThisFrame >= Mathf.Max(1, r.maxSwinging)) return false;
            inst.grantedThisFrame++;
            return true;
        }

        void AssignSlots(Vector3 player, bool havePlayer)
        {
            var r = Rules;
            var all = Zombie.All;
            if (r == null || !r.slotRing || !havePlayer)
            {
                for (int i = 0; i < all.Count; i++) if (all[i]) all[i].ClearSlot();
                SlotsHeld = Waiting = 0;
                return;
            }
            int n = Mathf.Clamp(r.slots, 3, 16);
            if (slotOpen.Length != n) { slotOpen = new bool[n]; slotPoint = new Vector3[n]; slotOwner = new Zombie[n]; }
            Vector3 centre = player;
            if (NavMesh.SamplePosition(player, out var ph, 1.5f, NavMesh.AllAreas)) centre = ph.position;
            for (int k = 0; k < n; k++)
            {
                float a = k * Mathf.PI * 2f / n;
                Vector3 p = centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r.slotRadius;
                // a place across a wall or off the walkable ground is shut
                slotOpen[k] = !NavMesh.Raycast(centre, p, out _, NavMesh.AllAreas);
                slotPoint[k] = p;
                slotOwner[k] = null;
            }
            ringCandidates.Clear();
            float range2 = r.ringRange * r.ringRange;
            for (int i = 0; i < all.Count; i++)
            {
                var z = all[i];
                if (!z || z.IsDead || !z.isActiveAndEnabled) continue;
                if (!z.IsChasing || z.blind || (z.transform.position - player).sqrMagnitude > range2) { z.ClearSlot(); continue; }
                ringCandidates.Add(z);
            }
            // the ones swinging keep their place, then the nearest choose
            ringCandidates.Sort((a, b) =>
            {
                int sa = a.CurrentState == Zombie.State.Attack ? 0 : 1, sb = b.CurrentState == Zombie.State.Attack ? 0 : 1;
                if (sa != sb) return sa.CompareTo(sb);
                return (a.transform.position - player).sqrMagnitude.CompareTo((b.transform.position - player).sqrMagnitude);
            });
            int held = 0, waiting = 0;
            occupied.Clear();
            // which directions of the waiting ring are open ground (12 bearings, once a pass)
            for (int c = 0; c < WaitDirs; c++)
            {
                float a = c * 360f / WaitDirs * Mathf.Deg2Rad;
                Vector3 w = centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r.waitRadius;
                waitOpen[c] = !NavMesh.Raycast(centre, w, out _, NavMesh.AllAreas);
            }
            foreach (var z in ringCandidates)
            {
                Vector3 to = z.transform.position - centre; to.y = 0f;
                float bearing = Mathf.Atan2(to.x, to.z);
                int best = -1; float bestDiff = float.MaxValue;
                for (int k = 0; k < n; k++)
                {
                    if (!slotOpen[k] || slotOwner[k]) continue;
                    float diff = Mathf.Abs(Mathf.DeltaAngle(bearing * Mathf.Rad2Deg, k * 360f / n));
                    if (k == z.Slot) diff -= 25f;           // keep the place it had unless another is much closer
                    if (diff < bestDiff) { bestDiff = diff; best = k; }
                }
                if (best >= 0)
                {
                    slotOwner[best] = z;
                    z.SetSlot(best, slotPoint[best], false);
                    occupied.Add(best * 360f / n);
                    held++;
                }
                else
                {
                    // rework 2: wait where the ring is emptiest (open ground, near its own side), so a column coming
                    // down a street spreads round the player instead of queueing behind the front rank
                    float own = bearing * Mathf.Rad2Deg, pick = own, bestScore = float.MinValue;
                    for (int c = 0; c < WaitDirs; c++)
                    {
                        if (!waitOpen[c]) continue;
                        float a = c * 360f / WaitDirs;
                        float gap = 180f;
                        foreach (float o in occupied) gap = Mathf.Min(gap, Mathf.Abs(Mathf.DeltaAngle(a, o)));
                        float score = Mathf.Min(gap, 60f) - 0.2f * Mathf.Abs(Mathf.DeltaAngle(a, own));
                        if (score > bestScore) { bestScore = score; pick = a; }
                    }
                    occupied.Add(pick);
                    float drift = Mathf.Sin(Time.time * 0.7f + (z.GetHashCode() & 1023) * 0.37f) * 8f;
                    Vector3 dir = Quaternion.Euler(0f, pick + drift, 0f) * Vector3.forward;
                    Vector3 w = centre + dir * r.waitRadius;
                    if (NavMesh.Raycast(centre, w, out var wh, NavMesh.AllAreas)) w = wh.position;
                    z.SetSlot(-1, w, true);
                    waiting++;
                }
            }
            SlotsHeld = held;
            Waiting = waiting;
        }

        void Separate()
        {
            int n = near.Count;
            Pushes = 0;
            if (n < 2) return;
            if (next.Length < n) { next = new int[n * 2]; pos = new Vector3[n * 2]; rad = new float[n * 2]; }
            head.Clear();
            for (int i = 0; i < n; i++)
            {
                pos[i] = near[i].transform.position;
                rad[i] = near[i].Agent.radius * Mathf.Abs(near[i].transform.lossyScale.x);
                int key = Key(pos[i]);
                next[i] = head.TryGetValue(key, out int h) ? h : -1;
                head[key] = i;
            }
            float k = Mathf.Clamp01(Time.deltaTime * 12f);
            for (int i = 0; i < n; i++)
            {
                var zi = near[i];
                bool movingI = Mobile(zi);
                int cx = Mathf.FloorToInt(pos[i].x / CellSize), cz = Mathf.FloorToInt(pos[i].z / CellSize);
                Vector3 push = Vector3.zero;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!head.TryGetValue(Pack(cx + dx, cz + dz), out int j)) continue;
                        for (; j >= 0; j = next[j])
                        {
                            if (j == i) continue;
                            Vector3 d = pos[i] - pos[j]; d.y = 0f;
                            float min = (rad[i] + rad[j]) * 1.05f;
                            float dd = d.sqrMagnitude;
                            if (dd >= min * min || Mathf.Abs(pos[i].y - pos[j].y) > 1.2f) continue;
                            float dist = Mathf.Sqrt(dd);
                            Vector3 dir = dist > 1e-3f ? d / dist : Quaternion.Euler(0f, (i * 137) % 360, 0f) * Vector3.forward;
                            // a zombie standing its ground (attacking, down, feeding) gives way less than one walking
                            float share = Mobile(near[j]) ? 0.5f : 0.8f;
                            push += dir * (min - dist) * share;
                        }
                    }
                if (push.sqrMagnitude < 1e-6f) continue;
                if (!movingI) push *= 0.35f;
                push = Vector3.ClampMagnitude(push * k, 0.06f);
                zi.Agent.Move(push);
                Pushes++;
            }
        }

        static bool Mobile(Zombie z) => z.CurrentState != Zombie.State.Attack && z.CurrentState != Zombie.State.Stagger && z.CurrentState != Zombie.State.Grab
                                        && z.CurrentState != Zombie.State.Thump && z.CurrentState != Zombie.State.Vault && z.CurrentState != Zombie.State.ThumpVehicle && !z.Feeding;

        // ------------------------------------------------------------------ player motion, rally groups (rework 2)
        /// <summary>The player's smoothed velocity (m/s).</summary>
        public static Vector3 PlayerVelocity { get; private set; }
        Vector3 lastPlayer;
        float nextGroups;
        /// <summary>Idle groups and their sizes last second (tests, debug).</summary>
        public static int GroupCount { get; private set; }
        public static int LargestGroup { get; private set; }

        /// <summary>Group size: 20, ±50% per group (Project Zomboid's rally groups).</summary>
        public static int GroupSize = 20;
        public const float JoinRange = 20f, LeaderSpacing = 15f;
        readonly Dictionary<Zombie, int> members = new Dictionary<Zombie, int>(64);
        readonly List<Zombie> idle = new List<Zombie>(128);

        static bool Idle(Zombie z) => z && !z.IsDead && !z.IsHunting && !z.Rushing
                                      && (z.CurrentState == Zombie.State.Idle || z.CurrentState == Zombie.State.Wander);

        /// <summary>
        /// Once a second: idle zombies gather round leaders (Project Zomboid's rally groups: about 20, travelling up to
        /// 20 m to join, leaders 15 m apart), so the dead stand in packs with empty streets between them; a leader's
        /// drift towards noise takes its pack along. Not for the blind, crawlers or hounds (loners).
        /// </summary>
        void Groups()
        {
            var all = Zombie.All;
            idle.Clear();
            members.Clear();
            for (int i = 0; i < all.Count; i++)
            {
                var z = all[i];
                if (!z) continue;
                bool loner = z.blind || z.variant == ZombieVariant.Crawler || z.variant == ZombieVariant.Hound || z.isBoss;
                if (!Idle(z) || loner) { z.Leader = null; continue; }
                idle.Add(z);
            }
            // keep what holds: a leader still idle and near
            foreach (var z in idle)
            {
                var l = z.Leader;
                if (l && l != z && (!Idle(l) || l.Leader != l || (l.transform.position - z.transform.position).sqrMagnitude > 30f * 30f)) z.Leader = null;
                if (z.Leader) members[z.Leader] = (members.TryGetValue(z.Leader, out int n) ? n : 0) + 1;
            }
            // the rest join the nearest leader with room, or lead their own
            foreach (var z in idle)
            {
                if (z.Leader) continue;
                Zombie best = null; float bd = JoinRange * JoinRange;
                bool leaderNear = false;
                foreach (var kv in members)
                {
                    var l = kv.Key;
                    if (!l || l.Leader != l) continue;
                    float d = (l.transform.position - z.transform.position).sqrMagnitude;
                    if (d < LeaderSpacing * LeaderSpacing) leaderNear = true;
                    int cap = Mathf.RoundToInt(GroupSize * (0.5f + ((l.GetHashCode() & 255) / 255f)));
                    if (d < bd && kv.Value < cap) { bd = d; best = l; }
                }
                if (best) { z.Leader = best; members[best]++; }
                else if (!leaderNear) { z.Leader = z; members[z] = 1; }
            }
            int groups = 0, largest = 0;
            foreach (var kv in members) if (kv.Key && kv.Key.Leader == kv.Key && kv.Value > 1) { groups++; largest = Mathf.Max(largest, kv.Value); }
            GroupCount = groups;
            LargestGroup = largest;
        }

        /// <summary>
        /// A zombie has spotted the player: the idle members of its group within 30 m come to look where it saw you
        /// ("alert the leader, alert the group").
        /// </summary>
        public static void AlertGroup(Zombie spotter)
        {
            if (!spotter || !spotter.Leader) return;
            var lead = spotter.Leader;
            var all = Zombie.All;
            for (int i = 0; i < all.Count; i++)
            {
                var z = all[i];
                if (!z || z == spotter || z.IsDead || (z.Leader != lead && z != lead)) continue;
                if (!Idle(z) || (z.transform.position - spotter.transform.position).sqrMagnitude > 30f * 30f) continue;
                z.Hear(spotter.LastKnown, 400f);
            }
        }

        static int Key(Vector3 p) => Pack(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));
        static int Pack(int x, int z) => (x * 73856093) ^ (z * 19349663);

        void Lod(Vector3 player, bool havePlayer)
        {
            var cam = Camera.main;
            Vector3 eye = cam ? cam.transform.position : player;
            var all = Zombie.All;
            ZombieLook.UpdateRim(DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f);
            // forget the dead and the gone
            if (cache.Count > all.Count + 32)
            {
                var dead = new List<Zombie>();
                foreach (var kv in cache) if (!kv.Key || kv.Key.IsDead) dead.Add(kv.Key);
                foreach (var z in dead) cache.Remove(z);
            }
            for (int i = 0; i < all.Count; i++)
            {
                var z = all[i];
                if (!z || z.IsDead || !z.Agent || !z.Agent.enabled) continue;
                float d = Vector3.Distance(z.transform.position, eye);
                var agent = z.Agent;
                var want = d < 28f ? ObstacleAvoidanceType.MedQualityObstacleAvoidance
                         : d < 65f ? ObstacleAvoidanceType.LowQualityObstacleAvoidance
                         : ObstacleAvoidanceType.NoObstacleAvoidance;
                if (agent.obstacleAvoidanceType != want) agent.obstacleAvoidanceType = want;
                if (z.IsChasing && havePlayer)
                {
                    // the front rank holds its place, the ones behind flow round it
                    int prio = 20 + Mathf.Clamp(Mathf.RoundToInt(Vector3.Distance(z.transform.position, player) * 1.5f), 0, 70);
                    if (agent.avoidancePriority != prio) agent.avoidancePriority = prio;
                }
                // shadows only where they can be seen to matter
                if (!cache.TryGetValue(z, out var c))
                {
                    c = new Cached { renderers = z.GetComponentsInChildren<SkinnedMeshRenderer>(true) };
                    c.modes = new ShadowCastingMode[c.renderers.Length];
                    for (int r = 0; r < c.renderers.Length; r++) c.modes[r] = c.renderers[r].shadowCastingMode;
                    cache[z] = c;
                }
                bool shadows = d < 40f;
                if (shadows != c.shadows)
                {
                    c.shadows = shadows;
                    for (int r = 0; r < c.renderers.Length; r++)
                        if (c.renderers[r]) c.renderers[r].shadowCastingMode = shadows ? c.modes[r] : ShadowCastingMode.Off;
                }
            }
        }
    }
}
