using UnityEngine;

namespace ZS
{
    /// <summary>
    /// How the car drives (fourth playtest: "add power sliding or drifting mechanics at high speeds" and "make it
    /// manual with proper gears and clutch, realistic but arcade oriented").
    ///   - The body keeps its momentum. Steering turns the car; the tyres pull the velocity round to where it points,
    ///     up to their grip. Grip breaks under the handbrake, under too much power in first, or when a bend is taken
    ///     too fast: then it slides, and throttle plus counter-steer hold the drift.
    ///   - A five-speed manual box with a clutch: hold C for the clutch, Shift up, Ctrl down. Changing gear without
    ///     the clutch grinds and fails. Pulling away, the clutch slips for you as long as you give it gas (the arcade
    ///     part); come to a stop in gear without the clutch and it stalls, and R starts it again.
    /// Tests and dev captures use devThrottle (automatic box) or the dev pedals (manual).
    /// </summary>
    public partial class Vehicle
    {
        [Header("Drivetrain")]
        public float mass = 1150f;
        [Tooltip("Newton-metres at the peak of the curve")] public float peakTorque = 165f;
        public float idleRpm = 850f, peakRpm = 3600f, redline = 6300f;
        [Tooltip("[0] is reverse, then first to fifth")] public float[] gearRatios = { 3.3f, 3.2f, 2.0f, 1.4f, 1.05f, 0.85f };
        public float finalDrive = 5.4f, wheelRadius = 0.31f;
        [Tooltip("Air drag, newtons per (m/s)^2")] public float drag = 1.15f;
        [Tooltip("Rolling resistance, newtons")] public float rolling = 170f;

        [Header("Grip")]
        [Tooltip("Sideways m/s^2 the tyres can give")] public float grip = 10f;
        [Tooltip("Forward m/s^2 before the driven wheels spin")] public float traction = 6.6f;
        [Tooltip("Speed lost in a slide, as a fraction of g when fully sideways (a sliding tyre is kinetic friction)")]
        public float slideScrub = 0.55f;
        [Tooltip("Share of the drive a fully sliding axle can still put down (the tyre's grip is a circle: what " +
                 "goes sideways can't also push forward)")]
        public float slideDrive = 0.35f;
        public float wheelbase = 2.6f;
        [Tooltip("Degrees of steering lock at walking pace (less at speed)")] public float maxSteer = 34f;
        [Tooltip("Automatic gears and clutch (dev captures; a setting later)")] public bool automatic;

        public int Gear { get; private set; }            // -1 reverse, 0 neutral, 1..5
        public float Rpm { get; private set; }
        public float ClutchPedal { get; private set; }   // 0 = up (engaged) .. 1 = down
        public bool Stalled { get; private set; }
        public float Wheelspin { get; private set; }
        /// <summary>Degrees between where the car points and where it is going.</summary>
        public float SlipAngle { get; private set; }
        public bool Drifting => Mathf.Abs(SlipAngle) > 12f && vel.magnitude > 7f;
        public string GearLabel => Gear < 0 ? "R" : Gear == 0 ? "N" : Gear.ToString();
        public Vector3 Velocity => vel;

        // dev pedals for tests (used when devManual is set; devThrottle alone drives an automatic box)
        [System.NonSerialized] public bool devManual, devClutch, devHandbrake;
        [System.NonSerialized] public float devGas, devBrake, devSteer;

        Vector3 vel;
        float yawRate, grindAt = -9f;
        float sideLoad;      // how much of the tyres' sideways grip the last step used, 0..1 (1 = sliding)
        AudioSource skid;

        Vector3 Forward => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 Right => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;

        void ResetDrivetrain()
        {
            vel = Vector3.zero;
            yawRate = 0f;
            Gear = 0;
            ClutchPedal = 0f;
            Stalled = false;
            Rpm = EngineDead || fuel <= 0f ? 0f : idleRpm;
            SlipAngle = 0f;
            Wheelspin = 0f;
            sideLoad = 0f;
            Speed = 0f;
            aLongSmooth = 0f; LoadShift = 0f;
            shiftCutUntil = limiterAt = -9f;
            if (skid) skid.Stop();
        }

        // ------------------------------------------------------------------ the box
        public void ShiftUp() => Shift(+1);
        public void ShiftDown() => Shift(-1);

