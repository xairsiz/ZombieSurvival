using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// Paces the zombie population for the whole map: zombies trickle in over time instead of all at once,
    /// there are more (and more runners) at night, each new day is a bit harder, and at night hordes sometimes
    /// form out of sight and come looking for you. Spawners ask the director before spawning.
    /// All numbers are on the GameManager object in the inspector.
    /// </summary>
    public class ZombieDirector : MonoBehaviour
    {
        public static ZombieDirector I { get; private set; }

        [Header("Population")]
        [Tooltip("Max zombies alive on the whole map during the day")] public int dayCap = 36;
        [Tooltip("Max zombies alive at deep night")] public int nightCap = 64;
        [Tooltip("Each new day raises the caps by this fraction")] public float threatPerDay = 0.12f;
        [Tooltip("Spawner max-alive multiplier at deep night")] public float nightSpawnerMultiplier = 1.8f;
        [Tooltip("Fraction of a spawner's zombies that already exist when you first walk up to it")] [Range(0, 1)] public float initialFill = 0.45f;

        [Header("Trickle (seconds between spawns per spawner)")]
        public Vector2 dayInterval = new Vector2(5f, 11f);
        public Vector2 nightInterval = new Vector2(1.6f, 4.5f);
        [Tooltip("Extra runner weight at deep night")] public float nightRunnerBonus = 0.08f;

        [Header("Night hordes")]
        [Tooltip("Chance per minute that a horde forms at deep night")] [Range(0, 1)] public float hordeChancePerMinute = 0.3f;
        public Vector2Int hordeSize = new Vector2Int(6, 11);
        public Vector2 hordeDistance = new Vector2(65f, 95f);
        [Tooltip("Minimum seconds between hordes")] public float hordeCooldown = 150f;

        [Header("Rush (Left 4 Dead style mob)")]
        [Tooltip("Zombies in a rush on day 1")] public int rushSize = 30;
        [Tooltip("More per day")] public int rushPerDay = 4;
        public int rushMax = 60;
        public Vector2 rushDistance = new Vector2(45f, 80f);
        [Tooltip("Seconds every zombie in a rush keeps knowing where you are")] public float rushKnows = 75f;
        [Tooltip("Chance per minute of a rush in daylight (nights use hordeChancePerMinute)")] [Range(0, 1)] public float dayRushChancePerMinute = 0.06f;
        [Tooltip("Seconds after the game starts before the first rush can roll")] public float firstRushDelay = 90f;

        public int HordesSoFar { get; private set; }
        /// <summary>Zombies spawned by the last rush (tests).</summary>
        public System.Collections.Generic.List<Zombie> LastRush { get; } = new System.Collections.Generic.List<Zombie>();
        public bool RushInProgress { get; private set; }
        /// <summary>When the next random rush roll happens (tests check there is none right after the start).</summary>
        public float NextRushRollAt => nextHordeRoll;

        // horde nights (every Progression.HordeEvery days)
        public bool HordeNightActive { get; private set; }
        public int HordeNightNumber { get; private set; }
        public int WavesTotal { get; private set; }
        public int WavesSpawned { get; private set; }
        float nextWaveAt;
        bool bossSent;
        int warnedDay;

        /// <summary>One line for the HUD under the clock: the countdown, or the wave in progress.</summary>
        public string HordeStatus
        {
            get
            {
                if (HordeNightActive) return WavesSpawned < WavesTotal ? $"HORDE NIGHT {HordeNightNumber}  ·  WAVE {Mathf.Max(1, WavesSpawned)} OF {WavesTotal}" : $"HORDE NIGHT {HordeNightNumber}  ·  HOLD OUT UNTIL DAWN";
                int d = Progression.DaysToHorde(DayNumber);
                if (d == 0) return "HORDE NIGHT TONIGHT";
                return d == 1 ? "HORDE NIGHT TOMORROW" : $"HORDE NIGHT IN {d} DAYS";
            }
        }
        public string LastEvent { get; private set; }
        public float LastEventTime { get; private set; } = -999f;

        float nextHordeRoll, lastHorde = -999f, nextCull;

        float Night => DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f;
        int DayNumber => DayNightCycle.I ? DayNightCycle.I.Day : 1;
        float Threat => 1f + threatPerDay * (DayNumber - 1);

        public int CurrentCap => Mathf.RoundToInt(Mathf.Lerp(dayCap, nightCap, Night) * Threat);
        public float SpawnerMultiplier => Mathf.Lerp(1f, nightSpawnerMultiplier, Night) * Mathf.Sqrt(Threat);
        public float RunnerBonus => nightRunnerBonus * Night;
        public bool CanSpawn => Zombie.All.Count < CurrentCap;

        public float NextInterval()
        {
            float n = Night;
            float a = Mathf.Lerp(dayInterval.x, nightInterval.x, n), b = Mathf.Lerp(dayInterval.y, nightInterval.y, n);
            return Random.Range(a, b) / Mathf.Sqrt(Threat);
        }

        void Awake() { I = this; }
        void OnDestroy() { if (I == this) I = null; }

        void Start()
        {
            if (DayNightCycle.I) { DayNightCycle.I.NightChanged += OnNightChanged; DayNightCycle.I.DayStarted += OnDayStarted; }
            // no rush the moment the game starts: the first roll used to happen on the first frame (6% by day, 30% at
            // night), so a rush could land on the player in the safehouse before they had moved
            nextHordeRoll = Time.time + firstRushDelay;
        }

        void OnNightChanged(bool night)
        {
            if (night && Progression.IsHordeDay(DayNumber)) { StartHordeNight(Progression.HordeNumber(DayNumber)); return; }
            if (!night && HordeNightActive) { EndHordeNight(); return; }
            Announce(night ? "NIGHT FALLS - THEY'RE MORE ACTIVE" : "DAWN - THE DEAD SLOW DOWN");
            if (night) AudioFX.Play2D("stinger_night", 0.8f, 1f, 0f);
            else AudioFX.Play2D("stinger_dawn", 0.6f, 1f, 0f);
        }

        void OnDayStarted(int day)
        {
            string news = Progression.NewThreats(day);
            if (news != null) Announce($"DAY {day}  ·  {news}");
        }

        public void AnnounceText(string text) => Announce(text);

        /// <summary>Horde night N: waves come every minute or two until all have come; the boss with the late wave.</summary>
        public void StartHordeNight(int number)
        {
            var plan = Progression.Plan(number);
            HordeNightActive = true;
            HordeNightNumber = plan.number;
            WavesTotal = plan.waves;
            WavesSpawned = 0;
            bossSent = false;
            nextWaveAt = Time.time + 20f;
            Announce($"HORDE NIGHT {plan.number}  ·  HOLD OUT UNTIL DAWN");
            AudioFX.Play2D("horde", 1f, 0.9f, 0f);
        }

        void EndHordeNight()
        {
            HordeNightActive = false;
            Announce($"DAWN  ·  YOU SURVIVED HORDE NIGHT {HordeNightNumber}");
            AudioFX.Play2D("stinger_dawn", 0.7f, 1f, 0f);
            PlayerSkills.Local?.AddXp(Progression.HordeSurvivedXp(HordeNightNumber));
        }

        /// <summary>Spawns the next wave now (also used by tests and the debug key).</summary>
        public bool SpawnWave(Vector3 player)
        {
            var plan = Progression.Plan(HordeNightNumber);
            int wave = WavesSpawned + 1;
            int size = plan.waveSize + Random.Range(-2, 3) + (wave - 1) * 2;
            var group = SpawnGroup(player, size, plan.Pick);
            if (group == null) return false;
            WavesSpawned = wave;
            Announce(wave == plan.waves ? $"LAST WAVE  ·  {wave} OF {plan.waves}" : $"WAVE {wave} OF {plan.waves}");
            if (plan.boss && !bossSent && wave >= plan.bossWave)
            {
                bossSent = true;
                var lead = group[0];
                Vector3 at = lead.transform.position;
                if (NavMesh.SamplePosition(at + lead.transform.right * 3f, out var bh, 3f, NavMesh.AllAreas)) at = bh.position;
                var boss = Zombie.Spawn(ZombieVariant.Giant, at, lead.transform.rotation, null);
                boss.MakeBoss(plan.bossNumber);
                group.Add(boss);
                Announce(boss.bossName + " IS COMING");
            }
            StartCoroutine(SendHorde(group, player));
            return true;
        }

        void Announce(string text)
        {
            LastEvent = text;
            LastEventTime = Time.time;
        }

        void Update()
        {
            var gm = GameManager.I;
            if (!gm || !gm.Player || (gm.Stats && gm.Stats.IsDead)) return;

            // too many after sunrise: quietly remove far-away idle zombies, one at a time
            if (Time.time > nextCull)
            {
                nextCull = Time.time + 1f;
                if (Zombie.All.Count > CurrentCap + 4) CullOne(gm.Player.transform.position);
            }

            // the evening before a horde night: a warning
            if (Progression.IsHordeDay(DayNumber) && !HordeNightActive && warnedDay != DayNumber && DayNightCycle.I && DayNightCycle.I.Hour >= 17.5f && DayNightCycle.I.Hour < 20f)
            {
                warnedDay = DayNumber;
                Announce("THE HORDE COMES TONIGHT  ·  FIND A PLACE TO HOLD");
            }

            // horde night waves (held back while too many are already alive)
            if (HordeNightActive && WavesSpawned < WavesTotal && Time.time > nextWaveAt)
            {
                if (Zombie.All.Count > CurrentCap + 45) nextWaveAt = Time.time + 8f;
                else nextWaveAt = Time.time + (SpawnWave(gm.Player.transform.position) ? Progression.Plan(HordeNightNumber).interval : 5f);
            }

            // rushes: often at deep night, now and then in daylight (not on horde nights, those have waves)
            if (!HordeNightActive && !RushInProgress && Time.time > nextHordeRoll)
            {
                nextHordeRoll = Time.time + 60f;
                float chance = Night > 0.8f ? hordeChancePerMinute : dayRushChancePerMinute;
                float cooldown = Night > 0.8f ? hordeCooldown : hordeCooldown * 2f;
                if (Time.time - lastHorde > cooldown && Random.value < chance) StartRush(gm.Player.transform.position, Night > 0.8f ? 1f : 0.6f);
            }
        }

        /// <summary>
        /// A rush, the way Left 4 Dead calls a mob (fourth playtest: "horde is too small... a LOT of zombies come all
        /// at once from everywhere"): a scream and a warning, then 30 (more every day, up to 60) pour in from three or
        /// four directions at once, running, and all of them know where you are for over a minute.
        /// </summary>
        public bool StartRush(Vector3 player, float scale = 1f)
        {
            if (RushInProgress) return false;
            int total = Mathf.Max(6, Mathf.RoundToInt(Mathf.Min(rushMax, rushSize + rushPerDay * (DayNumber - 1)) * scale));
            Announce("HERE THEY COME!");
            AudioFX.Play2D("horde", 1f, 0.95f, 0f);
            AudioFX.Play2D("zombie_screech", 0.8f, 0.9f, 0.05f);
            lastHorde = Time.time;
            HordesSoFar++;
            StartCoroutine(Rush(total));
            return true;
        }

        System.Collections.IEnumerator Rush(int total)
        {
            RushInProgress = true;
            LastRush.Clear();
            yield return new WaitForSeconds(2.5f);   // the warning first, then they come
            int sides = total >= 36 ? 4 : 3;
            float start = Random.value * 360f;
            var spots = new System.Collections.Generic.List<Vector3>();
            var gm = GameManager.I;
            for (int s = 0; s < sides && gm && gm.Player; s++)
            {
                int n = s == sides - 1 ? total - spots.Count : total / sides;
                FindSpots(gm.Player.transform.position, start + s * 360f / sides + Random.Range(-25f, 25f), n, spots);
            }
            // a few per frame, so a big mob doesn't hitch
            var batch = new System.Collections.Generic.List<Zombie>();
            for (int i = 0; i < spots.Count; i++)
            {
                if (!gm || !gm.Player) break;
                var look = gm.Player.transform.position - spots[i]; look.y = 0f;
                var v = Random.value < 0.22f + RunnerBonus ? ZombieVariant.Runner : Random.value < 0.06f && Progression.Unlocked(ZombieVariant.Brute, DayNumber) ? ZombieVariant.Brute : ZombieVariant.Walker;
                var z = Zombie.Spawn(v, spots[i], look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity, null);
                if (z) { batch.Add(z); LastRush.Add(z); }
                if (batch.Count >= 4 || i == spots.Count - 1)
                {
                    yield return null;   // agents land on the navmesh on their first frame
                    foreach (var b in batch) if (b && !b.IsDead) b.Rush(rushKnows);
                    batch.Clear();
                }
            }
            RushInProgress = false;
        }

        /// <summary>Up to n free spots on the navmesh around a point at this bearing from the player, with a path to them.</summary>
        void FindSpots(Vector3 player, float bearing, int n, System.Collections.Generic.List<Vector3> into)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float a = (bearing + Random.Range(-20f, 20f) * attempt) * Mathf.Deg2Rad;
                Vector3 c = player + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(rushDistance.x, rushDistance.y);
                var terr = WorldGround.TerrainAt(c);   // the open world has nine terrain tiles
                if (terr) c.y = terr.SampleHeight(c) + terr.transform.position.y;
                if (!NavMesh.SamplePosition(c, out var hit, 5f, NavMesh.AllAreas)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, player, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                int got = 0;
                for (int i = 0; i < n * 3 && got < n; i++)
                {
                    Vector2 o = Random.insideUnitCircle * 8f;
                    if (!NavMesh.SamplePosition(hit.position + new Vector3(o.x, 0, o.y), out var h2, 2f, NavMesh.AllAreas)) continue;
                    if (Physics.CheckCapsule(h2.position + Vector3.up * 0.5f, h2.position + Vector3.up * 1.6f, 0.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    into.Add(h2.position);
                    got++;
                }
                if (got > 0) return;
            }
        }

        void CullOne(Vector3 player)
        {
            var cam = Camera.main;
            foreach (var z in Zombie.All)
            {
                if (z.IsDead || z.IsChasing) continue;
                var p = z.transform.position;
                if (Vector3.Distance(p, player) < 60f) continue;
                if (cam)
                {
                    var vp = cam.WorldToViewportPoint(p + Vector3.up);
                    if (vp.z > 0 && vp.x > 0 && vp.x < 1 && vp.y > 0 && vp.y < 1) continue;
                }
                z.Despawn();
                return;
            }
        }

        /// <summary>Spawns a group out of sight that heads for the player's position. Public for testing (debug key).</summary>
        public bool SpawnHorde(Vector3 player)
        {
            var group = SpawnGroup(player, Random.Range(hordeSize.x, hordeSize.y + 1),
                () => Random.value < 0.25f + RunnerBonus ? ZombieVariant.Runner : Random.value < 0.08f && Progression.Unlocked(ZombieVariant.Brute, DayNumber) ? ZombieVariant.Brute : ZombieVariant.Walker);
            if (group == null) return false;
            StartCoroutine(SendHorde(group, player));
            lastHorde = Time.time;
            HordesSoFar++;
            Announce("A HORDE IS COMING");
            AudioFX.Play2D("horde", 0.9f, 1f, 0f);
            return true;
        }

        /// <summary>Spawns n zombies together somewhere out of sight with a walkable path to the player. Null if there was no room.</summary>
        System.Collections.Generic.List<Zombie> SpawnGroup(Vector3 player, int n, System.Func<ZombieVariant> pick)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                Vector3 c = player + new Vector3(dir.x, 0, dir.y) * Random.Range(hordeDistance.x, hordeDistance.y);
                var terr = WorldGround.TerrainAt(c);   // the open world has nine terrain tiles
                if (terr) c.y = terr.SampleHeight(c) + terr.transform.position.y;
                if (!NavMesh.SamplePosition(c, out var hit, 4f, NavMesh.AllAreas)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, player, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                int spawned = 0;
                var group = new System.Collections.Generic.List<Zombie>();
                for (int i = 0; i < n * 2 && spawned < n; i++)
                {
                    Vector2 o = Random.insideUnitCircle * 6f;
                    if (!NavMesh.SamplePosition(hit.position + new Vector3(o.x, 0, o.y), out var h2, 2f, NavMesh.AllAreas)) continue;
                    if (Physics.CheckCapsule(h2.position + Vector3.up * 0.5f, h2.position + Vector3.up * 1.6f, 0.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    var v = pick();
                    var look = player - h2.position; look.y = 0f;
                    var z = Zombie.Spawn(v, h2.position, look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity, null);
                    group.Add(z);
                    spawned++;
                }
                if (spawned == 0) continue;
                return group;
            }
            return null;
        }

        System.Collections.IEnumerator SendHorde(System.Collections.Generic.List<Zombie> group, Vector3 target)
        {
            yield return null; // agents are placed on the navmesh on their first frame
            float radius = hordeDistance.y + 30f;
            // horde-night waves come for you like a rush; plain hordes investigate where they heard you
            foreach (var z in group) if (z && !z.IsDead) { if (HordeNightActive) z.Rush(rushKnows); else z.Hear(target, radius); }
        }
    }
}
