using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// A car you can get running and drive.
    ///   - Broken-down cars need Engine Parts (hold E). An empty tank needs a Jerry Can (hold E).
    ///   - E gets in. W/S drive, A/D steer, Space brakes, H horn, E gets out (when nearly stopped).
    ///   - The engine is LOUD: every zombie for a long way round hears it, so a car gets you somewhere fast
    ///     and brings the town with you. Zombies you hit are run down, but every hit and every crash wears
    ///     the car out, and zombies that reach it beat on the bodywork until the engine dies.
    /// The car is a kinematic body that follows the ground (four height samples under the wheels), which keeps
    /// it stable on Morriston's steep streets. Tune the numbers on the prefabs in Prefabs/Props/Cars.
    /// </summary>
    public partial class Vehicle : MonoBehaviour, IInteractable
    {
        public static Vehicle Driven { get; private set; }

        public string displayName = "Car";
        [Header("State")]
        [Range(0, 1)] public float condition = 0.8f;
        [Range(0, 1)] public float fuel = 0.25f;
        [Tooltip("Engine Parts needed before it will start (0 = it runs)")] public int partsNeeded;

        [Header("Handling")]
        public float maxSpeed = 15f;
        public float reverseSpeed = 5f;
        public float acceleration = 5.5f;
        public float braking = 13f;
        [Tooltip("Degrees per second at full lock")] public float turnRate = 85f;
        [Tooltip("Half size of the body (set by the importer)")] public Vector3 halfExtents = new Vector3(0.85f, 0.65f, 2.1f);
        [Tooltip("Tank drained per second at full throttle")] public float fuelPerSecond = 0.0035f;

        [Header("Noise (metres zombies hear it from)")]
        public float idleNoise = 35f;
        public float driveNoise = 75f;

        public float Speed { get; private set; }
        /// <summary>Tests and dev captures: hold the throttle without a keyboard (-1..1).</summary>
        [System.NonSerialized] public float devThrottle;
        public bool EngineDead => condition <= 0.001f || partsNeeded > 0;

        /// <summary>First person in the driver's seat (cars with a modelled cabin, VEH005) rather than the chase
        /// camera. V switches; the choice is kept for the next car.</summary>
        public static bool PreferCockpit = true;
        public bool InCockpit => cockpit && cockpitView;
        public Cockpit Cockpit => cockpit;
        /// <summary>Seconds since the driver got in while the getting-in and key sequence runs; -1 when it is over.</summary>
        public float StartSequence { get; private set; } = -1f;
        /// <summary>The pedals as the driver's feet hold them this frame (0..1), for the cockpit and the HUD.</summary>
        public float GasPedal { get; private set; }
        public float BrakePedal { get; private set; }
        public bool HandbrakeOn { get; private set; }

        [Tooltip("A diesel (the W123): its own recorded idle, driving and starting sounds")]
        public bool diesel;

        Cockpit cockpit;
        AudioSource engineDrive;   // the second engine layer: on throttle and at revs (AUD002)
        bool cockpitView, doorShut, cranked, keyed;
        Vector3 camStartPos; Quaternion camStartRot;
        PlayerController driver;
        Rigidbody body;
        NavMeshObstacle obstacle;
        Collider[] own;
        AudioSource engine;
        float yaw, noiseTimer, hitSoundTimer, warnTimer;
        float lookYaw, lookPitch, lookIdle;   // free look around the car while driving
        float steer;                          // where the steering wheel is (-1..1), eased from the keys
        Vector3 camLocalPos; Quaternion camLocalRot; Transform camParent;
        Vector3 camVel;
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly Collider[] overlaps = new Collider[24];
        VehicleLights lights;
        VehicleDamage damage;
        // camera feel (remaster): trauma 0..1 drives a rotation-only shake (Eiserloh's trauma squared); the field of
        // view widens with speed. baseFov is the player's own, put back on getting out.
        float trauma, baseFov = -1f, shownFovKick;
        /// <summary>Zombies this car has already struck, and when: the speed loss and the thud happen once per body,
        /// though the overlap test hits it on every frame it stays in front of the bumper.</summary>
        readonly System.Collections.Generic.Dictionary<Zombie, float> struck = new System.Collections.Generic.Dictionary<Zombie, float>();
        public VehicleLights Lights => lights;
        public VehicleDamage Damage => damage;
        /// <summary>Camera shake (0..1), for tests and the HUD.</summary>
        public float Trauma => trauma;
        /// <summary>Kicks the camera: crashes, zombie hits, kerbs.</summary>
        public void AddTrauma(float amount) => trauma = Mathf.Clamp01(trauma + amount);

        const string PartsId = "engine_parts", FuelId = "fuel_can";

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (!body) body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            // No interpolation: the car is moved by setting its transform every frame. With interpolation on, Unity kept
            // pulling the rendered car back to its last physics pose and it jumped forward at each physics step
            // (the "teleporting" seen while driving).
            body.interpolation = RigidbodyInterpolation.None;
            obstacle = GetComponent<NavMeshObstacle>();
            own = GetComponentsInChildren<Collider>(true);
            yaw = transform.eulerAngles.y;
            cockpit = GetComponent<Cockpit>();
            lights = GetComponent<VehicleLights>();
            damage = GetComponent<VehicleDamage>();
            InitVisuals();
        }

        void OnDestroy() { if (Driven == this) Driven = null; }

        // ------------------------------------------------------------------ interaction
        enum Job { Repair, Refuel, Drive, NoFuel }

        Job NextJob(Inventory inv)
        {
            if (partsNeeded > 0 || condition <= 0.001f) return Job.Repair;
            bool hasCan = inv && Count(inv, FuelId) > 0;
            if (fuel < 0.5f && hasCan) return Job.Refuel;
            return fuel <= 0.005f ? Job.NoFuel : Job.Drive;
        }

        static int Count(Inventory inv, string id)
        {
            var gm = GameManager.I;
            var def = gm && gm.database ? gm.database.Get(id) : null;
            return def ? inv.Count(def) : 0;
        }

        Inventory PlayerInventory => GameManager.I ? GameManager.I.Inventory : null;
        int PartsToFix => Mathf.Max(1, partsNeeded - (PlayerSkills.Local ? PlayerSkills.Local.CarPartsDiscount : 0));

        public bool CanInteract => Driven == null;
        public float HoldTime
        {
            get
            {
                var job = NextJob(PlayerInventory);
                return job == Job.Repair ? 4f : job == Job.Refuel ? 3f : 0f;
            }
        }

        public string GetPrompt()
        {
            var inv = PlayerInventory;
            switch (NextJob(inv))
            {
                case Job.Repair:
                    int have = inv ? Count(inv, PartsId) : 0;
                    return $"Hold [E] Repair {displayName}  ({Mathf.Min(have, PartsToFix)}/{PartsToFix} Engine Parts)";
                case Job.Refuel: return $"Hold [E] Pour petrol into {displayName}  (tank {fuel * 100f:0}%)";
                case Job.NoFuel: return $"{displayName}: tank empty. Find a Jerry Can.";
                default: return $"[E] Drive {displayName}  (fuel {fuel * 100f:0}%, condition {condition * 100f:0}%)";
            }
        }

        public void Interact(PlayerInteractor interactor)
        {
            var gm = GameManager.I;
            var inv = interactor ? interactor.Inventory : PlayerInventory;
            if (!gm || !inv) return;
            switch (NextJob(inv))
            {
                case Job.Repair:
                {
                    var parts = gm.database.Get(PartsId);
                    if (!parts || inv.Count(parts) < PartsToFix)
                    {
                        GameManager.NotifyThrottled($"Needs {PartsToFix} Engine Parts. Search car boots and garages, or make them at a Workbench.", UIStyles.Muted);
                        return;
                    }
                    inv.Remove(parts, PartsToFix);
                    partsNeeded = 0;
                    condition = Mathf.Max(condition, 0.65f);
                    AudioFX.Play("craft_done", transform.position, 0.8f);
                    NoiseSystem.Emit(transform.position, 14f);
                    GameManager.Notify($"{displayName} repaired", UIStyles.Green);
                    PlayerSkills.Local?.AddXp(Progression.CarRepairXp);
                    inv.NotifyChanged();
                    break;
                }
                case Job.Refuel:
                {
                    var can = gm.database.Get(FuelId);
                    if (!can || inv.Remove(can, 1) < 1) return;
                    fuel = Mathf.Min(1f, fuel + 0.5f);
                    AudioFX.Play("drink", transform.position, 0.7f, 0.7f);
                    GameManager.Notify($"Tank {fuel * 100f:0}%", UIStyles.Green);
                    inv.NotifyChanged();
                    break;
                }
                case Job.NoFuel:
                    GameManager.NotifyThrottled("The tank is empty. Petrol stations, garages and car boots have Jerry Cans.", UIStyles.Muted);
                    break;
                default:
                    if (Time.frameCount == toggleFrame) return;   // the E press that just got you out
                    Enter(gm.Player);
                    break;
            }
        }

        // ------------------------------------------------------------------ getting in and out
        /// <summary>Frame on which someone got in or out. The interaction script and the car both read the E key, so
        /// without this the press that got you in also threw you straight back out in the same frame.</summary>
        static int toggleFrame = -1;

        /// <summary>E pressed while driving.</summary>
        public bool TryExitByKey()
        {
            if (Time.frameCount == toggleFrame) return false;
            if (vel.magnitude < 3f) { Exit(); return true; }
            GameManager.NotifyThrottled("Slow down to get out", UIStyles.Muted);
            return false;
        }

        void Enter(PlayerController player)
        {
            if (Driven || !player) return;
            toggleFrame = Time.frameCount;
            HitchLog.Note("got in a car");
            Driven = this;
            driver = player;
            var gm = GameManager.I;
            if (gm.Weapons) { gm.Weapons.Equip(-1); gm.Weapons.SetViewVisible(false); }
            if (Flashlight.I && Flashlight.I.On) Flashlight.I.Toggle();
            driver.SetDriving(true);
            var cam = driver.cam.transform;
            camParent = cam.parent; camLocalPos = cam.localPosition; camLocalRot = cam.localRotation;
            camStartPos = cam.position; camStartRot = cam.rotation;
            baseFov = driver.cam.fieldOfView;
            trauma = 0f; shownFovKick = 0f; camSmoothSet = false; slideLook = 0f; groundPrimed = false;
            struck.Clear();
            cam.SetParent(null, true);
            yaw = transform.eulerAngles.y;
            lookYaw = lookPitch = 0f;
            ResetDrivetrain();
            if (obstacle) obstacle.enabled = false;
            AudioFX.Play(AudioFX.Ensure() && AudioFX.I.Resolve("car_door_open", out _) ? "car_door_open" : "car_door", transform.position, 0.8f);
            if (cockpit)
            {
                // getting in (VEH005): into the seat, the door shuts, a hand turns the key, the starter turns, the
                // engine catches (Update runs the timing; Cockpit and DriverArms show it)
                cockpitView = PreferCockpit;
                StartSequence = 0f;
                doorShut = cranked = keyed = false;
                Rpm = 0f;
                cockpit.Begin(this);
                cockpit.ShowArms(false);
            }
            else
            {
                AudioFX.Play(StartClip, transform.position, 0.9f, 1f, 0f, 70f);
                EnsureEngineAudio();
            }
            NoiseSystem.Emit(transform.position, driveNoise);
            string view = cockpit ? "  ·  V cockpit / chase view" : "";
            GameManager.Notify(automatic ? "W gas  ·  S brake/reverse  ·  A/D steer  ·  Space handbrake  ·  E get out" + view : "Neutral. Hold C (clutch), Shift for first, ease off C with W.  ·  Ctrl gear down  ·  Space handbrake  ·  R restart  ·  E out" + view, UIStyles.Muted);
        }

        public void Exit()
        {
            if (Driven != this) return;
            toggleFrame = Time.frameCount;
            HitchLog.Note("got out of a car");
            var player = driver;
            // step out beside the car, wherever there is room
            Vector3 right = transform.right, fwd = transform.forward;
            Vector3 spot = transform.position + right * (halfExtents.x + 0.9f);
            foreach (var cand in new[] { right * (halfExtents.x + 0.9f), -right * (halfExtents.x + 0.9f), -fwd * (halfExtents.z + 1.1f), fwd * (halfExtents.z + 1.1f), Vector3.up * (halfExtents.y * 2f + 0.3f) })
            {
                Vector3 p = transform.position + cand;
                if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var g, 5f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) p.y = g.point.y;
                if (!Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.5f, 0.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) { spot = p; break; }
            }
            var cam = player.cam.transform;
            cam.SetParent(camParent, false);
            cam.localPosition = camLocalPos; cam.localRotation = camLocalRot;
            if (baseFov > 1f) player.cam.fieldOfView = baseFov;
            baseFov = -1f;
            if (damage) damage.Calm();
            player.SetDriving(false);
            player.Teleport(spot + Vector3.up * 0.1f, yaw);
            var gm = GameManager.I;
            if (gm && gm.Weapons) gm.Weapons.SetViewVisible(true);
            Driven = null;
            driver = null;
            StartSequence = -1f;
            GasPedal = BrakePedal = 0f;
            if (cockpit) cockpit.End();
            ResetDrivetrain();
            ResetVisuals();
            StopEngineAudio();
            if (obstacle) obstacle.enabled = true;
            AudioFX.Play("car_off", transform.position, 0.7f);
            AudioFX.Play("car_door", transform.position, 0.8f, 0.9f);
        }

        /// <summary>Cockpit (true) or chase camera, as V does; ignored for a car with no cockpit.</summary>
        public void SetCockpitView(bool on) { if (cockpit) cockpitView = PreferCockpit = on; }

        /// <summary>Dev captures and tests: look this way from the seat (degrees; pitch + is down) and hold it.</summary>
        public void DevLook(float yawDeg, float pitchDeg) { lookYaw = yawDeg; lookPitch = pitchDeg; lookIdle = -1000f; }

        /// <summary>The engine runs now (the key sequence was skipped).</summary>
        void CatchEngine()
        {
            cranked = doorShut = true;
            if (!EngineDead && fuel > 0f) Rpm = idleRpm;
            EnsureEngineAudio();
        }

        /// <summary>The starter for this engine: a petrol car's key and starter, or a diesel cranking to the catch.</summary>
        string StartClip => diesel ? "car_start_diesel" : "car_start";

        /// <summary>
        /// The engine is two real recordings (sixth playtest; AUD002): its idle, and the same engine working harder,
        /// each a seamless loop. The idle carries the sound near idle revs, the working loop takes over with revs and
        /// throttle; each is pitched by how far the revs are from where it was recorded.
        /// </summary>
        AudioLowPassFilter engineFilter;
        VehicleEngineSynth engineSynth;
        float load;
        Transform engineAudio;

        void EnsureEngineAudio()
        {
            // the engine's sources live on a child under the bonnet with its own low-pass (a filter acts on every
            // source on its object, so the skid and the alarm stay on the car itself), plus a synthesized firing-pulse
            // layer that follows the revs exactly (remaster: one recording pitched across the range sounded thin)
            if (!engineAudio)
            {
                engineAudio = new GameObject("EngineAudio").transform;
                engineAudio.SetParent(transform, false);
                engineAudio.localPosition = new Vector3(0f, 0.6f, halfExtents.z * 0.6f);
                var synthGo = new GameObject("EngineSynth");
                synthGo.transform.SetParent(engineAudio, false);
                var ss = synthGo.AddComponent<AudioSource>();
                ss.playOnAwake = false; ss.loop = true; ss.spatialBlend = 0.4f; ss.dopplerLevel = 0f;
                ss.minDistance = 4f; ss.maxDistance = 70f; ss.rolloffMode = AudioRolloffMode.Linear;
                engineSynth = synthGo.AddComponent<VehicleEngineSynth>();
            }
            if (engineSynth) engineSynth.Begin();
            AudioSource Make(string group)
            {
                var s = engineAudio.gameObject.AddComponent<AudioSource>();
                s.loop = true; s.playOnAwake = false; s.spatialBlend = 0.4f;
                s.minDistance = 4f; s.maxDistance = 90f; s.rolloffMode = AudioRolloffMode.Linear; s.dopplerLevel = 0f;
                s.clip = AudioFX.Ensure() ? AudioFX.I.Resolve(group, out _) : null;
                return s;
            }
            if (!engine) engine = Make(diesel ? "car_engine_diesel" : "car_engine");
            if (!engineDrive) engineDrive = Make(diesel ? "car_engine_diesel_drive" : "car_engine_drive");
            // the low-pass only after its object has a source: Unity refuses an audio filter on an object with none
            // (every driving test failed on that refusal and the null that followed, 2026-11-30)
            if (!engineFilter)
            {
                engineFilter = engineAudio.gameObject.AddComponent<AudioLowPassFilter>();
                if (engineFilter) engineFilter.cutoffFrequency = 3000f;
            }
            if (engine.clip && !engine.isPlaying) engine.Play();
            if (engineDrive.clip && !engineDrive.isPlaying) { engineDrive.volume = 0f; engineDrive.Play(); }
        }

        void StopEngineAudio()
        {
            if (engine) engine.Stop();
            if (engineDrive) engineDrive.Stop();
            if (engineSynth) engineSynth.End();
        }

        /// <summary>Zombies beating on the car while you sit in it.</summary>
        public void TakeHit(float damage)
        {
            if (condition <= 0f) return;
            condition = Mathf.Max(0f, condition - damage * 0.0012f);   // fourth playtest: the car needed more health
            if (Time.time > hitSoundTimer) { hitSoundTimer = Time.time + 0.25f; AudioFX.Play("impact_metal", transform.position, 0.9f, 0.8f, 0.15f, 40f); AddTrauma(0.1f); }
            if (driver) driver.Punch(Random.Range(-2.5f, 2.5f));
            if (condition <= 0f) Die();
        }

        void Die()
        {
            partsNeeded = Mathf.Max(partsNeeded, 2);
            vel *= 0.3f;
            GameManager.Notify($"The {displayName} is finished. Get out!", UIStyles.Red);
            AudioFX.Play("car_off", transform.position, 0.9f, 0.7f);
            StopEngineAudio();
        }

        // ------------------------------------------------------------------ driving
        void Update()
        {
            if (Driven != this || !driver) return;
            var gm = GameManager.I;
            var kb = Keyboard.current;
            bool input = kb != null && gm && !gm.Paused && !gm.InMenu && !gm.InventoryOpen && gm.Stats && !gm.Stats.IsDead;
            float dt = Time.deltaTime;
            if (gm && gm.Stats && gm.Stats.IsDead) { Exit(); return; }

            // pedals and keys (Vehicle.Drive.cs has the drivetrain): W gas, S brake, A/D steer, Space handbrake,
            // C clutch, Shift up, Ctrl down, R restart a stalled engine
            float throttle = 0f, brake = 0f, steerIn = 0f; bool handbrake = false, clutch = false;
            if (input)
            {
                if (kb.wKey.isPressed) throttle = 1f;
                if (kb.sKey.isPressed) { if (automatic) throttle -= 1f; else brake = 1f; }
                if (kb.dKey.isPressed) steerIn += 1f;
                if (kb.aKey.isPressed) steerIn -= 1f;
                handbrake = kb.spaceKey.isPressed;
                clutch = kb.cKey.isPressed;
                if (kb.leftShiftKey.wasPressedThisFrame) ShiftUp();
                if (kb.leftCtrlKey.wasPressedThisFrame) ShiftDown();
                if (kb.rKey.wasPressedThisFrame) Restart();
                if (kb.hKey.wasPressedThisFrame) { AudioFX.Play("car_horn", transform.position, 1f, 1f, 0f, 120f); NoiseSystem.Emit(transform.position, 110f); }
                if (kb.lKey.wasPressedThisFrame && lights) lights.ToggleHeadlights();
                if (kb.vKey.wasPressedThisFrame && cockpit) { cockpitView = !cockpitView; PreferCockpit = cockpitView; }
                if (kb.eKey.wasPressedThisFrame && TryExitByKey()) return;
            }
            bool wasAutomatic = automatic;
            if (devThrottle != 0f) { automatic = true; throttle = devThrottle; }
            if (devManual) { throttle = devGas; brake = devBrake; steerIn = devSteer; handbrake = devHandbrake; clutch = devClutch; }
            // getting in and turning the key (cars with a cockpit): nothing drives until the engine has caught. Tests and
            // dev captures (the dev pedals) don't wait for it.
            if (StartSequence >= 0f)
            {
                if (devThrottle != 0f || devManual) { StartSequence = -1f; if (!cranked) CatchEngine(); }
                else
                {
                    StartSequence += dt;
                    if (!doorShut && StartSequence >= Cockpit.SeatedAt - 0.2f) { doorShut = true; AudioFX.Play("car_door", transform.position, 0.8f, 0.95f); }
                    if (!keyed && StartSequence >= Cockpit.KeyAt) { keyed = true; AudioFX.Play("car_key", transform.position, 0.6f, 1f, 0f, 12f); }
                    if (!cranked && StartSequence >= Cockpit.CrankAt) { cranked = true; AudioFX.Play(StartClip, transform.position, 0.9f, 1f, 0f, 70f); }
                    if (StartSequence >= Cockpit.EngineAt && (!engine || !engine.isPlaying)) EnsureEngineAudio();
                    if (StartSequence < Cockpit.EngineAt) { throttle = brake = steerIn = 0f; handbrake = true; }
                    if (StartSequence >= Cockpit.DoneAt) StartSequence = -1f;
                }
            }
            bool power = !EngineDead && fuel > 0f && !(StartSequence >= 0f && StartSequence < Cockpit.EngineAt);
            if (!power && throttle != 0f && Time.time > warnTimer)
            {
                warnTimer = Time.time + 4f;
                GameManager.Notify(fuel <= 0f ? "Out of fuel" : "The engine is dead", UIStyles.Red);
            }
            // keyboard steering is all-or-nothing; the wheel turns over a fraction of a second
            steer = Mathf.MoveTowards(steer, steerIn, dt * (Mathf.Abs(steerIn) < Mathf.Abs(steer) ? 6f : 3.5f));

            Drive(dt, Mathf.Abs(throttle) > 0f && automatic ? throttle : Mathf.Max(0f, throttle), brake, steer, handbrake, clutch, power);
            // the feet as the cockpit shows them (the automatic box brakes on S while still rolling forward)
            bool autoBraking = automatic && throttle < 0f && Speed > 1f;
            GasPedal = autoBraking ? 0f : Mathf.Clamp01(Mathf.Abs(throttle));
            BrakePedal = Mathf.Max(brake, autoBraking ? -throttle : 0f);
            HandbrakeOn = handbrake;
            automatic = wasAutomatic;
            if (power && !Stalled && throttle != 0f) fuel = Mathf.Max(0f, fuel - fuelPerSecond * Mathf.Abs(throttle) * (0.4f + 0.6f * Rpm / redline) * (PlayerSkills.Local ? PlayerSkills.Local.FuelMultiplier : 1f) * dt);

            Move(dt);
            UpdateVisuals(dt);
            if (cockpit)
            {
                cockpit.Tick(this, dt, StartSequence, GasPedal, BrakePedal);
                cockpit.ShowArms(cockpitView && (StartSequence < 0f || StartSequence > 0.6f));
            }
            RunDown();
            UpdateSkid();

            // sound and noise: two real engine loops (EnsureEngineAudio). The idle loop was recorded at idle; the
            // working loop at about 1.25x idle (petrol: its fast idle after starting) or 1.5x (diesel: driving slowly).
            // Each is pitched by revs over its own recorded revs, and the working loop takes over with revs and throttle.
            if (engine && engine.isPlaying)
            {
                float master = AudioFX.I ? AudioFX.I.masterVolume : 1f;
                // load (remaster, research E15-16): on load with the throttle in gear, off load when lifting at revs;
                // a gear change cuts it for its fraction of a second, so the note dips with the shift
                float gas = Mathf.Clamp01(Mathf.Abs(throttle));
                if (Shifting) gas = 0f;
                load = Mathf.MoveTowards(load, gas, dt * (gas > load ? 6f : 3f));
                float work = Mathf.Clamp01(Mathf.Max((Rpm - idleRpm * 1.15f) / (idleRpm * 1.6f), load * 0.65f));
                engine.pitch = Mathf.Clamp(Rpm / idleRpm, 0.6f, 2.4f);
                engine.volume = (1f - work) * 0.6f * master;
                if (engineDrive && engineDrive.clip)
                {
                    engineDrive.pitch = Mathf.Clamp(Rpm / (idleRpm * (diesel ? 1.5f : 1.25f)), 0.6f, 2.9f);
                    engineDrive.volume = work * (0.38f + 0.37f * load) * master;
                }
                else engine.volume = Mathf.Max(engine.volume, 0.45f * master);           // no working loop: the idle carries it
                // off load the exhaust note is duller (a low-pass that opens with the throttle); the cockpit hears the
                // engine through the bulkhead, so it is a little duller still
                if (engineFilter) engineFilter.cutoffFrequency = Mathf.Lerp(InCockpit ? 1500f : 2200f, 16000f, Mathf.Clamp01(load * 0.85f + Rpm / redline * 0.3f));
                if (engineSynth) engineSynth.Set(Rpm, load, diesel, master * (InCockpit ? 0.2f : 0.16f));
            }
            noiseTimer -= dt;
            if (noiseTimer <= 0f && power && !Stalled)
            {
                noiseTimer = 0.7f;
                NoiseSystem.Emit(transform.position, Mathf.Lerp(idleNoise, driveNoise, Mathf.Clamp01(Rpm / redline)));
            }
            // the driver rides along (zombies chase the player's position)
            driver.transform.position = transform.position + Vector3.up * 0.4f;
        }

        bool IsOwn(Collider c)
        {
            for (int i = 0; i < own.Length; i++) if (own[i] == c) return true;
            return false;
        }

        void Move(float dt)
        {
            Vector3 flatFwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 step = new Vector3(vel.x, 0f, vel.z) * dt;
            float dist = step.magnitude;
            Vector3 pos = transform.position;
            if (dist > 0.0001f)
            {
                Vector3 dir = step / dist;
                // the body box, lifted clear of kerbs and gentle bumps, swept along where the car is actually going
                Vector3 centre = pos + Vector3.up * (halfExtents.y + 0.42f);
                Vector3 half = new Vector3(halfExtents.x * 0.9f, halfExtents.y * 0.6f, halfExtents.z * 0.95f);
                float room = dist;
                Vector3 wallNormal = Vector3.zero;
                Collider wallCol = null;
                int n = Physics.BoxCastNonAlloc(centre, half, dir, hits, Quaternion.Euler(0f, yaw, 0f), dist + 0.08f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < n; i++)
                {
                    var c = hits[i].collider;
                    if (!c || IsOwn(c) || c is TerrainCollider) continue;
                    if (hits[i].distance <= 0f) continue;              // already touching (e.g. parked against something): let it pull away
                    float gap = Mathf.Max(0f, hits[i].distance - 0.08f);
                    if (gap < room) { room = gap; wallNormal = hits[i].normal; wallCol = c; }
                    blocked = true;
                }
                pos += dir * room;
                if (blocked && room < dist * 0.5f)
                {
                    Vector3 nrm = new Vector3(wallNormal.x, 0f, wallNormal.z);
                    nrm = nrm.sqrMagnitude > 1e-4f ? nrm.normalized : -dir;
                    float impact = Mathf.Max(0f, -Vector3.Dot(vel, nrm));     // the part of the speed that went into the wall
                    // a parked car that is rammed (or only nudged hard) sets its alarm off (remaster)
                    if (impact > 1.2f && wallCol)
                    {
                        var other = wallCol.GetComponentInParent<VehicleLights>();
                        if (other && other != lights) other.TriggerAlarm();
                    }
                    if (impact > 1.5f) AddTrauma(Mathf.Clamp01(impact * 0.06f));
                    if (impact > 3.5f)
                    {
                        // the front takes it: a crack in the glass on a hard one, a headlight on a very hard one
                        bool frontal = Vector3.Dot(dir, transform.forward) > 0.5f;
                        if (damage && impact > 8f) damage.AddCrack();
                        if (lights && frontal && impact > 6.5f) lights.BreakHeadlight();
                        AudioFX.Play("car_crash", pos, Mathf.Clamp01(impact / 10f), 1f, 0.1f, 80f);
                        NoiseSystem.Emit(pos, 60f);
                        condition = Mathf.Max(0f, condition - impact * 0.005f);
                        if (driver) driver.Punch(Random.Range(-6f, 6f));
                        if (impact > 9f && GameManager.I && GameManager.I.Stats) GameManager.I.Stats.TakeDamage((impact - 9f) * 4f, pos + dir, 0.1f);
                        if (condition <= 0f) Die();
                    }
                    // glance off: keep the speed along the wall, lose what went into it, a little bounce back
                    vel = Vector3.ProjectOnPlane(vel, nrm) * 0.6f + nrm * impact * 0.12f;
                    yawRate *= 0.5f;
                    Speed = Vector3.Dot(vel, flatFwd);
                }
            }

            // follow the ground: one height under each wheel
            float hx = halfExtents.x * 0.82f, hz = halfExtents.z * 0.68f;
            Quaternion flat = Quaternion.Euler(0f, yaw, 0f);
            Vector3 fl = Ground(pos + flat * new Vector3(-hx, 0, hz)), fr = Ground(pos + flat * new Vector3(hx, 0, hz));
            Vector3 rl = Ground(pos + flat * new Vector3(-hx, 0, -hz)), rr = Ground(pos + flat * new Vector3(hx, 0, -hz));
            float y = (fl.y + fr.y + rl.y + rr.y) * 0.25f;
            // the suspension's share (remaster): a sudden step under a wheel (a kerb, a pothole, a body) jolts the body
            // on its springs and the camera; the chassis itself follows the ground as before
            if (groundPrimed)
            {
                float dF = (fl.y + fr.y) * 0.5f - groundFront, dR = (rl.y + rr.y) * 0.5f - groundRear;
                float dL = (fl.y + rl.y) * 0.5f - groundLeft, dRt = (fr.y + rr.y) * 0.5f - groundRight;
                Bump(dF, dR, dL, dRt, dt);
                float jolt = Mathf.Max(Mathf.Abs(dF), Mathf.Abs(dR));
                if (jolt > 0.04f && vel.magnitude > 3f) AddTrauma(Mathf.Clamp01(jolt * 1.6f));
            }
            groundFront = (fl.y + fr.y) * 0.5f; groundRear = (rl.y + rr.y) * 0.5f;
            groundLeft = (fl.y + rl.y) * 0.5f; groundRight = (fr.y + rr.y) * 0.5f;
            groundPrimed = true;
            Vector3 f = (fl + fr) * 0.5f - (rl + rr) * 0.5f, r = (fr + rr) * 0.5f - (fl + rl) * 0.5f;
            Vector3 up = Vector3.Cross(f, r).normalized;
            if (up.y < 0.5f) up = Vector3.up;                           // nonsense sample (a wall, a drop): stay level
            Vector3 fwd = Vector3.ProjectOnPlane(flatFwd, up).normalized;
            var rot = Quaternion.LookRotation(fwd, up);
            pos.y = Mathf.Lerp(pos.y, y, 1f - Mathf.Exp(-14f * dt));
            transform.SetPositionAndRotation(pos, Quaternion.Slerp(transform.rotation, rot, 1f - Mathf.Exp(-10f * dt)));
        }

        Vector3 Ground(Vector3 p)
        {
            float best = float.MinValue;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 1.4f, Vector3.down, hits, 5f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (IsOwn(hits[i].collider)) continue;
                if (hits[i].point.y > best) best = hits[i].point.y;
            }
            p.y = best > float.MinValue ? best : transform.position.y;
            return p;
        }

        /// <summary>Anything undead in front of a moving car gets hit; each one costs speed and bodywork.</summary>
        /// <summary>Closing speeds (m/s) of the impact tiers (remaster, research VD1): under 9 km/h a push and a
        /// stumble; 9-25 km/h a knock-down; over 25 km/h a launch over or off the bonnet.</summary>
        public const float PushSpeed = 2.5f, LaunchSpeed = 6.95f;
        /// <summary>The tier of the last zombie this car struck (0 push, 1 knock-down, 2 launch), for tests.</summary>
        public int LastImpactTier { get; private set; } = -1;
        public float LastImpactSpeed { get; private set; }

        /// <summary>Anything undead in front of a moving car gets hit; each one costs speed and bodywork. The damage
        /// is the game's (speed x 11 every frame the body is in front of the bumper); what is new is how it reads.</summary>
        void RunDown()
        {
            float v = vel.magnitude;
            if (v < 0.8f) return;
            Vector3 dir = new Vector3(vel.x, 0f, vel.z).normalized;
            Vector3 centre = transform.position + Vector3.up * 0.85f + dir * (halfExtents.z + 0.2f);
            int n = Physics.OverlapBoxNonAlloc(centre, new Vector3(halfExtents.x, 0.85f, 0.45f), overlaps, transform.rotation, 1 << Layers.Zombie, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var hz = overlaps[i] ? overlaps[i].GetComponentInParent<HitZone>() : null;
                var z = hz ? hz.owner : null;
                if (!z || z.IsDead) continue;
                bool huge = z.variant == ZombieVariant.Giant, big = z.variant == ZombieVariant.Brute;
                var id = z;
                bool first = !struck.TryGetValue(id, out float lastHit) || Time.time - lastHit > 0.6f;
                Vector3 at = z.transform.position + Vector3.up;
                if (v < PushSpeed)
                {
                    // walking pace: the bumper shoves it and it stumbles (no damage); it still slows the car
                    if (!first) continue;
                    struck[id] = Time.time;
                    z.TakeDamage(new DamageInfo { amount = 0f, point = at, direction = dir, melee = true, knockback = 1.4f });
                    vel *= huge ? 0.4f : big ? 0.8f : 0.96f;
                    LastImpactTier = 0; LastImpactSpeed = v;
                    if (Time.time > hitSoundTimer) { hitSoundTimer = Time.time + 0.2f; AudioFX.Play("impact_metal", at, 0.45f, 0.75f, 0.1f, 25f); }
                    continue;
                }
                bool killed = z.TakeDamage(new DamageInfo { amount = v * 11f, point = at, direction = (dir + Vector3.up * 0.15f).normalized, melee = true, knockback = 2.5f });
                condition = Mathf.Max(0f, condition - (huge ? 0.02f : big ? 0.008f : 0.0025f));
                if (first)
                {
                    struck[id] = Time.time;
                    // speed lost per body (research VD1): 3-6% for a common, 25-40% for a brute, a giant stops it
                    vel *= huge ? 0.25f : big ? Random.Range(0.6f, 0.75f) : Random.Range(0.94f, 0.97f);
                    LastImpactTier = v < LaunchSpeed ? 1 : 2; LastImpactSpeed = v;
                    // the thud: flesh, and the bonnet's metal on a fast hit
                    AudioFX.Play("body_fall", at, 1f, 0.85f, 0.1f, 40f);
                    if (v >= LaunchSpeed) AudioFX.Play("impact_metal", at, Mathf.Clamp01(v / 14f), 0.7f, 0.1f, 45f);
                    AddTrauma(Mathf.Clamp(0.12f + v * 0.025f, 0f, 0.45f) * (big || huge ? 1.6f : 1f));
                    if (driver) driver.Punch(Random.Range(-1.5f, 1.5f) * Mathf.Clamp01(v / 8f));
                    if (damage)
                    {
                        damage.AddBlood(at, v);
                        if ((v >= LaunchSpeed && Random.value < 0.22f) || ((big || huge) && v > 4f)) damage.AddCrack();
                    }
                    if (lights && v > 9f && (big || huge || Random.value < 0.08f)) lights.BreakHeadlight();
                }
                if (killed) Launch(z, v, dir, big || huge);
                if (condition <= 0f) { Die(); break; }
            }
            // forget bodies left behind a while ago
            if (struck.Count > 32)
            {
                var old = new System.Collections.Generic.List<Zombie>();
                foreach (var kv in struck) if (!kv.Key || Time.time - kv.Value > 2f) old.Add(kv.Key);
                foreach (var k in old) struck.Remove(k);
            }
        }

        /// <summary>
        /// The killing hit throws the ragdoll with the car's speed (remaster, research VD1): 9-25 km/h knocks it down
        /// (the car's velocity x 0.6 plus 2 m/s up); faster launches it, up over the bonnet or tumbling ahead and to the
        /// side. The ragdoll's own speed cap (5 m/s, for bodies that only crumple) is lifted for these bodies, and they
        /// never collide with this car (a kinematic body moved by setting its transform would only shove them into the
        /// road).
        /// </summary>
        void Launch(Zombie z, float v, Vector3 dir, bool heavy)
        {
            var bodies = z.GetComponentsInChildren<Rigidbody>();
            if (bodies.Length == 0) return;
            Vector3 side = Vector3.Cross(Vector3.up, dir) * Random.Range(-1f, 1f);
            Vector3 throwVel;
            if (v < LaunchSpeed) throwVel = vel * 0.6f + Vector3.up * 2f;
            else
            {
                // up and over: slower than the car along the road (it slides up the bonnet), a big lift, a little sideways
                float lift = Mathf.Lerp(3f, 6.5f, Mathf.InverseLerp(LaunchSpeed, 22f, v)) * (heavy ? 0.6f : 1f);
                throwVel = vel * Random.Range(0.7f, 0.95f) + Vector3.up * lift + side * v * 0.18f;
            }
            float cap = Mathf.Max(5f, throwVel.magnitude * 1.3f);
            foreach (var c in z.GetComponentsInChildren<Collider>())
                if (c.enabled) for (int k = 0; k < own.Length; k++) if (own[k] && own[k].enabled) Physics.IgnoreCollision(c, own[k], true);
            foreach (var rb in bodies)
            {
                if (rb.isKinematic) continue;
                rb.maxLinearVelocity = cap;
                rb.maxAngularVelocity = 14f;
                rb.linearVelocity = throwVel + Random.insideUnitSphere * 0.6f;
                rb.angularVelocity = Random.insideUnitSphere * (v < LaunchSpeed ? 3f : 8f);
            }
        }

        void LateUpdate()
        {
            if (Driven != this || !driver || !driver.cam) return;
            // chase camera, pulled in if a wall is in the way. The mouse orbits it around the car (fourth playtest:
            // no free look while driving); let go of the mouse and it swings back behind the car.
            var cam = driver.cam.transform;
            float dt = Time.deltaTime;
            var gm = GameManager.I;
            var mouse = Mouse.current;
            bool fp = InCockpit && cockpit.eye;
            if (mouse != null && gm && !gm.Paused && !gm.InMenu && !gm.InventoryOpen)
            {
                Vector2 d = mouse.delta.ReadValue() * driver.mouseSensitivity;
                if (d.sqrMagnitude > 0.0001f) { lookYaw += d.x; lookPitch = Mathf.Clamp(lookPitch - d.y, fp ? -35f : -18f, fp ? 55f : 40f); lookIdle = 0f; }
            }
            lookIdle += dt;
            if (lookIdle > (fp ? 2.5f : 1.5f))
            {
                float k = 1f - Mathf.Exp(-2.5f * dt);
                lookYaw = Mathf.LerpAngle(lookYaw, 0f, k);
                lookPitch = Mathf.Lerp(lookPitch, 0f, k);
            }
            lookYaw = Mathf.Repeat(lookYaw + 180f, 360f) - 180f;
            if (fp) { CockpitCamera(cam); camSmoothRot = cam.rotation; CameraFeel(cam, true, dt); return; }
            lookPitch = Mathf.Clamp(lookPitch, -18f, 40f);
            Vector3 focus = transform.position + Vector3.up * (halfExtents.y * 2f + 0.5f);
            Quaternion orbit = Quaternion.Euler(12f + lookPitch, yaw + lookYaw, 0f);
            Vector3 want = focus + orbit * Vector3.back * (halfExtents.z + 4.8f);
            Vector3 to = want - focus;
            if (Physics.SphereCast(focus, 0.3f, to.normalized, out var hit, to.magnitude, 1 << Layers.Default, QueryTriggerInteraction.Ignore))
                want = focus + to.normalized * Mathf.Max(1.2f, hit.distance - 0.2f);
            bool looking = lookIdle < 0.3f;   // follow the mouse tightly, the car softly
            cam.position = Vector3.SmoothDamp(cam.position, want, ref camVel, looking ? 0.03f : 0.12f);
            // in a slide the camera looks a third of the way towards where the car is going (research F18), so you can
            // see your line while sideways
            float slideYaw = Drifting && Speed > 0f ? Mathf.Clamp(SlipAngle, -45f, 45f) * 0.35f : 0f;
            slideLook = Mathf.Lerp(slideLook, slideYaw, 1f - Mathf.Exp(-4f * dt));
            Vector3 target = focus + Quaternion.Euler(0f, yaw + lookYaw - slideLook, 0f) * Vector3.forward * 4f;
            if (!camSmoothSet) { camSmoothRot = cam.rotation; camSmoothSet = true; }
            camSmoothRot = Quaternion.Slerp(camSmoothRot, Quaternion.LookRotation(target - cam.position), 1f - Mathf.Exp((looking ? -30f : -12f) * dt));
            cam.rotation = camSmoothRot;
            CameraFeel(cam, false, dt);
        }

        Quaternion camSmoothRot;
        bool camSmoothSet;
        float slideLook;

        /// <summary>
        /// Speed and impacts you can feel (remaster, research F18 and VD2): the field of view widens with speed (up to
        /// +8 degrees in the chase view, +4 in the cockpit), trauma from crashes and zombie hits shakes the view in yaw
        /// and pitch only (no roll, no movement: research warns roll and translation sicken and clip), and fast driving
        /// adds a faint road buzz. Trauma decays in about a second.
        /// </summary>
        void CameraFeel(Transform cam, bool cockpitView, float dt)
        {
            var c = driver ? driver.cam : null;
            if (!c) return;
            if (baseFov < 1f) baseFov = c.fieldOfView;
            float speed = vel.magnitude;
            float kick = (cockpitView ? 4f : 8f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 38f, speed));
            shownFovKick = Mathf.Lerp(shownFovKick, kick, 1f - Mathf.Exp(-2.5f * dt));
            c.fieldOfView = baseFov + shownFovKick;

            trauma = Mathf.MoveTowards(trauma, 0f, dt * 1.1f);
            float buzz = Mathf.InverseLerp(14f, 40f, speed) * 0.12f;
            float shake = trauma * trauma + buzz * buzz;
            if (shake < 0.0005f) return;
            float t = Time.time * (cockpitView ? 22f : 18f);
            float maxDeg = cockpitView ? 3.2f : 4.5f;
            float yawS = (Mathf.PerlinNoise(t, 1.7f) * 2f - 1f) * maxDeg * shake;
            float pitchS = (Mathf.PerlinNoise(4.1f, t) * 2f - 1f) * maxDeg * shake;
            cam.rotation = cam.rotation * Quaternion.Euler(pitchS, yawS, 0f);
        }

        /// <summary>First person in the driver's seat (VEH005): the head rides the body's lean, the mouse looks round
        /// the cabin (140 degrees each way, 35 up, 55 down to the pedals and the lever). Getting in, the camera comes
        /// from where the player stood, past the driver's door, into the seat.</summary>
        void CockpitCamera(Transform cam)
        {
            var eye = cockpit.eye;
            lookYaw = Mathf.Clamp(lookYaw, -140f, 140f);
            Quaternion look = eye.rotation * Quaternion.Euler(lookPitch, lookYaw, 0f);
            camVel = Vector3.zero;
            if (StartSequence >= 0f && StartSequence < Cockpit.SeatedAt)
            {
                float s = StartSequence / Cockpit.SeatedAt;
                s = s * s * (3f - 2f * s);
                Vector3 door = eye.position + transform.right * (cockpit.rightHandDrive ? 0.95f : -0.95f) + Vector3.up * 0.02f;
                Vector3 a = Vector3.Lerp(camStartPos, door, s), b = Vector3.Lerp(door, eye.position, s);
                cam.position = Vector3.Lerp(a, b, s);
                cam.rotation = Quaternion.Slerp(camStartRot, look, s);
                return;
            }
            cam.position = eye.position;
            cam.rotation = look;
        }
    }
}