        void Shift(int dir)
        {
            int target = Mathf.Clamp(Gear + dir, -1, 5);
            if (target == Gear) return;
            float fwd = Vector3.Dot(vel, Forward);
            if ((target == -1 || Gear == -1) && Mathf.Abs(fwd) > 1.5f) { Grind("Stop before you go into reverse"); return; }
            // knocking it out into neutral is fine; into a gear needs the clutch down (or the engine off)
            if (target != 0 && ClutchPedal < 0.6f && !automatic && !Stalled) { Grind("Hold C (clutch) to change gear"); return; }
            Gear = target;
            if (target != 0) shiftCutUntil = Time.time + shiftCut;
            AudioFX.Play2D("rl_bolt", 0.35f, 0.7f, 0.06f);
        }

        void Grind(string hint)
        {
            if (Time.time - grindAt < 0.4f) return;
            grindAt = Time.time;
            AudioFX.Play2D("car_grind", 0.7f, 1f, 0.08f);
            GameManager.NotifyThrottled(hint, UIStyles.Muted);
        }

        /// <summary>R: start a stalled engine (clutch down or in neutral).</summary>
        public void Restart()
        {
            if (!Stalled) return;
            if (EngineDead || fuel <= 0f) { GameManager.NotifyThrottled(fuel <= 0f ? "Out of fuel" : "The engine is dead", UIStyles.Red); return; }
            if (Gear != 0 && ClutchPedal < 0.6f) { GameManager.NotifyThrottled("Clutch down (C) or neutral first", UIStyles.Muted); return; }
            Stalled = false;
            Rpm = idleRpm;
            AudioFX.Play(StartClip, transform.position, 0.9f, 1f, 0f, 70f);
            EnsureEngineAudio();
        }

        void Stall()
        {
            Stalled = true;
            Rpm = 0f;
            StopEngineAudio();
            AudioFX.Play("car_off", transform.position, 0.8f, 1.1f);
            GameManager.Notify("Stalled. Clutch down (C) and press R to start it", UIStyles.Accent);
        }

        /// <summary>The automatic box: up near the redline, down when it bogs; S brakes to a stop, then reverses.</summary>
        void AutoBox(ref float throttle, ref float brake)
        {
            float fwd = Vector3.Dot(vel, Forward);
            if (throttle < -0.05f)
            {
                if (fwd > 1f) { brake = Mathf.Max(brake, -throttle); throttle = 0f; return; }
                Gear = -1;
                throttle = -throttle;
                return;
            }
            if (throttle > 0.05f && Gear <= 0) Gear = 1;
            if (Gear >= 1 && Gear < 5 && Rpm > redline - 600f) Gear++;
            else if (Gear > 1 && Rpm < 1700f) Gear--;
        }

        [Header("Feel (remaster)")]
        [Tooltip("How much of the grip moves between the axles with braking and acceleration (0 = none): braking " +
                 "lightens the rear (it steps out more readily), power loads it (the nose pushes wide)")]
        [Range(0f, 0.8f)] public float weightTransfer = 0.35f;
        [Tooltip("Seconds the drive is cut while a gear goes in (the automatic box takes longer)")]
        public float shiftCut = 0.1f;

        float shiftCutUntil = -9f, limiterAt = -9f, aLongSmooth;
        /// <summary>A gear is going in: no drive, and the engine note dips with it.</summary>
        public bool Shifting => Time.time < shiftCutUntil;
        /// <summary>The share of grip moved forward (+, braking) or back (-, accelerating), for tests and the HUD.</summary>
        public float LoadShift { get; private set; }

