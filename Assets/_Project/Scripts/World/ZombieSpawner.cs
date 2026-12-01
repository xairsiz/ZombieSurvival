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

        [Header("Rework 2: a persistent population (RC5, ZOM2)")]
        [Tooltip("The area counts as unseen while you are further than this")]
        public float regrowDistance = 150f;
        [Tooltip("A cleared area stays cleared (only walk-ins and hordes) for this many in-game hours after its last kill")]
        public float clearedLockHours = 48f;
        [Tooltip("Then it grows back by this share of its population per in-game day, while it has been unseen for 48 hours")]
        public float regrowPerDay = 0.05f;

        readonly List<Zombie> alive = new List<Zombie>();
        float nextSpawn;
        float nextCheck;
        bool filledOnce;
        /// <summary>Zombies killed here that have not grown back yet.</summary>
        public float Deficit { get; private set; }
        float lastGameHours = -1f, lastKillHours = -1000f, lastSeenHours = -1000f;

        static float GameHours => DayNightCycle.I ? DayNightCycle.I.Day * 24f + DayNightCycle.I.Hour : Time.time / 60f;

        /// <summary>
        /// Switched off, it stops filling too: switching a component off does not stop its coroutines, so the fill on
        /// arrival (one zombie every two frames up to the area's population) went on after the spawner was off. Switched
        /// on again, it fills its area as on arrival.
        /// </summary>
        void OnDisable()
        {
            StopAllCoroutines();
            filledOnce = false;
        }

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

            // the dead stay dead (RC5): a cleared area is locked for 2 in-game days after its last kill, then grows back
            // 5% a day while nobody has been near it for 2 days (a cleared-cell lock plus slow regrowth)
            float gh = GameHours;
            if (dist <= regrowDistance) lastSeenHours = gh;
            if (lastGameHours >= 0f && Deficit > 0f && gh - lastKillHours >= clearedLockHours && gh - lastSeenHours >= 48f)
                Deficit = Mathf.Max(0f, Deficit - maxAlive * regrowPerDay * Mathf.Max(0f, gh - lastGameHours) / 24f);
            lastGameHours = gh;

            if (dist > activationRange + radius) { filledOnce = false; return; }
            var director = ZombieDirector.I;
            // the area's own population; night changes how they move, not how many there are (ZOM2)
            int cap = maxAlive - Mathf.CeilToInt(Deficit);
            if (alive.Count >= cap) return;
            if (director && !director.CanSpawn) return;
            if (!filledOnce)
            {
                // they are all here when you arrive (no 45% start and trickle); only ones that wandered off are replaced
                filledOnce = true;
                StartCoroutine(Fill(cap - alive.Count));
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
            if (v == ZombieVariant.Hound && !SpecialsBudget.HoundEnabled) return ZombieVariant.Walker;     // RC28: off in Early Access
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
            Deficit = Mathf.Min(maxAlive, Deficit + 1f);
            lastKillHours = GameHours;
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
