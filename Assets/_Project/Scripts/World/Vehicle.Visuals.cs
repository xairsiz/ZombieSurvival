using UnityEngine;

namespace ZS
{
    /// <summary>
    /// What the car shows while it drives (VEH002; playtest 2026-11-29: "the car's wheels don't turn while the car is
    /// running"; research action C1, the fake chassis): the wheels roll with the road speed, the front ones steer, the
    /// handbrake locks the rear, wheelspin spins the rear, and the body pitches under braking and acceleration and rolls
    /// in bends on an under-damped spring. Physics is untouched: this is presentation only, and a parked car never runs
    /// it (Update returns before it for any car nobody drives).
    /// The importer (CarImporter) sets the pivots: each wheel pivot sits at the wheel centre with the car's axes
    /// (local X = the axle), and the body pivot sits on the ground under the middle of the car with the body meshes
    /// under it and the wheels outside it.
    /// </summary>
    public partial class Vehicle
    {
        [Header("Visuals (set by the car importer)")]
        [Tooltip("Leans with the suspension; the wheels are not under it")] public Transform bodyPivot;
        public Transform wheelFL, wheelFR, wheelRL, wheelRR;
        [Tooltip("Radius of the visible wheels in metres")] public float wheelVisualRadius = 0.31f;
        [Tooltip("Degrees of nose dive per m/s^2 of braking")] public float pitchPerAccel = 0.32f;
        [Tooltip("Degrees of body roll per m/s^2 of cornering")] public float rollPerAccel = 0.42f;
        public float maxPitch = 3.5f, maxRoll = 4.5f;

        float spinFront, spinRear, steerShown, lastSteerAngle;
        bool lastHandbrake;
        Vector2 lean, leanVel;                      // x = pitch, y = roll, in degrees
        float lastVLong;
        Quaternion pivotRest = Quaternion.identity;
        bool visualsReady;

        /// <summary>Degrees the front wheels show, for tests.</summary>
        public float WheelSteerShown => steerShown;
        /// <summary>Degrees the front wheels have rolled through (wraps at 360), for tests.</summary>
        public float WheelSpinShown => spinFront;
        public Vector2 BodyLean => lean;

        void InitVisuals()
        {
            if (bodyPivot) pivotRest = bodyPivot.localRotation;
            visualsReady = wheelFL || wheelFR || wheelRL || wheelRR || bodyPivot;
        }

        void UpdateVisuals(float dt)
        {
            if (!visualsReady || dt <= 0f) return;
            Vector3 f = Forward;
            float vLong = Vector3.Dot(vel, f);
            float r = Mathf.Max(0.05f, wheelVisualRadius);

            // ---- wheels: roll with the road; wheelspin turns the rear faster; the handbrake locks it
            float roll = vLong / r * Mathf.Rad2Deg * dt;
            spinFront = Mathf.Repeat(spinFront + roll, 360f);
            if (!(lastHandbrake && Mathf.Abs(vLong) > 0.3f))
            {
                float spinDir = Gear < 0 ? -1f : 1f;
                spinRear = Mathf.Repeat(spinRear + roll + Wheelspin * spinDir * 1400f * dt, 360f);
            }
            steerShown = Mathf.MoveTowards(steerShown, lastSteerAngle, 140f * dt);
            Quaternion steerRot = Quaternion.Euler(0f, steerShown, 0f);
            if (wheelFL) wheelFL.localRotation = steerRot * Quaternion.Euler(spinFront, 0f, 0f);
            if (wheelFR) wheelFR.localRotation = steerRot * Quaternion.Euler(spinFront, 0f, 0f);
            if (wheelRL) wheelRL.localRotation = Quaternion.Euler(spinRear, 0f, 0f);
            if (wheelRR) wheelRR.localRotation = Quaternion.Euler(spinRear, 0f, 0f);

            // ---- body: dive under braking, squat under power, lean out of bends
            if (bodyPivot)
            {
                float aLong = (vLong - lastVLong) / dt;
                float aLat = yawRate * Mathf.Deg2Rad * vLong;                       // centripetal, toward the bend
                Vector2 target = new Vector2(
                    Mathf.Clamp(-aLong * pitchPerAccel, -maxPitch, maxPitch),       // + pitch = nose down
                    Mathf.Clamp(aLat * rollPerAccel, -maxRoll, maxRoll));           // + roll = left side down
                // under-damped spring: about 1.2 Hz with a small overshoot. Integrated in steps of at most 1/120 s:
                // in one big step (a hitch, or the slow batch test) the explicit spring blew up to a 17 degree dive.
                int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 30);
                float h = dt / steps;
                for (int s = 0; s < steps; s++)
                {
                    leanVel += ((target - lean) * 55f - leanVel * 8.5f) * h;
                    lean += leanVel * h;
                }
                lean.x = Mathf.Clamp(lean.x, -maxPitch * 1.4f, maxPitch * 1.4f);
                lean.y = Mathf.Clamp(lean.y, -maxRoll * 1.4f, maxRoll * 1.4f);
                bodyPivot.localRotation = pivotRest * Quaternion.Euler(lean.x, 0f, lean.y);
            }
            lastVLong = vLong;
        }

        /// <summary>A car nobody drives settles: body level, front wheels straight (called once on exit).</summary>
        void ResetVisuals()
        {
            lean = leanVel = Vector2.zero;
            lastSteerAngle = 0f;
            lastVLong = 0f;
            if (bodyPivot) bodyPivot.localRotation = pivotRest;
        }
    }
}
