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
        [Tooltip("The old rule: quietly remove far idle zombies whenever more are alive than the cap (after sunrise). Off in rework 2: the dead persist")] public bool dawnCull = false;
        [Tooltip("Seconds after the game starts before the first rush can roll (rework 2, ZOM2: no random rush before minute 15)")] public float firstRushDelay = 900f;

        [Header("Remaster (each part has its own on/off switch, so the old rules can be restored)")]
        [Tooltip("Calm, build-up, peak, relax; noise hordes, runner packs and the crowd round the player")] public DirectorProfile pacing = new DirectorProfile();
        [Tooltip("Where zombies may appear: distance bands and never in view")] public SpawnValidator.Rules spawnRules = new SpawnValidator.Rules();
        [Tooltip("Hard caps on brutes, blind, hounds and giants")] public SpecialsBudget specials = new SpecialsBudget();

        Vector2 calmTime => pacing.calmTime;
        float peakIntensity => pacing.peakIntensity;
        Vector2 peakHold => pacing.peakHold;
        Vector2 relaxTime => pacing.relaxTime;
        float noiseHeatForHorde => pacing.noiseHeatForHorde;
        float noiseHordeCooldown => pacing.noiseHordeCooldown;
        Vector2Int runnerPackSize => pacing.runnerPackSize;
        /// <summary>Where a rush's groups gather: inside the rush band when the spawn rules are on.</summary>
        Vector2 RushRing => spawnRules.enabled ? new Vector2(spawnRules.rush.x + 5f, Mathf.Max(spawnRules.rush.x + 6f, spawnRules.rush.y - 9f)) : rushDistance;

        public enum Phase { Calm, BuildUp, Peak, Relax }
        public Phase CurrentPhase { get; private set; } = Phase.Calm;
        /// <summary>Why the director last changed phase (debug overlay, research: Booth's reason strings).</summary>
        public string PhaseReason { get; private set; } = "game start";
        public float PhaseStarted { get; private set; }
        public float Intensity { get; private set; }
        public float NoiseHeat { get; private set; }
        /// <summary>Zombies chasing or attacking within 20 m of the player.</summary>
        public int Engaged { get; private set; }
        public bool CrescendoActive { get; private set; }
        public int CrescendosSoFar { get; private set; }
        public int NoiseHordesSoFar { get; private set; }
        public int RunnerPacksSoFar { get; private set; }
        /// <summary>Zombies spawned by crescendo waves (tests).</summary>
        public System.Collections.Generic.List<Zombie> LastCrescendo { get; } = new System.Collections.Generic.List<Zombie>();
        /// <summary>One line for a debug overlay.</summary>
        public string DebugLine => $"{CurrentPhase} {Time.time - PhaseStarted:0}s ({PhaseReason})  intensity {Intensity:0}  engaged {Engaged}  noise {NoiseHeat:0.0}";

        float phaseUntil, lastNoiseSeen = -10f, lastNoiseCounted = -10f, nextNoiseHorde, nextPackRoll, nextTick, lastTick, lastEngagedTime = -10f;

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
        public float SpawnerMultiplier => Mathf.Lerp(1f, nightSpawnerMultiplier, Night) * Mathf.Sqrt(Threat) * PhasePressure;
        public float RunnerBonus => nightRunnerBonus * Night;
        // while relaxing the street empties a little: no new wanderers above 70% of the cap
        public bool CanSpawn => Zombie.All.Count < (CurrentPhase == Phase.Relax && !HordeNightActive ? Mathf.RoundToInt(CurrentCap * 0.7f) : CurrentCap);

        /// <summary>How hard the spawners push in this phase (horde nights are never modulated).</summary>
        public float PhasePressure
        {
            get
            {
                if (HordeNightActive || !pacing.enabled) return 1f;
                switch (CurrentPhase)
                {
                    case Phase.Calm: return 0.85f;
                    case Phase.BuildUp: return Mathf.Lerp(pacing.buildUpPressure.x, pacing.buildUpPressure.y, Mathf.Clamp01((Time.time - PhaseStarted) / 90f));
                    case Phase.Peak: return 1.1f;
                    default: return pacing.relaxPressure;
                }
            }
        }

        public float NextInterval()
        {
            float n = Night;
            float a = Mathf.Lerp(dayInterval.x, nightInterval.x, n), b = Mathf.Lerp(dayInterval.y, nightInterval.y, n);
            return Random.Range(a, b) / Mathf.Sqrt(Threat) / Mathf.Max(0.3f, PhasePressure);
        }

        void Awake() { I = this; HordeCrowd.Ensure(); CrescendoEvent.Started += OnCrescendoStarted; }
        void OnDestroy() { CrescendoEvent.Started -= OnCrescendoStarted; if (I == this) I = null; }

        // a section's loud set piece (pier gate, bus-station seal, flood pump) sends the waves
        static void OnCrescendoStarted(CrescendoEvent e)
        {
            if (e) TriggerCrescendo(e.transform.position, e.strength);
        }

        void Start()
        {
            if (DayNightCycle.I) { DayNightCycle.I.NightChanged += OnNightChanged; DayNightCycle.I.DayStarted += OnDayStarted; }
            // no rush the moment the game starts: the first roll used to happen on the first frame (6% by day, 30% at
            // night), so a rush could land on the player in the safehouse before they had moved
            // rework 2 (ZOM2): never before minute 15, also in scenes saved with the old 90 s
            firstRushDelay = Mathf.Max(firstRushDelay, 900f);
            nextHordeRoll = Time.time + firstRushDelay;
            SetPhase(Phase.Calm, "game start", Random.Range(calmTime.x, calmTime.y));
            nextNoiseHorde = Time.time + 60f;
            nextPackRoll = Time.time + firstRushDelay;
        }

        // ------------------------------------------------------------------ pacing (remaster)
        void SetPhase(Phase p, string reason, float seconds = 0f)
        {
            CurrentPhase = p;
            PhaseReason = reason;
            PhaseStarted = Time.time;
            phaseUntil = Time.time + seconds;
        }

        /// <summary>A zombie hit the player (Zombie.cs): intensity rises with the share of health lost.</summary>
        public void OnPlayerHurt(float damage)
        {
            var st = GameManager.I ? GameManager.I.Stats : null;
            float max = st ? Mathf.Max(1f, st.maxHealth) : 100f;
            Intensity = Mathf.Min(150f, Intensity + 100f * damage / max);
        }

        /// <summary>A zombie died: one killed close to the player raises intensity (closer = more).</summary>
        public void OnZombieKilled(Zombie z)
        {
            var gm = GameManager.I;
            if (!z || !gm || !gm.Player) return;
            float d = Vector3.Distance(z.transform.position, gm.Player.transform.position);
            var r = pacing.killRange;
            if (d < r.y) Intensity = Mathf.Min(150f, Intensity + pacing.killIntensity * Mathf.Clamp01(1f - (d - r.x) / Mathf.Max(0.1f, r.y - r.x)));
        }

        /// <summary>The director's decisions, a few times a second (not every frame).</summary>
        void UpdatePacing(Vector3 player)
        {
            if (Time.time < nextTick) return;
            float dt = lastTick > 0f ? Time.time - lastTick : 0f;
            lastTick = Time.time;
            nextTick = Time.time + 1f / Mathf.Max(1f, pacing.tickRate);
            int n = 0;
            foreach (var z in Zombie.All)
                if (z && z.IsChasing && (z.transform.position - player).sqrMagnitude < 400f) n++;
            Engaged = n;
            if (n > 0) lastEngagedTime = Time.time;
            // intensity only drains while nothing is on the player (L4D), all of it in about 30 s
            if (Engaged == 0) Intensity = Mathf.Max(0f, Intensity - 100f / Mathf.Max(1f, pacing.fullDecaySeconds) * dt);

            // loud noises (gunshots, horns, crashes) build heat that fades; enough of it brings a horde to look
            if (NoiseSystem.LastNoiseTime > lastNoiseSeen)
            {
                lastNoiseSeen = NoiseSystem.LastNoiseTime;
                // spaced by the noises' own times, not the tick's (ticking at 5 Hz lost a third of a 3-shots-a-second burst)
                if (NoiseSystem.LastNoiseRadius >= pacing.loudNoise && NoiseSystem.LastNoiseTime - lastNoiseCounted > 0.25f)
                {
                    lastNoiseCounted = NoiseSystem.LastNoiseTime;
                    NoiseHeat += Mathf.Clamp(NoiseSystem.LastNoiseRadius / 70f, 0.5f, 1.6f);
                }
            }
            NoiseHeat *= Mathf.Pow(0.5f, dt / Mathf.Max(1f, pacing.noiseHeatHalfLife));

            if (HordeNightActive) return;      // horde nights have their own pacing (like L4D's bosses)
            if (!pacing.enabled)
            {
                // the old director: always building up, rushes on their timer
                if (CurrentPhase != Phase.BuildUp) SetPhase(Phase.BuildUp, "pacing off");
                return;
            }
            switch (CurrentPhase)
            {
                case Phase.Calm:
                    if (Intensity >= peakIntensity) SetPhase(Phase.Peak, $"intensity {Intensity:0} during the calm", Random.Range(peakHold.x, peakHold.y));
                    else if (Time.time >= phaseUntil) SetPhase(Phase.BuildUp, "calm over");
                    break;
                case Phase.BuildUp:
                    if (Intensity >= peakIntensity && Time.time - PhaseStarted >= pacing.minBuildUp) SetPhase(Phase.Peak, $"intensity {Intensity:0}", Random.Range(peakHold.x, peakHold.y));
                    break;
                case Phase.Peak:
                    // hold the peak, then wait for a natural break in the fight before relaxing (L4D's peak fade)
                    if (Time.time >= phaseUntil && !RushInProgress && !CrescendoActive && Intensity < peakIntensity * pacing.peakExitShare
                        && Time.time - lastEngagedTime >= pacing.peakExitQuiet)
                        SetPhase(Phase.Relax, "the fight died down", Random.Range(relaxTime.x, relaxTime.y));
                    break;
                case Phase.Relax:
                    if (Time.time >= phaseUntil) SetPhase(Phase.BuildUp, "relax over");
                    break;
            }

            // a horde comes to see what the noise was (not while relaxing)
            if (NoiseHeat >= noiseHeatForHorde && Time.time >= nextNoiseHorde && CurrentPhase != Phase.Relax && !RushInProgress && !CrescendoActive
                && Zombie.All.Count < CurrentCap + 20)
            {
                if (SpawnNoiseHorde(player, NoiseSystem.LastNoisePosition)) { NoiseHeat = 0f; nextNoiseHorde = Time.time + noiseHordeCooldown; }
                else nextNoiseHorde = Time.time + 10f;
            }

            // at night the build-up sometimes sends a pack of runners from behind
            if (CurrentPhase == Phase.BuildUp && Night > 0.6f && Time.time >= nextPackRoll && !RushInProgress)
            {
                nextPackRoll = Time.time + 60f;
                if (Random.value < pacing.runnerPackChancePerMinute) SpawnRunnerPack(player);
            }
        }

        /// <summary>Lets the next noise horde come at once (tests, debug): normally there is none in the first minute and 120 s between them.</summary>
        public void AllowNoiseHordeNow() => nextNoiseHorde = 0f;

        /// <summary>The yaw (degrees) behind where the player is looking.</summary>
        static float BehindBearing(Vector3 player)
        {
            var cam = Camera.main;
            Vector3 f = cam ? cam.transform.forward : Vector3.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            return Mathf.Atan2(-f.x, -f.z) * Mathf.Rad2Deg;
        }

        /// <summary>A group out of sight that heads for a noise it heard (they investigate; they do not know where you are).</summary>
        public bool SpawnNoiseHorde(Vector3 player, Vector3 noise)
        {
            int n = Random.Range(hordeSize.x, hordeSize.y + 1) + Mathf.RoundToInt(Mathf.Clamp(NoiseHeat - noiseHeatForHorde, 0f, 10f));
            var group = SpawnGroup(player, n, () => Random.value < 0.18f + RunnerBonus ? ZombieVariant.Runner : ZombieVariant.Walker, BehindBearing(player));
            if (group == null) return false;
            NoiseHordesSoFar++;
            HordesSoFar++;
            lastHorde = Time.time;
            Announce("THEY HEARD THAT");
            // the warning comes from where they are: a distant crowd and a shriek
            AudioFX.Play("horde", group[0].transform.position + Vector3.up * 2f, 1f, 0.95f, 0.04f, 160f);
            AudioFX.Play("zombie_screech", group[0].transform.position + Vector3.up * 2f, 1f, 0.9f, 0.1f, 140f);
            StartCoroutine(SendToNoise(group, noise));
            return true;
        }

        System.Collections.IEnumerator SendToNoise(System.Collections.Generic.List<Zombie> group, Vector3 noise)
        {
            yield return null;
            foreach (var z in group) if (z && !z.IsDead) z.Hear(noise, 400f);
        }

        /// <summary>A pack of runners from behind that shriek together, then come for you knowing where you are.</summary>
        public bool SpawnRunnerPack(Vector3 player)
        {
            var group = SpawnGroup(player, Random.Range(runnerPackSize.x, runnerPackSize.y + 1), () => ZombieVariant.Runner, BehindBearing(player), 45f, 70f);
            if (group == null) return false;
            RunnerPacksSoFar++;
            AudioFX.Play("zombie_screech", group[0].transform.position + Vector3.up * 1.8f, 1f, 1.2f, 0.06f, 120f);
            AudioFX.Play("zombie_screech", group[0].transform.position + Vector3.up * 1.8f, 0.9f, 1.32f, 0.06f, 120f);
            StartCoroutine(SendRush(group, 40f));
            if (CurrentPhase == Phase.BuildUp) SetPhase(Phase.Peak, "runner pack", Random.Range(peakHold.x, peakHold.y));
            return true;
        }

        System.Collections.IEnumerator SendRush(System.Collections.Generic.List<Zombie> group, float seconds)
        {
            yield return new WaitForSeconds(0.6f);
            foreach (var z in group) if (z && !z.IsDead) z.Rush(seconds);
        }

        // ------------------------------------------------------------------ crescendo events (remaster)
        /// <summary>
        /// A crescendo: something loud the player switched on (an alarm, the funfair rides, a generator, a bell).
        /// Section objects call this; strength 1 is a normal event (three waves about a rush's size in all), 2 a big one.
        /// The director goes to its peak, announces it, and sends waves from out of sight, mostly from behind the
        /// player, every 10-14 s. False if there is no director or one is already running.
        /// </summary>
        public static bool TriggerCrescendo(Vector3 position, float strength = 1f)
        {
            if (!I) { Debug.LogWarning("[Director] TriggerCrescendo: no ZombieDirector in the scene"); return false; }
            return I.StartCrescendo(position, strength);
        }

        public bool StartCrescendo(Vector3 position, float strength)
        {
            if (CrescendoActive) return false;
            strength = Mathf.Clamp(strength, 0.25f, 3f);
            CrescendoActive = true;
            CrescendosSoFar++;
            LastCrescendo.Clear();
            SetPhase(Phase.Peak, $"crescendo x{strength:0.0}", Random.Range(peakHold.x, peakHold.y));
            // no specials on top of a crescendo for a while after it (the guard from the research plan)
            if (specials.enabled) specials.blockedUntil = Mathf.Max(specials.blockedUntil, Time.time + 40f + Random.Range(pacing.specialGraceAfterCrescendo.x, pacing.specialGraceAfterCrescendo.y));
            Announce("THEY'RE COMING  ·  HOLD ON");
            AudioFX.Play2D("horde", 1f, 0.9f, 0f);
            AudioFX.Play("zombie_screech", position + Vector3.up * 2f, 1f, 0.85f, 0.1f, 220f);
            StartCoroutine(Crescendo(position, strength));
            return true;
        }

        System.Collections.IEnumerator Crescendo(Vector3 position, float strength)
        {
            int waves = strength >= 1.6f ? 4 : 3;
            int total = Mathf.RoundToInt(Mathf.Min(rushMax, rushSize + rushPerDay * (DayNumber - 1)) * strength);
            int perWave = Mathf.Clamp(total / waves, 6, 40);
            yield return new WaitForSeconds(3f);
            for (int w = 0; w < waves; w++)
            {
                var gm = GameManager.I;
                if (!gm || !gm.Player) break;
                while (RushInProgress) yield return new WaitForSeconds(0.5f);
                StartCoroutine(Rush(perWave, false));
                yield return null;
                while (RushInProgress) yield return null;
                foreach (var z in LastRush) if (z) LastCrescendo.Add(z);
                AudioFX.Play2D("zombie_screech", 0.6f, 0.85f, 0.1f);
                if (w < waves - 1) yield return new WaitForSeconds(Random.Range(9f, 14f));
            }
            CrescendoActive = false;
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
            if (pacing.enabled) SetPhase(Phase.Relax, "dawn after the horde night", Random.Range(relaxTime.x, relaxTime.y));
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
            // the Hound is off in Early Access (RC28): its share of a wave walks instead
            var group = SpawnGroup(player, size, () => { var v = plan.Pick(); return v == ZombieVariant.Hound && !SpecialsBudget.HoundEnabled ? ZombieVariant.Walker : v; });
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

            // rework 2 (ZOM2): no dawn despawn. The population persists; only a rush pays for itself by retiring far,
            // unseen idle wanderers (StartRush). Kept as a switch for the old behaviour
            if (dawnCull && Time.time > nextCull)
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

            UpdatePacing(gm.Player.transform.position);

            // rushes: often at deep night, now and then in daylight (not on horde nights, those have waves). Only in a
            // build-up: never in the calm or while the player catches their breath after a peak; the longer the
            // build-up has run, the likelier (pressure builds)
            if (!HordeNightActive && !RushInProgress && !CrescendoActive && Time.time > nextHordeRoll)
            {
                if (CurrentPhase != Phase.BuildUp) nextHordeRoll = Time.time + 5f;
                else
                {
                    nextHordeRoll = Time.time + 60f;
                    float chance = (Night > 0.8f ? hordeChancePerMinute : dayRushChancePerMinute) * (pacing.enabled ? Mathf.Lerp(1f, 2f, Mathf.Clamp01((Time.time - PhaseStarted) / 150f)) : 1f);
                    float cooldown = Night > 0.8f ? hordeCooldown : hordeCooldown * 2f;
                    if (Time.time - lastHorde > cooldown && Random.value < chance) StartRush(gm.Player.transform.position, Night > 0.8f ? 1f : 0.6f);
                }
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
            specials.OnRush();
            if (!HordeNightActive && pacing.enabled) SetPhase(Phase.Peak, "rush", Random.Range(peakHold.x, peakHold.y));
            // the rush is paid for out of one live budget: idle wanderers far away and out of sight make room
            if (pacing.enabled)
            {
                int excess = Zombie.All.Count + total - (CurrentCap + 20);
                for (int k = 0; k < excess && CullOne(player); k++) { }
            }
            StartCoroutine(Rush(total, true));
            return true;
        }

        System.Collections.IEnumerator Rush(int total, bool warn)
        {
            RushInProgress = true;
            LastRush.Clear();
            yield return new WaitForSeconds(warn ? 2.5f : 0.5f);   // the warning first, then they come
            int sides = total >= 36 ? 4 : 3;
            var spots = new System.Collections.Generic.List<Vector3>();
            var sideOf = new System.Collections.Generic.List<int>();
            var gm = GameManager.I;
            // one side is always behind where the player is looking (L4D: most mobs come from behind)
            float start = gm && gm.Player ? BehindBearing(gm.Player.transform.position) + Random.Range(-30f, 30f) : Random.value * 360f;
            for (int s = 0; s < sides && gm && gm.Player; s++)
            {
                int n = s == sides - 1 ? total - spots.Count : total / sides;
                FindSpots(gm.Player.transform.position, start + s * 360f / sides + Random.Range(-25f, 25f), n, spots);
                while (sideOf.Count < spots.Count) sideOf.Add(s);
            }
            // the runners come together, as a pack, from one side (the same share of runners as before)
            int packSide = Random.Range(0, sides);
            // a few per frame, so a big mob doesn't hitch
            var batch = new System.Collections.Generic.List<Zombie>();
            for (int i = 0; i < spots.Count; i++)
            {
                if (!gm || !gm.Player) break;
                var look = gm.Player.transform.position - spots[i]; look.y = 0f;
                float runnerChance = (0.22f + RunnerBonus) * (sideOf[i] == packSide ? 2.1f : 0.45f);
                var v = Random.value < runnerChance ? ZombieVariant.Runner : Random.value < 0.06f && Progression.Unlocked(ZombieVariant.Brute, DayNumber) ? specials.Filter(ZombieVariant.Brute) : ZombieVariant.Walker;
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
                var ring = RushRing;
                Vector3 c = player + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(ring.x, ring.y);
                var terr = WorldGround.TerrainAt(c);   // the open world has nine terrain tiles
                if (terr) c.y = terr.SampleHeight(c) + terr.transform.position.y;
                if (!NavMesh.SamplePosition(c, out var hit, 5f, NavMesh.AllAreas)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, player, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                int got = 0;
                // out of the player's sight first (no zombie popping into view); only if that leaves too few, the rest
                for (int pass = 0; pass < 2 && got < n; pass++)
                    for (int i = 0; i < n * 3 && got < n; i++)
                    {
                        Vector2 o = Random.insideUnitCircle * 8f;
                        if (!NavMesh.SamplePosition(hit.position + new Vector3(o.x, 0, o.y), out var h2, 2f, NavMesh.AllAreas)) continue;
                        if (!SpawnValidator.Check(h2.position, SpawnKind.Rush, player, pass == 1)) continue;
                        into.Add(h2.position);
                        got++;
                    }
                if (got > 0) return;
            }
        }


        bool CullOne(Vector3 player)
        {
            var cam = Camera.main;
            foreach (var z in Zombie.All)
            {
                if (z.IsDead || z.IsHunting || z.isBoss) continue;
                var p = z.transform.position;
                if (Vector3.Distance(p, player) < 60f) continue;
                if (cam)
                {
                    var vp = cam.WorldToViewportPoint(p + Vector3.up);
                    if (vp.z > 0 && vp.x > 0 && vp.x < 1 && vp.y > 0 && vp.y < 1) continue;
                }
                z.Despawn();
                return true;
            }
            return false;
        }

        /// <summary>Spawns a group out of sight that heads for the player's position. Public for testing (debug key).</summary>
        public bool SpawnHorde(Vector3 player)
        {
            var group = SpawnGroup(player, Random.Range(hordeSize.x, hordeSize.y + 1),
                () => Random.value < 0.25f + RunnerBonus ? ZombieVariant.Runner : Random.value < 0.08f && Progression.Unlocked(ZombieVariant.Brute, DayNumber) ? specials.Filter(ZombieVariant.Brute) : ZombieVariant.Walker);
            if (group == null) return false;
            StartCoroutine(SendHorde(group, player));
            lastHorde = Time.time;
            HordesSoFar++;
            Announce("A HORDE IS COMING");
            AudioFX.Play2D("horde", 0.9f, 1f, 0f);
            return true;
        }

        /// <summary>Spawns n zombies together somewhere out of sight with a walkable path to the player. Null if there was no room.</summary>
        System.Collections.Generic.List<Zombie> SpawnGroup(Vector3 player, int n, System.Func<ZombieVariant> pick, float bearing = float.NaN, float minDist = -1f, float maxDist = -1f)
        {
            if (minDist < 0f) { minDist = hordeDistance.x; maxDist = hordeDistance.y; }
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                // a preferred bearing (behind the player) for the first tries, then anywhere
                if (!float.IsNaN(bearing) && attempt < 8)
                {
                    float a = (bearing + Random.Range(-40f, 40f)) * Mathf.Deg2Rad;
                    dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                }
                Vector3 c = player + new Vector3(dir.x, 0, dir.y) * Random.Range(minDist, maxDist);
                var terr = WorldGround.TerrainAt(c);   // the open world has nine terrain tiles
                if (terr) c.y = terr.SampleHeight(c) + terr.transform.position.y;
                if (!NavMesh.SamplePosition(c, out var hit, 4f, NavMesh.AllAreas)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, player, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                int spawned = 0;
                var group = new System.Collections.Generic.List<Zombie>();
                // hidden spots first; a group that found almost none may use far, visible ones (it is 45 m+ out)
                for (int i = 0; i < n * 3 && spawned < n; i++)
                {
                    Vector2 o = Random.insideUnitCircle * 6f;
                    if (!NavMesh.SamplePosition(hit.position + new Vector3(o.x, 0, o.y), out var h2, 2f, NavMesh.AllAreas)) continue;
                    if (!SpawnValidator.Check(h2.position, SpawnKind.Horde, player, i >= n * 2 && spawned < n / 2)) continue;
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
