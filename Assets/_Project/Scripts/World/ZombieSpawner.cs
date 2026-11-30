using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Keeps a population of zombies alive around this point while the player is nearby.
    /// Zombies spawn out of sight and despawn when the player is far away (keeps the game light).
    /// </summary>
    public class ZombieSpawner : MonoBehaviour
    {
        public float radius = 35f;
        public int maxAlive = 8;
        public float activationRange = 140f;
        public float despawnRange = 190f;
        public float respawnDelay = 40f;
        [Header("Variant weights")]
        public float walkerWeight = 1f;
        public float runnerWeight = 0.05f;
        public float bruteWeight = 0.06f;
        public float soldierWeight = 0f;
        public float policeWeight = 0f;
        public float firefighterWeight = 0f;
        public float crawlerWeight = 0.1f;
        public float blindWeight = 0.07f;
        public float giantWeight = 0.012f;
        public float houndWeight = 0.035f;

        [Header("Rework 2: no refill behind your back (roster research ZR9)")]
        [Tooltip("Killed zombies are not replaced while you are around; the area grows back only while you are this far away")]
        public float regrowDistance = 150f;
        [Tooltip("Share of the area's population that grows back per game hour while you are away: day, night")]
        public Vector2 regrowPerHour = new Vector2(0.05f, 0.25f);

        readonly List<Zombie> alive = new List<Zombie>();
        float nextSpawn;
        float nextCheck;
        bool filledOnce;
        /// <summary>Zombies killed here that have not grown back yet.</summary>
        public float Deficit { get; private set; }
        float lastGameHours = -1f;

        static float GameHours => DayNightCycle.I ? DayNightCycle.I.Day * 24f + DayNightCycle.I.Hour : Time.time / 60f;

        void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 0.75f + Random.value * 0.5f;
            var gm = GameManager.I;
            if (!gm || !gm.Player) return;
            Vector3 player = gm.Player.transform.position;
            float dist = Vector3.Distance(player, transform.position);

            alive.RemoveAll(z => z == null || z.IsDead);

            // despawn idle zombies when the player is far away
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                var z = alive[i];
                if (Vector3.Distance(z.transform.position, player) > despawnRange && !z.IsHunting && !z.Drifting)
                {
                    alive.RemoveAt(i);
                    z.Despawn();
                }
            }

            // the dead grow back only while you are far away, slowly by day and faster at night
            float gh = GameHours;
            if (lastGameHours >= 0f && dist > regrowDistance && Deficit > 0f)
            {
                float night = DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f;
                Deficit = Mathf.Max(0f, Deficit - maxAlive * Mathf.Lerp(regrowPerHour.x, regrowPerHour.y, night) * Mathf.Max(0f, gh - lastGameHours));
            }
            lastGameHours = gh;

            if (dist > activationRange + radius) { filledOnce = false; return; }
            var director = ZombieDirector.I;
            int cap = Mathf.RoundToInt(maxAlive * (director ? director.SpawnerMultiplier : 1f)) - Mathf.CeilToInt(Deficit);
            if (alive.Count >= cap) return;
            if (director && !director.CanSpawn) return;
            if (!filledOnce)
            {
                // a few are already here when you arrive; the rest trickle in over time (night = faster)
                filledOnce = true;
                int initial = Mathf.CeilToInt(cap * (director ? director.initialFill : 1f));
                StartCoroutine(Fill(initial - alive.Count));
                nextSpawn = Time.time + (director ? director.NextInterval() : respawnDelay);
                return;
            }
            if (Time.time < nextSpawn) return;
            TrySpawn(player, false);
            nextSpawn = Time.time + (director ? director.NextInterval() : respawnDelay);
        }

        /// <summary>Instantiating a rigged zombie costs a few milliseconds: one a frame keeps it off the frame-time graph.</summary>
        System.Collections.IEnumerator Fill(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var gm = GameManager.I;
                if (!gm || !gm.Player) yield break;
                var director = ZombieDirector.I;
                if (director && !director.CanSpawn) yield break;
                TrySpawn(gm.Player.transform.position, true);
                yield return null;
                yield return null;
            }
        }

        bool TrySpawn(Vector3 player, bool initial)
        {
            var cam = Camera.main;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector2 c = Random.insideUnitCircle * radius;
                Vector3 p = transform.position + new Vector3(c.x, 0f, c.y);
                var terr = WorldGround.TerrainAt(p);   // the open world has nine terrain tiles
                if (terr) p.y = terr.SampleHeight(p) + terr.transform.position.y;
                // small radius so zombies never spawn on roofs
                if (!NavMesh.SamplePosition(p, out var hit, 2.5f, NavMesh.AllAreas)) continue;
                p = hit.position;
                var rules = SpawnValidator.Current;
                if (rules.enabled)
                {
                    // remaster: the shared rule book (distance band, never in view unless something is in the way)
                    if (!SpawnValidator.Check(p, initial ? SpawnKind.WandererInitial : SpawnKind.Wanderer, player)) continue;
                }
                else
                {
                    // never inside a wall or a building block
                    if (Physics.CheckCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.6f, 0.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    float d = Vector3.Distance(p, player);
                    if (d < (initial ? 22f : 30f)) continue;
                    // don't pop in right in front of the player
                    if (!initial && cam && d < 70f)
                    {
                        Vector3 vp = cam.WorldToViewportPoint(p + Vector3.up);
                        if (vp.z > 0 && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.1f && vp.y < 1.1f) continue;
                    }
                }
                var v = PickVariant();
                // specials: the budget's caps, and never closer than its distance or in view
                if (SpecialsBudget.IsSpecial(v) && rules.enabled && !SpawnValidator.Check(p, SpawnKind.Special, player)) v = ZombieVariant.Walker;
                var z = Zombie.Spawn(v, p, Quaternion.Euler(0, Random.Range(0, 360f), 0), this);
                alive.Add(z);
                return true;
            }
            return false;
        }

        ZombieVariant PickVariant()
        {
            var v = PickAnyVariant();
            int day = DayNightCycle.I ? DayNightCycle.I.Day : 1;
            if (!Progression.Unlocked(v, day)) return ZombieVariant.Walker;
            return ZombieDirector.I ? ZombieDirector.I.specials.Filter(v) : v;
        }

        ZombieVariant PickAnyVariant()
        {
            float runner = runnerWeight + (ZombieDirector.I ? ZombieDirector.I.RunnerBonus : 0f); // more runners at night
            float total = walkerWeight + runner + bruteWeight + soldierWeight + policeWeight + firefighterWeight + crawlerWeight + blindWeight + giantWeight + houndWeight;
            float r = Random.value * total;
            if ((r -= walkerWeight) < 0) return ZombieVariant.Walker;
            if ((r -= runner) < 0) return ZombieVariant.Runner;
            if ((r -= bruteWeight) < 0) return ZombieVariant.Brute;
            if ((r -= soldierWeight) < 0) return ZombieVariant.Soldier;
            if ((r -= policeWeight) < 0) return ZombieVariant.Police;
            if ((r -= firefighterWeight) < 0) return ZombieVariant.Firefighter;
            if ((r -= crawlerWeight) < 0) return ZombieVariant.Crawler;
            if ((r -= blindWeight) < 0) return ZombieVariant.Blind;
            if ((r -= giantWeight) < 0) return ZombieVariant.Giant;
            if ((r -= houndWeight) < 0) return ZombieVariant.Hound;
            return ZombieVariant.Walker;
        }

        public void OnZombieDied(Zombie z)
        {
            alive.Remove(z);
            Deficit = Mathf.Min(maxAlive * 2f, Deficit + 1f);
            // killing zombies buys you a breather before replacements wander in
            nextSpawn = Mathf.Max(nextSpawn, Time.time + (ZombieDirector.I ? ZombieDirector.I.NextInterval() * 2f : respawnDelay));
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.25f, 0.2f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
