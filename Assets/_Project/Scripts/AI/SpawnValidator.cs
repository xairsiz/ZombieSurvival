using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>What a spawn is for: the distance band and the sight rule depend on it.</summary>
    public enum SpawnKind { Wanderer, WandererInitial, Rush, Horde, Special }

    /// <summary>
    /// The one rule book for where a zombie may appear (remaster ZD3; studios research #9: anti-facespawn). The director
    /// and every spawner ask it before they create a zombie; it says no with a reason, which is counted for the debug
    /// overlay. Rules: on the navmesh, room for a body, inside the distance band for the kind of spawn, and never where
    /// the player can see it unless something solid is in between. Zombie.Spawn itself stays unchecked (tests, debug
    /// keys and scripted set pieces place zombies on purpose).
    /// </summary>
    public static class SpawnValidator
    {
        [System.Serializable]
        public class Rules
        {
            [Tooltip("Off: the old checks only (navmesh, room, the spawner's own distance)")] public bool enabled = true;
            [Tooltip("Trickle wanderers: metres from the player")] public Vector2 wanderer = new Vector2(40f, 200f);
            [Tooltip("The first fill when the player walks up to a spawner")] public Vector2 wandererInitial = new Vector2(22f, 260f);
            [Tooltip("Rush mobs (they know where you are)")] public Vector2 rush = new Vector2(25f, 55f);
            [Tooltip("Hordes that come to a noise")] public Vector2 horde = new Vector2(45f, 110f);
            [Tooltip("Specials: never closer than this (Back 4 Blood's 10 m)")] public Vector2 special = new Vector2(25f, 200f);
            [Tooltip("Spawns closer than this need to be hidden behind something even when outside the view")] public float alwaysOccludedWithin = 25f;
            [Tooltip("Beyond this the fog hides a body: it may appear in view")] public float visibleBeyond = 95f;
        }

        public static Rules Current => ZombieDirector.I ? ZombieDirector.I.spawnRules : fallback;
        static readonly Rules fallback = new Rules();

        /// <summary>Rejections by reason since the start (debug overlay, tests).</summary>
        public static readonly Dictionary<string, int> Rejected = new Dictionary<string, int>();
        public static int Accepted { get; private set; }
        public static string LastReason { get; private set; } = "";

        static bool No(string reason) { LastReason = reason; Rejected.TryGetValue(reason, out int n); Rejected[reason] = n + 1; return false; }

        static Vector2 Band(SpawnKind kind, Rules r)
        {
            switch (kind)
            {
                case SpawnKind.WandererInitial: return r.wandererInitial;
                case SpawnKind.Rush: return r.rush;
                case SpawnKind.Horde: return r.horde;
                case SpawnKind.Special: return r.special;
                default: return r.wanderer;
            }
        }

        /// <summary>
        /// Checks a ground point (already on the navmesh) for a spawn of this kind. <paramref name="allowVisible"/>
        /// relaxes only the sight rule (a rush that found too few hidden spots may use far, visible ones).
        /// </summary>
        public static bool Check(Vector3 p, SpawnKind kind, Vector3 player, bool allowVisible = false)
        {
            var r = Current;
            if (Physics.CheckCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.6f, 0.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) return No("no room");
            if (!r.enabled) { Accepted++; return true; }
            float d = Vector3.Distance(p, player);
            var band = Band(kind, r);
            if (d < band.x) return No(kind + ": too close");
            if (d > band.y) return No(kind + ": too far");
            if ((!allowVisible && d < r.visibleBeyond) || d < r.alwaysOccludedWithin)
            {
                var cam = Camera.main;
                if (cam && Seen(cam, p, d < r.alwaysOccludedWithin)) return No(kind + ": in view");
            }
            Accepted++;
            return true;
        }

        /// <summary>
        /// True if the camera can see a body standing here: inside the view (or, near the player, anywhere) and with a
        /// clear line from the eye to its head or its middle.
        /// </summary>
        public static bool Seen(Camera cam, Vector3 p, bool anyDirection)
        {
            if (!anyDirection)
            {
                Vector3 vp = cam.WorldToViewportPoint(p + Vector3.up);
                if (vp.z <= 0f || vp.x < -0.08f || vp.x > 1.08f || vp.y < -0.08f || vp.y > 1.08f) return false;
            }
            Vector3 eye = cam.transform.position;
            bool head = !Physics.Linecast(eye, p + Vector3.up * 1.6f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
            if (head) return true;
            return !Physics.Linecast(eye, p + Vector3.up * 0.9f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Snaps a point to the navmesh and checks it. False (with a reason) if there is no ground or it fails.</summary>
        public static bool Find(Vector3 around, float snap, SpawnKind kind, Vector3 player, out Vector3 at, bool allowVisible = false)
        {
            at = around;
            if (!NavMesh.SamplePosition(around, out var hit, snap, NavMesh.AllAreas)) return No("no navmesh");
            at = hit.position;
            return Check(at, kind, player, allowVisible);
        }
    }

    /// <summary>
    /// Hard caps on specials (remaster ZD2; Back 4 Blood's patch numbers): at most two of a type and four in all alive,
    /// none for 45-75 s after a rush or a crescendo, and none within 25 m or in view (SpawnValidator). The director and
    /// the spawners ask it before choosing a special; refused, they pick an ordinary walker. Horde nights and the boss
    /// are not counted against it (they are the show).
    /// </summary>
    [System.Serializable]
    public class SpecialsBudget
    {
        public bool enabled = true;
        public int maxPerType = 2;
        public int maxAlive = 4;
        [Tooltip("No new specials for this long after a rush or crescendo (seconds, random in the range)")] public Vector2 cooldownAfterRush = new Vector2(45f, 75f);

        [System.NonSerialized] public float blockedUntil;
        [System.NonSerialized] public string lastRefusal = "";
        [System.NonSerialized] public int refusals;

        public static bool IsSpecial(ZombieVariant v) =>
            v == ZombieVariant.Brute || v == ZombieVariant.Blind || v == ZombieVariant.Hound || v == ZombieVariant.Giant;

        public void OnRush() { if (enabled) blockedUntil = Mathf.Max(blockedUntil, Time.time + Random.Range(cooldownAfterRush.x, cooldownAfterRush.y)); }

        /// <summary>
        /// Rework 2 (RC28, ZOM1): the Hound is cut from Early Access. Its data stays (dormant) behind this switch, the
        /// mirror of WorldRules `specials.hound` (default off); while it is off no spawner, rush or wave makes one.
        /// </summary>
        public static bool HoundEnabled = false;

        /// <summary>The variant to use: the asked-for one, or a walker if the budget is spent.</summary>
        public ZombieVariant Filter(ZombieVariant v)
        {
            if (v == ZombieVariant.Hound && !HoundEnabled) return Refuse(v, "hounds are off (specials.hound)");
            if (!enabled || !IsSpecial(v)) return v;
            if (Time.time < blockedUntil) return Refuse(v, "cooling down after a rush");
            var d = ZombieDirector.I;
            if (d && d.pacing.enabled && d.CurrentPhase == ZombieDirector.Phase.Relax && !d.HordeNightActive) return Refuse(v, "the director is relaxing");
            int same = 0, all = 0;
            foreach (var z in Zombie.All)
            {
                if (!z || z.IsDead || z.isBoss || !IsSpecial(z.variant)) continue;
                all++;
                if (z.variant == v) same++;
            }
            if (same >= maxPerType) return Refuse(v, $"{maxPerType} {v}s alive");
            if (all >= maxAlive) return Refuse(v, $"{maxAlive} specials alive");
            return v;
        }

        ZombieVariant Refuse(ZombieVariant v, string why)
        {
            refusals++;
            lastRefusal = $"{v}: {why}";
            return ZombieVariant.Walker;
        }
    }
}
