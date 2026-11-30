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

        void Awake() { inst = this; }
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
            for (int i = 0; i < all.Count; i++)
                if (all[i] && all[i].CurrentState == Zombie.State.Attack) swingingNow++;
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
                    held++;
                }
                else
                {
                    // wait outside, drifting sideways a little, ready to step in
                    float drift = Mathf.Sin(Time.time * 0.7f + (z.GetHashCode() & 1023) * 0.37f) * 0.35f;
                    Vector3 dir = Quaternion.Euler(0f, drift * Mathf.Rad2Deg, 0f) * (to.sqrMagnitude > 0.01f ? to.normalized : Vector3.forward);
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

        static bool Mobile(Zombie z) => z.CurrentState != Zombie.State.Attack && z.CurrentState != Zombie.State.Stagger && !z.Feeding;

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