        // ------------------------------------------------------------------ driving, in small fixed steps
        /// <summary>The drive model integrated in steps of at most 1/120 s (remaster: stable at 100+ km/h and the same
        /// at any frame rate; the explicit spring and the grip steps misbehaved in long frames).</summary>
        void Drive(float dt, float throttle, float brake, float steer, bool handbrake, bool clutchHeld, bool power)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 8);
            float h = dt / steps;
            for (int i = 0; i < steps; i++) DriveStep(h, throttle, brake, steer, handbrake, clutchHeld, power);
        }

        void DriveStep(float dt, float throttle, float brake, float steer, bool handbrake, bool clutchHeld, bool power)
        {
            int gearBefore = Gear;
            if (automatic) { AutoBox(ref throttle, ref brake); clutchHeld = false; }
            if (Gear != gearBefore && Gear != 0) shiftCutUntil = Time.time + (automatic ? shiftCut * 2f : shiftCut);
            ClutchPedal = Mathf.MoveTowards(ClutchPedal, clutchHeld ? 1f : 0f, dt * (clutchHeld ? 10f : 3.2f));
            float engage = 1f - ClutchPedal;
            bool running = power && !Stalled;
            Vector3 f = Forward;
            float speed = vel.magnitude;
            float vLong = Vector3.Dot(vel, f);

            // ---- engine speed: free-revving, slipping the clutch, or locked to the wheels
            float ratio = Gear == 0 ? 0f : (Gear < 0 ? -gearRatios[0] : gearRatios[Mathf.Clamp(Gear, 1, 5)]) * finalDrive;
            float coupled = Mathf.Abs(vLong / (2f * Mathf.PI * wheelRadius) * 60f * ratio);
            float pullAway = 1100f + throttle * 1300f;
            float slip = 0f;   // 0 = clutch locked, 1 = engine turning freely
            if (!running) Rpm = Mathf.MoveTowards(Rpm, Gear != 0 && engage > 0.5f ? coupled : 0f, 4000f * dt);
            else if (Gear == 0 || engage < 0.15f)
            {
                Rpm = Mathf.MoveTowards(Rpm, Mathf.Lerp(idleRpm, redline, throttle), 7000f * dt);
                slip = 1f;
            }
            else if (throttle > 0.05f && coupled < pullAway)
            {
                // pulling away: the clutch slips so it doesn't stall (the arcade part)
                Rpm = Mathf.MoveTowards(Rpm, pullAway, 6000f * dt);
                slip = 1f - Mathf.Clamp01(coupled / pullAway);
            }
            else
            {
                Rpm = Mathf.MoveTowards(Rpm, coupled, 20000f * dt);
                if (engage > 0.85f && coupled < 480f && throttle < 0.05f) { Stall(); running = false; }
            }
            if (running && (Gear == 0 || engage < 0.5f) && Rpm < idleRpm) Rpm = Mathf.MoveTowards(Rpm, idleRpm, 4000f * dt);
            // the rev limiter bounces (research D12): the ignition cuts and the revs drop 450, an audible stutter
            bool limiting = Time.time - limiterAt < 0.09f;
            if (running && throttle > 0.5f && Rpm > redline - 40f && !limiting) { Rpm -= 450f; limiterAt = Time.time; limiting = true; }

            // ---- drive force at the wheels (more than the tyres can take spins them)
            float torque = running && Rpm < redline && !limiting && !Shifting ? peakTorque * TorqueCurve(Rpm) * throttle : 0f;
            float lockAmount = Gear == 0 ? 0f : engage * (1f - 0.5f * slip);
            float driveAccel = torque * ratio / wheelRadius * 0.9f * lockAmount / mass;
            float tractionNow = traction * Mathf.Lerp(0.6f, 1f, condition);
            Wheelspin = Mathf.Clamp01((Mathf.Abs(driveAccel) - tractionNow) / tractionNow);
            driveAccel = Mathf.Clamp(driveAccel, -tractionNow, tractionNow);
            // the friction circle (fifth playtest: "power slides don't slow down, it slides as if on ice"): tyres
            // busy holding the car sideways have less left to push it forward
            driveAccel *= Mathf.Lerp(1f, slideDrive, sideLoad);
            // zombies pressing on the front hold a slow car back (VEH007; PZ: a car that ploughs into a horde stops)
            if (zombiesAround && speed < 3f) driveAccel *= 1f - zombiesAround.CrowdDrag;
            // engine braking (lift off in gear), brakes, handbrake, air and rolling resistance all slow it
            float engineBrake = running && throttle < 0.05f && Gear != 0 && engage > 0.5f
                ? peakTorque * 0.16f * Mathf.Clamp01(Rpm / redline) * Mathf.Abs(ratio) / wheelRadius / mass : 0f;
            // a sliding car scrubs speed in proportion to how sideways it is (kinetic friction along the slide)
            float scrub = speed > 1.5f ? slideScrub * 9.81f * Mathf.Abs(Mathf.Sin(SlipAngle * Mathf.Deg2Rad)) * Mathf.Lerp(0.8f, 1f, condition) : 0f;
            float resist = (drag * speed * speed + rolling) / mass + brake * 9.5f + (handbrake ? 4.5f : 0f) + engineBrake + scrub;
            float newLong = Mathf.MoveTowards(vLong + driveAccel * dt, 0f, resist * dt);
            // weight transfer (research B6): the longitudinal acceleration, smoothed like a suspension settling,
            // moves grip between the axles
            float aLong = (Mathf.Abs(newLong) - Mathf.Abs(vLong)) / Mathf.Max(1e-4f, dt);
            aLongSmooth = Mathf.Lerp(aLongSmooth, aLong, 1f - Mathf.Exp(-8f * dt));
            LoadShift = Mathf.Clamp(-aLongSmooth / 9.81f, -0.7f, 1f) * weightTransfer;
            vel += f * (newLong - vLong);
            vLong = newLong;

            // ---- steering turns the car; the velocity follows only as far as the tyres grip
            float steerAngle = maxSteer * Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(speed / 30f)) * steer;
            lastSteerAngle = steerAngle;      // shown on the front wheels (Vehicle.Visuals.cs)
            lastHandbrake = handbrake;
            float rearGrip = handbrake ? 0.25f : Mathf.Lerp(1f, 0.4f, Wheelspin);
            if (Drifting && throttle > 0.4f) rearGrip = Mathf.Min(rearGrip, 0.55f);        // power holds the slide
            // braking or lifting mid-bend unloads the rear (it steps out); power loads it and the nose runs wide
            rearGrip = Mathf.Clamp(rearGrip * (1f - LoadShift), 0.15f, 1f);
            float frontGrip = Mathf.Clamp(1f + LoadShift * 0.6f, 0.75f, 1.1f);
            float target = vLong / wheelbase * Mathf.Tan(steerAngle * Mathf.Deg2Rad) * Mathf.Rad2Deg * Mathf.Min(1f, frontGrip + 0.1f);
            target *= 1f + 0.9f * (1f - rearGrip);                                          // a loose rear swings round
            target += steer * 45f * (1f - rearGrip) * Mathf.Clamp01(speed / 10f);
            yawRate = Mathf.MoveTowards(yawRate, target, 420f * dt);
            yaw += yawRate * dt;

            // ---- sideways: momentum carries on, the tyres pull it round up to their grip; a slide scrubs speed
            f = Forward;
            Vector3 r = Right;
            float lat = Vector3.Dot(vel, r), lon = Vector3.Dot(vel, f);
            float lateralGrip = grip * Mathf.Lerp(0.55f, 1f, condition) * (0.45f + 0.55f * rearGrip);
            float newLat = Mathf.MoveTowards(lat, 0f, lateralGrip * dt);
            // grip used this step: 1 when the tyres could not take out all the sideways speed (sliding)
            sideLoad = Mathf.Clamp01(Mathf.Abs(lat) / Mathf.Max(0.001f, lateralGrip * dt * 1.5f));
            sideLoad *= Mathf.Clamp01((Mathf.Abs(SlipAngle) - 4f) / 10f);      // ordinary cornering is not a slide
            vel = f * lon + r * newLat;
            SlipAngle = vel.magnitude > 2f ? Mathf.Atan2(newLat, Mathf.Abs(lon)) * Mathf.Rad2Deg : 0f;
            Speed = lon;
        }

        /// <summary>Torque fraction across the rev range: soft at idle, peak around 3600, falling off to the redline.</summary>
        float TorqueCurve(float rpm)
        {
            float x = (rpm - peakRpm) / (peakRpm - idleRpm);
            return Mathf.Clamp(1f - 0.45f * x * x, 0.35f, 1f);
        }

        void UpdateSkid()
        {
            float speed = vel.magnitude;
            float amount = Mathf.Clamp01((Mathf.Abs(SlipAngle) - 8f) / 22f) * Mathf.Clamp01(speed / 8f) + Wheelspin * 0.7f * Mathf.Clamp01(speed / 3f + 0.4f);
            if (amount > 0.02f && !skid)
            {
                skid = gameObject.AddComponent<AudioSource>();
                skid.loop = true; skid.playOnAwake = false; skid.spatialBlend = 0.5f; skid.dopplerLevel = 0f;
                skid.minDistance = 5f; skid.maxDistance = 70f; skid.rolloffMode = AudioRolloffMode.Linear;
                skid.clip = AudioFX.Ensure() ? AudioFX.I.Resolve("car_skid", out _) : null;
            }
            if (!skid || !skid.clip) return;
            if (amount > 0.02f && !skid.isPlaying) skid.Play();
            skid.volume = Mathf.Clamp01(amount) * 0.7f * (AudioFX.I ? AudioFX.I.masterVolume : 1f);
            skid.pitch = 0.85f + 0.3f * Mathf.Clamp01(speed / 25f);
            if (amount <= 0.02f && skid.isPlaying) skid.Stop();
            if (amount > 0.3f) NoiseSystem.Emit(transform.position, 30f);
        }
    }
}
