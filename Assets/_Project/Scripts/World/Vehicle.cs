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
            cam.SetParent(null, true);
            yaw = transform.eulerAngles.y;
            lookYaw = lookPitch = 0f;
            ResetDrivetrain();
            if (obstacle) obstacle.enabled = false;
            AudioFX.Play("car_door", transform.position, 0.8f);
            AudioFX.Play("car_start", transform.position, 0.9f, 1f, 0f, 70f);
            EnsureEngineAudio();
            NoiseSystem.Emit(transform.position, driveNoise);
            GameManager.Notify(automatic ? "W gas  ·  S brake/reverse  ·  A/D steer  ·  Space handbrake  ·  E get out" : "Neutral. Hold C (clutch), Shift for first, ease off C with W.  ·  Ctrl gear down  ·  Space handbrake  ·  R restart  ·  E out", UIStyles.Muted);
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
            player.SetDriving(false);
            player.Teleport(spot + Vector3.up * 0.1f, yaw);
            var gm = GameManager.I;
            if (gm && gm.Weapons) gm.Weapons.SetViewVisible(true);
            Driven = null;
            driver = null;
            ResetDrivetrain();
            if (engine) engine.Stop();
            if (obstacle) obstacle.enabled = true;
            AudioFX.Play("car_off", transform.position, 0.7f);
            AudioFX.Play("car_door", transform.position, 0.8f, 0.9f);
        }

        void EnsureEngineAudio()
        {
            if (!engine)
            {
                engine = gameObject.AddComponent<AudioSource>();
                engine.loop = true; engine.playOnAwake = false; engine.spatialBlend = 0.4f;
                engine.minDistance = 4f; engine.maxDistance = 90f; engine.rolloffMode = AudioRolloffMode.Linear; engine.dopplerLevel = 0f;
                engine.clip = AudioFX.Ensure() ? AudioFX.I.Resolve("car_engine", out _) : null;
            }
            if (engine.clip) engine.Play();
        }

        /// <summary>Zombies beating on the car while you sit in it.</summary>
        public void TakeHit(float damage)
        {
            if (condition <= 0f) return;
            condition = Mathf.Max(0f, condition - damage * 0.0012f);   // fourth playtest: the car needed more health
            if (Time.time > hitSoundTimer) { hitSoundTimer = Time.time + 0.25f; AudioFX.Play("impact_metal", transform.position, 0.9f, 0.8f, 0.15f, 40f); }
            if (driver) driver.Punch(Random.Range(-2.5f, 2.5f));
            if (condition <= 0f) Die();
        }

        void Die()
        {
            partsNeeded = Mathf.Max(partsNeeded, 2);
            vel *= 0.3f;
            GameManager.Notify($"The {displayName} is finished. Get out!", UIStyles.Red);
            AudioFX.Play("car_off", transform.position, 0.9f, 0.7f);
            if (engine) engine.Stop();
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
                if (kb.eKey.wasPressedThisFrame && TryExitByKey()) return;
            }
            bool wasAutomatic = automatic;
            if (devThrottle != 0f) { automatic = true; throttle = devThrottle; }
            if (devManual) { throttle = devGas; brake = devBrake; steerIn = devSteer; handbrake = devHandbrake; clutch = devClutch; }
            bool power = !EngineDead && fuel > 0f;
            if (!power && throttle != 0f && Time.time > warnTimer)
            {
                warnTimer = Time.time + 4f;
                GameManager.Notify(fuel <= 0f ? "Out of fuel" : "The engine is dead", UIStyles.Red);
            }
            // keyboard steering is all-or-nothing; the wheel turns over a fraction of a second
            steer = Mathf.MoveTowards(steer, steerIn, dt * (Mathf.Abs(steerIn) < Mathf.Abs(steer) ? 6f : 3.5f));

            Drive(dt, Mathf.Abs(throttle) > 0f && automatic ? throttle : Mathf.Max(0f, throttle), brake, steer, handbrake, clutch, power);
            automatic = wasAutomatic;
            if (power && !Stalled && throttle != 0f) fuel = Mathf.Max(0f, fuel - fuelPerSecond * Mathf.Abs(throttle) * (0.4f + 0.6f * Rpm / redline) * (PlayerSkills.Local ? PlayerSkills.Local.FuelMultiplier : 1f) * dt);

            Move(dt);
            RunDown();
            UpdateSkid();

            // sound and noise: the engine note follows the revs
            if (engine && engine.isPlaying)
            {
                engine.pitch = 0.55f + 1.25f * Mathf.Clamp01(Rpm / redline) + (throttle > 0f ? 0.05f : 0f);
                engine.volume = (0.4f + 0.22f * Mathf.Clamp01(throttle)) * (AudioFX.I ? AudioFX.I.masterVolume : 1f);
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
                int n = Physics.BoxCastNonAlloc(centre, half, dir, hits, Quaternion.Euler(0f, yaw, 0f), dist + 0.08f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < n; i++)
                {
                    var c = hits[i].collider;
                    if (!c || IsOwn(c) || c is TerrainCollider) continue;
                    if (hits[i].distance <= 0f) continue;              // already touching (e.g. parked against something): let it pull away
                    float gap = Mathf.Max(0f, hits[i].distance - 0.08f);
                    if (gap < room) { room = gap; wallNormal = hits[i].normal; }
                    blocked = true;
                }
                pos += dir * room;
                if (blocked && room < dist * 0.5f)
                {
                    Vector3 nrm = new Vector3(wallNormal.x, 0f, wallNormal.z);
                    nrm = nrm.sqrMagnitude > 1e-4f ? nrm.normalized : -dir;
                    float impact = Mathf.Max(0f, -Vector3.Dot(vel, nrm));     // the part of the speed that went into the wall
                    if (impact > 3.5f)
                    {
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
        void RunDown()
        {
            float v = vel.magnitude;
            if (v < 2.5f) return;
            Vector3 dir = new Vector3(vel.x, 0f, vel.z).normalized;
            Vector3 centre = transform.position + Vector3.up * 0.85f + dir * (halfExtents.z + 0.2f);
            int n = Physics.OverlapBoxNonAlloc(centre, new Vector3(halfExtents.x, 0.85f, 0.45f), overlaps, transform.rotation, 1 << Layers.Zombie, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var hz = overlaps[i] ? overlaps[i].GetComponentInParent<HitZone>() : null;
                var z = hz ? hz.owner : null;
                if (!z || z.IsDead) continue;
                bool huge = z.variant == ZombieVariant.Giant, big = z.variant == ZombieVariant.Brute;
                z.TakeDamage(new DamageInfo { amount = v * 11f, point = z.transform.position + Vector3.up, direction = (dir + Vector3.up * 0.15f).normalized, melee = true, knockback = 2.5f });
                vel *= huge ? 0.25f : big ? 0.6f : 0.86f;
                condition = Mathf.Max(0f, condition - (huge ? 0.02f : big ? 0.008f : 0.0025f));
                if (Time.time > hitSoundTimer) { hitSoundTimer = Time.time + 0.12f; AudioFX.Play("body_fall", z.transform.position, 1f, 0.85f, 0.1f, 40f); }
                if (condition <= 0f) { Die(); break; }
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
            if (mouse != null && gm && !gm.Paused && !gm.InMenu && !gm.InventoryOpen)
            {
                Vector2 d = mouse.delta.ReadValue() * driver.mouseSensitivity;
                if (d.sqrMagnitude > 0.0001f) { lookYaw += d.x; lookPitch = Mathf.Clamp(lookPitch - d.y, -18f, 40f); lookIdle = 0f; }
            }
            lookIdle += dt;
            if (lookIdle > 1.5f)
            {
                float k = 1f - Mathf.Exp(-2.5f * dt);
                lookYaw = Mathf.LerpAngle(lookYaw, 0f, k);
                lookPitch = Mathf.Lerp(lookPitch, 0f, k);
            }
            lookYaw = Mathf.Repeat(lookYaw + 180f, 360f) - 180f;
            Vector3 focus = transform.position + Vector3.up * (halfExtents.y * 2f + 0.5f);
            Quaternion orbit = Quaternion.Euler(12f + lookPitch, yaw + lookYaw, 0f);
            Vector3 want = focus + orbit * Vector3.back * (halfExtents.z + 4.8f);
            Vector3 to = want - focus;
            if (Physics.SphereCast(focus, 0.3f, to.normalized, out var hit, to.magnitude, 1 << Layers.Default, QueryTriggerInteraction.Ignore))
                want = focus + to.normalized * Mathf.Max(1.2f, hit.distance - 0.2f);
            bool looking = lookIdle < 0.3f;   // follow the mouse tightly, the car softly
            cam.position = Vector3.SmoothDamp(cam.position, want, ref camVel, looking ? 0.03f : 0.12f);
            Vector3 target = focus + Quaternion.Euler(0f, yaw + lookYaw, 0f) * Vector3.forward * 4f;
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(target - cam.position), 1f - Mathf.Exp((looking ? -30f : -12f) * dt));
        }
    }
}
