using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The driven car as a real body (rework 2, VEH006; eighth playtest: "rework the driving physics: heavy but
    /// realistic"). Research: the driving-feel and Unity vehicle-physics notes (2026-11-30).
    ///   - A dynamic Rigidbody of the car's real mass (E39 1.6 t, W212 1.72 t, Defender 1.85 t, Transit 2.3 t, Fiesta
    ///     1.08 t), its centre of mass low and set, its inertia set (yaw x1.2: slow to turn in, slow to straighten).
    ///   - Four spring-damper wheels: each probes the road with five rays along the lower arc of its tyre (kerbs roll up,
    ///     no pop), the spring is preloaded at ride height and soft (1.0-1.45 Hz, the research's band), bump and rebound are
    ///     damped apart (the body floats but settles), a progressive bump stop, anti-roll bars. Roll and dive are what
    ///     the body really does: about 6.5 degrees per g of roll, 3 degrees of dive at 1 g.
    ///   - Tyres: slip ratio and slip angle on a Magic-Formula-shaped curve with a sliding plateau at 78% of the peak
    ///     (a slide costs grip and is harder to hold), combined in a friction circle (power or brakes in a bend take
    ///     side grip away), load sensitivity (weight transfer costs total grip), gentle understeer (front grip x0.96).
    ///     Every tyre force is capped by what would cancel its slip in one step, so nothing jitters at a standstill.
    ///   - The drivetrain is the old one (engine curve, clutch, five gears, stall, limiter) turning real wheels: the
    ///     engine's revs follow the driven wheels, its inertia is felt through the gears, the wheels can spin and lock.
    ///   - Brakes with a 65% front bias and ABS on the modern cars; the handbrake locks the rear wheels: it slides.
    ///   - Steering limited by speed to what the front tyres can use (plus the counter-steer a slide needs).
    /// Parked cars stay kinematic and cost nothing; getting in wakes the body, getting out brakes it to rest and it
    /// sleeps again. Zombies and ragdolls never push the car (excluded layers; VehicleZombies keeps them out).
    /// </summary>
    public partial class Vehicle
    {
        [Header("Physics (rework 2, VEH006)")]
        [Tooltip("Drive as a dynamic Rigidbody on four spring-damper wheels (off: the old kinematic model)")]
        public bool physicsDrive = true;
        /// <summary>
        /// The switch for the physical car (master plan RC24: "behind a switch until its tests pass"). Off, every car
        /// drives on the old kinematic model with its old numbers; on (the default since its tests pass with it on), a
        /// car that is got into wakes as a live body with its class's handling (mass, gearing, engine).
        /// </summary>
        public static bool PhysicsCars = true;

        /// <summary>One car class's handling. Springs and dampers in Hz and damping ratio, so a change of mass keeps the feel.</summary>
        [System.Serializable]
        public class Handling
        {
            public string name = "saloon";
            public float mass = 1600f;
            [Tooltip("Centre of mass above the ground and ahead of mid-wheelbase (m)")] public float comHeight = 0.52f, comAhead = 0.03f;
            [Tooltip("Inertia over a box of the car's size: pitch, yaw, roll")] public Vector3 inertiaMul = new Vector3(1.1f, 1.2f, 1.1f);
            public float frontHz = 1.05f, rearHz = 1.2f;
            [Tooltip("Damping ratios: bump (compression) and rebound")] public float bumpZeta = 0.22f, reboundZeta = 0.36f;
            [Tooltip("Wheel travel from ride height (m)")] public float bumpTravel = 0.10f, droopTravel = 0.13f;
            [Tooltip("Anti-roll bars, N per m of travel difference")] public float arbFront = 8000f, arbRear = 0f;
            [Tooltip("Roll-centre heights: where the tyre forces act above the road (m)")] public float rcFront = 0.06f, rcRear = 0.12f;
            [Tooltip("Peak tyre friction on dry tarmac")] public float mu = 0.92f;
            [Tooltip("Front grip share (below 1: gentle understeer)")] public float frontGrip = 0.96f;
            public float latPeakDeg = 8.5f, longPeak = 0.1f;
            [Tooltip("Sliding grip as a share of the peak")] public float plateau = 0.78f;
            public float lockDeg = 35f;
            [Tooltip("Brake torque per wheel at full pedal (N m)")] public float brakeFront = 2500f, brakeRear = 1300f, handbrake = 1800f;
            public bool abs = true;
            [Tooltip("0 rear-wheel drive, 1 front, 2 all four")] public int drive;
            [Tooltip("Air drag, N per (m/s)^2 (0.5 rho Cd A)")] public float drag = 0.36f;
            [Tooltip("[0] reverse, then the forward gears")] public float[] gears = { 4.04f, 4.23f, 2.52f, 1.66f, 1.22f, 1.00f };
            public float finalDrive = 3.15f;
            public float peakTorque = 250f, peakRpm = 3500f, redline = 6500f, idleRpm = 750f;
            public float engineInertia = 0.25f;
            [Tooltip("A diesel's flat torque and low redline (also picks the diesel engine sounds)")] public bool diesel;
            [Tooltip("Rear tyres peak a degree later than the fronts (stability)")] public float rearPeakExtra = 1f;
            [Tooltip("Traction control: cuts the throttle above this driven-wheel slip (0 = off)")] public float tractionControl = 0.15f;
        }

        /// <summary>The handling of each car class (research section M and H11: values are the notes' proposals, tuned
        /// against the test protocol; real figures where the sources give them).</summary>
        public static Handling HandlingFor(string displayName, float massHint)
        {
            string n = displayName ?? "";
            var h = new Handling();
            if (n.Contains("525i"))               // the E39-type saloon (master plan VEH4-VEH10, "Heavy"): 2.8 l six, rear drive
            {
                h.name = "E39"; h.mass = 1600f; h.comHeight = 0.50f; h.comAhead = 0.04f;
                h.frontHz = 1.15f; h.rearHz = 1.25f; h.bumpZeta = 0.25f; h.reboundZeta = 0.40f; h.bumpTravel = 0.11f; h.droopTravel = 0.14f;
                // a front bar only (the Unity note's D5): the same roll, but the rear keeps its grip in a lane change
                h.arbFront = 6500f; h.arbRear = 0f; h.rcFront = 0.08f; h.rcRear = 0.12f;
                h.mu = 0.95f; h.frontGrip = 0.96f; h.latPeakDeg = 8f; h.rearPeakExtra = 3f; h.longPeak = 0.08f; h.plateau = 0.80f; h.lockDeg = 35f;
                h.brakeFront = 1650f; h.brakeRear = 1000f; h.handbrake = 2600f;     // past the tyres' limit: ABS holds ~0.85 g (X37)
                h.peakTorque = 290f; h.peakRpm = 3700f; h.redline = 6500f; h.idleRpm = 750f;
                h.gears = new[] { 4.04f, 4.23f, 2.52f, 1.66f, 1.22f, 1.00f }; h.finalDrive = 2.93f;
                h.drag = 0.36f;
            }
            else if (n.Contains("350 Executive")) // the W212-type (VEH5, VEH10): softer, heavier, a 400 N m diesel
            {
                h.name = "W212"; h.mass = 1720f; h.comHeight = 0.52f; h.comAhead = 0.08f;
                h.frontHz = 1.05f; h.rearHz = 1.15f; h.bumpZeta = 0.25f; h.reboundZeta = 0.40f; h.bumpTravel = 0.12f; h.droopTravel = 0.16f;
                h.arbFront = 5500f; h.arbRear = 0f; h.rcFront = 0.08f; h.rcRear = 0.12f;
                h.mu = 0.90f; h.frontGrip = 0.94f; h.latPeakDeg = 8f; h.longPeak = 0.08f; h.plateau = 0.80f; h.lockDeg = 34f;
                h.rearPeakExtra = 2f;
                h.brakeFront = 1700f; h.brakeRear = 1050f; h.handbrake = 2700f;
                h.peakTorque = 400f; h.peakRpm = 2100f; h.redline = 4600f; h.idleRpm = 700f; h.diesel = true;
                h.gears = new[] { 3.42f, 4.38f, 2.86f, 1.92f, 1.37f, 1.00f }; h.finalDrive = 2.65f;
                h.drag = 0.35f;
            }
            else if (n.Contains("Pippa"))         // a small hatchback: light, front drive, firmer
            {
                h.name = "Fiesta"; h.mass = 1080f; h.comHeight = 0.50f; h.comAhead = 0.18f; h.drive = 1;
                h.frontHz = 1.3f; h.rearHz = 1.45f; h.arbFront = 4500f; h.arbRear = 1200f; h.lockDeg = 36f; h.mu = 0.9f;
                h.inertiaMul = new Vector3(1.05f, 1.1f, 1.05f);
                h.peakTorque = 124f; h.peakRpm = 3500f; h.redline = 6300f; h.idleRpm = 800f;
                h.gears = new[] { 3.6f, 3.58f, 1.93f, 1.28f, 0.95f, 0.76f }; h.finalDrive = 4.06f;
                h.brakeFront = 1700f; h.brakeRear = 800f; h.handbrake = 1200f; h.abs = false; h.drag = 0.34f;
            }
            else if (n.Contains("Ranger"))        // a short 4x4: tall, soft, solid axles, all-wheel drive diesel
            {
                h.name = "Defender"; h.mass = 1850f; h.comHeight = 0.75f; h.comAhead = 0.05f; h.drive = 2;
                h.frontHz = 0.95f; h.rearHz = 1.05f; h.bumpTravel = 0.14f; h.droopTravel = 0.18f;
                h.arbFront = 6000f; h.arbRear = 3000f; h.rcFront = 0.25f; h.rcRear = 0.3f; h.mu = 0.85f; h.lockDeg = 36f;
                h.peakTorque = 300f; h.peakRpm = 1950f; h.redline = 4500f; h.idleRpm = 750f;
                h.gears = new[] { 3.53f, 3.69f, 2.13f, 1.40f, 1.00f, 0.77f }; h.finalDrive = 4.29f;
                h.brakeFront = 2600f; h.brakeRear = 1500f; h.handbrake = 2000f; h.abs = false; h.drag = 0.55f;
            }
            else if (n.Contains("Courier"))       // a long-wheelbase van: heavy, tall, rear drive diesel
            {
                h.name = "Transit"; h.mass = 2300f; h.comHeight = 0.80f; h.comAhead = 0.2f;
                h.frontHz = 1.15f; h.rearHz = 1.3f; h.arbFront = 9000f; h.arbRear = 2000f; h.rcFront = 0.1f; h.rcRear = 0.2f; h.mu = 0.88f; h.lockDeg = 38f;
                h.peakTorque = 375f; h.peakRpm = 2000f; h.redline = 4500f; h.idleRpm = 750f;
                h.gears = new[] { 3.68f, 4.71f, 2.55f, 1.49f, 1.00f, 0.77f }; h.finalDrive = 3.73f;
                h.brakeFront = 3400f; h.brakeRear = 2000f; h.handbrake = 2400f; h.drag = 0.6f;
            }
            else { h.name = "generic"; h.mass = Mathf.Max(1100f, massHint); }
            return h;
        }

        /// <summary>One wheel of the physical car.</summary>
        public class Wheel
        {
            public Transform pivot;
            public Vector3 restLocal;          // the wheel centre at ride height, car space
            public Quaternion restRot;
            public bool front, left, driven;
            public float radius;
            public float k, cBump, cRebound, staticLoad;
            public float compression, lastCompression;   // m from ride height, + into the arch
            public bool grounded;
            public Vector3 contact, normal;
            public float load;                 // N on the road
            public float omega;                // rad/s
            public float steer;                // degrees
            public float spin;                 // degrees shown
            public float alpha;                // the relaxed slip angle (rad)
            /// <summary>Slip ratio (+ spinning, - locking) and slip angle (degrees), for the audio stream and the HUD.</summary>
            public float slipRatio, slipAngle;
            public Collider surface;
        }

        public Handling handling;
        public Wheel[] Wheels => wheels;
        Wheel[] wheels;
        bool physicsActive, settling;
        float settleQuiet, settleFor;
        float pThrottle, pBrake;
        bool pHandbrake, pClutch, pPower, pAuto;
        float lastMaxSpin, lastAutoShift = -9f, tcGain = 1f;
        float track = 1.5f, axleFront, axleRear;
        Vector3 lastVel, accelLocal;
        readonly RaycastHit[] probeHits = new RaycastHit[8];
        const float G = 9.81f;
        static readonly float[] ProbeAngles = { -40f, -20f, 0f, 20f, 40f };

        /// <summary>The car's acceleration in its own space (m/s^2), smoothed: the cockpit head and tests read it.</summary>
        public Vector3 AccelLocal => accelLocal;
        /// <summary>The car body is a live physics body now (driven, or braking to rest after the driver got out).</summary>
        public bool PhysicsLive => physicsActive;

        bool handlingApplied;

        /// <summary>The drivetrain's numbers from the handling (rework 2: real masses and gearing), the first time the
        /// car wakes as a live body. The old model keeps the prefab's own numbers.</summary>
        void ApplyHandling()
        {
            if (handlingApplied) return;
            handlingApplied = true;
            mass = handling.mass;
            peakTorque = handling.peakTorque; peakRpm = handling.peakRpm; redline = handling.redline; idleRpm = handling.idleRpm;
            if (handling.diesel) diesel = true;
            gearRatios = handling.gears; finalDrive = handling.finalDrive;
        }

        void InitPhysics()
        {
            handling = HandlingFor(displayName, mass);
            var pivots = new[] { wheelFL, wheelFR, wheelRL, wheelRR };
            wheels = new Wheel[4];
            for (int i = 0; i < 4; i++)
            {
                var w = new Wheel { pivot = pivots[i], front = i < 2, left = i % 2 == 0, radius = Mathf.Max(0.2f, wheelRadius) };
                w.restLocal = pivots[i] ? pivots[i].localPosition
                    : new Vector3((w.left ? -1f : 1f) * halfExtents.x * 0.8f, wheelRadius, (w.front ? 1f : -1f) * wheelbase * 0.5f);
                w.restRot = pivots[i] ? pivots[i].localRotation : Quaternion.identity;
                w.driven = handling.drive == 2 || (handling.drive == 0 ? !w.front : w.front);
                wheels[i] = w;
            }
            axleFront = (wheels[0].restLocal.z + wheels[1].restLocal.z) * 0.5f;
            axleRear = (wheels[2].restLocal.z + wheels[3].restLocal.z) * 0.5f;
            track = Mathf.Abs(wheels[1].restLocal.x - wheels[0].restLocal.x);
        }

        /// <summary>Getting in: the parked (kinematic) car becomes a live body on its springs, at rest.</summary>
        void WakePhysics()
        {
            if (!physicsDrive || !PhysicsCars || wheels == null) return;
            ApplyHandling();
            var h = handling;
            float L = Mathf.Max(1.5f, axleFront - axleRear);
            float mid = (axleFront + axleRear) * 0.5f;
            float comZ = mid + h.comAhead;
            body.isKinematic = false;
            body.useGravity = true;
            body.mass = h.mass;
            body.linearDamping = 0f; body.angularDamping = 0.05f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.maxDepenetrationVelocity = 3f;
            body.maxAngularVelocity = 7f;
            // the layers the live body ignores while driven (the driver rides inside it); remembered so getting out and
            // parking put back exactly what the parked car had (rework 3, VEH008: they were never put back, and a car
            // you had driven let the player walk through it for the rest of the game)
            if (!parkedLayersKept) { parkedExclude = body.excludeLayers; parkedLayersKept = true; }
            body.excludeLayers = DrivenExclude;
            body.centerOfMass = new Vector3(0f, h.comHeight, comZ);
            // a box of the car's size (PhysX's cuboid), scaled per axis
            float W = halfExtents.x * 2f, H = halfExtents.y * 2f, Lc = halfExtents.z * 2f, m = h.mass;
            body.inertiaTensor = new Vector3((H * H + Lc * Lc) * m / 12f * h.inertiaMul.x, (W * W + Lc * Lc) * m / 12f * h.inertiaMul.y, (W * W + H * H) * m / 12f * h.inertiaMul.z);
            body.inertiaTensorRotation = Quaternion.identity;
            Rpm = EngineDead || fuel <= 0f ? 0f : idleRpm;
            // springs from the static load on each corner: preloaded so ride height is the rest position
            float frontShare = Mathf.Clamp01((comZ - axleRear) / L);
            foreach (var w in wheels)
            {
                float corner = h.mass * (w.front ? frontShare : 1f - frontShare) * 0.5f;
                float sprung = Mathf.Max(80f, corner - 40f);
                float hz = w.front ? h.frontHz : h.rearHz;
                float omegaN = 2f * Mathf.PI * hz;
                w.k = sprung * omegaN * omegaN;
                w.cBump = h.bumpZeta * 2f * Mathf.Sqrt(w.k * sprung);
                w.cRebound = h.reboundZeta * 2f * Mathf.Sqrt(w.k * sprung);
                w.staticLoad = corner * G;
                w.omega = 0f; w.alpha = 0f; w.compression = w.lastCompression = 0f;
                w.slipRatio = w.slipAngle = 0f;
            }
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            lastVel = Vector3.zero; accelLocal = Vector3.zero;
            physicsActive = true;
            settling = false;
        }

        /// <summary>Layers the live body ignores while someone drives it: zombies and ragdolls (separated one way by
        /// VehicleZombies), the driver riding inside it, triggers and interactables.</summary>
        static LayerMask DrivenExclude => (1 << Layers.Zombie) | (1 << Layers.Ragdoll) | (1 << Layers.Player) | (1 << Layers.IgnoreRaycast) | (1 << Layers.Interactable);
        LayerMask parkedExclude;
        bool parkedLayersKept;
        /// <summary>The layers the car's body ignores now (tests).</summary>
        public LayerMask BodyExcludes => body ? body.excludeLayers : (LayerMask)0;

        /// <summary>The driver got out: brake to rest, then sleep as a kinematic body again. The player is solid to the
        /// body again at once (they step out beside a car that may still roll and rock on its springs for a second or
        /// more); zombies and ragdolls stay excluded until it sleeps.</summary>
        void SettlePhysics()
        {
            if (!physicsActive) return;
            body.excludeLayers = DrivenExclude & ~(1 << Layers.Player);
            settling = true;
            settleQuiet = 0f; settleFor = 0f;
        }

        void SleepPhysics()
        {
            physicsActive = false;
            settling = false;
            if (parkedLayersKept) body.excludeLayers = parkedExclude;
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            body.useGravity = false;
            if (wheels != null) foreach (var w in wheels) { w.omega = 0f; w.slipRatio = w.slipAngle = 0f; }
            vel = Vector3.zero; Speed = 0f; SlipAngle = 0f; Wheelspin = 0f;
            yaw = transform.eulerAngles.y;
        }

        void FixedUpdate()
        {
            if (!physicsActive) return;
            float dt = Time.fixedDeltaTime;
            if (settling)
            {
                settleFor += dt;
                bool still = body.linearVelocity.magnitude < 0.08f && body.angularVelocity.magnitude < 0.05f;
                settleQuiet = still ? settleQuiet + dt : 0f;
                if (settleQuiet > 0.4f || settleFor > 6f) { SleepPhysics(); return; }
            }
            PhysicsStep(dt);
        }

        /// <summary>One physics step of the live car.</summary>
        void PhysicsStep(float dt)
        {
            var h = handling;
            var t = transform;
            Vector3 up = t.up, fwd = t.forward, right = t.right;
            float throttle = pThrottle, brake = pBrake;
            bool handbrake = pHandbrake, clutchHeld = pClutch, power = pPower;
            if (settling) { throttle = 0f; brake = 1f; handbrake = true; clutchHeld = true; power = false; }

            // ---- the gearbox and clutch (as before)
            Vector3 v = body.linearVelocity;
            vel = v;
            float vLong = Vector3.Dot(v, fwd);
            bool automatic = pAuto;          // as Update had it this frame (the dev throttle switches it on for a frame)
            int gearBefore = Gear;
            if (automatic)
            {
                AutoBox(ref throttle, ref brake);
                clutchHeld = false;
                // the automatic shifts at least 1 s apart, and never up while a driven wheel spins (VEH10) unless the
                // engine is at its limiter (else a spinning first gear could never leave it)
                if (Gear >= 1 && gearBefore >= 1 && Gear != gearBefore
                    && (Time.time - lastAutoShift < 1f || (Gear > gearBefore && lastMaxSpin > 0.1f && Rpm < redline - 150f))) Gear = gearBefore;
                if (Gear != gearBefore) lastAutoShift = Time.time;
            }
            if (Gear != gearBefore && Gear != 0) shiftCutUntil = Time.time + (automatic ? 0.25f : shiftCut);
            // the pedal itself moves in Update with the driver's foot; settling (nobody in the car) holds it down here
            if (settling) ClutchPedal = 1f;

            // ---- suspension: probe, spring, damper, bump stop
            for (int i = 0; i < 4; i++) Probe(wheels[i], dt);
            // anti-roll bars: the more compressed side is held up, the other pulled down
            float arbF = (wheels[0].compression - wheels[1].compression) * h.arbFront;
            float arbR = (wheels[2].compression - wheels[3].compression) * h.arbRear;
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                if (!w.grounded) { w.load = 0f; continue; }
                float x = w.compression;
                float vComp = (x - w.lastCompression) / dt;
                float spring = w.staticLoad + w.k * x;
                float stopAt = h.bumpTravel - 0.03f;
                if (x > stopAt) spring += w.k * 6f * (x - stopAt) * (1f + (x - stopAt) / 0.03f);
                float damper = vComp * (vComp > 0f ? w.cBump : w.cRebound);
                float bar = i == 0 ? arbF : i == 1 ? -arbF : i == 2 ? arbR : -arbR;
                float f = Mathf.Max(0f, spring + damper + bar);
                w.load = f;
                body.AddForceAtPosition(up * f, t.TransformPoint(w.restLocal));
            }

            // ---- steering: limited by speed to what the front tyres can use; counter-steer may go further
            float speed = v.magnitude;
            float L = Mathf.Max(1.5f, axleFront - axleRear);
            float latPeak = h.latPeakDeg;
            float limit = Mathf.Min(h.lockDeg, Mathf.Atan(L * 0.95f * G / Mathf.Max(1f, vLong * vLong)) * Mathf.Rad2Deg + latPeak * 0.75f);
            float beta = speed > 3f ? Mathf.Atan2(Vector3.Dot(v, right), Mathf.Abs(vLong)) * Mathf.Rad2Deg : 0f;
            if (Mathf.Abs(beta) > 3f && Mathf.Sign(steer) == Mathf.Sign(beta)) limit = Mathf.Min(h.lockDeg, Mathf.Max(limit, Mathf.Abs(beta) + limit));
            float delta = steer * limit;
            lastSteerAngle = delta;
            lastHandbrake = handbrake;
            // Ackermann, 70%: the inside wheel turns more
            float dIn = delta, dOut = delta;
            if (Mathf.Abs(delta) > 0.1f)
            {
                float R = L / Mathf.Tan(Mathf.Abs(delta) * Mathf.Deg2Rad);
                float inner = Mathf.Atan(L / Mathf.Max(0.5f, R - track * 0.5f)) * Mathf.Rad2Deg, outer = Mathf.Atan(L / (R + track * 0.5f)) * Mathf.Rad2Deg;
                dIn = Mathf.Sign(delta) * Mathf.Lerp(Mathf.Abs(delta), inner, 0.7f);
                dOut = Mathf.Sign(delta) * Mathf.Lerp(Mathf.Abs(delta), outer, 0.7f);
            }
            // turning right (delta > 0) the right wheel is inside
            wheels[0].steer = delta > 0f ? dOut : dIn;
            wheels[1].steer = delta > 0f ? dIn : dOut;
            wheels[2].steer = wheels[3].steer = 0f;

            // ---- the engine, through the clutch and gears to the driven wheels
            bool running = power && !Stalled;
            float engage = 1f - ClutchPedal;
            float ratio = Gear == 0 ? 0f : (Gear < 0 ? -gearRatios[0] : gearRatios[Mathf.Clamp(Gear, 1, gearRatios.Length - 1)]) * finalDrive;
            int nDriven = 0; float wDriven = 0f;
            foreach (var w in wheels) if (w.driven) { nDriven++; wDriven += w.omega; }
            wDriven /= Mathf.Max(1, nDriven);
            float coupled = Mathf.Abs(wDriven * ratio) * 60f / (2f * Mathf.PI);
            float pullAway = 1100f + throttle * 1300f;
            float slip = 0f;
            if (!running) Rpm = Mathf.MoveTowards(Rpm, Gear != 0 && engage > 0.5f ? coupled : 0f, 4000f * dt);
            else if (Gear == 0 || engage < 0.15f)
            {
                Rpm = Mathf.MoveTowards(Rpm, Mathf.Lerp(idleRpm, redline, throttle), 4500f * dt);
                slip = 1f;
            }
            else if ((throttle > 0.05f || automatic) && coupled < pullAway && (automatic || Gear == 1 || Gear == -1))
            {
                // pulling away the clutch slips so it doesn't stall (the arcade part; an automatic's converter always does)
                Rpm = Mathf.MoveTowards(Rpm, automatic && throttle < 0.05f ? idleRpm : pullAway, 6000f * dt);
                slip = 1f - Mathf.Clamp01(coupled / Mathf.Max(1f, pullAway));
            }
            else
            {
                Rpm = Mathf.MoveTowards(Rpm, coupled, 20000f * dt);
                if (!automatic && engage > 0.85f && coupled < 480f && throttle < 0.05f) { Stall(); running = false; }
            }
            if (running && (Gear == 0 || engage < 0.5f) && Rpm < idleRpm) Rpm = Mathf.MoveTowards(Rpm, idleRpm, 4000f * dt);
            bool limiting = Time.time - limiterAt < 0.075f;
            if (running && throttle > 0.5f && Rpm > redline - 40f && !limiting) { Rpm -= 450f; limiterAt = Time.time; limiting = true; }
            float engineTorque = running && Rpm < redline && !limiting && !Shifting ? peakTorque * TorqueCurve(Rpm) * throttle : 0f;
            if (automatic && Shifting) engineTorque = running ? peakTorque * TorqueCurve(Rpm) * throttle * 0.3f : 0f;   // the automatic cuts to 30%
            if (zombiesAround && speed < 3f) engineTorque *= 1f - zombiesAround.CrowdDrag;
            // traction control (on by default, VEH10): the throttle eases back while a driven wheel spins past the
            // limit and comes back as it grips (a gain that falls 3 per second and recovers 1.5, never below 20%)
            if (h.tractionControl > 0f)
            {
                tcGain = lastMaxSpin > h.tractionControl ? Mathf.Max(0.35f, tcGain - 6f * dt) : Mathf.Min(1f, tcGain + 3f * dt);
                engineTorque *= tcGain;
            }
            // the handbrake takes the drive off the wheels (the clutch or converter slips), so the rear can lock
            // a slipping manual clutch passes about half the torque; an automatic's converter passes all of it
            // (a front-drive car keeps its drive: the handbrake holds the rear, and power pulls the nose round)
            float lockAmount = Gear == 0 || (handbrake && h.drive != 1) ? 0f : engage * (automatic ? 1f : 1f - 0.5f * slip);
            // engine friction when lifting in gear (15 + 0.008 rpm N m)
            float engineBrake = running && throttle < 0.05f && Gear != 0 && engage > 0.5f && Rpm > idleRpm * 1.2f ? 15f + 0.008f * Rpm : 0f;
            float driveTotal = (engineTorque * ratio * 0.9f - Mathf.Sign(wDriven) * engineBrake * Mathf.Abs(ratio)) * lockAmount;
            float driveEach = nDriven > 0 ? driveTotal / nDriven : 0f;
            float inertiaDriven = 1.1f + lockAmount * (1f - slip) * h.engineInertia * ratio * ratio / Mathf.Max(1, nDriven);

            // ---- tyres
            float condGrip = Mathf.Lerp(0.75f, 1f, condition);
            float C = 2f - 2f / Mathf.PI * Mathf.Asin(Mathf.Clamp(h.plateau, 0.3f, 0.98f));
            float B = Mathf.Tan(Mathf.PI / (2f * C));
            float maxSpin = 0f;
            bool stick = speed < 0.4f && (brake > 0.1f || handbrake);
            // at rest the braked wheels hold the whole car (the handbrake alone: the two rear wheels take it all)
            int nBraked = 0;
            for (int i = 0; i < 4; i++)
                if (wheels[i].grounded && wheels[i].load > 1f && (brake > 0.1f || (handbrake && !wheels[i].front))) nBraked++;
            float holdShare = nBraked > 0 ? 4f / nBraked : 0f;
            const int Sub = 8;
            float hs = dt / Sub;
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                float I = w.driven ? inertiaDriven : 1.1f;
                float driveT = w.driven ? driveEach : 0f;
                float brakeT = brake * (w.front ? h.brakeFront : h.brakeRear) + (handbrake && !w.front ? h.handbrake : 0f);
                if (!w.grounded || w.load <= 1f)
                {
                    // in the air: the wheel spins up or stops by itself
                    w.omega += driveT / I * dt;
                    float db = (brakeT + 5f) / I * dt;
                    w.omega = Mathf.Abs(w.omega) <= db ? 0f : w.omega - Mathf.Sign(w.omega) * db;
                    w.slipRatio = 0f; w.slipAngle = 0f;
                    continue;
                }
                Vector3 n = w.normal;
                Vector3 wf = Quaternion.AngleAxis(w.steer, up) * fwd;
                wf = (wf - n * Vector3.Dot(wf, n)).normalized;
                Vector3 ws = Vector3.Cross(n, wf).normalized;
                Vector3 pv = body.GetPointVelocity(w.contact);
                float vx = Vector3.Dot(pv, wf), vy = Vector3.Dot(pv, ws);
                // slip angle, relaxed over a short length of road (it springs back after a slide)
                float aTarget = Mathf.Atan2(vy, Mathf.Max(Mathf.Abs(vx), 3f));
                w.alpha += (aTarget - w.alpha) * Mathf.Min(1f, (Mathf.Abs(vx) + 0.5f) * dt / 0.2f);
                float alphaPeak = (h.latPeakDeg + (w.front ? 0f : h.rearPeakExtra)) * Mathf.Deg2Rad;
                float an = w.alpha / alphaPeak;
                float fz = w.load;
                float mShare = fz / G;
                float loadFactor = Mathf.Clamp(1f - 0.10f * (fz / Mathf.Max(1f, w.staticLoad) - 1f), 0.75f, 1.1f);
                float mu = h.mu * (w.front ? h.frontGrip : 1f) * condGrip * loadFactor;
                float r = w.radius;
                float fxSum = 0f, vxl = vx, sNow = 0f;
                bool absOn = h.abs && brake > 0.05f && Mathf.Abs(vx) > 1.4f;
                // a braked wheel at rest holds like static friction (research: stiction): in one step it takes up its
                // share of the car's leftover speed and of the slope. The sub-stepped curve below only took a fifth of
                // the speed a step (the wheel's own inertia soaks up the rest), so a stopped car crept ~1 cm/s
                bool holding = stick && brakeT > 0f;
                if (holding)
                {
                    w.omega = 0f;
                    fxSum = Mathf.Clamp(-(vx / dt + Vector3.Dot(Physics.gravity, wf)) * mShare * holdShare, -mu * fz, mu * fz) * Sub;
                }
                for (int k = 0; k < Sub && !holding; k++)
                {
                    float sr = (w.omega * r - vxl) / Mathf.Max(Mathf.Abs(vxl), 1.5f);
                    float sn = sr / h.longPeak;
                    float rho = Mathf.Sqrt(sn * sn + an * an);
                    float muRho = rho > 1e-4f ? Mathf.Sin(C * Mathf.Atan(B * rho)) : 0f;
                    float fxCurve = rho > 1e-4f ? mu * muRho * fz * sn / rho : 0f;
                    float fxCancel = (w.omega * r - vxl) / (r * r * hs / I + hs / mShare);
                    float fx = Mathf.Abs(fxCancel) < Mathf.Abs(fxCurve) ? fxCancel : fxCurve;
                    float bt = brakeT;
                    // ABS holds the slip near the tyre's peak: it eases the pressure from a quarter past the tyre's peak
                    // slip (10% on a 0.08 tyre) and nearly lets go 7 points later. It used to ease from a fixed 8%,
                    // exactly the saloons' peak, so they braked just under their grip (100-0 km/h 47.4-48.5 m; integration
                    // 2026-12-01, master plan X37: 45-48 m).
                    float absFrom = h.longPeak * 1.25f;
                    if (absOn && sr < -absFrom) bt *= Mathf.Clamp01(1f - (-sr - absFrom) / 0.07f);
                    w.omega += (driveT - fx * r) * hs / I;
                    float db = (bt + 0.012f * fz * r) * hs / I;     // brake and rolling resistance oppose the spin
                    w.omega = Mathf.Abs(w.omega) <= db ? 0f : w.omega - Mathf.Sign(w.omega) * db;
                    vxl += fx * hs / mShare;
                    fxSum += fx;
                    sNow = sr;
                }
                float fxAvg = fxSum / Sub;
                // side force from the same curve, its share of the friction circle; never more than cancels the slide
                float snF = sNow / h.longPeak;
                float rhoF = Mathf.Sqrt(snF * snF + an * an);
                float muF = rhoF > 1e-4f ? Mathf.Sin(C * Mathf.Atan(B * rhoF)) : 0f;
                float fyCurve = rhoF > 1e-4f ? -mu * muF * fz * an / rhoF : 0f;
                float fyCancel = -vy * mShare / dt;
                float fy = Mathf.Abs(fyCancel) < Mathf.Abs(fyCurve) ? fyCancel : fyCurve;
                // at rest with the brakes on the tyre holds like static friction (research: stiction), so a parked car
                // being beaten on, or on a slope, does not creep (the slope's pull included, else it crept a little a step)
                if (stick) fy = Mathf.Clamp(-(vy / dt + Vector3.Dot(Physics.gravity, ws)) * mShare, -mu * fz, mu * fz);
                // arcade handbrake (rework 2, the owner's heavy-but-realistic feel): the rear tyres lose most of their side grip
                // while it is held, locked or not, so the tail comes round even when the rear wheels still turn
                if (handbrake && !w.front && !stick) fy *= 0.45f;
                Vector3 at = w.contact + up * (w.front ? h.rcFront : h.rcRear);
                body.AddForceAtPosition(wf * fxAvg + ws * fy, at);
                w.slipRatio = sNow;
                w.slipAngle = w.alpha * Mathf.Rad2Deg;
                if (w.driven) maxSpin = Mathf.Max(maxSpin, sNow);
            }
            // arcade handbrake turn (rework 2: the owner's heavy-but-realistic feel). With the handbrake held and the wheel turned,
            // going forward, the tail is helped round: up to 3 rad/s^2 toward a yaw rate of 1.8 rad/s at full lock, from
            // a walking pace, fading to half above 60 km/h. The tyres alone gave a 23 km/h handbrake turn 6 degrees of
            // slip in a second (a real car does about that; the game's handbrake turn is the arcade part)
            int onGround = 0;
            for (int i = 0; i < 4; i++) if (wheels[i].grounded) onGround++;
            if (handbrake && !settling && Mathf.Abs(steer) > 0.05f && onGround >= 3 && vLong > 2f)
            {
                float yawNow = Vector3.Dot(body.angularVelocity, up);
                float want = steer * 1.8f * Mathf.Clamp01((vLong - 2f) / 3f) * Mathf.Lerp(1f, 0.5f, (vLong - 16f) / 14f);
                float gap = want - yawNow;
                if (gap * steer > 0f) body.AddTorque(up * Mathf.Clamp(gap * 5f, -3f, 3f), ForceMode.Acceleration);
            }
            // air
            body.AddForce(-h.drag * speed * v);

            // ---- what the rest of the game reads
            lastMaxSpin = maxSpin;
            Wheelspin = Mathf.Clamp01((maxSpin - 0.15f) / 0.5f);
            v = body.linearVelocity;
            vel = v;
            vLong = Vector3.Dot(v, fwd);
            Speed = vLong;
            float vLat = Vector3.Dot(v, right);
            SlipAngle = v.magnitude > 2f ? Mathf.Atan2(vLat, Mathf.Abs(vLong)) * Mathf.Rad2Deg : 0f;
            Vector3 a = (v - lastVel) / dt;
            lastVel = v;
            accelLocal = Vector3.Lerp(accelLocal, t.InverseTransformDirection(a), 1f - Mathf.Exp(-12f * dt));
            LoadShift = Mathf.Clamp(-accelLocal.z / G, -0.7f, 1f);
            yawRate = body.angularVelocity.y * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Where the road is under a wheel: five rays along the lower arc of the tyre (-40 to 40 degrees about the
        /// axle), from the top of its travel; the wheel sits as low as the first thing its circle touches allows.
        /// </summary>
        void Probe(Wheel w, float dt)
        {
            var h = handling;
            var t = transform;
            Vector3 down = -t.up, axle = t.right;
            Vector3 top = t.TransformPoint(w.restLocal + Vector3.up * h.bumpTravel);
            float travel = h.bumpTravel + h.droopTravel;
            float r = w.radius;
            float best = travel;
            Vector3 contact = top + down * (travel + r), normal = t.up;
            Collider surf = null;
            foreach (float ang in ProbeAngles)
            {
                float c = Mathf.Cos(ang * Mathf.Deg2Rad), s = Mathf.Sin(ang * Mathf.Deg2Rad);
                Vector3 dir = Quaternion.AngleAxis(ang, axle) * down;
                float len = (travel + r) / c + 0.05f;
                int n = Physics.RaycastNonAlloc(top, dir, probeHits, len, Layers.WorldMask, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    var hit = probeHits[k];
                    if (!hit.collider || IsOwn(hit.collider) || hit.distance <= 0f) continue;
                    if (Vector3.Dot(hit.normal, t.up) < 0.3f) continue;           // a wall, not road
                    float side = hit.distance * s;
                    if (Mathf.Abs(side) >= r) continue;
                    float drop = hit.distance * c - Mathf.Sqrt(r * r - side * side);
                    if (drop < best) { best = drop; contact = hit.point; normal = hit.normal; surf = hit.collider; }
                }
            }
            w.lastCompression = w.compression;
            w.grounded = best < travel;
            w.compression = w.grounded ? h.bumpTravel - best : -h.droopTravel;
            if (!w.grounded) w.lastCompression = w.compression;
            w.contact = contact;
            w.normal = normal;
            w.surface = surf;
        }

        /// <summary>The wheels as the physics has them: each at its spring's travel, steered, turning at its own speed.</summary>
        void UpdatePhysicsVisuals(float dt)
        {
            if (wheels == null) return;
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                if (!w.pivot) continue;
                w.spin = Mathf.Repeat(w.spin + w.omega * Mathf.Rad2Deg * dt, 360f);
                float x = Mathf.Clamp(w.compression, -handling.droopTravel, handling.bumpTravel + 0.02f);
                w.pivot.localPosition = w.restLocal + Vector3.up * x;
                w.pivot.localRotation = w.restRot * Quaternion.Euler(0f, w.steer, 0f) * Quaternion.Euler(w.spin, 0f, 0f);
            }
            spinFront = wheels[0].spin;
            steerShown = (wheels[0].steer + wheels[1].steer) * 0.5f;
            // the body's own lean on its springs, for the HUD and tests: from the four wheels' travel (front against
            // rear: pitch, + nose down; left against right: roll, + left side down). The road's contact normals would
            // read a kerb edge as a tilted road (the first run measured a 10 degree "dive" at a kerb).
            float L = Mathf.Max(1.5f, axleFront - axleRear);
            float xf = (wheels[0].compression + wheels[1].compression) * 0.5f, xr = (wheels[2].compression + wheels[3].compression) * 0.5f;
            float xl = (wheels[0].compression + wheels[2].compression) * 0.5f, xrt = (wheels[1].compression + wheels[3].compression) * 0.5f;
            lean = new Vector2(Mathf.Atan2(xf - xr, L) * Mathf.Rad2Deg, Mathf.Atan2(xl - xrt, Mathf.Max(1f, track)) * Mathf.Rad2Deg);
            heave = -(xf + xr) * 0.5f;
        }

        /// <summary>A hit on the world (the live body's collider): trauma, damage and sounds by the speed lost.</summary>
        void OnCollisionEnter(Collision c)
        {
            if (!physicsActive || c == null || c.collider == null) return;
            if (c.collider.gameObject.layer == Layers.Zombie || c.collider.gameObject.layer == Layers.Ragdoll) return;
            float impact = c.impulse.magnitude / Mathf.Max(1f, body.mass);      // m/s of speed lost
            if (impact < 1.2f) return;
            Vector3 at = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            Vector3 dir = (at - transform.position); dir.y = 0f; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.forward;
            Crash(impact, at, dir, c.collider);
        }

        /// <summary>A crash (rework 2: from the physics' own impulse; the same tiers as the old swept box).</summary>
        void Crash(float impact, Vector3 at, Vector3 dir, Collider other)
        {
            if (impact > 1.2f && other)
            {
                var otherLights = other.GetComponentInParent<VehicleLights>();
                if (otherLights && otherLights != lights) otherLights.TriggerAlarm();
            }
            if (impact > 1.5f) { AddTrauma(Mathf.Clamp01(impact * 0.06f)); NoteImpact(at, impact / 12f, ImpactKind.Crash); }
            if (impact <= 3.5f) return;
            bool frontal = Vector3.Dot(dir, transform.forward) > 0.5f;
            if (damage && impact > 8f) damage.AddCrack();
            if (lights && frontal && impact > 6.5f) lights.BreakHeadlight();
            AudioFX.Play(impact > 8f ? "car_impact_heavy" : "car_impact_medium", at, Mathf.Clamp01(impact / 10f), 1f, -1f, 80f);
            NoiseSystem.Emit(at, 60f);
            condition = Mathf.Max(0f, condition - impact * 0.005f);
            if (driver) driver.Punch(Random.Range(-6f, 6f));
            if (impact > 9f && Driven == this && GameManager.I && GameManager.I.Stats) GameManager.I.Stats.TakeDamage((impact - 9f) * 4f, at, 0.1f);
            if (condition <= 0f) Die();
        }

        /// <summary>Scales the live car's speed (a body struck, the engine dying), or the old model's velocity.</summary>
        void ScaleVelocity(float k)
        {
            if (physicsActive)
            {
                Vector3 v = body.linearVelocity;
                Vector3 vertical = Vector3.Project(v, transform.up);
                body.linearVelocity = vertical + (v - vertical) * k;
                vel = body.linearVelocity;
            }
            else vel *= k;
        }
    }
}
